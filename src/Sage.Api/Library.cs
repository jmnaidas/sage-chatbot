using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.IO.Compression;
using Npgsql;

namespace Sage.Api;

public record LibraryChange(string Action,Guid Id=default,string Name="",string Description="",string Preference="",string Language="",Guid? Association=null,bool Enabled=false,int Rank=0);

public partial class ConversationStore
{
    internal static bool LibraryScope(string scope)=>scope is {Length:35} && scope.StartsWith("kb:",StringComparison.Ordinal) && Guid.TryParseExact(scope[3..],"N",out _);
    private static readonly string[] Presets=["General","Engineering","Coding","Travel","Beauty and Skincare","Fashion","Portfolio Projects","Personal","Gaming","Finance","Creative Writing"];
    private static async Task Access(NpgsqlConnection c,string owner,Guid space)
    {
        await Lock(c,owner);
        if(await Value(c,"SELECT true FROM sage.membership WHERE owner_id=@owner AND workspace_id=@space",new{owner,space}) is not true)throw Missing();
    }
    private static string Clean(string? text,int max,bool optional=false)
    {
        if(text==null||text.Length>max||(!optional&&string.IsNullOrWhiteSpace(text))||text.Any(char.IsControl))throw new ChatFault(400,"invalid_text");
        return text.Trim();
    }

    private string LatestManifest()
    {
        try{
            var path=Path.Combine(Sage.Infrastructure.Persistence.DatabaseTarget.Folder(target.Target),"backups");
            var folder=new DirectoryInfo(path);
            if(!folder.Exists||folder.Attributes.HasFlag(FileAttributes.ReparsePoint))return "";
            return folder.EnumerateFiles("*.manifest").Where(f=>!f.Attributes.HasFlag(FileAttributes.ReparsePoint))
                .MaxBy(f=>f.LastWriteTimeUtc)?.LastWriteTimeUtc.ToString("O")??"";
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){return "";}
    }

    internal async Task<JsonElement> Catalog(string owner,Guid space)
    {
        await EnsureWriter();
        await using var c=await Open();
        await using var tx=await c.BeginTransactionAsync();
        await Access(c,owner,space);
        var args=new{space,owner,manifest=LatestManifest()};
        if(await Run(c,"INSERT INTO sage.personalization(workspace_id,owner_id) VALUES(@space,@owner) ON CONFLICT DO NOTHING",args)==1)
            await Run(c,"""
                INSERT INTO sage.topic(id,workspace_id,owner_id,name,preset,rank)
                SELECT gen_random_uuid(),@space,@owner,title,true,ord FROM unnest(@presets) WITH ORDINALITY AS t(title,ord)
                """,new{space,owner,presets=Presets});
        var text=await Value(c,"""
            SELECT json_build_object('manifest',@manifest,'suggestions',p.suggestions,
            'exhausted',(SELECT count(*) FROM sage.operation o JOIN sage.deletion d ON o.id=d.id
                WHERE d.owner_id=@owner AND d.workspace_id=@space AND o.state='exhausted'),
            'topics',(SELECT coalesce(json_agg(t ORDER BY pinned DESC,rank,name),'[]') FROM
                (SELECT id,name,preference,language,library_id,pinned,rank,uses,last_used,preset FROM sage.topic
                 WHERE workspace_id=@space AND owner_id=@owner)t),
            'libraries',(SELECT coalesce(json_agg(x ORDER BY name),'[]') FROM
               (SELECT l.id,l.name,l.description,l.revision,
                (SELECT coalesce(json_agg(y ORDER BY created_at DESC),'[]') FROM
                    (SELECT d.id,d.created_at,d.active,d.latest,e.filename,e.number,e.hash,b.state,b.stage,b.reason,b.tries,
                     (SELECT sum(octet_length(content)) FROM sage.edition WHERE document_id=d.id) bytes,
                     (SELECT json_agg(json_build_object('id',v.id,'number',v.number,'filename',v.filename,'created',v.created_at)
                        ORDER BY v.number DESC) FROM sage.edition v WHERE v.document_id=d.id) versions
                     FROM sage.document d JOIN sage.build b ON b.id=d.latest JOIN sage.edition e ON b.edition_id=e.id
                     WHERE d.library_id=l.id AND d.deleted_at IS NULL)y) documents
                FROM sage.library l WHERE l.owner_id=@owner AND l.workspace_id=@space AND l.deleted_at IS NULL)x))
            ::text FROM sage.personalization p WHERE workspace_id=@space AND owner_id=@owner
            """,args);
        await tx.CommitAsync();
        return JsonSerializer.Deserialize<JsonElement>((string)text!);
    }

    internal async Task Change(string owner,Guid space,LibraryChange input)
    {
        await EnsureWriter();
        await using var c=await Open();
        await using var tx=await c.BeginTransactionAsync();
        await Access(c,owner,space);
        var action=input.Action;
        var id=input.Id;
        var args=new{owner,space,id,enabled=input.Enabled};
        if(action is "library" or "topic")
        {
            var name=Clean(input.Name,100);
            var description=Clean(input.Description,500,true);
            var pref=Clean(input.Preference,300,true);
            var language=Clean(input.Language,32,true);
            var association=input.Association??Guid.Empty;
            if(association!=Guid.Empty&&await Value(c,"SELECT true FROM sage.library WHERE id=@association AND owner_id=@owner AND workspace_id=@space AND deleted_at IS NULL",new{owner,space,association}) is not true)throw Missing();
            string sql=action=="library"
                ? id==Guid.Empty?"INSERT INTO sage.library(id,workspace_id,owner_id,name,description) VALUES(gen_random_uuid(),@space,@owner,@name,@description)"
                  :"UPDATE sage.library SET name=@name,description=@description WHERE id=@id AND owner_id=@owner AND workspace_id=@space AND deleted_at IS NULL"
                : id==Guid.Empty?"""
                  INSERT INTO sage.topic(id,workspace_id,owner_id,name,preference,language,library_id,pinned,rank)
                  VALUES(gen_random_uuid(),@space,@owner,@name,@pref,@language,nullif(@association,@zero),@enabled,@rank)
                  """:"""
                  UPDATE sage.topic SET name=@name,preference=@pref,language=@language,library_id=nullif(@association,@zero),pinned=@enabled,rank=@rank
                  WHERE id=@id AND workspace_id=@space AND owner_id=@owner
                  """;
            if(await Run(c,sql,new{owner,space,id,name,description,pref,language,association,zero=Guid.Empty,enabled=input.Enabled,rank=input.Rank})!=1)throw Missing();
        }
        else if(action is "cancel" or "retry" or "rebuild")
        {
            await using var q=Cmd(c,"""
               SELECT b.edition_id,b.state FROM sage.document d JOIN sage.library l ON d.library_id=l.id JOIN sage.build b ON b.id=d.latest
               WHERE d.id=@id AND l.workspace_id=@space AND l.owner_id=@owner AND l.deleted_at IS NULL AND d.deleted_at IS NULL FOR UPDATE OF d,b
               """,args);
            await using var row=await q.ExecuteReaderAsync();
            if(!await row.ReadAsync())throw Missing();
            var edition=row.GetGuid(0);var state=row.GetString(1);await row.CloseAsync();
            if(action=="cancel" && state is "queued" or "processing")
                await Run(c,"UPDATE sage.build SET state='cancelled',fence=NULL,stage='cancelled' WHERE id=(SELECT latest FROM sage.document WHERE id=@id)",args);
            else if(action=="retry" && state is "failed" or "cancelled" || action=="rebuild"&&state=="ready")
                await Queue(c,id,edition,Guid.NewGuid());
            else throw Conflict();
        }
        else
        {
            var sql=action switch{
               "suggestions"=>"UPDATE sage.personalization SET suggestions=@enabled WHERE workspace_id=@space AND owner_id=@owner",
               "clear"=>"UPDATE sage.topic SET uses=0,last_used=NULL WHERE workspace_id=@space AND owner_id=@owner",
               "reset"=>"UPDATE sage.topic SET preference='',language='',library_id=NULL WHERE id=@id AND workspace_id=@space AND owner_id=@owner",
               "remove"=>"""
                   UPDATE sage.conversation SET topic_id=NULL WHERE topic_id=@id AND workspace_id=@space AND owner_id=@owner;
                   DELETE FROM sage.topic WHERE id=@id AND workspace_id=@space AND owner_id=@owner AND NOT preset
                   """,
               _=>throw new ChatFault(400,"unknown_action")};
            if(action=="remove"&&await Value(c,"SELECT true FROM sage.topic WHERE id=@id AND owner_id=@owner AND workspace_id=@space AND NOT preset",args) is not true)throw Missing();
            if(await Run(c,sql,args)<1)throw Missing();
        }
        await tx.CommitAsync();
    }
    private static Task<int> Queue(NpgsqlConnection c,Guid id,Guid edition,Guid build)=>Run(c,"""
        UPDATE sage.build SET state='cancelled',fence=NULL WHERE id=(SELECT latest FROM sage.document WHERE id=@id) AND state IN ('queued','processing');
        INSERT INTO sage.build(id,edition_id) VALUES(@build,@edition);
        UPDATE sage.document SET latest=@build WHERE id=@id
        """,new{id,edition,build});

    internal async Task<Guid> Upload(string owner,Guid space,Guid library,Guid? replace,string name,HttpRequest request,CancellationToken ct)
    {
        const int max=20*1024*1024;
        name=Clean(name,140);
        if(name!=Path.GetFileName(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.Contains("..")||name.Any(ch=>char.GetUnicodeCategory(ch)==System.Globalization.UnicodeCategory.Format))throw new ChatFault(400,"unsafe_name");
        var kind=Path.GetExtension(name).ToLowerInvariant();
        if(kind is not (".txt" or ".md" or ".pdf" or ".docx" or ".note"))throw new ChatFault(415,"unsupported_format");
        if(request.ContentLength is null or <=0 or >max)throw new ChatFault(413,"limit_20_MiB");
        await EnsureWriter();
        await using var c=await Open();
        var info=new{space,library,owner};
        const string authorized="SELECT true FROM sage.library l JOIN sage.membership m USING(owner_id,workspace_id) WHERE l.id=@library AND l.workspace_id=@space AND l.owner_id=@owner AND l.deleted_at IS NULL";
        if(await Value(c,authorized,info) is not true)throw Missing();
        var bytes=new byte[(int)request.ContentLength.Value];
        await request.Body.ReadExactlyAsync(bytes,ct);
        if(kind==".pdf"&&!bytes.AsSpan().StartsWith("%PDF-"u8)||kind==".docx"&&!bytes.AsSpan().StartsWith("PK\x03\x04"u8))throw new ChatFault(415,"signature_mismatch");
        if(kind is ".txt" or ".md" or ".note"){
            try{
                var text=new UTF8Encoding(false,true).GetString(bytes);
                if(string.IsNullOrWhiteSpace(text)||text.Any(ch=>char.IsControl(ch)&&ch is not ('\n' or '\t' or '\r')))throw new ChatFault(415,"plain_utf8_required");
            }catch(DecoderFallbackException){throw new ChatFault(415,"plain_utf8_required");}
        }
        var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        await using var tx=await c.BeginTransactionAsync(ct);
        await Access(c,owner,space);
        if(await Value(c,authorized,info) is not true)throw Missing();
        if(await Value(c,"SELECT true FROM sage.document d JOIN sage.edition e ON e.document_id=d.id WHERE d.library_id=@library AND d.deleted_at IS NULL AND e.hash=@hash",new{library,hash}) is true)throw new ChatFault(409,"duplicate_content");
        if(await Value(c,"SELECT coalesce(sum(octet_length(content)),0)::bigint FROM sage.edition e JOIN sage.document d ON e.document_id=d.id JOIN sage.library l ON l.id=d.library_id WHERE l.workspace_id=@space AND l.owner_id=@owner",info) is long used && used+bytes.Length>100*1024*1024)throw new ChatFault(413,"workspace_quota");
        var id=replace??Guid.NewGuid();var build=Guid.NewGuid();var edition=Guid.NewGuid();
        if(replace==null)await Run(c,"INSERT INTO sage.document(id,library_id,latest) VALUES(@id,@library,@build)",new{id,library,build});
        else if(await Value(c,"SELECT true FROM sage.document WHERE id=@id AND library_id=@library AND deleted_at IS NULL FOR UPDATE",new{id,library}) is not true)throw Missing();
        await Run(c,"INSERT INTO sage.edition(id,document_id,number,filename,kind,hash,content) SELECT @edition,@id,coalesce(max(number),0)+1,@name,@kind,@hash,@bytes FROM sage.edition WHERE document_id=@id",new{edition,id,name,kind,hash,bytes});
        await Queue(c,id,edition,build);
        await tx.CommitAsync(ct);
        return id;
    }
    private static async Task ApplySource(NpgsqlConnection c,Intent intent)
    {
        var args=new{owner=intent.Owner,space=intent.Workspace,id=intent.Conversation,whole=intent.Kind=="library"};
        await Run(c,"""
            UPDATE sage.library SET deleted_at=now(),name='Removed',description=''
             WHERE @whole AND id=@id AND owner_id=@owner AND workspace_id=@space AND deleted_at IS NULL;
            UPDATE sage.topic SET library_id=NULL WHERE @whole AND library_id=@id AND owner_id=@owner AND workspace_id=@space;
            UPDATE sage.document d SET deleted_at=now(),active=NULL FROM sage.library l
              WHERE d.library_id=l.id AND l.owner_id=@owner AND l.workspace_id=@space AND d.deleted_at IS NULL
              AND ((@whole AND l.id=@id) OR (NOT @whole AND d.id=@id));
            UPDATE sage.build b SET state='cancelled',fence=NULL FROM sage.edition e JOIN sage.document d ON d.id=e.document_id
              JOIN sage.library l ON l.id=d.library_id WHERE b.edition_id=e.id AND d.deleted_at IS NOT NULL
              AND l.owner_id=@owner AND l.workspace_id=@space AND b.state IN ('queued','processing');
            UPDATE sage.conversation c SET revision=revision+1 WHERE c.owner_id=@owner AND c.workspace_id=@space AND EXISTS(
                SELECT FROM sage.citation x JOIN sage.document d ON x.document_id=d.id WHERE x.conversation_id=c.id AND d.deleted_at IS NOT NULL AND length(x.excerpt)>0);
            UPDATE sage.message m SET body='Source removed. Answer unavailable.',revision=revision+1,updated_at=now()
              WHERE m.owner_id=@owner AND m.workspace_id=@space AND m.role='assistant' AND m.body<>'Source removed. Answer unavailable.' AND EXISTS(
                SELECT FROM sage.citation x JOIN sage.document d ON x.document_id=d.id WHERE x.message_id=m.id AND d.deleted_at IS NOT NULL);
            UPDATE sage.citation x SET excerpt='',source='Unavailable',title='Removed source',locator=NULL
              FROM sage.document d WHERE x.document_id=d.id AND x.owner_id=@owner AND x.workspace_id=@space
              AND d.deleted_at IS NOT NULL AND x.excerpt<>''
            """,args);
    }

    internal async Task<JsonElement> Preview(string owner,Guid space,Guid edition,Guid? build)
    {
        await EnsureWriter();
        await using var c=await Open();
        var data=await Value(c,"""
            SELECT json_build_object('name',e.filename,'version',e.number,'current',d.active=b.id,
               'passages',(SELECT json_agg(t ORDER BY position) FROM
                 (SELECT locator,body,position FROM sage.passage WHERE build_id=b.id ORDER BY position LIMIT 100)t))::text
            FROM sage.library l JOIN sage.membership m USING(owner_id,workspace_id)
            JOIN sage.document d ON d.library_id=l.id JOIN sage.edition e ON e.document_id=d.id
            JOIN sage.build b ON b.edition_id=e.id
            WHERE l.workspace_id=@space AND l.owner_id=@owner AND l.deleted_at IS NULL AND d.deleted_at IS NULL
             AND e.id=@edition AND (@build='00000000-0000-0000-0000-000000000000'::uuid OR b.id=@build) AND b.state IN ('ready','superseded') ORDER BY b.created_at DESC LIMIT 1
            """,new{space,owner,edition,build=build??Guid.Empty});
        return JsonSerializer.Deserialize<JsonElement>(data as string??throw Missing());
    }
}

internal static class LibraryRoutes
{
    private static string Owner(HttpContext c)=>c.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    internal static void MapLibrary(this WebApplication app)
    {
        var api=app.MapGroup("/api/workspaces/{space:guid}/library").RequireAuthorization();
        api.MapGet("",(Guid space,HttpContext ctx,ConversationStore store)=>store.Catalog(Owner(ctx),space));
        api.MapPost("",async(Guid space,LibraryChange input,HttpContext ctx,ConversationStore store)=>{
            try{await store.Change(Owner(ctx),space,input);return Results.NoContent();}
            catch(PostgresException ex)when(ex.SqlState=="23505"){return Results.Conflict(new{code="name_already_used"});}
        });
        api.MapPost("/{library:guid}/upload",async(Guid space,Guid library,string name,Guid? replace,HttpContext ctx,ConversationStore store,CancellationToken ct)=>
            Results.Ok(new{id=await store.Upload(Owner(ctx),space,library,replace,name,ctx.Request,ct)}));
        api.MapGet("/preview/{edition:guid}",(Guid space,Guid edition,Guid? build,HttpContext ctx,ConversationStore store)=>store.Preview(Owner(ctx),space,edition,build));
        api.MapDelete("/{kind}/{id:guid}",async(Guid space,string kind,Guid id,HttpContext ctx,ConversationStore store)=>{
            if(kind is not ("document" or "library")||ctx.Request.Headers["X-Sage-Confirm"]!=id.ToString())return Results.BadRequest();
            await store.Delete(Owner(ctx),id,kind,space);return Results.NoContent();
        });
    }
}
