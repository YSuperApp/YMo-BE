namespace YMo_BE.DTOs;

public sealed record DriverBankResponse(Guid Id, string BankCode, string BankName, string AccountNumber,
    string AccountHolderName, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
