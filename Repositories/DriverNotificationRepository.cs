using System.Data;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Repositories;

public sealed class DriverNotificationRepository(AppDbContext db)
{
    private IQueryable<DriverNotification> Owned(Guid driverId) =>
        db.DriverNotifications.Where(n => n.DeletedAt == null && db.DriverProfiles.Any(p => p.Id == driverId && p.AccountId == n.DriverAccountId));

    public async Task<DriverNotificationPage> ListAsync(Guid driverId, DriverNotificationQuery input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var all = Owned(driverId).AsNoTracking();
        var unread = await all.CountAsync(x => x.ReadAt == null, ct);
        var query = input.UnreadOnly ? all.Where(x => x.ReadAt == null) : all;
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((input.Page - 1) * input.PageSize).Take(input.PageSize).ToArrayAsync(ct);
        await tx.CommitAsync(ct);
        return new(items.Select(Map).ToArray(), input.Page, input.PageSize, count, input.Page * input.PageSize < count, unread);
    }
    public Task<int> UnreadCountAsync(Guid driverId, CancellationToken ct) => Owned(driverId).CountAsync(x => x.ReadAt == null, ct);
    public async Task<DriverNotificationResponse> ReadAsync(Guid driverId, Guid id, CancellationToken ct) =>
        Map(await Owned(driverId).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) ?? throw Missing());

    public async Task SetReadAsync(Guid driverId, Guid id, bool isRead, DateTimeOffset now, CancellationToken ct)
    {
        if (!await Owned(driverId).AnyAsync(x => x.Id == id, ct)) throw Missing();
        await Owned(driverId).Where(x => x.Id == id && (isRead ? x.ReadAt == null : x.ReadAt != null))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReadAt, isRead ? (DateTimeOffset?)now : null).SetProperty(x => x.PublishedAt, (DateTimeOffset?)null), ct);
    }
    public Task<int> ReadAllAsync(Guid driverId, DateTimeOffset now, CancellationToken ct) =>
        Owned(driverId).Where(x => x.ReadAt == null && x.CreatedAt <= now).ExecuteUpdateAsync(s => s.SetProperty(x => x.ReadAt, now).SetProperty(x => x.PublishedAt, (DateTimeOffset?)null), ct);
    public async Task DeleteAsync(Guid driverId, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        // Include already-deleted own rows so DELETE is idempotent without exposing another owner.
        var query = db.DriverNotifications.Where(n => n.Id == id && db.DriverProfiles.Any(p => p.Id == driverId && p.AccountId == n.DriverAccountId));
        if (!await query.AnyAsync(ct)) throw Missing();
        await query.Where(x => x.DeletedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.DeletedAt, now).SetProperty(x => x.PublishedAt, (DateTimeOffset?)null), ct);
    }
    public async Task<DriverNotificationResponse> SendAsync(Guid driverId, SendDriverNotificationInput input, DateTimeOffset now, CancellationToken ct)
    {
        // PostgreSQL stores microseconds; canonicalize before both saving and comparing a replay.
        var expiresAt = input.ExpiresAt is { } expiry
            ? new DateTimeOffset(expiry.UtcDateTime.Ticks - expiry.UtcDateTime.Ticks % 10, TimeSpan.Zero) : (DateTimeOffset?)null;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var key = $"admin:{driverId:D}:{input.RequestId:D}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
        var existing = await db.DriverNotifications.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == key, ct);
        if (existing is not null)
        {
            if (existing.Title != input.Title.Trim() || existing.Body != input.Body.Trim() || existing.Type != input.Type || existing.ExpiresAt != expiresAt)
                throw new BusinessException("NOTIFICATION_REQUEST_REUSED", "Mã yêu cầu đã được dùng với nội dung khác.", 409);
            await tx.CommitAsync(ct); return Map(existing);
        }
        var accountId = await db.DriverProfiles.Where(x => x.Id == driverId).Select(x => (Guid?)x.AccountId).SingleOrDefaultAsync(ct)
            ?? throw new BusinessException("DRIVER_NOT_FOUND", "Không tìm thấy tài xế.", 404);
        if (expiresAt <= now) throw new BusinessException("NOTIFICATION_EXPIRY_INVALID", "Hạn hiệu lực phải ở tương lai.", 400);
        var entity = new DriverNotification { DriverAccountId = accountId, Type = input.Type, Title = input.Title.Trim(), Body = input.Body.Trim(),
            CreatedAt = now, ExpiresAt = expiresAt, IdempotencyKey = key };
        db.DriverNotifications.Add(entity); await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return Map(entity);
    }
    private static BusinessException Missing() => new("NOTIFICATION_NOT_FOUND", "Không tìm thấy thông báo.", 404);
    public static DriverNotificationResponse Map(DriverNotification n) => new(n.Id, n.Type, n.Title, n.Body, n.CreatedAt, n.ReadAt, n.TripId, n.WalletTransactionId, n.WithdrawalId, n.ExpiresAt);
}
