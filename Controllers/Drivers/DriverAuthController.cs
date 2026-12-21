using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Drivers;

[ApiController, Route("api/driver/auth"), AllowAnonymous, EnableRateLimiting("auth")]
public sealed class DriverAuthController(DriverAuthService auth) : ControllerBase
{
    [HttpPost("register")]
    public Task<DriverAuthResponse> Register(RegisterDriverRequest input, CancellationToken ct) => auth.RegisterAsync(input, ct);
    [HttpPost("login")]
    public Task<DriverAuthResponse> Login(LoginDriverRequest input, CancellationToken ct) =>
        auth.LoginAsync(input, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
}
