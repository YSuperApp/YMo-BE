namespace YMo_BE.Entities;

public sealed class DriverPushDevice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DriverId { get; set; }
    public string Token { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public DateTimeOffset RegisteredAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
}

public enum DriverPushStatus { Pending, AwaitingReceipt, Delivered, Failed, Skipped }
public sealed class DriverPushDelivery
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid NotificationId { get; set; }
    public Guid DeviceId { get; set; }
    public DriverPushStatus Status { get; set; }
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public string? TicketId { get; set; }
    public string? ErrorCode { get; set; }
}
