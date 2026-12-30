using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Drivers;

[ApiController, Route("api/driver/bank"), Authorize(Policy = DriverAuthentication.DriverPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DriverBankController(DriverBankService bank) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(DriverBankResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await bank.GetAsync(User.DriverId(), ct);
        return result is null ? NoContent() : Ok(result);
    }
}
