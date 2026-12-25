using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using YMo_BE.Enums;

namespace YMo_BE.Dispatch;

public sealed record DriverLocationInput(
    [property: JsonRequired] Guid SessionId, [property: JsonRequired] double Latitude, [property: JsonRequired] double Longitude,
    [property: JsonRequired] double Accuracy, [property: JsonRequired] DateTimeOffset ObservedAt);

public sealed record CreateDispatchTripInput(
    [property: JsonRequired] Guid RequestId, [property: JsonRequired] double PickupLatitude, [property: JsonRequired] double PickupLongitude,
    [property: JsonRequired] double DestinationLatitude, [property: JsonRequired] double DestinationLongitude,
    [property: Required, StringLength(180, MinimumLength = 1)] string PickupLabel,
    [property: Required, StringLength(180, MinimumLength = 1)] string DestinationLabel,
    [property: JsonRequired] VehicleType VehicleType, [property: JsonRequired] DispatchPayment Payment, DateTimeOffset? ScheduledPickupAt = null);

public sealed record DispatchTripResponse(Guid Id, DispatchTripStatus Status,
    double PickupLatitude, double PickupLongitude, double DestinationLatitude, double DestinationLongitude,
    string PickupLabel, string DestinationLabel, VehicleType VehicleType, DispatchPayment Payment,
    DateTimeOffset CreatedAt, DateTimeOffset? ScheduledPickupAt, Guid? DriverId, DateTimeOffset? CompletedAt,
    string? FareAmount = null, string? CommissionAmount = null, string? DriverIncomeAmount = null);
// Transient current notification only; Id equals Trip.Id. No SQL invitation entity/history.
public sealed record DispatchOfferResponse(Guid Id, DateTimeOffset ExpiresAt, int PickupEtaSeconds, int PickupDistanceMeters, DispatchTripResponse Trip,
    decimal? DriverIncomeAmount = null, int? DistanceMeters = null, int? DurationSeconds = null, string? PassengerNote = null);
public sealed record DriverDispatchState(bool Enabled, int H3Resolution, DispatchOfferResponse? Offer, DispatchTripResponse? Trip);
public sealed record PickupRoute(Guid DriverId, int Seconds, int Meters);

public interface IPickupRouting
{
    Task<IReadOnlyList<PickupRoute>> RoutesAsync(IReadOnlyList<DriverPresence> drivers, DispatchTrip trip, CancellationToken ct);
}
public interface IDispatchEvents
{
    Task ChangedAsync(Guid driverId, CancellationToken ct);
}
