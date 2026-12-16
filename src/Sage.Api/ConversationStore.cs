using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;
using Sage.Infrastructure.Persistence;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Sage.Persistence.Tests")]
namespace Sage.Api;

public record CreateChat(Guid CreateKey,string Title,string Mode="general",string Scope="");
public record ChangeTitle(string Title,long Revision);
public sealed class ChatFault(int status,string code) : Exception(code)
{
    public int Status=>status;
}
public sealed record Admission(Guid Conversation,Guid Attempt,Guid Response,AiMessage[] History,string? Existing=null,string? Style=null);
public interface IStreamJournal
{
    Task<Admission> Admit(string owner,string sid,StreamInput input,AiSettings settings);
    Task Write(Admission turn,string state,string text,EvidenceChunk[] evidence,string origin);
    Task<bool> Cancel(string owner,string sid,Guid request);
}

public partial class ConversationStore(DatabaseTarget target) : IStreamJournal
{
    internal Action<string>? FaultBoundary { private get; set; }
    private async Task CommitTurn(NpgsqlTransaction tx,string stage)
    {
        FaultBoundary?.Invoke(stage+".before");
        await tx.CommitAsync();
        FaultBoundary?.Invoke(stage+".after");
    }
    internal const string Corpus="f8068a31fd09f64b4048706c64643aacad17cb97f4ca1d3238c0b31ca9d67309";

    private static string Hash(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    private const string Allowed="""
        c.owner_id=@owner AND c.deleted_at IS NULL AND EXISTS
        (SELECT FROM sage.membership m WHERE m.owner_id=c.owner_id AND m.workspace_id=c.workspace_id)
        """;
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    private static ChatFault Missing()=>new(404,"unavailable");
    private static ChatFault Conflict()=>new(409,"revision_or_request_conflict");
    internal async Task<NpgsqlConnection> Open()
    {
        var c=target.Runtime();
        try {await c.OpenAsync();await target.VerifyAsync(c,false,default);return c;}
        catch {await c.DisposeAsync();throw;}
    }
    private static NpgsqlCommand Cmd(NpgsqlConnection c,string sql,object args)
    {
        var q=new NpgsqlCommand(sql,c);
        foreach(var p in args.GetType().GetProperties())
            q.Parameters.AddWithValue(p.Name,p.GetValue(args)??DBNull.Value);
        return q;
    }
    private static async Task<int> Run(NpgsqlConnection c,string sql,object args)
    {
        await using var q=Cmd(c,sql,args);
        return await q.ExecuteNonQueryAsync();
    }
    private static async Task<object?> Value(NpgsqlConnection c,string sql,object args)
    {
        await using var q=Cmd(c,sql,args);
        return await q.ExecuteScalarAsync();
    }
    private static async Task Lock(NpgsqlConnection c,string owner)=>
        await Run(c,"SELECT pg_advisory_xact_lock(hashtextextended(@owner,113))",new{owner});

    private static void Validate(string title,string mode,string scope)
    {
        if(string.IsNullOrWhiteSpace(title)||title.Length>120||title.Any(char.IsControl)||
           !(mode=="general" && scope=="" || mode=="knowledge" && (scope==KnowledgeSlice.Scope||LibraryScope(scope))))
            throw new ChatFault(400,"invalid_conversation");
    }
    private static async Task<Guid> Insert(NpgsqlConnection c,string owner,Guid space,CreateChat input)
    {
        Validate(input.Title,input.Mode,input.Scope);
        if(input.CreateKey==Guid.Empty)throw new ChatFault(400,"missing_key");
        if(LibraryScope(input.Scope)&&await Value(c,"SELECT true FROM sage.library WHERE id=@lib AND owner_id=@owner AND workspace_id=@space AND deleted_at IS NULL",new{lib=Guid.Parse(input.Scope[3..]),owner,space}) is not true)throw Missing();
        var args=new {owner,space,key=input.CreateKey,title=input.Title.Trim(),mode=input.Mode,scope=input.Scope};
        var id=await Value(c,"""
            INSERT INTO sage.conversation(id,owner_id,workspace_id,create_key,title,mode,scope)
            SELECT gen_random_uuid(),owner_id,workspace_id,@key,@title,@mode,@scope FROM sage.membership
              WHERE workspace_id=@space AND owner_id=@owner
            ON CONFLICT(owner_id,create_key) DO NOTHING RETURNING id
            """,args);
        if(id is Guid created)return created;
        return await Value(c,"SELECT c.id FROM sage.conversation c WHERE "+Allowed+
            " AND workspace_id=@space AND create_key=@key AND mode=@mode AND scope=@scope",args) is Guid prior ? prior : throw Missing();
    }
    public async Task<Guid> Create(string owner,Guid space,CreateChat input)
    {
        await EnsureWriter();
        await using var c=await Open();
        await using var tx=await c.BeginTransactionAsync();
        await Lock(c,owner);
        if(await Value(c,"SELECT epoch FROM sage.writer FOR SHARE",new{}) is not Guid current || current!=epoch)throw new ChatFault(503,"writer_lost");
        var id=await Insert(c,owner,space,input);
        await tx.CommitAsync();
        return id;
    }

    public async Task<object> List(string owner,Guid space,int offset)
    {
        if(offset<0 || offset>100000)throw new ChatFault(400,"page");
        await EnsureWriter();
        await using var c=await Open();
        var args=new{owner,space,offset};
        if(await Value(c,"SELECT true FROM sage.membership WHERE owner_id=@owner AND workspace_id=@space",args) is not true)throw Missing();
        await using var q=Cmd(c,"SELECT id,title,mode,scope,revision,updated_at FROM sage.conversation c WHERE "+Allowed+
           " AND workspace_id=@space ORDER BY updated_at DESC,id DESC LIMIT 50 OFFSET @offset",args);
        await using var r=await q.ExecuteReaderAsync();
        var list=new List<object>();
        while(await r.ReadAsync())list.Add(new{id=r.GetGuid(0),title=r.GetString(1),mode=r.GetString(2),scope=r.GetString(3),revision=r.GetInt64(4),updatedAt=r.GetDateTime(5)});
        return list;
    }
    public async Task<object> Read(string owner,Guid id,long before)
    {
        await EnsureWriter();
        await using var c=await Open();
        var args=new{owner,id,before};
        var rows=new List<object>();
        await using var q=Cmd(c,"""
            SELECT c.title,c.mode,c.scope,c.revision,h.id,h.ordinal,h.role,CASE WHEN EXISTS(SELECT FROM sage.citation z WHERE z.message_id=h.id AND z.document_id IS NOT NULL AND z.excerpt='') THEN 'Source removed. Answer unavailable.' ELSE h.body END,h.state,h.created_at,h.request_id,
                (SELECT json_agg(json_build_object('chunkId',e.chunk_id,'source',e.source,'version',e.version,
                    'document',e.document_id,'edition',e.edition_id,'build',e.build_id,
                    'historical',e.build_id IS NOT NULL AND NOT EXISTS(SELECT FROM sage.document d WHERE d.active=e.build_id),
                    'title',e.title,'text',e.excerpt,'corpus',e.corpus,'digest',e.digest) ORDER BY e.position)::text
                 FROM sage.citation e WHERE e.message_id=h.id AND e.owner_id=c.owner_id AND e.workspace_id=c.workspace_id),h.simulated,h.model,h.origin,c.topic_id
            FROM sage.conversation c LEFT JOIN LATERAL
             (SELECT m.*,a.request_id,a.simulated,a.model,a.origin FROM sage.message m JOIN sage.attempt a ON a.id=m.attempt_id
              WHERE m.conversation_id=c.id AND m.owner_id=c.owner_id AND m.workspace_id=c.workspace_id AND m.ordinal<@before
              ORDER BY m.ordinal DESC LIMIT 50) h ON true
            WHERE c.id=@id AND
            """+" "+Allowed+" ORDER BY h.ordinal",args);
        await using var r=await q.ExecuteReaderAsync();
        if(!await r.ReadAsync())throw Missing();
        var result=new{id,topic=r.IsDBNull(15)?(Guid?)null:r.GetGuid(15),title=r.GetString(0),mode=r.GetString(1),scope=r.GetString(2),revision=r.GetInt64(3),messages=rows};
        do
        {
            if(!r.IsDBNull(4))rows.Add(new{id=r.GetGuid(4),ordinal=r.GetInt64(5),role=r.GetString(6),body=r.GetString(7),
                state=r.GetString(8),createdAt=r.GetDateTime(9),requestId=r.GetGuid(10),
                simulated=r.GetBoolean(12),model=r.GetString(13),origin=r.GetString(14),
                evidence=JsonSerializer.Deserialize<JsonElement>(r.IsDBNull(11)?"[]":r.GetString(11))});
        }while(await r.ReadAsync());
        return result;
    }
    public async Task Rename(string owner,Guid id,ChangeTitle input)
    {
        Validate(input.Title,"general","");
        await EnsureWriter();
        await using var c=await Open();
        var args=new{owner,id,title=input.Title.Trim(),revision=input.Revision};
        if(await Run(c,"UPDATE sage.conversation c SET title=@title,revision=revision+1,updated_at=now() WHERE "+Allowed+
            " AND id=@id AND revision=@revision",args)!=1)
        {
            if(await Value(c,"SELECT true FROM sage.conversation c WHERE "+Allowed+" AND id=@id",args) is true)throw Conflict();
            throw Missing();
        }
    }

    public async Task<Admission> Admit(string owner,string sid,StreamInput input,AiSettings settings)
    {
        await EnsureWriter();
        await using var c=await Open();
        await using var tx=await c.BeginTransactionAsync();
        await Lock(c,owner);
        if(await Value(c,"SELECT epoch FROM sage.writer FOR SHARE",new{}) is not Guid current || current!=epoch)throw new ChatFault(503,"writer_lost");
        var request=Guid.Parse(input.RequestId);
        var id=input.ConversationId;
        if(id is null)
        {
            var personal=await Value(c,"SELECT id FROM sage.workspace WHERE owner_id=@owner AND kind='personal'",new{owner});
            if(personal is not Guid space)throw Missing();
            var name=new string(input.Prompt.Where(ch=>!char.IsControl(ch) && !char.IsSurrogate(ch)).Take(60).ToArray()).Trim();
            id=await Insert(c,owner,space,new(request,name.Length==0?"New conversation":name,input.Mode,input.Scope));
        }
        var args=new{owner,id,request,prompt=input.Prompt,mode=input.Mode,scope=input.Scope};
        if(await Value(c,"SELECT true FROM sage.conversation c WHERE "+Allowed+" AND id=@id AND mode=@mode AND scope=@scope FOR UPDATE",args) is not true)throw Missing();
        if(await Value(c,"SELECT true FROM sage.receipt WHERE owner_id=@owner AND request_id=@request",args) is true)
        {
            await using var existing=Cmd(c,"""
                SELECT a.id,r.id,a.state FROM sage.attempt a JOIN sage.message u ON u.attempt_id=a.id AND u.role='user'
                JOIN sage.message r ON r.attempt_id=a.id AND r.role='assistant'
                WHERE a.owner_id=@owner AND a.conversation_id=@id AND a.request_id=@request AND u.body=@prompt
                """,args);
            await using var row=await existing.ExecuteReaderAsync();
            if(!await row.ReadAsync())throw Conflict();
            return new(id.Value,row.GetGuid(0),row.GetGuid(1),[],row.GetString(2));
        }
        if(await Value(c,"SELECT true FROM sage.attempt WHERE owner_id=@owner AND finished_at IS NULL",args) is true)
            throw new ChatFault(409,"generation_running");
        if(LibraryScope(input.Scope) && await Value(c,"SELECT true FROM sage.library l JOIN sage.conversation c ON c.owner_id=l.owner_id AND c.workspace_id=l.workspace_id WHERE c.id=@id AND l.owner_id=@owner AND l.id=@lib AND l.deleted_at IS NULL",new{id,owner,lib=Guid.Parse(input.Scope[3..])}) is not true)throw Missing();
        if(input.Mode=="knowledge" && input.Scope==KnowledgeSlice.Scope && await Value(c,"SELECT true FROM sage.attempt WHERE conversation_id=@id AND corpus<>@corpus",new{id,corpus=Corpus}) is true)
            throw new ChatFault(409,"corpus_changed");
        string? style=null;
        if(input.Topic is Guid topic){
            if(input.ConversationId==null){
                if(await Run(c,"UPDATE sage.conversation c SET topic_id=t.id FROM sage.topic t WHERE c.id=@id AND t.id=@topic AND t.workspace_id=c.workspace_id AND t.owner_id=c.owner_id AND c.owner_id=@owner",new{owner,id,topic})!=1)throw Missing();
            }
            style=await Value(c,"""
                UPDATE sage.topic t SET uses=uses+1,last_used=now() FROM sage.conversation c
                WHERE t.id=@topic AND t.id=c.topic_id AND c.id=@id AND t.owner_id=@owner AND c.workspace_id=t.workspace_id
                RETURNING json_build_object('topic',t.name,'style',t.preference,'language',t.language)::text
                """,new{topic,id,owner}) as string??throw Missing();
        }else if(await Value(c,"SELECT topic_id IS NOT NULL FROM sage.conversation WHERE id=@id",args) is true)throw Conflict();
        var turn=new Admission(id.Value,Guid.NewGuid(),Guid.NewGuid(),await Context(c,owner,id.Value,input.Mode,settings.Provider),Style:style);
        await Run(c,"""
            INSERT INTO sage.receipt SELECT owner_id,@request,workspace_id,id,'accepted' FROM sage.conversation WHERE id=@id AND owner_id=@owner;
            INSERT INTO sage.attempt(id,owner_id,workspace_id,conversation_id,request_id,session_hash,epoch,state,provider,model,embedding,simulated,corpus)
                SELECT @attempt,owner_id,workspace_id,id,@request,@session,@epoch,'accepted',@provider,@model,@embedding,@simulation,@corpus
                FROM sage.conversation WHERE id=@id AND owner_id=@owner;
            INSERT INTO sage.message(id,workspace_id,owner_id,conversation_id,attempt_id,ordinal,role,body,state)
                SELECT p.mid,c.workspace_id,c.owner_id,c.id,@attempt,c.next_ordinal+p.delta,p.role,p.body,p.state
                FROM sage.conversation c CROSS JOIN (VALUES(gen_random_uuid(),0,'user',@prompt,'completed'),
                      (@response,1,'assistant','','accepted')) p(mid,delta,role,body,state) WHERE c.id=@id AND c.owner_id=@owner;
            UPDATE sage.conversation SET next_ordinal=next_ordinal+2,revision=revision+1,updated_at=now() WHERE id=@id AND owner_id=@owner;
            """,new{owner,id,request,session=Hash(sid),epoch=epoch,attempt=turn.Attempt,response=turn.Response,prompt=input.Prompt,
                provider=settings.Provider,model=settings.GenerationModel,embedding=input.Mode=="knowledge"?settings.EmbeddingModel:"",
                simulation=settings.Provider=="deterministic",corpus=LibraryScope(input.Scope)?input.Scope:input.Mode=="knowledge"?Corpus:""});
        await CommitTurn(tx,"admit");
        return turn;
    }

    private static async Task<AiMessage[]> Context(NpgsqlConnection c,string owner,Guid id,string mode,string provider)
    {
        if(mode!="general")return [];
        await using var q=Cmd(c,"""
            SELECT m.role,m.body FROM sage.message m JOIN sage.attempt a ON a.id=m.attempt_id
            WHERE m.owner_id=@owner AND m.conversation_id=@id AND a.state='completed' AND a.provider=@provider
            ORDER BY m.ordinal DESC LIMIT 8
            """,new{owner,id,provider});
        await using var r=await q.ExecuteReaderAsync();
        List<AiMessage> messages=[];
        while(await r.ReadAsync()) messages.Insert(0,new(r.GetString(0),r.GetString(1)));
        while(messages.Count>=2 && messages.Sum(m=>m.Content.Length)>8000)messages.RemoveRange(0,2);
        return messages.ToArray();
    }
}
