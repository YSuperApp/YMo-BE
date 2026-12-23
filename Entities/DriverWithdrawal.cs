namespace YMo_BE.Entities;

public enum DriverWithdrawalStatus { Pending, Processing, Completed, Rejected, Cancelled }

public sealed class DriverWithdrawal
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid WalletId { get; set; }
    public Guid DriverId { get; set; }
    public decimal Amount { get; set; }
    public DriverWithdrawalStatus Status { get; set; }
    public string? TransferReference { get; set; }
    public string? TransferImageUrl { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
}
