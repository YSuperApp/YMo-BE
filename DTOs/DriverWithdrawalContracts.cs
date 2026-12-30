namespace YMo_BE.DTOs;

public sealed class CreateDriverWithdrawalInput
{
    public Guid RequestId { get; set; }
    public string Amount { get; set; } = "";
}
public sealed record WithdrawalBeneficiary(Guid Id,string BankName,string AccountNumberMasked,string AccountHolderName,DateTimeOffset UpdatedAt);
public sealed record DriverWithdrawalOptions(string Balance,string HeldBalance,WithdrawalBeneficiary? Bank);
public sealed record DriverWithdrawalReceipt(Guid Id,string Amount,string Status,DateTimeOffset CreatedAt);
