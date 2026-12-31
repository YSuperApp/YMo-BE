using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController, Route("api/admin/system-wallet"), EnableCors(AdminAuthentication.CorsPolicy)]
[Authorize(Policy = AdminAuthentication.SessionPolicy), Authorize(Policy = "AdminOverview")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminSystemWalletController(AppDbContext db) : ControllerBase
{
    [HttpGet] public Task<SystemWalletView> Get(CancellationToken ct, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? type = null) =>
        new AdminSystemWalletService(db).GetAsync(page, pageSize, type, ct);
}
