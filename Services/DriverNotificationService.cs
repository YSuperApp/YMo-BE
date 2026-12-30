using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Repositories;

namespace YMo_BE.Services;

public interface IDriverNotificationEvents { Task ChangedAsync(Guid driverId, CancellationToken ct); }

public sealed class DriverNotificationService(DriverNotificationRepository repository, IDriverNotificationEvents events, TimeProvider clock)
{
    public Task<DriverNotificationPage> ListAsync(Guid driverId, DriverNotificationQuery input, CancellationToken ct)
    {
        if (input.Page is < 1 or > 10000 || input.PageSize is < 1 or > 50)
            throw new BusinessException("NOTIFICATION_QUERY_INVALID", "Phân trang không hợp lệ.", 400);
        return repository.ListAsync(driverId, input, ct);
    }
    public Task<int> UnreadCountAsync(Guid driverId, CancellationToken ct) => repository.UnreadCountAsync(driverId, ct);
    public Task<DriverNotificationResponse> ReadAsync(Guid driverId, Guid id, CancellationToken ct) => repository.ReadAsync(driverId, id, ct);
    public async Task SetReadAsync(Guid driverId, Guid id, bool isRead, CancellationToken ct)
    {
        await repository.SetReadAsync(driverId, id, isRead, clock.GetUtcNow(), ct); await NotifyAsync(driverId);
    }
    public async Task ReadAllAsync(Guid driverId, CancellationToken ct)
    {
        await repository.ReadAllAsync(driverId, clock.GetUtcNow(), ct); await NotifyAsync(driverId);
    }
    public async Task DeleteAsync(Guid driverId, Guid id, CancellationToken ct)
    {
        await repository.DeleteAsync(driverId, id, clock.GetUtcNow(), ct); await NotifyAsync(driverId);
    }
    public async Task<DriverNotificationResponse> SendAsync(Guid driverId, SendDriverNotificationInput input, CancellationToken ct)
    {
        if (input.RequestId == Guid.Empty || input.Type is not (DriverNotificationType.Policy or DriverNotificationType.System) ||
            string.IsNullOrWhiteSpace(input.Title) || input.Title.Length > 200 || string.IsNullOrWhiteSpace(input.Body) || input.Body.Length > 5000)
            throw new BusinessException("NOTIFICATION_INVALID", "Loại hoặc nội dung thông báo không hợp lệ.", 400);
        var result = await repository.SendAsync(driverId, input, clock.GetUtcNow(), ct); await NotifyAsync(driverId); return result;
    }
    private async Task NotifyAsync(Guid driverId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { await events.ChangedAsync(driverId, timeout.Token); }
        catch (Exception) { /* The committed row remains queued for the durable publisher. */ }
    }
}
