namespace YMo_BE.DTOs.Customers;

public sealed record CustomerNotificationItem(Guid Id,Guid TripId,string Kind,string Title,string Body,DateTimeOffset CreatedAt,DateTimeOffset? ReadAt);
public sealed record CustomerNotificationPage(IReadOnlyList<CustomerNotificationItem> Items,int UnreadCount);
public sealed record CustomerPushRegistration(string Kind,string Endpoint,string? P256dh=null,string? Auth=null);
