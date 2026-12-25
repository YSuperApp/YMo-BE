using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Drivers;

[ApiController, Route("api/driver/dispatch"), Authorize(Policy = DriverAuthentication.DriverPolicy)]
public sealed class DriverDispatchController(DriverDispatchService dispatch) : ControllerBase
{
    [HttpPut("location"), EnableRateLimiting("driver-location")]
    public async Task<IActionResult> Location(DriverLocationInput input, CancellationToken ct)
    { await dispatch.LocationAsync(User.DriverId(), input, ct); return NoContent(); }
    [HttpDelete("location")]
    public async Task<IActionResult> RemoveLocation([FromQuery] Guid sessionId, CancellationToken ct)
    { await dispatch.RemoveLocationAsync(User.DriverId(), sessionId, ct); return NoContent(); }
    [HttpGet("state")]
    public Task<DriverDispatchState> State(CancellationToken ct) => dispatch.StateAsync(User.DriverId(), ct);
    [HttpGet("income/today")]
    public Task<DriverDailyIncomeResponse> TodayIncome(
        [FromServices] DriverIncomeService income, CancellationToken ct) => income.TodayAsync(User.DriverId(), ct);
    [HttpGet("trips/history")]
    public Task<DriverTripHistoryResponse> History([FromQuery] DriverTripHistoryInput input,
        [FromServices] DriverTripHistoryService history, CancellationToken ct) => history.ReadAsync(User.DriverId(), input, ct);
    [HttpPost("trips/{id:guid}/route"), EnableRateLimiting("driver-trip-route")]
    public Task<DriverTripRouteResponse> Route(Guid id, DriverTripRouteInput input,
        [FromServices] DriverTripRouteService routes, CancellationToken ct) => routes.ReadAsync(User.DriverId(), id, input, ct);
    [HttpGet("demand")]
    public Task<DispatchDemandResponse> Demand([FromQuery, BindRequired] double latitude, [FromQuery, BindRequired] double longitude,
        [FromServices] DispatchDemandService demand, CancellationToken ct) => demand.ReadAsync(User.DriverId(), latitude, longitude, ct);
    [HttpPost("trips/{id:guid}/accept")]
    public Task<DispatchTripResponse> Accept(Guid id, CancellationToken ct) => dispatch.AcceptAsync(User.DriverId(), id, ct);
    [HttpPost("trips/{id:guid}/decline")]
    public async Task<IActionResult> Decline(Guid id, CancellationToken ct)
    { await dispatch.DeclineAsync(User.DriverId(), id, ct); return NoContent(); }
    [HttpPost("trips/{id:guid}/arrive")]
    public Task<DispatchTripResponse> Arrive(Guid id, CancellationToken ct) => dispatch.TransitionAsync(User.DriverId(), id, DispatchTripStatus.Arrived, ct);
    [HttpPost("trips/{id:guid}/start")]
    public Task<DispatchTripResponse> Start(Guid id, CancellationToken ct) => dispatch.TransitionAsync(User.DriverId(), id, DispatchTripStatus.InProgress, ct);
    [HttpPost("trips/{id:guid}/complete")]
    public Task<DispatchTripResponse> Complete(Guid id, CancellationToken ct) => dispatch.TransitionAsync(User.DriverId(), id, DispatchTripStatus.Completed, ct);
    [HttpPost("trips/{id:guid}/cancel")]
    public Task<DispatchTripResponse> Cancel(Guid id, CancellationToken ct) => dispatch.TransitionAsync(User.DriverId(), id, DispatchTripStatus.Cancelled, ct);
}
