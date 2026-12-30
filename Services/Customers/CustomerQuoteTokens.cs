using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

// Opaque, purpose-scoped authenticated encryption. Never store or log the quote token on the client.
// A quote is not a reservation; Phase06 must authenticate, validate this token and enforce idempotency.
public sealed record CustomerQuoteClaims(string ServiceId, long Amount, string Currency, int DistanceMeters,
    int DurationSeconds, string RouteHash, string TariffVersion, Guid Nonce,
    string? OwnerHash, CustomerRoutePoint Pickup, CustomerRoutePoint Destination);
public sealed class CustomerQuoteTokens(IDataProtectionProvider provider)
{
    private readonly ITimeLimitedDataProtector protector=provider.CreateProtector("YMo.Customer.FareQuote.v2-booking").ToTimeLimitedDataProtector();
    private static string Fingerprint(CustomerRouteInput input) {
        static CustomerRouteWaypoint Trim(CustomerRouteWaypoint p)=>p with {Address=p.Address?.Trim()};
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new CustomerRouteInput(Trim(input.Origin),Trim(input.Destination),input.TravelMode))));
    }

    private static string? OwnerHash(CustomerIdentity? owner) => owner is null ? null :
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[]{owner.Issuer,owner.Subject})));
    private static bool Valid(CustomerRoutePoint? point) => point is not null && CustomerPlacesService.CoordinatesValid(point.Latitude,point.Longitude);
    private static CustomerRoutePoint? Point(CustomerRouteWaypoint input, CustomerRoutePoint? provider) =>
        input.Latitude is double lat && input.Longitude is double lng ? new(lat,lng) : provider;

    public CustomerQuote Issue(CustomerRouteInput input, CustomerRoute route, string service, long amount, DateTimeOffset expiration, CustomerIdentity? owner = null) {
        if (amount<=0 || input.TravelMode!=route.TravelMode || !CustomerFarePolicy.ServicesFor(route.TravelMode).Contains(service)) throw Invalid();
        var pickup=Point(input.Origin,route.ResolvedOrigin);var destination=Point(input.Destination,route.ResolvedDestination);
        if(!Valid(pickup)||!Valid(destination)||pickup==destination) throw Invalid();
        var claims=new CustomerQuoteClaims(service,amount,CustomerFarePolicy.Currency,route.DistanceMeters,route.DurationSeconds,
            Fingerprint(input),CustomerFarePolicy.Version,Guid.NewGuid(),OwnerHash(owner),pickup!,destination!);
        return new(protector.Protect(JsonSerializer.Serialize(claims),expiration),service,amount,CustomerFarePolicy.Currency,expiration);
    }

    public CustomerQuoteClaims Verify(string token, CustomerRouteInput expected, string service, CustomerIdentity? owner = null) {
        if (string.IsNullOrWhiteSpace(token) || token.Length>4096) throw Invalid();
        try {
            var claims=JsonSerializer.Deserialize<CustomerQuoteClaims>(protector.Unprotect(token,out _));
            if (claims is null || claims.ServiceId!=service || claims.RouteHash!=Fingerprint(expected) ||
                !CustomerFarePolicy.ServicesFor(expected.TravelMode).Contains(service) ||
                claims.Amount<=0 || claims.Amount>10000000000L || claims.Currency!=CustomerFarePolicy.Currency || claims.DistanceMeters is <=0 or >10000000 ||
                claims.DurationSeconds is <=0 or >604800 || claims.TariffVersion!=CustomerFarePolicy.Version ||
                claims.Nonce==Guid.Empty || claims.OwnerHash!=OwnerHash(owner) || !Valid(claims.Pickup) || !Valid(claims.Destination) || claims.Pickup==claims.Destination) throw Invalid();
            return claims;
        } catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException) { throw Invalid(); }
    }
    private static BusinessException Invalid()=>new("QUOTE_INVALID_OR_EXPIRED","Báo giá không hợp lệ hoặc đã hết hạn. Vui lòng tính lại.",409);
}
