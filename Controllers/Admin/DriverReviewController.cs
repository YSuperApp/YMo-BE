using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Cors;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;
using System.Security.Claims;

namespace YMo_BE.Controllers.Admin;

[ApiController, Route("api/admin/drivers/{driverId:guid}"), Authorize(Policy = DriverAuthentication.AdminPolicy), EnableCors(AdminAuthentication.CorsPolicy)]
public sealed class DriverReviewController(DriverProfileService profiles) : ControllerBase
{
    private Guid? Actor=>Guid.TryParse(User.FindFirstValue("admin_id"),out var id)&&id!=Guid.Empty?id:null;
    [HttpGet, Authorize(Policy = AdminPermissionCodes.DriversView)] public Task<DriverOnboardingResponse> Get(Guid driverId, CancellationToken ct) => profiles.GetAsync(driverId, ct);
    [HttpPost("documents/review"), Authorize(Policy = AdminPermissionCodes.DriverDocumentsReview)] public Task<DriverDocumentsResponse> Document(Guid driverId, ReviewDocumentRequest input, CancellationToken ct) => profiles.ReviewDocumentAsync(driverId, input, ct,Actor);
    [HttpPost("vehicle/review"), Authorize(Policy = AdminPermissionCodes.DriverVehiclesReview)] public Task<DriverVehicleResponse> Vehicle(Guid driverId, ReviewVehicleRequest input, CancellationToken ct) => profiles.ReviewVehicleAsync(driverId, input, ct,Actor);
    [HttpPost("review"), Authorize(Policy = AdminPermissionCodes.DriversReview)] public Task<DriverProfileResponse> Driver(Guid driverId, ReviewDriverRequest input, CancellationToken ct) => profiles.ReviewDriverAsync(driverId, input, ct,Actor);
}
