using System.Text;
using System.Text.Json;
using Npgsql;
using Sage.Infrastructure.Persistence;

namespace Sage.Api;

public partial class ConversationStore : IAsyncDisposable
{
    private readonly SemaphoreSlim exclusive=new(1,1);
    private NpgsqlConnection? leader;
    private Guid epoch;
    private string Journal=>Path.Combine(DatabaseTarget.Folder(target.Target),"deletions.jsonl");
    private sealed record Intent(Guid Operation,Guid Conversation,Guid Workspace,string Owner,string? Kind=null);
    internal bool Started=>leader!=null;

    private async Task Release()
    {
        var session=leader;
        leader=null;
        if(session!=null)await session.DisposeAsync();
    }

    public async Task EnsureWriter()
    {
        await exclusive.WaitAsync();
        try
        {
            if(leader!=null)
            {
                try { if(await Value(leader,"SELECT epoch FROM sage.writer",new{}) is Guid stored && stored==epoch)return; }
                catch(NpgsqlException){}
                await Release();
            }
            leader=await Open();
            if(await Value(leader,"SELECT pg_try_advisory_lock(17683102)",new{}) is not true)throw new ChatFault(503,"writer_busy");
            epoch=Guid.NewGuid();
            await using var tx=await leader.BeginTransactionAsync();
            await Run(leader,"UPDATE sage.writer SET epoch=@epoch",new{epoch});
            foreach(var line in File.ReadLines(Journal))
            {
                var intent=JsonSerializer.Deserialize<Intent>(line)??throw new InvalidDataException();
                await Apply(leader,intent);
            }
            await Sweep(leader,epoch);
            await tx.CommitAsync();
        }
        catch {await Release();throw;}
        finally {exclusive.Release();}
    }

    private static async Task Sweep(NpgsqlConnection c,Guid epoch)
    {
        await Run(c,"""
            WITH stale AS (
              UPDATE sage.attempt SET state=CASE WHEN state='cancel_requested' THEN 'cancelled' ELSE 'interrupted' END,
              failure='reconciled',finished_at=now(),revision=revision+1
              WHERE finished_at IS NULL AND (epoch<>@epoch OR lease<=now())
                AND EXISTS(SELECT FROM sage.writer WHERE epoch=@epoch)
              RETURNING id,state,owner_id,request_id
            ), messages AS (
              UPDATE sage.message m SET state=s.state,updated_at=now(),revision=revision+1
              FROM stale s WHERE m.attempt_id=s.id AND m.role='assistant'
            )
            UPDATE sage.receipt r SET outcome=s.state FROM stale s
            WHERE r.owner_id=s.owner_id AND r.request_id=s.request_id
            """,new{epoch});
    }

    public async Task Reconcile()
    {
        await EnsureWriter();
        await using var c=await Open();
        await Sweep(c,epoch);
    }
    internal async Task Heartbeat(Admission turn,CancellationTokenSource stop)
    {
        try
        {
            while(!stop.IsCancellationRequested)
            {
                await Task.Delay(5000,stop.Token);
                await using var c=await Open();
                if(await Run(c,"""
                    UPDATE sage.attempt SET lease=now()+interval '30 seconds'
                    WHERE id=@id AND epoch=@epoch AND lease>now() AND state='running'
                    AND EXISTS(SELECT FROM sage.writer WHERE epoch=@epoch)
                    """,new{id=turn.Attempt,epoch})!=1)break;
            }
        }
        catch(OperationCanceledException) when(stop.IsCancellationRequested){return;}
        catch(Exception){ }
        if(!stop.IsCancellationRequested)stop.Cancel();
    }

    private static async Task Apply(NpgsqlConnection c,Intent intent)
    {
        if(intent.Kind is "library" or "document"){await ApplySource(c,intent);return;}
        if(intent.Kind!=null)throw new InvalidDataException();
        await Run(c,"""
            UPDATE sage.conversation SET deleted_at=now(),revision=revision+1
              WHERE id=@id AND owner_id=@owner AND workspace_id=@space AND deleted_at IS NULL;
            UPDATE sage.attempt SET state='cancel_requested',cancelled_at=now(),lease=now()
              WHERE owner_id=@owner AND workspace_id=@space AND conversation_id=@id AND finished_at IS NULL;
            INSERT INTO sage.deletion(id,owner_id,workspace_id,conversation_id)
              SELECT @op,owner_id,workspace_id,id FROM sage.conversation
              WHERE id=@id AND owner_id=@owner AND workspace_id=@space AND deleted_at IS NOT NULL
              ON CONFLICT(conversation_id) DO NOTHING;
            INSERT INTO sage.operation(id) SELECT id FROM sage.deletion WHERE id=@op AND purged_at IS NULL
              ON CONFLICT(id) DO NOTHING
            """,new{id=intent.Conversation,owner=intent.Owner,space=intent.Workspace,op=intent.Operation});
    }

    public async Task Delete(string owner,Guid id,string? kind=null,Guid? workspace=null)
    {
        await EnsureWriter();
        await exclusive.WaitAsync();
        try
        {
            await using var c=await Open();
            await using var tx=await c.BeginTransactionAsync();
            await Lock(c,owner);
            var args=new{owner,id};
            Guid space;
            if(kind==null){
                if(await Value(c,"SELECT true FROM sage.deletion WHERE owner_id=@owner AND conversation_id=@id",args) is true)return;
                if(await Value(c,"SELECT workspace_id FROM sage.conversation c WHERE "+Allowed+" AND id=@id FOR UPDATE",args) is not Guid parent)throw Missing();
                space=parent;
            }else{
                space=workspace??throw Missing();
                var query=kind=="library"?"SELECT true FROM sage.library l JOIN sage.membership m USING(workspace_id,owner_id) WHERE l.id=@id":
                  "SELECT true FROM sage.document d JOIN sage.library l ON d.library_id=l.id JOIN sage.membership m USING(workspace_id,owner_id) WHERE d.id=@id";
                if(await Value(c,query+" AND l.owner_id=@owner AND l.workspace_id=@space",new{owner,id,space}) is not true)throw Missing();
            }
            var intent=new Intent(Guid.NewGuid(),id,space,owner,kind);
            using(var file=new FileStream(Journal,FileMode.Open,FileAccess.Write,FileShare.Read,4096,FileOptions.WriteThrough))
            {
                file.Seek(0,SeekOrigin.End);
                file.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(intent)+"\n"));
                file.Flush(true);
            }
            await Apply(c,intent);
            await Sweep(c,epoch);
            await tx.CommitAsync();
        }
        catch {await Release();throw;}
        finally {exclusive.Release();}
    }

    public async ValueTask DisposeAsync()
    {
        await exclusive.WaitAsync();
        try {await Release();}finally{exclusive.Release();}
    }
}

public sealed class RecoveryLoop(IStreamJournal journal) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(journal is not ConversationStore store)return;
        while(!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(5000,stoppingToken);
            if(store.Started)
                try{await store.Reconcile();}
                catch(Exception){ /* Readiness and write paths independently fail closed. */ }
        }
    }
}
