using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController, Route("api/admin/finance"), EnableCors(AdminAuthentication.CorsPolicy)]
[Authorize(Policy = AdminAuthentication.SessionPolicy), Authorize(Policy = "AdminOverview")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AdminFinanceController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    [HttpGet] public Task<AdminFinanceView> Get(CancellationToken ct, [FromQuery] string range = "today", [FromQuery] string transactions = "recent") =>
        new AdminFinanceService(db, clock).GetAsync(range, transactions, ct);
}
