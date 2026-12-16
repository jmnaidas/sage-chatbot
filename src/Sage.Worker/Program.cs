using Npgsql;
using Sage.Infrastructure.Persistence;
using System.Security.Cryptography;
using System.Text;

if(args is ["--parse",var kind])return await Extraction.Child(kind);
if(args.Length is <1 or >2 || args.Length==2 && args[1] is not ("--once" or "--check"))return 2;
var target=DatabaseTarget.Load(args[0]);
var folder=DatabaseTarget.Folder(target.Target);
var login="sage_worker"+target.Suffix;
var password=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(folder,"worker.bin")),null,DataProtectionScope.CurrentUser));
var options=new NpgsqlConnectionStringBuilder {
    Host="127.0.0.1",Port=target.Port,Database=target.Database,Username=login,Password=password,Pooling=false,
    SslMode=SslMode.VerifyFull,RootCertificate=Path.Combine(folder,"ca.pem"),SearchPath="pg_catalog",
    Timeout=2,CommandTimeout=5,IncludeErrorDetail=false,LogParameters=false
};
using var stop=new CancellationTokenSource();
// Only the local launcher supplies a private lifetime pipe. EOF includes launcher loss.
if(Environment.GetEnvironmentVariable("SAGE_LAUNCHER_PIPE")=="1" && Console.IsInputRedirected)
    _=Task.Run(()=>{
        try { Console.ReadLine(); } catch(IOException){ }
        try { stop.Cancel(); } catch(ObjectDisposedException){ }
    });
Console.CancelKeyPress+=(_,e)=>{e.Cancel=true;stop.Cancel();};
do
{
    try
    {
        await using var c=new NpgsqlConnection(options.ConnectionString);
        await c.OpenAsync(stop.Token);
        async Task<object?> Run(string sql,params object[] values)
        {
            await using var q=new NpgsqlCommand(sql,c);
            foreach(var v in values)q.Parameters.Add(new NpgsqlParameter{Value=v});
            return await q.ExecuteScalarAsync(stop.Token);
        }
        if(await Run("""
            SELECT current_user=$1 AND current_database()=$2 AND installation=$3 AND environment=$4 AND db=current_database()
             AND NOT has_schema_privilege('sage','CREATE') AND NOT has_table_privilege('sage."AspNetUsers"','SELECT')
             AND NOT has_column_privilege('sage.message','body','SELECT')
             AND (SELECT ssl FROM pg_stat_ssl WHERE pid=pg_backend_pid())
            FROM sage_guard.target
            """,login,target.Database,target.Id,target.EnvironmentName) is not true)return 3;
        if(args is [_, "--check"]){
            if(await Run("SELECT has_table_privilege('sage.build','UPDATE') AND has_table_privilege('sage.passage','INSERT') AND sage_vector.vector_dims('[1,2]'::sage_vector.vector)=2") is not true)return 4;
            return 0;
        }
        var claim=Guid.NewGuid();
        await using(var tx=await c.BeginTransactionAsync(stop.Token))
        {
            await Run("""
                UPDATE sage.processing_attempt SET result='lease_expired',finished_at=now()
                WHERE finished_at IS NULL AND expires_at<=now();
                UPDATE sage.operation SET state='exhausted',revision=revision+1
                WHERE state='leased' AND tries>=3 AND due<=now()
                """);
            var result=await Run("""
                WITH candidate AS (SELECT id FROM sage.operation WHERE state IN ('pending','leased') AND tries<3 AND due<=now()
                    ORDER BY due LIMIT 1 FOR UPDATE SKIP LOCKED),
                leased AS (UPDATE sage.operation SET state='leased',fence=$1,tries=tries+1,revision=revision+1,
                    due=now()+interval '30 seconds' WHERE id IN (SELECT id FROM candidate) RETURNING id,tries,due)
                INSERT INTO sage.processing_attempt(id,operation_id,number,expires_at)
                SELECT $1,id,tries,due FROM leased RETURNING operation_id
                """,claim);
            await tx.CommitAsync(stop.Token);
            if(result is Guid job)
            {
                await using var purge=await c.BeginTransactionAsync(stop.Token);
                var id=await Run("""
                    SELECT d.conversation_id FROM sage.deletion d JOIN sage.operation o ON o.id=d.id
                    JOIN sage.conversation c ON (c.id,c.workspace_id,c.owner_id)=(d.conversation_id,d.workspace_id,d.owner_id)
                    WHERE o.id=$1 AND o.fence=$2 AND o.state='leased' AND o.due>now() AND c.deleted_at IS NOT NULL FOR UPDATE OF o
                    """,job,claim);
                if(id is not Guid deleted)throw new InvalidDataException();
                await Run("DELETE FROM sage.message WHERE conversation_id=$1",deleted);
                await Run("DELETE FROM sage.attempt WHERE conversation_id=$1",deleted);
                if(await Run("DELETE FROM sage.conversation WHERE id=$1 AND deleted_at IS NOT NULL RETURNING id",deleted) is not Guid)throw new InvalidDataException();
                await Run("UPDATE sage.deletion SET purged_at=now() WHERE id=$1",job);
                await Run("UPDATE sage.processing_attempt SET result='purged',finished_at=now() WHERE id=$1",claim);
                if(await Run("UPDATE sage.operation SET state='completed',revision=revision+1 WHERE id=$1 AND fence=$2 AND due>clock_timestamp() RETURNING id",job,claim) is not Guid)throw new InvalidDataException();
                await purge.CommitAsync(stop.Token);
                Console.WriteLine("Purge committed");
            }
        }
        await Ingestion.Poll(c,stop.Token);
        if(args.Length==2)return 0;
    }
    catch(OperationCanceledException) when(stop.IsCancellationRequested){break;}
    catch(Exception ex)
    {
        Console.Error.WriteLine("Cleanup unavailable: "+(ex is PostgresException pg?pg.SqlState:ex.GetType().Name));
        if(args.Length==2)return 1;
    }
    try {await Task.Delay(5000,stop.Token);}catch(OperationCanceledException){break;}
}while(!stop.IsCancellationRequested);
return 0;
