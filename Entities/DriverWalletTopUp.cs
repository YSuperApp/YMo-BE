namespace YMo_BE.Entities;

public sealed class DriverWalletTopUp
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DriverId { get; set; }
    public Guid RequestId { get; set; }
    public long OrderCode { get; set; }
    public long Amount { get; set; }
    public string Status { get; set; } = "Pending";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? PaidAt { get; set; }
}
