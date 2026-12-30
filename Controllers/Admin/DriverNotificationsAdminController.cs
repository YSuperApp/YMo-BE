using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Cors;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController, Route("api/admin/drivers/{driverId:guid}/notifications"), Authorize(Policy = DriverAuthentication.AdminPolicy), EnableCors(AdminAuthentication.CorsPolicy)]
public sealed class DriverNotificationsAdminController(DriverNotificationService notifications) : ControllerBase
{
    [HttpPost, Authorize(Policy = AdminPermissionCodes.DriverNotificationsSend)] public Task<DriverNotificationResponse> Send(Guid driverId, SendDriverNotificationInput input, CancellationToken ct) => notifications.SendAsync(driverId, input, ct);
}
