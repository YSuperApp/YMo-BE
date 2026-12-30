using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Admin;

[ApiController,Route("api/admin/trips"),EnableCors(AdminAuthentication.CorsPolicy)]
[Authorize(Policy=AdminAuthentication.SessionPolicy),Authorize(Policy="AdminOverview")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class AdminTripsController(AdminTripsService trips):ControllerBase
{
    [HttpGet]public Task<AdminTripPage> List([FromQuery]AdminTripListInput input,CancellationToken ct)=>trips.ListAsync(input,ct);
}
