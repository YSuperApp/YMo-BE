using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using YMo_BE.DTOs;
using YMo_BE.Services;

namespace YMo_BE.Helpers;

public static class AdminAuthentication
{
    public const string CookieName = "ymo_admin_session";
    public const string ClientHeader = "X-YMo-Admin-Client";
    public const string CorsPolicy = "AdminClients";
    public const string SessionPolicy = "AdminDatabaseSession";
    public const string DriverOfficeReadPolicy = "AdminDriverOfficeRead";
    public const string SessionItem = "YMo.Admin.Session";
    private const string CookieSourceItem = "YMo.Admin.CookieSource";

    public static bool HasClientHeader(HttpRequest request) => request.Headers[ClientHeader].Count == 1 && request.Headers[ClientHeader][0] == "web";
    public static CookieOptions Cookie(HttpContext context, IHostEnvironment environment, DateTimeOffset? expires = null)
    {
        var local = context.Request.Host.Host is "localhost" or "127.0.0.1" or "[::1]";
        var secure = context.Request.IsHttps || !environment.IsDevelopment() || !local;
        return new() {HttpOnly = true, Secure = secure, SameSite = secure ? SameSiteMode.None : SameSiteMode.Lax,
            Path = "/api/admin", IsEssential = true, Expires = expires};
    }

    public static JwtBearerEvents Events() => new()
    {
        OnMessageReceived = context => {
            if (!context.Request.Path.StartsWithSegments("/api/admin") || context.Request.Headers.ContainsKey("Authorization") ||
                !context.Request.Cookies.TryGetValue(CookieName, out var cookie)) return Task.CompletedTask;
            if (!HasClientHeader(context.Request)) {context.Fail("Admin client header required."); return Task.CompletedTask;}
            context.Token = cookie; context.HttpContext.Items[CookieSourceItem] = true;
            return Task.CompletedTask;
        },
        OnTokenValidated = async context => {
            var principal = context.Principal!;
            var idClaim = principal.FindFirstValue("admin_id");
            if (idClaim is null)
            {
                // Preserve existing server-issued service bearer tokens, never treat them as browser sessions.
                if (context.HttpContext.Items.ContainsKey(CookieSourceItem)) context.Fail("Invalid admin session.");
                return;
            }
            if (!Guid.TryParse(idClaim, out var id)) {context.Fail("Invalid admin identity."); return;}
            var user = await context.HttpContext.RequestServices.GetRequiredService<AdminAuthService>()
                .ValidateAsync(id, principal.FindFirstValue("admin_stamp"), context.HttpContext.RequestAborted);
            if (user is null) {context.Fail("Admin session is no longer active."); return;}
            var identity = (ClaimsIdentity)principal.Identity!;
            foreach (var claim in identity.FindAll("permission").Concat(identity.FindAll("is_super_admin")).ToArray()) identity.RemoveClaim(claim);
            identity.AddClaim(new("is_super_admin", user.IsSuperAdmin ? "true" : "false"));
            foreach (var permission in user.Permissions) identity.AddClaim(new("permission", permission));
            if (!long.TryParse(principal.FindFirstValue("exp"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            {context.Fail("Invalid admin expiration."); return;}
            context.HttpContext.Items[SessionItem] = new AdminSessionResponse(user, DateTimeOffset.FromUnixTimeSeconds(seconds));
        }
    };
}
