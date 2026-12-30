using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController,Route("api/admin/platform-fee"),EnableCors(AdminAuthentication.CorsPolicy)]
[Authorize(Policy=AdminAuthentication.SessionPolicy),Authorize(Policy="AdminOverview")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None),RequestSizeLimit(8192)]
public sealed class AdminPlatformFeeController(PlatformFeeService service):ControllerBase
{
    [HttpGet]public Task<PlatformFeeSettingsView> Get(CancellationToken ct)=>service.GetAsync(ct);
    [HttpPost,Consumes("application/json")]public Task<PlatformFeeSettingsView> Change(ChangePlatformFeeInput input,CancellationToken ct)=>
        service.ChangeAsync(Guid.Parse(User.FindFirstValue("admin_id")!),input,ct);
}
