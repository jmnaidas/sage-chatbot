using System.Text.Json;
using Npgsql;
using Sage.Api;
using Xunit;
using Xunit.Abstractions;

public class CommitBoundaryTests(PostgresFixture fixture,ITestOutputHelper log):IClassFixture<PostgresFixture>
{
    private readonly AiSettings settings=new("deterministic","","");
    private async Task<string> Owner(){
        await using var db=await fixture.Open();
        return (string)(await new NpgsqlCommand("SELECT owner_id FROM sage.workspace WHERE kind='personal'",db).ExecuteScalarAsync())!;
    }

    [Theory]
    [InlineData("admit.before","completed","done")]
    [InlineData("admit.after","interrupted","")]
    [InlineData("running.before","interrupted","")]
    [InlineData("running.after","interrupted","do")]
    [InlineData("completed.before","interrupted","do")]
    [InlineData("completed.after","completed","done")]
    public async Task LostOutcome(string boundary,string expected,string body)
    {
        var owner=await Owner();
        var input=new StreamInput(Guid.NewGuid().ToString(),"Synthetic uncertain commit");
        int generations=0;
        await using(var store=new ConversationStore(fixture.Target)){
            store.FaultBoundary=s=>{if(s==boundary)throw new IOException("lost outcome");};
            await Assert.ThrowsAsync<IOException>(async()=>{
                var t=await store.Admit(owner,"first",input,settings);
                generations++;
                await store.Write(t,"running","do",[],"fixture");
                await store.Write(t,"completed","done",[],"fixture");
            });
        }
        await using var next=new ConversationStore(fixture.Target);
        var receipt=await next.Admit(owner,"second",input,settings);
        if(receipt.Existing==null){
            Assert.Equal("admit.before",boundary);
            generations++;
            await next.Write(receipt,"completed","done",[],"fixture");
        }
        Assert.Equal(expected,(await next.Admit(owner,"second",input,settings)).Existing);
        Assert.InRange(generations,0,1);
        var rows=JsonSerializer.SerializeToElement(await next.Read(owner,receipt.Conversation,long.MaxValue)).GetProperty("messages");
        Assert.Equal(2,rows.GetArrayLength());
        Assert.Equal(body,rows[1].GetProperty("body").GetString());
        Assert.Equal(expected,rows[1].GetProperty("state").GetString());
    }

    [Fact]
    public async Task LiveLease()
    {
        var owner=await Owner();
        await using var store=new ConversationStore(fixture.Target);
        var input=new StreamInput(Guid.NewGuid().ToString(),"Lease timer");
        using var loop=new RecoveryLoop(store);
        await loop.StartAsync(default);
        var start=System.Diagnostics.Stopwatch.StartNew();
        var t=await store.Admit(owner,"session",input,settings);
        await Task.Delay(29000);
        string? state;
        do{
            await Task.Delay(200);
            state=(await store.Admit(owner,"observer",input,settings)).Existing;
        }while(state!="interrupted" && start.ElapsedMilliseconds<35400);
        log.WriteLine($"Lease recovered at {start.ElapsedMilliseconds} ms");
        Assert.Equal("interrupted",state);
        Assert.True(start.ElapsedMilliseconds<=35000);
        await Assert.ThrowsAsync<OperationCanceledException>(()=>store.Write(t,"completed","late",[],"fixture"));
        await loop.StopAsync(default);
    }
}
