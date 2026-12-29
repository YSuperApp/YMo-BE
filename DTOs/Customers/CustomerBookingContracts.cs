using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace YMo_BE.DTOs.Customers;

public sealed record CreateCustomerBookingInput(
    [property: JsonRequired] Guid RequestId,
    [Required, StringLength(4096, MinimumLength = 16)] string QuoteId,
    [Required, StringLength(20)] string ServiceId,
    [Required] CustomerRouteInput Route,
    [Required, StringLength(200)] string PickupLabel,
    [Required, StringLength(200)] string DestinationLabel,
    [Required, StringLength(12)] string PaymentMethod,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ScheduledPickupAt = null);

public sealed record CustomerBookingResponse(Guid Id, string TripCode, string Status, int Version, string ServiceId,
    string PickupLabel, string DestinationLabel, int DistanceMeters, int DurationSeconds, long Amount, string Currency,
    string PaymentMethod, string PaymentStatus, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? SearchUntil = null, CustomerAssignedDriver? Driver = null, CustomerTripTracking? Tracking = null, CustomerTripReceipt? Receipt = null, CustomerTripCancellation? Cancellation = null, DateTimeOffset? ScheduledPickupAt = null);
public sealed record CustomerTripCancellation(string? Actor, DateTimeOffset? CancelledAt);
public sealed record CustomerAssignedDriver(string? Name, decimal Rating, string? VehicleBrand, string? VehicleColor, string? LicensePlate, bool HasAvatar = false);
public sealed record CustomerDriverAvatar(string Uri);
public sealed record CustomerActiveBookingResponse(CustomerBookingResponse? Trip);

public sealed record CustomerTrackingPoint(double Latitude, double Longitude);
public sealed record CustomerDriverPosition(double Latitude, double Longitude, DateTimeOffset ObservedAt, DateTimeOffset ExpiresAt);
public sealed record CustomerTripTracking(CustomerTrackingPoint Pickup, CustomerTrackingPoint Destination, DateTimeOffset SnapshotAt, CustomerDriverPosition? DriverPosition);

// Informational fare receipt, never a tax invoice or proof of an online payment.
public sealed record CustomerTripReceipt(DateTimeOffset CompletedAt, DateTimeOffset? PaidAt, CustomerAssignedDriver? Driver, bool CanRate = false, CustomerTripRatingResponse? Rating = null);
