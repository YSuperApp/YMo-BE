namespace YMo_BE.Entities;

public sealed class DriverWallet
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DriverId { get; set; }
    public decimal Balance { get; set; }
    public decimal HeldBalance { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
