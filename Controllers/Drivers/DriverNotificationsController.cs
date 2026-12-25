using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Drivers;

[ApiController, Route("api/driver/notifications"), Authorize(Policy = DriverAuthentication.DriverPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DriverNotificationsController(DriverNotificationService notifications) : ControllerBase
{
    [HttpPut("devices")]
    public async Task<IActionResult> RegisterDevice(DriverPushRegistration input, [FromServices] DriverPushService push, CancellationToken ct)
    {await push.RegisterAsync(User.DriverId(), input.Token, ct); return NoContent();}
    [HttpDelete("devices")]
    public async Task<IActionResult> RevokeDevice(DriverPushRegistration input, [FromServices] DriverPushService push, CancellationToken ct)
    {await push.RevokeAsync(User.DriverId(), input.Token, ct); return NoContent();}
    [HttpGet] public Task<DriverNotificationPage> List([FromQuery] DriverNotificationQuery input, CancellationToken ct) => notifications.ListAsync(User.DriverId(), input, ct);
    [HttpGet("unread-count")] public async Task<NotificationUnreadCount> Count(CancellationToken ct) => new(await notifications.UnreadCountAsync(User.DriverId(), ct));
    [HttpGet("{id:guid}")] public Task<DriverNotificationResponse> Get(Guid id, CancellationToken ct) => notifications.ReadAsync(User.DriverId(), id, ct);
    [HttpPut("{id:guid}/read")] public async Task<IActionResult> SetRead(Guid id, NotificationReadInput input, CancellationToken ct)
    { await notifications.SetReadAsync(User.DriverId(), id, input.IsRead!.Value, ct); return NoContent(); }
    [HttpPut("read-all")] public async Task<IActionResult> ReadAll(CancellationToken ct)
    { await notifications.ReadAllAsync(User.DriverId(), ct); return NoContent(); }
    [HttpDelete("{id:guid}")] public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    { await notifications.DeleteAsync(User.DriverId(), id, ct); return NoContent(); }
}
