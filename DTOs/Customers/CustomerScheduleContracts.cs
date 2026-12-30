namespace YMo_BE.DTOs.Customers;

public sealed record CustomerScheduleItem(Guid Id,string TripCode,string Status,string ServiceId,string PickupLabel,string DestinationLabel,
    long Amount,string Currency,int DistanceMeters,DateTimeOffset ScheduledPickupAt,DateTimeOffset CreatedAt);
public sealed record CustomerSchedulePage(IReadOnlyList<CustomerScheduleItem> Items,string? NextCursor,int UpcomingCount,int CancelledCount);
