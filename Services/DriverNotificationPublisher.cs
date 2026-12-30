using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;

namespace YMo_BE.Services;

public sealed class DriverNotificationPublisher(IServiceScopeFactory scopes, ILogger<DriverNotificationPublisher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await PublishBatchAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), scope.ServiceProvider.GetRequiredService<IDriverNotificationEvents>(), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogWarning("Notification delivery will retry ({ErrorType}).", ex.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
    public static async Task<int> PublishBatchAsync(AppDbContext db, IDriverNotificationEvents events, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var batch = await db.DriverNotifications.FromSqlRaw("SELECT * FROM \"DriverNotification\" WHERE \"PublishedAt\" IS NULL ORDER BY \"CreatedAt\" LIMIT 100 FOR UPDATE SKIP LOCKED").ToArrayAsync(ct);
        var accounts = batch.Select(x => x.DriverAccountId).Distinct().ToArray();
        var drivers = await db.DriverProfiles.AsNoTracking().Where(x => accounts.Contains(x.AccountId)).Select(x => x.Id).ToArrayAsync(ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct); timeout.CancelAfter(TimeSpan.FromSeconds(5));
        foreach (var id in drivers) await events.ChangedAsync(id, timeout.Token);
        foreach (var row in batch) row.PublishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct); await tx.CommitAsync(ct);
        return batch.Length;
    }
}
