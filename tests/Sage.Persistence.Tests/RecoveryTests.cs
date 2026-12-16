using System.Net.Http.Json;
using System.Text.Json;
using Sage.Api;
using Xunit.Abstractions;
using System.Diagnostics;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Sage.Infrastructure.Persistence;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

public sealed class RecoveryTests(PostgresFixture fixture, ITestOutputHelper output) : IClassFixture<PostgresFixture>
{
    private sealed class Host(DatabaseTarget target, string root) : WebApplicationFactory<Program>
    {
        public string Password { get; } = System.Text.Encoding.UTF8.GetString(System.Security.Cryptography.ProtectedData.Unprotect(
            File.ReadAllBytes(Path.Combine(DatabaseTarget.Folder(target.Target),"synthetic.bin")),null,System.Security.Cryptography.DataProtectionScope.CurrentUser));
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string,string?> {
                ["Sage:OwnerPassword"] = Password,
                ["Sage:Ai:Provider"] = "deterministic", ["Sage:WebRoot"] = root
            }));
            builder.ConfigureServices(s => s.AddSingleton(target).AddSingleton<IDatabaseReadiness>(new DatabaseReadiness(target))
                .AddSingleton<IGenerationProvider>(new WaitingProvider()));
        }
        public HttpClient Client() => CreateClient(new() { BaseAddress = new Uri("https://localhost:7243"), AllowAutoRedirect = false });
    }

    [Fact]
    public async Task RestartBlockedQueryAndAssetLoss()
    {
        var root = Directory.CreateTempSubdirectory();
        var index = Path.Combine(root.FullName,"index.html");
        try
        {
            File.WriteAllText(index,"fixture");
            await using var connection = await fixture.Open(true);
            await using var token = new NpgsqlCommand("SELECT token FROM sage.foundation",connection);
            var proof = await token.ExecuteScalarAsync();
            using (var first = new Host(fixture.Target,root.FullName))
            using (var client = first.Client())
                Assert.Equal(HttpStatusCode.OK,(await client.GetAsync("/api/health")).StatusCode);
            using var second = new Host(fixture.Target,root.FullName);
            using var next = second.Client();
            Assert.Equal(HttpStatusCode.OK,(await next.GetAsync("/api/health")).StatusCode);
            File.Delete(index);
            Assert.Equal(HttpStatusCode.ServiceUnavailable,(await next.GetAsync("/api/health")).StatusCode);
            File.WriteAllText(index,"fixture");
            await using (var tx = await connection.BeginTransactionAsync())
            {
                await using var block = new NpgsqlCommand("LOCK TABLE sage.foundation IN ACCESS EXCLUSIVE MODE",connection,tx);
                await block.ExecuteNonQueryAsync();
                var timer = Stopwatch.StartNew();
                var result = await next.GetAsync("/api/health");
                timer.Stop();
                output.WriteLine($"Blocked check {timer.ElapsedMilliseconds} ms including HTTP");
                Assert.Equal(HttpStatusCode.ServiceUnavailable,result.StatusCode);
                Assert.InRange(timer.ElapsedMilliseconds,1800,2250);
                await tx.RollbackAsync();
            }
            Assert.Equal(HttpStatusCode.OK,(await next.GetAsync("/api/health")).StatusCode);
            await using var fresh = await fixture.Open();
            await using var read = new NpgsqlCommand("SELECT token FROM sage.foundation",fresh);
            Assert.True(proof is Guid && proof.Equals(await read.ExecuteScalarAsync()));
        }
        finally { File.Delete(index); root.Delete(); }
    }
    private sealed class WaitingProvider : IGenerationProvider
    {
        public async IAsyncEnumerable<string> Generate(IReadOnlyList<AiMessage> messages,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellation)
        {
            yield return "test";
            await Task.Delay(TimeSpan.FromSeconds(15), cancellation);
        }
    }

    [Fact]
    public async Task ActiveCancellationAndRevocationDuringDatabaseLoss()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            using var host = new Host(fixture.Target,root.FullName);
            using var client = host.Client();
            client.DefaultRequestHeaders.Add("Origin","https://localhost:7243");
            async Task<HttpResponseMessage> Post(string path, object body)
            {
                var csrf = await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
                using var request = new HttpRequestMessage(HttpMethod.Post,path) { Content=JsonContent.Create(body) };
                request.Headers.Add("X-CSRF-TOKEN",csrf.GetProperty("token").GetString());
                return await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead);
            }
            Assert.Equal(HttpStatusCode.OK,(await Post("/api/auth/login",new {userName="owner",password=host.Password})).StatusCode);
            var id = Guid.NewGuid().ToString();
            using var stream = await Post("/api/stream",new {requestId=id,prompt="synthetic"});
            using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync());
            Assert.Equal("event: accepted",await reader.ReadLineAsync());
            await using var connection = await fixture.Open(true);
            await using var tx = await connection.BeginTransactionAsync();
            await using var block = new NpgsqlCommand("LOCK TABLE sage.foundation IN ACCESS EXCLUSIVE MODE",connection,tx);
            await block.ExecuteNonQueryAsync();
            Assert.Equal(HttpStatusCode.ServiceUnavailable,(await client.GetAsync("/api/health")).StatusCode);
            Assert.Equal(HttpStatusCode.NoContent,(await Post($"/api/stream/{id}/cancel",new {})).StatusCode);
            Assert.Contains("event: cancelled",await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(3)));
            Assert.Equal(HttpStatusCode.NoContent,(await Post("/api/auth/logout",new {})).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/auth/session")).StatusCode);
            await tx.RollbackAsync();
        }
        finally {root.Delete();}
    }
    [Fact]
    public async Task PersistentOwnerStampRevocationAndRestart()
    {
        var root=Directory.CreateTempSubdirectory();
        try
        {
            using var first=new Host(fixture.Target,root.FullName);
            using var a=first.Client();
            using var b=first.Client();
            async Task<HttpResponseMessage> Send(HttpClient client,string path,object body)
            {
                var csrf=await client.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
                using var request=new HttpRequestMessage(HttpMethod.Post,path){Content=JsonContent.Create(body)};
                request.Headers.Add("Origin","https://localhost:7243");
                request.Headers.Add("X-CSRF-TOKEN",csrf.GetProperty("token").GetString());
                return await client.SendAsync(request);
            }
            Task<HttpResponseMessage> Login(HttpClient client,string password) =>
                Send(client,"/api/auth/login",new {userName="owner",password});
            Assert.Equal(HttpStatusCode.OK,(await Login(a,first.Password)).StatusCode);
            var login=await Login(b,first.Password);
            Assert.True(login.IsSuccessStatusCode);
            var cookie=login.Headers.GetValues("Set-Cookie").Single(x=>x.StartsWith("__Host-Sage.Spike=")).Split(';')[0];
            var spaces=await a.GetFromJsonAsync<JsonElement>("/api/workspaces");
            Assert.Equal("personal",spaces.EnumerateArray().Single().GetProperty("kind").GetString());
            using var restarted=new Host(fixture.Target,root.FullName);
            using var replay=restarted.Client();
            replay.DefaultRequestHeaders.Add("Cookie",cookie);
            Assert.Equal(HttpStatusCode.Unauthorized,(await replay.GetAsync("/api/auth/session")).StatusCode);
            var changed=first.Password+"!";
            Assert.Equal(HttpStatusCode.NoContent,(await Send(a,"/api/auth/password",new {current=first.Password,next=changed})).StatusCode);
            using var other=restarted.Client();
            try
            {
                Assert.Equal(HttpStatusCode.Unauthorized,(await b.GetAsync("/api/auth/session")).StatusCode);
                Assert.True((await Login(other,changed)).IsSuccessStatusCode);
            }
            finally
            {
                if((await other.GetAsync("/api/auth/session")).StatusCode!=HttpStatusCode.OK)await Login(other,changed);
                Assert.Equal(HttpStatusCode.NoContent,(await Send(other,"/api/auth/password",new {current=changed,next=first.Password})).StatusCode);
            }
            using var throttle=other;
            for(int i=0;i<3;i++)Assert.Equal(HttpStatusCode.Unauthorized,(await Login(other,"incorrect")).StatusCode);
            Assert.Equal(HttpStatusCode.TooManyRequests,(await Login(other,"incorrect")).StatusCode);
        }
        finally {root.Delete();}
    }

    [Fact]
    public void AbsoluteExpiry()
    {
        var clock=new Clock();
        var sessions=new SpikeSessions(clock);
        var sid=sessions.Create();
        clock.Time=clock.Time.AddMinutes(59);
        Assert.True(sessions.Valid(sid));
        clock.Time=clock.Time.AddMinutes(1);
        Assert.False(sessions.Valid(sid));
    }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Time=DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow()=>Time;
    }
}
