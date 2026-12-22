using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.Dispatch;
using YMo_BE.Helpers;

namespace YMo_BE.Controllers.Customers;

[ApiController, Route("api/customer/trips"), Authorize(Policy = CustomerAuthentication.Policy)]
public sealed class CustomerTripsController(DispatchBookingService bookings) : ControllerBase
{
    private CustomerIdentity Owner => CustomerIdentity.TryRead(User, out var identity) ? identity! :
        throw new BusinessException("CUSTOMER_IDENTITY_REQUIRED", "Phiên đăng nhập khách hàng không hợp lệ.", 401);
    [HttpPost, EnableRateLimiting("booking")]
    public async Task<ActionResult<DispatchTripResponse>> Create(CreateDispatchTripInput input, CancellationToken ct)
    {
        var trip = await bookings.CreateAsync(Owner, input, ct);
        return CreatedAtAction(nameof(Get), new { id = trip.Id }, trip);
    }
    [HttpGet("{id:guid}")]
    public Task<DispatchTripResponse> Get(Guid id, CancellationToken ct) => bookings.GetAsync(Owner, id, ct);
    [HttpPost("{id:guid}/cancel")]
    public Task<DispatchTripResponse> Cancel(Guid id, CancellationToken ct) => bookings.CancelAsync(Owner, id, ct);
}
