using YMo_BE.Dispatch;
using YMo_BE.Enums;

namespace YMo_BE.DTOs;

public sealed class DriverTripHistoryInput
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public string Status { get; set; } = "all";
    public string? Date { get; set; }
}

public sealed record DriverTripHistoryItem(Guid Id, Guid TripId, string TripCode, string Status,
    DateTimeOffset EndedAt, string PickupLabel, string DestinationLabel, VehicleType VehicleType,
    int? SeatCount, int? DistanceMeters, string? FareAmount, DispatchPayment? Payment, string? CancellationReason);
public sealed record DriverTripHistoryResponse(IReadOnlyList<DriverTripHistoryItem> Items,
    int Page, int PageSize, int TotalCount, bool HasMore);
