namespace YMo_BE.Entities;

public sealed class PlatformFeePolicy
{
    public long Id { get; set; }
    public decimal RatePercent { get; set; }
    public string Note { get; set; } = "";
    public Guid? CreatedByAdminId { get; set; }
    public AdminAccount? CreatedByAdmin { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
