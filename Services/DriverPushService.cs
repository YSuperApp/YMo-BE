using YMo_BE.Data;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using System.Text.RegularExpressions;

namespace YMo_BE.Services;

public sealed class DriverPushOptions
{
    public bool Enabled { get; set; }
    public string? AccessToken { get; set; }
}
public sealed record DriverPushRegistration(string Token);
public sealed class DriverPushService(AppDbContext db, TimeProvider clock)
{
    private static void Validate(string token)
    {
        if (token is null || token.Length > 256 || !Regex.IsMatch(token, @"^(ExpoPushToken|ExponentPushToken)\[[a-zA-Z0-9_-]{1,220}\]$"))
            throw new BusinessException("PUSH_TOKEN_INVALID", "Mã thiết bị nhận thông báo không hợp lệ.", 400);
    }
    public async Task RegisterAsync(Guid driverId, string token, CancellationToken ct)
    {
        Validate(token);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"push:" + token}, 0))", ct);
        if (!await db.DriverProfiles.AnyAsync(x => x.Id == driverId, ct)) throw new BusinessException("DRIVER_NOT_FOUND", "Không tìm thấy tài xế.", 404);
        var now = clock.GetUtcNow();
        var existing = await db.DriverPushDevices.SingleOrDefaultAsync(x => x.Token == token && x.IsActive, ct);
        if (existing is not null && (existing.DriverId != driverId || existing.ExpiresAt <= now))
        {
            existing.IsActive = false; await db.SaveChangesAsync(ct); existing = null;
        }
        if (existing is null)
        {
            existing = new DriverPushDevice {DriverId = driverId, Token = token, RegisteredAt = now};
            db.DriverPushDevices.Add(existing);
        }
        existing.LastSeenAt = now; existing.ExpiresAt = now.AddDays(30);
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task RevokeAsync(Guid driverId, string token, CancellationToken ct)
    {
        Validate(token);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"push:" + token}, 0))", ct);
        await db.DriverPushDevices.Where(x => x.DriverId == driverId && x.Token == token && x.IsActive)
            .ExecuteUpdateAsync(x => x.SetProperty(d => d.IsActive, false), ct);
        await tx.CommitAsync(ct);
    }
}
