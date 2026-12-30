using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

namespace YMo_BE.Controllers.Customers;

[ApiController, Route("api/customer/trips"), Authorize(Policy = CustomerAuthentication.Policy),
    ResponseCache(NoStore=true,Location=ResponseCacheLocation.None), RequestSizeLimit(8192)]
public sealed class CustomerTripsController(CustomerBookingService bookings) : ControllerBase
{
    private CustomerIdentity Owner => CustomerIdentity.TryRead(User, out var identity) ? identity! :
        throw new BusinessException("CUSTOMER_IDENTITY_REQUIRED", "Phiên đăng nhập khách hàng không hợp lệ.", 401);
    [HttpPost, EnableRateLimiting("booking")]
    public async Task<ActionResult<CustomerBookingResponse>> Create(CreateCustomerBookingInput input,CancellationToken ct)
    {
        var trip=await bookings.CreateAsync(Owner,input,ct);
        return CreatedAtAction(nameof(Get),new {id=trip.Id},trip);
    }
    [HttpGet("active")]
    public Task<CustomerActiveBookingResponse> Active(CancellationToken ct)=>bookings.ActiveAsync(Owner,ct);
    [HttpGet("latest-completed")]
    public Task<CustomerActiveBookingResponse> LatestCompleted(CancellationToken ct)=>bookings.LatestCompletedAsync(Owner,ct);
    [HttpGet("history")]
    public Task<CustomerTripHistoryPage> History([FromQuery] int limit=20,[FromQuery] string? cursor=null,
        [FromQuery] string status="all",[FromQuery] string? date=null,CancellationToken ct=default)
        =>bookings.HistoryAsync(Owner,limit,cursor,ct,status,date);
    [HttpGet("history/{id:guid}")]
    public Task<CustomerHistoryDetail> HistoryDetail(Guid id,CancellationToken ct)=>bookings.HistoryDetailAsync(Owner,id,ct);
    [HttpGet("schedules")]
    public Task<CustomerSchedulePage> Schedules([FromQuery]string status="upcoming",[FromQuery]int limit=20,[FromQuery]string? cursor=null,CancellationToken ct=default)
        =>bookings.SchedulesAsync(Owner,status,limit,cursor,ct);
    [HttpGet("{id:guid}")]
    public Task<CustomerBookingResponse> Get(Guid id,CancellationToken ct)=>bookings.GetAsync(Owner,id,ct);
    [HttpGet("{id:guid}/driver-avatar")]
    public Task<CustomerDriverAvatar> DriverAvatar(Guid id,CancellationToken ct)=>bookings.DriverAvatarAsync(Owner,id,ct);
    [HttpPost("{id:guid}/cancel"),EnableRateLimiting("booking")]
    public Task<CustomerBookingResponse> Cancel(Guid id,CancellationToken ct)=>bookings.CancelAsync(Owner,id,ct);
}
