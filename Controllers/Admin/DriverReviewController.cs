using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController, Route("api/admin/drivers/{driverId:guid}"), Authorize(Policy = DriverAuthentication.AdminPolicy)]
public sealed class DriverReviewController(DriverProfileService profiles) : ControllerBase
{
    [HttpGet] public Task<DriverOnboardingResponse> Get(Guid driverId, CancellationToken ct) => profiles.GetAsync(driverId, ct);
    [HttpPost("documents/review")] public Task<DriverDocumentsResponse> Document(Guid driverId, ReviewDocumentRequest input, CancellationToken ct) => profiles.ReviewDocumentAsync(driverId, input, ct);
    [HttpPost("vehicle/review")] public Task<DriverVehicleResponse> Vehicle(Guid driverId, ReviewVehicleRequest input, CancellationToken ct) => profiles.ReviewVehicleAsync(driverId, input, ct);
    [HttpPost("review")] public Task<DriverProfileResponse> Driver(Guid driverId, ReviewDriverRequest input, CancellationToken ct) => profiles.ReviewDriverAsync(driverId, input, ct);
}
