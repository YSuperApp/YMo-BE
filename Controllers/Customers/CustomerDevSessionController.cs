using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Customers;

[ApiController, Route("api/customer/dev-session"), ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CustomerDevSessionController(CustomerDevSessionService sessions) : ControllerBase
{
    [TypeFilter(typeof(CustomerDevBodyLimitFilter))]
    [HttpPost, AllowAnonymous, Consumes("application/json"), RequestSizeLimit(4096), EnableRateLimiting(CustomerDevSessions.RatePolicy)]
    public ActionResult<CustomerDevSessionResponse> Create([FromBody] CustomerDevSessionInput input) => Ok(sessions.Issue(input));

    [HttpPost("logout"), Authorize(Policy = CustomerAuthentication.Policy)]
    public IActionResult Logout() { sessions.Revoke(User); return NoContent(); }
}
