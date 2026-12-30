namespace YMo_BE.DTOs;

public sealed class AdminWithdrawalQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public string? Search { get; set; }
    public string? Status { get; set; }
}
public sealed record AdminWithdrawalRow(Guid Id,Guid DriverId,string DriverName,string? PhoneNumber,string Amount,string Status,
    string? TransferReference,string? Note,DateTimeOffset CreatedAt,DateTimeOffset UpdatedAt,DateTimeOffset? CompletedAt);
public sealed record AdminWithdrawalPage(IReadOnlyList<AdminWithdrawalRow> Items,int Page,int PageSize,int TotalCount);
