using System.Globalization;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class DriverWalletService(IDriverWalletRepository repository)
{
    private static string Money(decimal value) => value.ToString("0", CultureInfo.InvariantCulture);
    public async Task<DriverWalletResponse> GetAsync(Guid driverId, CancellationToken ct)
    {
        var wallet = await repository.ReadAsync(driverId, ct);
        return new(wallet?.Id, Money(wallet?.Balance ?? 0), Money(wallet?.HeldBalance ?? 0), "VND", wallet?.UpdatedAt);
    }
    public async Task<DriverWalletHistoryResponse> HistoryAsync(Guid driverId, DriverWalletHistoryInput input, CancellationToken ct)
    {
        var filter = Filter(input);
        var (items, count) = await repository.HistoryAsync(driverId, filter, ct);
        return new(items.Select(x => Map(x.Transaction, x.TripCode)).ToArray(), filter.Page, filter.PageSize, count, (long)filter.Page * filter.PageSize < count);
    }
    public static DriverWalletHistoryFilter Filter(DriverWalletHistoryInput input)
    {
        if (input.Page is < 1 or > 10000 || input.PageSize is < 1 or > 50 || input.Direction is not ("all" or "in" or "out")) throw InvalidFilter();
        DateTimeOffset? from = null, until = null;
        if (input.Date is not null)
        {
            if (!DateOnly.TryParseExact(input.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || date.Year is < 2000 or > 9998) throw InvalidFilter();
            from = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(7)).ToUniversalTime();
            until = from.Value.AddDays(1);
        }
        DriverWalletTransactionType[]? types = input.Direction switch {
            "in" => [DriverWalletTransactionType.TripIncome, DriverWalletTransactionType.WithdrawalRelease, DriverWalletTransactionType.TopUp],
            "out" => [DriverWalletTransactionType.PlatformFee, DriverWalletTransactionType.WithdrawalHold, DriverWalletTransactionType.WithdrawalPaid],
            _ => null
        };
        return new(input.Page, input.PageSize, types, from, until);
    }
    public static DriverWalletTransactionResponse Map(DriverWalletTransaction entry, string? tripCode = null)
    {
        var available = entry.Type switch {
            DriverWalletTransactionType.TripIncome or DriverWalletTransactionType.WithdrawalRelease or DriverWalletTransactionType.TopUp => entry.Amount,
            DriverWalletTransactionType.PlatformFee or DriverWalletTransactionType.WithdrawalHold => -entry.Amount,
            _ => 0
        };
        var held = entry.Type switch {
            DriverWalletTransactionType.WithdrawalHold => entry.Amount,
            DriverWalletTransactionType.WithdrawalRelease or DriverWalletTransactionType.WithdrawalPaid => -entry.Amount,
            _ => 0
        };
        return new(entry.Id, entry.Type, Money(entry.Amount), Money(available), Money(held), Money(entry.BalanceAfter),
            Money(entry.HeldBalanceAfter), entry.TripId, entry.WithdrawalId, entry.Description, entry.CreatedAt, tripCode, entry.TopUpId);
    }
    private static BusinessException InvalidFilter() => new("WALLET_FILTER_INVALID", "Bộ lọc lịch sử giao dịch không hợp lệ.", 400);
}
