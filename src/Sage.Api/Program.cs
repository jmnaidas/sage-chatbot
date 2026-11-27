using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.FileProviders;
using Sage.Api;

var validateOwnerOnly = args.Contains("--validate-owner", StringComparer.Ordinal);
var builder = WebApplication.CreateBuilder(args.Where(x => x != "--validate-owner").ToArray());
const string origin = "https://localhost:7243";
builder.WebHost.UseUrls(origin);
builder.Services.AddSingleton<TestOwnerStore>();
builder.Services.AddIdentityCore<IdentityUser>(o => { o.Password.RequiredLength = 12; o.User.RequireUniqueEmail = false; })
    .AddUserStore<TestOwnerStore>();
builder.Services.AddScoped<IUserStore<IdentityUser>>(sp => sp.GetRequiredService<TestOwnerStore>());
builder.Services.AddSingleton<SpikeSessions>();
builder.Services.AddSingleton<SpikeStreams>();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddCookie(IdentityConstants.ApplicationScheme, o =>
{
    o.Cookie.Name = "__Host-Sage.Spike";
    o.Cookie.HttpOnly = true; o.Cookie.SecurePolicy = CookieSecurePolicy.Always; o.Cookie.SameSite = SameSiteMode.Strict;
    o.ExpireTimeSpan = TimeSpan.FromHours(1); o.SlidingExpiration = false;
    o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    o.Events.OnValidatePrincipal = c =>
    {
        if (!c.HttpContext.RequestServices.GetRequiredService<SpikeSessions>().Valid(c.Principal?.FindFirstValue("sid"))) c.RejectPrincipal();
        return Task.CompletedTask;
    };
});
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(o => { o.HeaderName = "X-CSRF-TOKEN"; o.Cookie.Name = "__Host-Sage.Csrf"; o.Cookie.SecurePolicy = CookieSecurePolicy.Always; o.Cookie.SameSite = SameSiteMode.Strict; });
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddFixedWindowLimiter("login", x => { x.PermitLimit = 5; x.Window = TimeSpan.FromMinutes(1); x.QueueLimit = 0; });
});
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var password = builder.Configuration["Sage:OwnerPassword"];
    var result = await OwnerProvisioning.CreateAsync(scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>(), password);
    if (!result.Succeeded)
    {
        Console.Error.WriteLine("Owner provisioning was not completed. No API listener was started.");
        foreach (var error in result.Errors) Console.Error.WriteLine(error.Description);
        Environment.ExitCode = 2;
        await app.DisposeAsync();
        return;
    }
}
if (validateOwnerOnly) { Console.WriteLine("Owner password satisfies the Identity policy."); await app.DisposeAsync(); return; }
var webRoot = Path.GetFullPath(builder.Configuration["Sage:WebRoot"] ?? Path.Combine(app.Environment.ContentRootPath, "..", "sage-web", "out"));
var hashes = Directory.Exists(webRoot) ? Directory.GetFiles(webRoot, "*.html", SearchOption.AllDirectories)
    .SelectMany(f => Regex.Matches(File.ReadAllText(f), @"<script\b[^>]*>([\s\S]*?)</script>").Cast<Match>())
    .Where(m => m.Groups[1].Length > 0).Select(m => "'sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(m.Groups[1].Value))) + "'").Distinct() : [];
var csp = "default-src 'self'; script-src 'self' " + string.Join(" ", hashes) + "; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; frame-src 'none'; frame-ancestors 'none'; object-src 'none'; base-uri 'none'; form-action 'self'";
app.UseAuthentication();
app.Use(async (ctx, next) =>
{
    if (!ctx.Request.IsHttps || ctx.Request.Host.Value != "localhost:7243") { ctx.Response.StatusCode = 400; return; }
    ctx.Response.Headers.ContentSecurityPolicy = csp;
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers.XFrameOptions = "DENY";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), clipboard-read=()";
    if (ctx.Request.Path.StartsWithSegments("/api")) ctx.Response.Headers.CacheControl = "no-store";
    if (ctx.Request.Path.StartsWithSegments("/api") && ctx.Request.Method is not ("GET" or "HEAD"))
    {
        if (ctx.Request.Headers.Origin != origin) { ctx.Response.StatusCode = 403; await ctx.Response.WriteAsJsonAsync(new { code = "invalid_origin" }); return; }
        try { await ctx.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(ctx); }
        catch (AntiforgeryValidationException) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsJsonAsync(new { code = "invalid_csrf" }); return; }
    }
    await next();
});
app.UseAuthorization(); app.UseRateLimiter();
app.MapGet("/api/health", () => Results.Ok(new { service = "sage-m1a", simulated = true, assetsReady = File.Exists(Path.Combine(webRoot, "index.html")) }));
app.MapGet("/api/auth/csrf", (HttpContext ctx, IAntiforgery csrf) => Results.Ok(new { token = csrf.GetAndStoreTokens(ctx).RequestToken }));
app.MapPost("/api/auth/login", async (LoginInput input, HttpContext ctx, UserManager<IdentityUser> users, SpikeSessions sessions) =>
{
    if (string.IsNullOrEmpty(input.Password) || string.IsNullOrEmpty(input.UserName) || input.Password.Length > 256 || input.UserName.Length > 64) return Results.BadRequest();
    var user = await users.FindByNameAsync(input.UserName);
    if (user is null || !await users.CheckPasswordAsync(user, input.Password)) return Results.Unauthorized();
    var sid = sessions.Create();
    var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Name, "owner"), new Claim("sid", sid)], IdentityConstants.ApplicationScheme));
    await ctx.SignInAsync(IdentityConstants.ApplicationScheme, principal, new AuthenticationProperties { IsPersistent = false });
    return Results.Ok(new { name = "owner" });
}).RequireRateLimiting("login");
app.MapPost("/api/auth/logout", async (HttpContext ctx, SpikeSessions sessions, SpikeStreams streams) =>
{
    if (ctx.User.FindFirstValue("sid") is { } sid) { sessions.Revoke(sid); streams.Revoke(sid); }
    await ctx.SignOutAsync(IdentityConstants.ApplicationScheme); return Results.NoContent();
});
app.MapGet("/api/auth/session", (HttpContext ctx) => Results.Ok(new { name = ctx.User.Identity!.Name })).RequireAuthorization();
app.MapGet("/api/stream/status", (HttpContext ctx, SpikeStreams streams) => Results.Ok(streams.Status(ctx.User.FindFirstValue("sid")!))).RequireAuthorization();
app.MapPost("/api/stream/{id}/cancel", (string id, HttpContext ctx, SpikeStreams streams) => streams.Cancel(ctx.User.FindFirstValue("sid")!, id) ? Results.NoContent() : Results.NotFound()).RequireAuthorization();
app.MapPost("/api/stream", async (StreamInput input, HttpContext ctx, SpikeStreams streams, SpikeSessions sessions) =>
{
    if (!Guid.TryParse(input.RequestId, out _) || string.IsNullOrWhiteSpace(input.Prompt) || input.Prompt.Length > 2000) { ctx.Response.StatusCode = 400; return; }
    var sid = ctx.User.FindFirstValue("sid")!;
    var (attempt, error) = streams.Begin(sid, input.RequestId, input.Prompt);
    if (error != null) { ctx.Response.StatusCode = 409; await ctx.Response.WriteAsJsonAsync(new { code = error, requestId = attempt?.RequestId }); return; }
    ctx.Response.ContentType = "text/event-stream"; ctx.Response.Headers["X-Accel-Buffering"] = "no";
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, attempt!.Stop.Token);
    async Task Emit(string name, object data) { await ctx.Response.WriteAsync($"event: {name}\ndata: {JsonSerializer.Serialize(data)}\n\n", ctx.RequestAborted); await ctx.Response.Body.FlushAsync(ctx.RequestAborted); }
    try
    {
        await Emit("accepted", new { requestId = input.RequestId, simulated = true });
        await Emit("phase", new { phase = "simulating" });
        foreach (var word in "This is a deterministic simulated response for the Sage M1A transport validation. It is not AI inference. You can expand this same window, return to mini mode, or hide and restore Sage while these words arrive. The conversation and draft stay in one shared application. Use Stop to cancel a subsequent response. ".Split(' '))
        {
            stop.Token.ThrowIfCancellationRequested();
            if (!sessions.Valid(sid)) throw new OperationCanceledException();
            await Emit("delta", new { text = word + " " });
            await Task.Delay(app.Configuration.GetValue("Sage:StreamDelayMs", 180), stop.Token);
        }
        streams.Finish(attempt, "completed"); await Emit("completed", new { requestId = input.RequestId });
    }
    catch (OperationCanceledException) { streams.Finish(attempt, "cancelled"); if (!ctx.RequestAborted.IsCancellationRequested) await Emit("cancelled", new { requestId = input.RequestId }); }
    catch (IOException) { streams.Finish(attempt, "interrupted"); }
}).RequireAuthorization();
if (Directory.Exists(webRoot))
{
    var files = new PhysicalFileProvider(webRoot);
    app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
    app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
}
app.Run();
public record LoginInput(string UserName, string Password);
public record StreamInput(string RequestId, string Prompt);
public partial class Program { }
