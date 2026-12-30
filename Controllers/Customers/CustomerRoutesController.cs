using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs.Customers;
using YMo_BE.Services.Customers;

namespace YMo_BE.Controllers.Customers;

// Guest route preview is read-only. No trip, fare or Driver mutation is performed here.
[ApiController, Route("api/customer/routes"), AllowAnonymous, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None), RequestSizeLimit(4096)]
public sealed class CustomerRoutesController(CustomerRouteService routes) : ControllerBase
{
    [HttpPost("preview")]
    public Task<CustomerRouteResponse> Preview(CustomerRouteInput input, CancellationToken ct) => routes.PreviewAsync(input, ct);
}
