using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace Sage.Api;

internal static class SessionSecurity
{
    internal static async Task Validate(CookieValidatePrincipalContext context)
    {
        var services=context.HttpContext.RequestServices;
        var sessions=services.GetRequiredService<SpikeSessions>();
        var principal=context.Principal!;
        var sid=principal.FindFirstValue("sid");
        if(!sessions.Valid(sid)){ context.RejectPrincipal(); return; }
        var path=context.Request.Path;
        // During storage loss the only session-local operations allowed are revocation and cancellation.
        if(path.Equals("/api/auth/logout") || path.Equals("/api/live") || path.Equals("/api/health") ||
           path.Equals("/api/auth/csrf") || (path.StartsWithSegments("/api/stream") && path.Value!.EndsWith("/cancel",StringComparison.Ordinal)))
            return;
        if(!path.StartsWithSegments("/api")) return;
        var users=services.GetRequiredService<UserManager<IdentityUser>>();
        var user=await users.GetUserAsync(principal);
        if(user?.NormalizedUserName!="OWNER" || user.SecurityStamp is null || user.SecurityStamp!=principal.FindFirstValue("stamp"))
        {
            sessions.Revoke(sid!);
            services.GetRequiredService<SpikeStreams>().Revoke(sid!);
            context.RejectPrincipal();
        }
    }
}
