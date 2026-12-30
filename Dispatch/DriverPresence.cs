using YMo_BE.Helpers;

namespace YMo_BE.Dispatch;

public sealed record DriverPresence(Guid DriverId, Guid SessionId, double Latitude, double Longitude, double Accuracy,
    DateTimeOffset ObservedAt, DateTimeOffset ReceivedAt, string Cell, bool Available)
{
    public long ObservedMilliseconds => ObservedAt.ToUnixTimeMilliseconds();
    public static bool Fresh(DriverPresence p, DateTimeOffset now, int lifetime) =>
        p.DriverId != Guid.Empty && p.SessionId != Guid.Empty && DispatchGrid.Valid(p.Latitude, p.Longitude) &&
        double.IsFinite(p.Accuracy) && p.Accuracy is >= 0 and <= 100 && p.ReceivedAt <= now && p.ReceivedAt > now.AddSeconds(-lifetime) &&
        p.ObservedAt > now.AddSeconds(-lifetime) && p.ObservedAt <= now.AddSeconds(5);
    public static void Validate(double lat, double lng, double accuracy, DateTimeOffset observedAt, DateTimeOffset now)
    {
        if (!DispatchGrid.Valid(lat, lng) || !double.IsFinite(accuracy) || accuracy is < 0 or > 100 ||
            observedAt < now.AddSeconds(-20) || observedAt > now.AddSeconds(5))
            throw new BusinessException("LOCATION_INVALID", "Vị trí chưa đủ chính xác hoặc đã cũ. Vui lòng bật GPS và thử lại.", 400);
    }
}

public interface IDriverPresenceStore
{
    Task<bool> PutAsync(DriverPresence presence, CancellationToken ct);
    Task<DriverPresence?> GetAsync(Guid driverId, CancellationToken ct);
    Task<IReadOnlyList<DriverPresence>> InCellsAsync(IReadOnlyList<string> cells, CancellationToken ct);
    Task RemoveAsync(Guid driverId, Guid sessionId, CancellationToken ct);
}
