using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController,Route("api/admin/fare-rates"),EnableCors(AdminAuthentication.CorsPolicy)]
[Authorize(Policy=AdminAuthentication.SessionPolicy),Authorize(Policy="AdminOverview")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None),RequestSizeLimit(32768)]
public sealed class AdminFareRatesController(AdminFareRateService service):ControllerBase
{
    [HttpGet] public Task<AdminFareRateSettings> Get(CancellationToken ct)=>service.GetAsync(ct);
    [HttpPut,Consumes("application/json")] public Task<AdminFareRateSettings> Change(ChangeFareRatesInput input,CancellationToken ct)=>
        service.ChangeAsync(Guid.Parse(User.FindFirstValue("admin_id")!),input,ct);
}
