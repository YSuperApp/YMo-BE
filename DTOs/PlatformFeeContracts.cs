namespace YMo_BE.DTOs;

public sealed class ChangePlatformFeeInput
{
    public string ExpectedVersion { get; set; } = "";
    public decimal RatePercent { get; set; }
    public string Note { get; set; } = "";
}
public sealed record PlatformFeePolicyView(string Version,decimal RatePercent,string Note,Guid? CreatedByAdminId,string CreatedByName,DateTimeOffset CreatedAt);
public sealed record PlatformFeeSettingsView(PlatformFeePolicyView Current,IReadOnlyList<PlatformFeePolicyView> History);
