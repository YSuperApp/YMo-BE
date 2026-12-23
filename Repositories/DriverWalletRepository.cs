using System.Data;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Repositories;

public sealed class DriverWalletRepository(AppDbContext db) : IDriverWalletRepository
{
    private async Task RequireDriverAsync(Guid driverId, CancellationToken ct)
    {
        if (!await db.DriverProfiles.AnyAsync(x => x.Id == driverId, ct))
            throw new BusinessException("DRIVER_NOT_FOUND", "Không tìm thấy tài xế.", 404);
    }
    public async Task<DriverWallet?> ReadAsync(Guid driverId, CancellationToken ct)
    {
        await RequireDriverAsync(driverId, ct);
        return await db.DriverWallets.AsNoTracking().SingleOrDefaultAsync(x => x.DriverId == driverId, ct);
    }
    public async Task<(IReadOnlyList<DriverWalletTransaction> Items, int TotalCount)> HistoryAsync(Guid driverId, DriverWalletHistoryFilter filter, CancellationToken ct)
    {
        await RequireDriverAsync(driverId, ct);
        await using var snapshot = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var query = HistoryQuery(db, driverId, filter);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((filter.Page - 1) * filter.PageSize).Take(filter.PageSize).ToArrayAsync(ct);
        await snapshot.CommitAsync(ct);
        return (items, count);
    }
    public static IQueryable<DriverWalletTransaction> HistoryQuery(AppDbContext db, Guid driverId, DriverWalletHistoryFilter filter)
    {
        var query = from entry in db.DriverWalletTransactions.AsNoTracking()
                    join wallet in db.DriverWallets on entry.WalletId equals wallet.Id
                    where wallet.DriverId == driverId
                    select entry;
        if (filter.Types is not null) query = query.Where(x => filter.Types.Contains(x.Type));
        if (filter.From is { } from) query = query.Where(x => x.CreatedAt >= from);
        if (filter.Until is { } until) query = query.Where(x => x.CreatedAt < until);
        return query;
    }
}
