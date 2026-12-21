using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Drivers;

[ApiController, Route("api/driver/profile"), Authorize(Policy = DriverAuthentication.DriverPolicy)]
public sealed class DriverProfileController(DriverProfileService profiles) : ControllerBase
{
    [HttpGet] public Task<DriverOnboardingResponse> Get(CancellationToken ct) => profiles.GetAsync(User.DriverId(), ct);
    [HttpPut] public Task<DriverProfileResponse> Update(DriverProfileInput input, CancellationToken ct) => profiles.UpdateAsync(User.DriverId(), input, ct);
    [HttpPut("vehicle")] public Task<DriverVehicleResponse> Vehicle(DriverVehicleInput input, CancellationToken ct) => profiles.VehicleAsync(User.DriverId(), input, ct);
    [HttpPut("documents/personal")] public Task<DriverDocumentsResponse> Personal(PersonalDocumentsInput input, CancellationToken ct) => profiles.PersonalDocumentsAsync(User.DriverId(), input, ct);
    [HttpPut("documents/vehicle")] public Task<DriverDocumentsResponse> VehicleDocuments(VehicleDocumentsInput input, CancellationToken ct) => profiles.VehicleDocumentsAsync(User.DriverId(), input, ct);
    [HttpPost("submit")] public Task<DriverProfileResponse> Submit(CancellationToken ct) => profiles.SubmitAsync(User.DriverId(), ct);
}
