using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YMo_BE.DTOs.Customers;
using YMo_BE.Services.Customers;

namespace YMo_BE.Controllers.Customers;

[ApiController, Route("api/customer/quotes"), AllowAnonymous, ResponseCache(NoStore=true,Location=ResponseCacheLocation.None), RequestSizeLimit(4096)]
public sealed class CustomerQuotesController(CustomerQuoteService quotes, ICustomerFareRates rates) : ControllerBase
{
    [HttpGet("rates")]
    public Task<CustomerFareSchedule> Rates(CancellationToken ct)=>rates.GetAsync(ct);

    [HttpPost("preview")]
    public Task<CustomerQuoteResponse> Preview(CustomerRouteInput input, CancellationToken ct)=>quotes.PreviewAsync(input,ct);
}
