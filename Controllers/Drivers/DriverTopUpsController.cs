using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Drivers;

[ApiController, Route("api/driver/wallet/top-ups"), Authorize(Policy = DriverAuthentication.DriverPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[EnableRateLimiting("driver-top-up")]
public sealed class DriverTopUpsController(DriverTopUpService service) : ControllerBase
{
    [HttpPost] public Task<DriverTopUpResponse> Create(CreateDriverTopUpRequest input, CancellationToken ct) => service.CreateAsync(User.DriverId(), input, ct);
    [HttpGet("{id:guid}")] public Task<DriverTopUpResponse> Get(Guid id, CancellationToken ct) => service.ReadAsync(User.DriverId(), id, ct);
    [HttpGet("latest")] public Task<DriverTopUpResponse?> Latest(CancellationToken ct) => service.LatestAsync(User.DriverId(), ct);
    [HttpPost("{id:guid}/cancel")] public Task<DriverTopUpResponse> Cancel(Guid id, CancellationToken ct) => service.CancelAsync(User.DriverId(), id, ct);
}
