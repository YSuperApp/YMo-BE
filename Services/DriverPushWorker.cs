using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.Entities;

namespace YMo_BE.Services;

public sealed class DriverPushDeliveryService(AppDbContext db, IDriverPushTransport transport, TimeProvider clock)
{
    public Task<int> QueueAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow(); var cutoff = now.AddDays(-1);
        return db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "DriverPushDelivery" ("Id", "NotificationId", "DeviceId", "Status", "Attempts", "NextAttemptAt", "CreatedAt")
            SELECT gen_random_uuid(), n."Id", d."Id", 0, 0, {now}, {now}
            FROM "DriverNotification" n JOIN "DriverProfiles" p ON p."AccountId" = n."DriverAccountId"
            JOIN "DriverPushDevice" d ON d."DriverId" = p."Id"
            WHERE d."IsActive" AND d."ExpiresAt" > {now} AND n."CreatedAt" > d."RegisteredAt" AND n."CreatedAt" > {cutoff}
              AND n."ReadAt" IS NULL AND n."DeletedAt" IS NULL AND (n."ExpiresAt" IS NULL OR n."ExpiresAt" > {now})
              AND NOT EXISTS (SELECT 1 FROM "DriverPushDelivery" q WHERE q."NotificationId" = n."Id" AND q."DeviceId" = d."Id")
            ORDER BY n."CreatedAt" LIMIT 100 ON CONFLICT ("NotificationId", "DeviceId") DO NOTHING
            """, ct);
    }
    public async Task<int> ProcessAsync(CancellationToken ct)
    {
        await QueueAsync(ct); var now = clock.GetUtcNow();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var batch = await db.DriverPushDeliveries.FromSqlInterpolated($"""
            SELECT * FROM "DriverPushDelivery" WHERE "Status" IN (0,1) AND "NextAttemptAt" <= {now}
            ORDER BY "NextAttemptAt", "Id" LIMIT 10 FOR UPDATE SKIP LOCKED
            """).ToArrayAsync(ct);
        foreach (var row in batch)
        {
            var device = await db.DriverPushDevices.FindAsync([row.DeviceId], ct);
            var notification = await db.DriverNotifications.AsNoTracking().SingleAsync(x => x.Id == row.NotificationId, ct);
            if (device is null || !device.IsActive || device.ExpiresAt <= now || notification.ReadAt is not null || notification.DeletedAt is not null ||
                notification.ExpiresAt <= now || notification.CreatedAt < now.AddDays(-1)) {row.Status = DriverPushStatus.Skipped; continue;}
            var receipt = row.Status == DriverPushStatus.AwaitingReceipt;
            var result = receipt ? await transport.ReceiptAsync(row.TicketId!, ct) :
                await transport.SendAsync(new(device.Token, notification.Title, notification.Body, notification.Id, device.DriverId), ct);
            row.Attempts++; row.ErrorCode = result.ErrorCode;
            if (result.Success)
            {
                row.Status = receipt ? DriverPushStatus.Delivered : DriverPushStatus.AwaitingReceipt;
                if (!receipt) row.TicketId = result.TicketId;
                row.NextAttemptAt = now.AddMinutes(15);
            }
            else
            {
                if (result.ErrorCode == "DeviceNotRegistered") device.IsActive = false;
                if (!result.Retryable || row.Attempts >= 8) row.Status = DriverPushStatus.Failed;
                else row.NextAttemptAt = receipt ? now.AddMinutes(15) : now.AddSeconds(Math.Min(300, 15 * Math.Pow(2, row.Attempts)));
            }
        }
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); return batch.Length;
    }
}
public sealed class DriverPushWorker(IServiceScopeFactory scopes, IOptions<DriverPushOptions> options, ILogger<DriverPushWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (options.Value.Enabled)
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<DriverPushDeliveryService>().ProcessAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) {break;}
            catch (Exception ex) {logger.LogWarning("Push delivery will retry ({ErrorType}).", ex.GetType().Name);}
            try {await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);} catch (OperationCanceledException) {break;}
        }
    }
}
