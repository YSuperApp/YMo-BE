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
    [Required, StringLength(12)] string PaymentMethod);

public sealed record CustomerBookingResponse(Guid Id, string TripCode, string Status, int Version, string ServiceId,
    string PickupLabel, string DestinationLabel, int DistanceMeters, int DurationSeconds, long Amount, string Currency,
    string PaymentMethod, string PaymentStatus, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? SearchUntil = null, CustomerAssignedDriver? Driver = null);
public sealed record CustomerAssignedDriver(string? Name, decimal Rating, string? VehicleBrand, string? VehicleColor, string? LicensePlate);
public sealed record CustomerActiveBookingResponse(CustomerBookingResponse? Trip);
