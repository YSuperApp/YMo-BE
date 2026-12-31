namespace YMo_BE.Entities;

public sealed class SystemWallet
{
    public static readonly Guid MainId = Guid.Parse("aa000000-0000-0000-0000-000000000001");
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = "SYSTEM_VND";
    public decimal Balance { get; set; }
    public decimal TripHeldBalance { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public enum SystemWalletTransactionType { TripPaymentHeld = 1, TripPayout, PlatformFee, CustomerRefund, Reversal }

public sealed class SystemWalletTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long Sequence { get; set; }
    public Guid WalletId { get; set; }
    public SystemWalletTransactionType Type { get; set; }
    public decimal BalanceChange { get; set; }
    public decimal TripHeldChange { get; set; }
    public decimal BalanceAfter { get; set; }
    public decimal TripHeldBalanceAfter { get; set; }
    public Guid TripId { get; set; }
    public Guid? TripPaymentId { get; set; }
    public Guid? DriverWalletTransactionId { get; set; }
    public Guid? ReversalOfId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
