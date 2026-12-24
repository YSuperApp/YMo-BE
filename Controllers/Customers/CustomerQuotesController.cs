using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using YMo_BE.Helpers;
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
    public async Task<ActionResult<CustomerQuoteResponse>> Preview(CustomerRouteInput input, CancellationToken ct)
    {
        // Public preview still works for guests. Booking requires a freshly issued owner-bound quote.
        CustomerIdentity? owner=null;
        if(Request.Headers.ContainsKey("Authorization")) {
            var auth=await HttpContext.AuthenticateAsync(CustomerAuthentication.Scheme);
            if(!auth.Succeeded || auth.Principal is null || !CustomerIdentity.TryRead(auth.Principal,out owner))
                return Unauthorized();
        }
        return Ok(await quotes.PreviewAsync(input,ct,owner));
    }
}
