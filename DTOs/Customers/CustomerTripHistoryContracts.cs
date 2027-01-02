namespace YMo_BE.DTOs.Customers;

// Minimal owner-only history list: no assignments, driver identity, session, GPS or quote data.
public sealed record CustomerHistoryItem(Guid Id,string TripCode,string Status,string ServiceId,
    string PickupLabel,string DestinationLabel,long Amount,string Currency,string PaymentStatus,DateTimeOffset CreatedAt,
    int? DistanceMeters=null,string? PaymentMethod=null,int? RatingStars=null);
public sealed record CustomerTripHistoryPage(IReadOnlyList<CustomerHistoryItem> Items,string? NextCursor);
public sealed record CustomerRebookStops(CustomerTrackingPoint Pickup,CustomerTrackingPoint Destination);
public sealed record CustomerHistoryDetail(CustomerBookingResponse Trip,CustomerRebookStops? Rebook);
