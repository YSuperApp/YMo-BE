using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using System.Security.Cryptography;

namespace YMo_BE.Services.Customers;

public sealed class CustomerQuoteService(CustomerRouteService routes, ICustomerFareRates rates, CustomerQuoteTokens tokens, TimeProvider clock)
{
    public async Task<CustomerQuoteResponse> PreviewAsync(CustomerRouteInput input, CancellationToken ct, CustomerIdentity? owner = null)
    {
        // Never accept distance, fare or duration supplied by the frontend. One Google request for selected mode.
        var result=await routes.PreviewAsync(input,ct);
        if(result.Route is not { } route) return new(null,[],"no-route","none");
        var schedule=await rates.GetAsync(ct);
        if(schedule.Status!="available") return new(route,[],"unavailable",schedule.Source);
        try {
            var expiry=clock.GetUtcNow().AddMinutes(30);
            var quotes=CustomerFarePolicy.ServicesFor(route.TravelMode).Select(service=>
                tokens.Issue(input,route,service,CustomerFarePolicy.Calculate(service,route.DistanceMeters,schedule),expiry,owner)).ToArray();
            return new(route,quotes,"available",schedule.Source);
        } catch (Exception ex) when (ex is BusinessException or OverflowException or CryptographicException) {
            // Keep the main route flow available even when the quote is unavailable.
            return new(route,[],"unavailable","quote-unavailable");
        }
    }
}
