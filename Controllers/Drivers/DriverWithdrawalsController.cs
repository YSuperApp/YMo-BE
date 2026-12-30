using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Drivers;

[ApiController,Route("api/driver/withdrawals"),Authorize(Policy=DriverAuthentication.DriverPolicy)]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None),RequestSizeLimit(4096),EnableRateLimiting("driver-withdrawal")]
public sealed class DriverWithdrawalsController(DriverWithdrawalService service):ControllerBase
{
    [HttpGet("options")]public Task<DriverWithdrawalOptions> Options(CancellationToken ct)=>service.OptionsAsync(User.DriverId(),ct);
    [HttpPost,Consumes("application/json")]public Task<DriverWithdrawalReceipt> Create(CreateDriverWithdrawalInput input,CancellationToken ct)=>service.CreateAsync(User.DriverId(),input,ct);
}
