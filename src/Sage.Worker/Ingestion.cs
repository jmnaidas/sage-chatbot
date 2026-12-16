using Npgsql;
using Sage.Api;
using System.Text.Json;
using System.Security.Cryptography;

internal static class Ingestion
{
    private static NpgsqlCommand Query(NpgsqlConnection c,string sql,params object[] args){
        var q=new NpgsqlCommand(sql,c);
        foreach(var arg in args)q.Parameters.Add(new NpgsqlParameter{Value=arg});
        return q;
    }
    private static async Task<int> Execute(NpgsqlConnection c,CancellationToken ct,string sql,params object[] args){
        await using var q=Query(c,sql,args);
        return await q.ExecuteNonQueryAsync(ct);
    }
    public static async Task Poll(NpgsqlConnection c,CancellationToken stop){
        await Execute(c,stop,"""
            DELETE FROM sage.edition e USING sage.document d WHERE e.document_id=d.id AND d.deleted_at IS NOT NULL;
            UPDATE sage.build SET state='failed',reason='lease_exhausted' WHERE state='processing' AND due<=now() AND tries>=3
            """);
        if(Environment.GetEnvironmentVariable("Sage__Ai__Provider")!="ollama")return;
        var token=Guid.NewGuid();
        await using var claim=Query(c,"""
            WITH chosen AS (
              SELECT b.id FROM sage.build b JOIN sage.edition e ON e.id=b.edition_id
              JOIN sage.document d ON d.latest=b.id AND d.id=e.document_id JOIN sage.library l ON l.id=d.library_id
              WHERE b.state IN ('queued','processing') AND b.due<=now() AND b.tries<3 AND d.deleted_at IS NULL AND l.deleted_at IS NULL
              AND NOT EXISTS(SELECT FROM sage.attempt WHERE finished_at IS NULL)
              ORDER BY b.due LIMIT 1 FOR UPDATE OF b SKIP LOCKED
            ), lease AS (
              UPDATE sage.build SET state='processing',stage='extracting',tries=tries+1,due=now()+interval '90 seconds',fence=$1
              WHERE id IN(SELECT id FROM chosen) RETURNING id,edition_id
            )
            SELECT b.id,e.document_id,e.kind,e.content,e.hash FROM lease b JOIN sage.edition e ON e.id=b.edition_id
            """,token);
        await using var row=await claim.ExecuteReaderAsync(stop);
        if(!await row.ReadAsync(stop))return;
        var build=row.GetGuid(0);var doc=row.GetGuid(1);var kind=row.GetString(2);
        var bytes=row.GetFieldValue<byte[]>(3);var hash=row.GetString(4);
        await row.CloseAsync();
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(stop);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        var ct=deadline.Token;
        try{
            if(Convert.ToHexString(SHA256.HashData(bytes))!=hash)throw new InvalidDataException("integrity_failed");
            var timer=System.Diagnostics.Stopwatch.StartNew();
            var parts=await Extraction.Read(bytes,kind,ct);
            var parsed=timer.ElapsedMilliseconds;
            using var model=new OllamaProvider(new("ollama","gemma3:4b","nomic-embed-text"));
            var vectors=new List<float[]>();
            foreach(var batch in parts.Chunk(8)){
                while(true){
                    if(await Execute(c,ct,"""
                        UPDATE sage.build SET due=now()+interval '90 seconds',stage=$3
                        WHERE id=$1 AND fence=$2 AND state='processing' AND due>now()
                        """,build,token,$"Embedding {vectors.Count}/{parts.Length}")!=1)return;
                    await using var busy=Query(c,"SELECT EXISTS(SELECT FROM sage.attempt WHERE finished_at IS NULL)");
                    if(await busy.ExecuteScalarAsync(ct) is false)break;
                    await Task.Delay(1500,ct);
                }
                using var timed=CancellationTokenSource.CreateLinkedTokenSource(ct);timed.CancelAfter(60000);
                var result=await model.Embed(batch.Select(p=>p.Body).ToArray(),timed.Token);
                if(result.Any(x=>x.Length!=768||x.All(v=>v==0)))throw new InvalidDataException("embedding_dimensions");
                vectors.AddRange(result);
            }
            var embedded=timer.ElapsedMilliseconds;
            await using var tx=await c.BeginTransactionAsync(ct);
            await using var check=Query(c,"""
                SELECT true FROM sage.document d JOIN sage.library l ON d.library_id=l.id
                JOIN sage.build b ON d.latest=b.id WHERE d.id=$1 AND b.id=$2 AND b.fence=$3
                AND d.deleted_at IS NULL AND l.deleted_at IS NULL AND b.state='processing' AND b.due>now()
                FOR UPDATE OF l,d,b
                """,doc,build,token);
            if(await check.ExecuteScalarAsync(ct) is not true)return;
            for(var i=0;i<parts.Length;i++){
                await Execute(c,ct,"""
                    INSERT INTO sage.passage(id,build_id,position,locator,body,embedding)
                    VALUES($1,$2,$3,$4,$5,$6::sage_vector.vector)
                    """,Guid.NewGuid(),build,i,parts[i].Locator,parts[i].Body,JsonSerializer.Serialize(vectors[i]));
            }
            if(await Execute(c,ct,"UPDATE sage.build SET state='ready',stage='published',profile=$3,reason=NULL WHERE id=$1 AND fence=$2 AND due>clock_timestamp()",build,token,model.EmbeddingProfile)!=1)return;
            await Execute(c,ct,"UPDATE sage.build SET state='superseded' WHERE id=(SELECT active FROM sage.document WHERE id=$1)",doc);
            await Execute(c,ct,"UPDATE sage.document SET active=$2 WHERE id=$1",doc,build);
            await Execute(c,ct,"UPDATE sage.library SET revision=revision+1 WHERE id=(SELECT library_id FROM sage.document WHERE id=$1)",doc);
            await tx.CommitAsync(ct);
            if(Environment.GetEnvironmentVariable("SAGE_WORKER_METRICS")=="1")
                Console.WriteLine($"parse_chunk_ms={parsed} embed_wait_ms={embedded-parsed} publish_ms={timer.ElapsedMilliseconds-embedded} passages={parts.Length}");
        }
        catch(Exception e)when(!stop.IsCancellationRequested && e is not NpgsqlException){
            var problem=e is InvalidDataException ? e.Message : e is OperationCanceledException?"processing_timeout":"embedding_unavailable";
            if(problem.Length>50||problem.Any(ch=>!char.IsAsciiLetter(ch)&&ch!='_'))problem="invalid_document";
            await Execute(c,stop,"""
                UPDATE sage.build SET state=CASE WHEN tries>=3 OR $3 THEN 'failed' ELSE 'queued' END,
                reason=$4,stage='stopped',due=now()+interval '10 seconds'
                WHERE id=$1 AND fence=$2 AND state='processing' AND due>now()
                """,build,token,e is InvalidDataException,problem);
        }
    }
}
