using Npgsql;
namespace Sage.Api;

public partial class ConversationStore
{
    public async Task Write(Admission turn,string state,string text,EvidenceChunk[] evidence,string origin)
    {
        if(state is not ("running" or "completed" or "cancelled" or "failed" or "interrupted") ||
            (evidence.Length>0 && state!="completed")) throw new InvalidOperationException();
        await using var c=await Open();
        await using var tx=await c.BeginTransactionAsync();
        var args=new {id=turn.Attempt,epoch=epoch,body=text,state,origin,response=turn.Response};
        var valid=await Value(c,"""
            UPDATE sage.attempt a SET state=@state,origin=@origin,revision=a.revision+1,
              lease=now()+interval '30 seconds',
              first_at=CASE WHEN @body<>'' THEN coalesce(first_at,now()) ELSE first_at END,
              finished_at=CASE WHEN @state='running' THEN NULL ELSE now() END,
              failure=CASE WHEN @state IN ('failed','interrupted') THEN @state ELSE NULL END
            FROM sage.conversation c WHERE a.conversation_id=c.id AND c.deleted_at IS NULL
              AND a.id=@id AND a.epoch=@epoch AND EXISTS(SELECT FROM sage.writer WHERE epoch=@epoch) AND a.finished_at IS NULL AND a.lease>now()
              AND (a.state<>'cancel_requested' OR @state='cancelled')
            RETURNING c.mode
            """,args);
        if(valid is not string mode)throw new OperationCanceledException();
        if(await Run(c,"""
            UPDATE sage.message SET body=@body,state=@state,revision=revision+1,updated_at=now()
            WHERE id=@response AND attempt_id=@id AND role='assistant' AND starts_with(@body,body)
            """,args)!=1)throw Conflict();
        await Run(c,"""
            UPDATE sage.receipt r SET outcome=@state FROM sage.attempt a
            WHERE a.id=@id AND r.owner_id=a.owner_id AND r.request_id=a.request_id
            """,args);
        var position=0;
        foreach(var e in evidence.DistinctBy(x=>x.ChunkId))
        {
            if(mode=="knowledge" && e.Build!=null){await SaveSource(c,turn,e,position++);continue;}
            if(mode!="knowledge" || !KnowledgeSlice.IsOriginal(e))throw Conflict();
            var excerpt=KnowledgeSlice.Excerpt(e.Text);
            await Run(c,"""
                INSERT INTO sage.citation(workspace_id,owner_id,conversation_id,message_id,position,corpus,chunk_id,version,source,title,excerpt,digest)
                SELECT workspace_id,owner_id,conversation_id,id,@position,@corpus,@chunk,@version,@source,@title,@excerpt,@digest
                FROM sage.message WHERE id=@response AND state='completed'
                """,new{position=position++,corpus=Corpus,chunk=e.ChunkId,version=e.Version,source=e.Source,title=e.Title,excerpt,digest=Hash(excerpt),response=turn.Response});
        }
        await CommitTurn(tx,state);
    }
    public async Task<bool> Cancel(string owner,string sid,Guid request)
    {
        await using var c=await Open();
        return await Run(c,"""
            UPDATE sage.attempt SET state='cancel_requested',cancelled_at=now(),revision=revision+1
            WHERE owner_id=@owner AND request_id=@request AND session_hash=@session AND finished_at IS NULL
            """,new{owner,request,session=Hash(sid)})==1;
    }
}

internal static class HistoryEndpoints
{
    private static string Owner(HttpContext ctx)=>ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)!.Value;
    public static void MapHistory(this WebApplication app)
    {
        var routes=app.MapGroup("/api").RequireAuthorization();
        routes.MapGet("/workspaces/{space:guid}/chats",(Guid space,int? offset,HttpContext ctx,ConversationStore store)=>
            store.List(Owner(ctx),space,offset??0));
        routes.MapPost("/workspaces/{space:guid}/chats",async (Guid space,CreateChat input,HttpContext ctx,ConversationStore store)=>
            Results.Ok(new{id=await store.Create(Owner(ctx),space,input)}));
        routes.MapGet("/chats/{id:guid}",(Guid id,long? before,HttpContext ctx,ConversationStore store)=>
            store.Read(Owner(ctx),id,before??long.MaxValue));
        routes.MapDelete("/chats/{id:guid}",async (Guid id,HttpContext ctx,ConversationStore store)=>{
            if(ctx.Request.Headers["X-Sage-Confirm"]!=id.ToString())return Results.BadRequest();
            await store.Delete(Owner(ctx),id);return Results.NoContent();
        });
        routes.MapPut("/chats/{id:guid}",async (Guid id,ChangeTitle input,HttpContext ctx,ConversationStore store)=>{
            await store.Rename(Owner(ctx),id,input);return Results.NoContent();
        });
    }
}
