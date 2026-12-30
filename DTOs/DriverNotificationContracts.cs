using System.ComponentModel.DataAnnotations;
using YMo_BE.Entities;

namespace YMo_BE.DTOs;

public sealed class DriverNotificationQuery
{
    [Range(1, 10000)] public int Page { get; set; } = 1;
    [Range(1, 50)] public int PageSize { get; set; } = 20;
    public bool UnreadOnly { get; set; }
}
public sealed class NotificationReadInput { [Required] public bool? IsRead { get; set; } }
public sealed class SendDriverNotificationInput
{
    public Guid RequestId { get; set; }
    public DriverNotificationType Type { get; set; } = DriverNotificationType.System;
    [Required, StringLength(200)] public string Title { get; set; } = "";
    [Required, StringLength(5000)] public string Body { get; set; } = "";
    public DateTimeOffset? ExpiresAt { get; set; }
}
public sealed record DriverNotificationResponse(Guid Id, DriverNotificationType Type, string Title, string Body,
    DateTimeOffset CreatedAt, DateTimeOffset? ReadAt, Guid? TripId, Guid? WalletTransactionId, Guid? WithdrawalId, DateTimeOffset? ExpiresAt);
public sealed record DriverNotificationPage(IReadOnlyList<DriverNotificationResponse> Items, int Page, int PageSize, int TotalCount, bool HasMore, int UnreadCount);
public sealed record NotificationUnreadCount(int UnreadCount);
