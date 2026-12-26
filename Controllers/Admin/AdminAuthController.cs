using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController, Route("api/admin/auth"), EnableCors(AdminAuthentication.CorsPolicy)]
public sealed class AdminAuthController(AdminAuthService auth, IHostEnvironment environment) : ControllerBase
{
    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("auth")]
    public async Task<AdminSessionResponse> Login(AdminLoginRequest input, CancellationToken ct)
    {
        RequireClient();
        var result = await auth.LoginAsync(input, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        Response.Cookies.Append(AdminAuthentication.CookieName, result.AccessToken,
            AdminAuthentication.Cookie(HttpContext, environment, input.RememberMe ? result.Session.ExpiresAt : null));
        return result.Session;
    }

    [HttpGet("me"), Authorize(Policy = AdminAuthentication.SessionPolicy)]
    public AdminSessionResponse Me() => (AdminSessionResponse)HttpContext.Items[AdminAuthentication.SessionItem]!;

    [HttpPost("logout"), Authorize(Policy = AdminAuthentication.SessionPolicy)]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        RequireClient();
        await auth.LogoutAsync(Guid.Parse(User.FindFirstValue("admin_id")!), User.FindFirstValue("admin_stamp"),
            HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        Response.Cookies.Delete(AdminAuthentication.CookieName, AdminAuthentication.Cookie(HttpContext, environment));
        return NoContent();
    }

    private void RequireClient()
    {
        if (!AdminAuthentication.HasClientHeader(Request))
            throw new BusinessException("ADMIN_CLIENT_REQUIRED", "Yêu cầu đăng nhập quản trị không hợp lệ.", 403);
    }
}
