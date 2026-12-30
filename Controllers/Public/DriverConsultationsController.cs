using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YMo_BE.DTOs;
using YMo_BE.Services;

namespace YMo_BE.Controllers.Public;

[ApiController, Route("api/public/driver-consultations"), AllowAnonymous, RequestSizeLimit(4096), EnableRateLimiting("driver-consultation")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class DriverConsultationsController(DriverConsultationService service) : ControllerBase
{
    [HttpPost, Consumes("application/json")]
    public Task<DriverConsultationReceipt> Submit(CreateDriverConsultation input, CancellationToken ct) => service.SubmitAsync(input, ct);
}
