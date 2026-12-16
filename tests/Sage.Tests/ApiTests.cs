using Microsoft.Extensions.DependencyInjection;
using Sage.Infrastructure.Persistence;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;
internal sealed class TestReadiness : IDatabaseReadiness
{
    public bool Available = true;
    public Task<bool> Ready(CancellationToken ct) => Task.FromResult(Available);
}
public class ApiTests
{
    private sealed class Factory(int delay = 1) : WebApplicationFactory<Program>
    {
        internal readonly TestReadiness Database = new();
        internal readonly string Password = "A!a1" + Guid.NewGuid().ToString("N");
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder.ConfigureServices(s => {s.Seed(Password);s.AddSingleton<IDatabaseReadiness>(Database);}).ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string,string?> { ["Sage:OwnerPassword"] = Password, ["Sage:StreamDelayMs"] = delay.ToString() }));
        internal HttpClient Client() { var c = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost:7243"), AllowAutoRedirect = false }); c.DefaultRequestHeaders.Add("Origin", "https://localhost:7243"); return c; }
    }
    private static async Task<HttpResponseMessage> Post(HttpClient c, string path, object body)
    {
        var csrf = await c.GetFromJsonAsync<JsonElement>("/api/auth/csrf");
        using var request = new HttpRequestMessage(HttpMethod.Post,path) { Content = JsonContent.Create(body) }; request.Headers.Add("X-CSRF-TOKEN", csrf.GetProperty("token").GetString()); return await c.SendAsync(request);
    }
    private static Task<HttpResponseMessage> Login(HttpClient c, Factory f) => Post(c,"/api/auth/login", new { userName="owner", password=f.Password });
    [Fact] public async Task ProtectedAccessRequiresSession() { using var f = new Factory(); using var c=f.Client(); Assert.Equal(HttpStatusCode.Unauthorized,(await c.GetAsync("/api/auth/session")).StatusCode); }
    [Fact] public async Task StreamAndCancellationRequireAuthenticationEvenWithCsrf() { using var f=new Factory(); using var c=f.Client(); Assert.Equal(HttpStatusCode.Unauthorized,(await Post(c,"/api/stream",new{requestId=Guid.NewGuid().ToString(),prompt="hello"})).StatusCode); Assert.Equal(HttpStatusCode.Unauthorized,(await Post(c,"/api/stream/test/cancel",new{})).StatusCode); }
    [Fact] public async Task RejectsUnexpectedHost() { using var f=new Factory(); using var c=f.Client(); c.DefaultRequestHeaders.Host="evil.example"; Assert.Equal(HttpStatusCode.BadRequest,(await c.GetAsync("/api/health")).StatusCode); }
    [Fact] public async Task IdentityLoginLogoutAndIndependentSessions() { using var f=new Factory(); using var c=f.Client(); using var other=f.Client(); var login=await Login(c,f); Assert.Equal(HttpStatusCode.OK,login.StatusCode); Assert.Contains(login.Headers.GetValues("Set-Cookie"),x=>x.Contains("secure")&&x.Contains("httponly")&&x.Contains("samesite=strict")); Assert.Equal(HttpStatusCode.OK,(await c.GetAsync("/api/auth/session")).StatusCode); Assert.Equal(HttpStatusCode.Unauthorized,(await other.GetAsync("/api/auth/session")).StatusCode); Assert.Equal(HttpStatusCode.NoContent,(await Post(c,"/api/auth/logout",new{})).StatusCode); Assert.Equal(HttpStatusCode.Unauthorized,(await c.GetAsync("/api/auth/session")).StatusCode); }
    [Fact] public async Task RejectsMissingCsrf() { using var f=new Factory(); using var c=f.Client(); Assert.Equal(HttpStatusCode.BadRequest,(await c.PostAsJsonAsync("/api/auth/login",new {userName="owner",password=f.Password})).StatusCode); }
    [Fact] public async Task RejectsForeignOrigin() { using var f=new Factory(); using var c=f.Client(); c.DefaultRequestHeaders.Remove("Origin"); c.DefaultRequestHeaders.Add("Origin","https://evil.example"); Assert.Equal(HttpStatusCode.Forbidden,(await Post(c,"/api/auth/login",new{userName="owner",password=f.Password})).StatusCode); }
    [Fact] public async Task RejectsWrongPassword() { using var f=new Factory(); using var c=f.Client(); Assert.Equal(HttpStatusCode.Unauthorized,(await Post(c,"/api/auth/login",new{userName="owner",password="wrong"})).StatusCode); }
    [Fact] public async Task StreamIsDeterministicAndDuplicateIsRejected() { using var f=new Factory(); using var c=f.Client(); await Login(c,f); var input=new{ requestId=Guid.NewGuid().ToString(),prompt="hello"}; var r=await Post(c,"/api/stream",input); Assert.Equal("text/event-stream",r.Content.Headers.ContentType?.MediaType); var text=await r.Content.ReadAsStringAsync(); Assert.Contains("event: accepted",text); Assert.Contains("event: delta",text); Assert.Contains("event: completed",text); Assert.Contains("deterministic",text); Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"/api/stream",input)).StatusCode); }
    [Fact] public void CancellationIsSessionScoped() { var streams=new Sage.Api.SpikeStreams(); var(a,_)=streams.Begin("one","request","hello"); Assert.False(streams.Cancel("two","request")); Assert.True(streams.Cancel("one","request")); Assert.True(a!.Stop.IsCancellationRequested); }
    [Fact] public async Task HttpCancellationStopsRunningStreamAndRejectsConcurrentSend()
    {
        using var f=new Factory(100); using var c=f.Client(); Assert.Equal(HttpStatusCode.OK,(await Login(c,f)).StatusCode);
        var token=(await c.GetFromJsonAsync<JsonElement>("/api/auth/csrf")).GetProperty("token").GetString(); var id=Guid.NewGuid().ToString();
        using var request=new HttpRequestMessage(HttpMethod.Post,"/api/stream"){Content=JsonContent.Create(new{requestId=id,prompt="cancel"})};request.Headers.Add("X-CSRF-TOKEN",token);
        using var response=await c.SendAsync(request,HttpCompletionOption.ResponseHeadersRead);using var reader=new StreamReader(await response.Content.ReadAsStreamAsync());Assert.Equal("event: accepted",await reader.ReadLineAsync());
        Assert.Equal(HttpStatusCode.Conflict,(await Post(c,"/api/stream",new{requestId=Guid.NewGuid().ToString(),prompt="duplicate"})).StatusCode);
        f.Database.Available = false;
        Assert.Equal(HttpStatusCode.NoContent,(await Post(c,$"/api/stream/{id}/cancel",new{})).StatusCode);Assert.Contains("event: cancelled",await reader.ReadToEndAsync());
    }
    [Fact] public async Task AuthenticatedMutationStillRequiresCsrf() { using var f=new Factory();using var c=f.Client();await Login(c,f);Assert.Equal(HttpStatusCode.BadRequest,(await c.PostAsJsonAsync("/api/auth/logout",new{})).StatusCode);Assert.Equal(HttpStatusCode.OK,(await c.GetAsync("/api/auth/session")).StatusCode); }
    [Fact] public void RevocationCancelsOwnedGenerationOnly() { var streams=new Sage.Api.SpikeStreams(); var(a,_)=streams.Begin("one","request","hello"); var(b,_)=streams.Begin("two","request","hello"); streams.Revoke("one"); Assert.True(a!.Stop.IsCancellationRequested); Assert.False(b!.Stop.IsCancellationRequested); }
    [Fact]
    public async Task DatabaseLossBlocksAdmissionButAllowsRevocation()
    {
        using var f = new Factory();
        using var client = f.Client();
        Assert.Equal(HttpStatusCode.OK, (await Login(client,f)).StatusCode);
        f.Database.Available = false;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/api/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/live")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Post(client, "/api/stream", new { requestId = Guid.NewGuid(), prompt="hello" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Post(client,"/api/stream/missing/cancel", new {})).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,(await Post(client,"/api/auth/logout",new{})).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/auth/session")).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await Login(client,f)).StatusCode);
        f.Database.Available = true;
        Assert.Equal(HttpStatusCode.OK,(await Login(client,f)).StatusCode);
    }
}
