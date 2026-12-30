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
public sealed record AdminWithdrawalBank(Guid Id,string BankCode,string BankName,string AccountNumber,string AccountHolderName,DateTimeOffset UpdatedAt);
public sealed record AdminWithdrawalDetail(AdminWithdrawalRow Request,AdminWithdrawalBank? Bank,string? QrPayload,string? QrUnavailableReason,
    string PaymentContent,Guid? HandledByAdminId,string? HandledByName,bool CanProcess,string? ProofKey);
public sealed class RejectAdminWithdrawal { public string Reason { get; set; }=""; }
public sealed class CompleteAdminWithdrawal
{
    public string ProofKey { get; set; }="";
    public string? TransferReference { get; set; }
    public Guid BankId { get; set; }
    public DateTimeOffset BankUpdatedAt { get; set; }
}
