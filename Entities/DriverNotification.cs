namespace YMo_BE.Entities;

public enum DriverNotificationType : short { Trip = 1, Wallet = 2, Withdrawal = 3, Profile = 4, Policy = 5, System = 6 }

public sealed class DriverNotification
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DriverAccountId { get; set; }
    public DriverNotificationType Type { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    public Guid? TripId { get; set; }
    public Guid? WalletTransactionId { get; set; }
    public Guid? WithdrawalId { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public string IdempotencyKey { get; set; } = "";
    // Durable invalidation queue: reset on read/delete, delivered only after commit.
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
}
