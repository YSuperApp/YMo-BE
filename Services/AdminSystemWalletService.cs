using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class AdminSystemWalletService(AppDbContext db)
{
    public async Task<SystemWalletView> GetAsync(int page, int pageSize, string? type, CancellationToken ct)
    {
        SystemWalletTransactionType? selected = null;
        if (page < 1 || page > 1000000 || pageSize is not (20 or 50) ||
            (!string.IsNullOrEmpty(type) && (!Enum.TryParse<SystemWalletTransactionType>(type, out var parsed) || !Enum.IsDefined(parsed) || parsed.ToString() != type)))
            throw new BusinessException("SYSTEM_WALLET_QUERY_INVALID", "Bộ lọc giao dịch không hợp lệ.", 400);
        if (!string.IsNullOrEmpty(type)) selected = Enum.Parse<SystemWalletTransactionType>(type);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var wallet = await db.SystemWallets.AsNoTracking().SingleAsync(ct);
        var all = db.SystemWalletTransactions.AsNoTracking().Where(x => x.WalletId == wallet.Id);
        var totalFees = await all.Where(x => x.Type == SystemWalletTransactionType.PlatformFee).SumAsync(x => x.BalanceChange, ct);
        var query = selected is null ? all : all.Where(x => x.Type == selected);
        var count = await query.CountAsync(ct);
        var rows = await (from entry in query
            join trip in db.DispatchTrips on entry.TripId equals trip.Id
            orderby entry.Sequence descending
            select new {Entry = entry, trip.TripCode}).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        var result = new SystemWalletView(Money(wallet.Balance), Money(wallet.TripHeldBalance), Money(totalFees), wallet.UpdatedAt,
            page, pageSize, count, rows.Select(x => new SystemWalletEntry(x.Entry.Id.ToString(), x.Entry.Sequence.ToString(CultureInfo.InvariantCulture),
                x.Entry.Type.ToString(), Money(x.Entry.BalanceChange), Money(x.Entry.TripHeldChange), Money(x.Entry.BalanceAfter),
                Money(x.Entry.TripHeldBalanceAfter), x.Entry.TripId, x.TripCode, x.Entry.TripPaymentId, x.Entry.DriverWalletTransactionId,
                x.Entry.Description, x.Entry.CreatedAt)).ToList());
        await tx.CommitAsync(ct); return result;
    }
    private static string Money(decimal value) => value.ToString("0", CultureInfo.InvariantCulture);
}
