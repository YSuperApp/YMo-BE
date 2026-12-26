namespace YMo_BE.DTOs;

public sealed record CreateDriverTopUpRequest(Guid RequestId, long Amount);
public sealed record DriverTopUpPaymentDetails(string BankBin, string AccountNumber, string AccountName, string Description, DateTimeOffset ExpiresAt);
public sealed record DriverTopUpResponse(Guid Id, string Amount, string Status, string? CheckoutUrl, DateTimeOffset CreatedAt, DateTimeOffset? PaidAt, string? QrCode = null, DriverTopUpPaymentDetails? PaymentDetails = null);
