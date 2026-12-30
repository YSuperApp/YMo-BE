using YMo_BE.Entities;

namespace YMo_BE.Interfaces;

public sealed record DriverWalletHistoryFilter(int Page, int PageSize, DriverWalletTransactionType[]? Types, DateTimeOffset? From, DateTimeOffset? Until);
public sealed record DriverWalletHistoryEntry(DriverWalletTransaction Transaction, string? TripCode);
public interface IDriverWalletRepository
{
    Task<DriverWallet?> ReadAsync(Guid driverId, CancellationToken ct);
    Task<(IReadOnlyList<DriverWalletHistoryEntry> Items, int TotalCount)> HistoryAsync(Guid driverId, DriverWalletHistoryFilter filter, CancellationToken ct);
}
