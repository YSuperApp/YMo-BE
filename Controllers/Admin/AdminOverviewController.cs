using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController, Route("api/admin/overview"), EnableCors(AdminAuthentication.CorsPolicy)]
[Authorize(Policy = AdminAuthentication.SessionPolicy), Authorize(Policy = "AdminOverview")]
public sealed class AdminOverviewController(AdminOverviewService overview) : ControllerBase
{
    [HttpGet] public Task<AdminOverviewResponse> Get([FromQuery] string range = "today", [FromQuery] string? date = null,
        CancellationToken ct = default) => overview.GetAsync(range, date, ct);
}
