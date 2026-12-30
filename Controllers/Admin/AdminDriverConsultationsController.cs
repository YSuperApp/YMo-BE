using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController, Route("api/admin/driver-consultations"), EnableCors(AdminAuthentication.CorsPolicy)]
[Authorize(Policy = AdminAuthentication.SessionPolicy), Authorize(Policy = AdminPermissionCodes.ConsultationsManage)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None), RequestSizeLimit(16384)]
public sealed class AdminDriverConsultationsController(DriverConsultationService service) : ControllerBase
{
    private Guid AdminId => Guid.Parse(User.FindFirstValue("admin_id")!);
    [HttpGet] public Task<DriverConsultationPage> List([FromQuery] DriverConsultationQuery query, CancellationToken ct) => service.ListAsync(query, ct);
    [HttpPost("{id:guid}/claim")] public Task<DriverConsultationRow> Claim(Guid id, CancellationToken ct) => service.ClaimAsync(id, AdminId, ct);
    [HttpPatch("{id:guid}"), Consumes("application/json")] public Task<DriverConsultationRow> Update(Guid id, UpdateDriverConsultation input, CancellationToken ct) => service.UpdateAsync(id, AdminId, input, ct);
}
