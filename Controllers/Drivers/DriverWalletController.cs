using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Drivers;

[ApiController, Route("api/driver/wallet"), Authorize(Policy = DriverAuthentication.DriverPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DriverWalletController(DriverWalletService wallet) : ControllerBase
{
    [HttpGet]
    public Task<DriverWalletResponse> Get(CancellationToken ct) => wallet.GetAsync(User.DriverId(), ct);
    [HttpGet("transactions")]
    public Task<DriverWalletHistoryResponse> Transactions([FromQuery] DriverWalletHistoryInput input, CancellationToken ct) => wallet.HistoryAsync(User.DriverId(), input, ct);
}
