using YMo_BE.Entities;

namespace YMo_BE.Interfaces;

public sealed record DriverWalletHistoryFilter(int Page, int PageSize, DriverWalletTransactionType[]? Types, DateTimeOffset? From, DateTimeOffset? Until);
public interface IDriverWalletRepository
{
    Task<DriverWallet?> ReadAsync(Guid driverId, CancellationToken ct);
    Task<(IReadOnlyList<DriverWalletTransaction> Items, int TotalCount)> HistoryAsync(Guid driverId, DriverWalletHistoryFilter filter, CancellationToken ct);
}
