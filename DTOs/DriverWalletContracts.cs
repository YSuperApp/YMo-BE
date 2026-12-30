using YMo_BE.Entities;

namespace YMo_BE.DTOs;

public sealed record DriverWalletResponse(Guid? Id, string Balance, string HeldBalance, string Currency, DateTimeOffset? UpdatedAt);
public sealed record DriverWalletTransactionResponse(Guid Id, DriverWalletTransactionType Type, string Amount,
    string BalanceChange, string HeldBalanceChange, string BalanceAfter, string HeldBalanceAfter,
    Guid? TripId, Guid? WithdrawalId, string Description, DateTimeOffset CreatedAt, string? TripCode = null, Guid? TopUpId = null);
public sealed record DriverWalletHistoryResponse(IReadOnlyList<DriverWalletTransactionResponse> Items, int Page, int PageSize, int TotalCount, bool HasMore);
public sealed class DriverWalletHistoryInput
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public string Direction { get; set; } = "all";
    public string? Date { get; set; }
}
