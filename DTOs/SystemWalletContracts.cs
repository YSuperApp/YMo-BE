namespace YMo_BE.DTOs;

public sealed record SystemWalletEntry(string Id, string Sequence, string Type, string BalanceChange, string TripHeldChange,
    string BalanceAfter, string TripHeldBalanceAfter, Guid TripId, string TripCode, Guid? TripPaymentId,
    Guid? DriverWalletTransactionId, string Description, DateTimeOffset CreatedAt);
public sealed record SystemWalletView(string Balance, string TripHeldBalance, string TotalPlatformFees,
    DateTimeOffset UpdatedAt, int Page, int PageSize, int TotalCount, IReadOnlyList<SystemWalletEntry> Items);
