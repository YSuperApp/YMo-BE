using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Drivers;

[ApiController, Route("api/driver/trip-preferences"), Authorize(Policy = DriverAuthentication.DriverPolicy)]
public sealed class DriverTripPreferencesController(DriverTripPreferencesService preferences) : ControllerBase
{
    [HttpGet]
    public Task<DriverTripPreferencesResponse> Get(CancellationToken ct) => preferences.GetAsync(User.DriverId(), ct);
    [HttpPut]
    public Task<DriverTripPreferencesResponse> Update(DriverTripPreferencesInput input, CancellationToken ct) =>
        preferences.UpdateAsync(User.DriverId(), input, ct);
}
