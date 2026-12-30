using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController,Route("api/admin/withdrawals"),EnableCors(AdminAuthentication.CorsPolicy)]
[Authorize(Policy=AdminAuthentication.SessionPolicy),Authorize(Policy="AdminOverview")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class AdminWithdrawalsController(AdminWithdrawalService service):ControllerBase
{
    [HttpGet]public Task<AdminWithdrawalPage> List([FromQuery]AdminWithdrawalQuery input,CancellationToken ct)=>service.ListAsync(input,ct);
}
