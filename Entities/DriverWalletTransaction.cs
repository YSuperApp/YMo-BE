namespace YMo_BE.Entities;

public enum DriverWalletTransactionType { TripIncome = 1, PlatformFee, WithdrawalHold, WithdrawalRelease, WithdrawalPaid, TopUp }

public sealed class DriverWalletTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public long Sequence { get; set; }
    public Guid WalletId { get; set; }
    public DriverWalletTransactionType Type { get; set; }
    public decimal Amount { get; set; }
    public decimal BalanceAfter { get; set; }
    public decimal HeldBalanceAfter { get; set; }
    public Guid? TripId { get; set; }
    public Guid? WithdrawalId { get; set; }
    public Guid? TopUpId { get; set; }
    public string IdempotencyKey { get; set; } = "";
    public string Description { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}
