using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

// Opaque, purpose-scoped authenticated encryption. Never store or log the quote token on the client.
// A quote is not a reservation; Phase06 must authenticate, validate this token and enforce idempotency.
public sealed record CustomerQuoteClaims(string ServiceId, long Amount, string Currency, int DistanceMeters,
    int DurationSeconds, string RouteHash, string TariffVersion, Guid Nonce);
public sealed class CustomerQuoteTokens(IDataProtectionProvider provider)
{
    private readonly ITimeLimitedDataProtector protector=provider.CreateProtector("YMo.Customer.FareQuote.v1").ToTimeLimitedDataProtector();
    private static string Fingerprint(CustomerRouteInput input) {
        static CustomerRouteWaypoint Trim(CustomerRouteWaypoint p)=>p with {Address=p.Address?.Trim()};
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new CustomerRouteInput(Trim(input.Origin),Trim(input.Destination),input.TravelMode))));
    }

    public CustomerQuote Issue(CustomerRouteInput input, CustomerRoute route, string service, long amount, DateTimeOffset expiration) {
        if (amount<=0 || input.TravelMode!=route.TravelMode || !CustomerFarePolicy.ServicesFor(route.TravelMode).Contains(service)) throw Invalid();
        var claims=new CustomerQuoteClaims(service,amount,CustomerFarePolicy.Currency,route.DistanceMeters,route.DurationSeconds,
            Fingerprint(input),CustomerFarePolicy.Version,Guid.NewGuid());
        return new(protector.Protect(JsonSerializer.Serialize(claims),expiration),service,amount,CustomerFarePolicy.Currency,expiration);
    }

    public CustomerQuoteClaims Verify(string token, CustomerRouteInput expected, string service) {
        if (string.IsNullOrWhiteSpace(token) || token.Length>4096) throw Invalid();
        try {
            var claims=JsonSerializer.Deserialize<CustomerQuoteClaims>(protector.Unprotect(token,out _));
            if (claims is null || claims.ServiceId!=service || claims.RouteHash!=Fingerprint(expected) ||
                !CustomerFarePolicy.ServicesFor(expected.TravelMode).Contains(service) ||
                claims.Amount<=0 || claims.Currency!=CustomerFarePolicy.Currency || claims.DistanceMeters<=0 ||
                claims.DurationSeconds<=0 || claims.TariffVersion!=CustomerFarePolicy.Version ||
                claims.Nonce==Guid.Empty) throw Invalid();
            return claims;
        } catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException) { throw Invalid(); }
    }
    private static BusinessException Invalid()=>new("QUOTE_INVALID_OR_EXPIRED","Báo giá không hợp lệ hoặc đã hết hạn. Vui lòng tính lại.",409);
}
