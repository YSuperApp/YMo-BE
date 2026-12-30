using YMo_BE.DTOs;
using YMo_BE.Entities;

namespace YMo_BE.Interfaces;

public sealed record DriverAggregate(DriverProfile Profile, DriverVehicle? Vehicle,
    DriverDocument? Documents, DriverSession? OpenSession);
public sealed record SessionKey(Guid DriverId, Guid SessionId);

public interface IDriverRepository
{
    Task<DriverAggregate?> ReadAsync(Guid driverId, CancellationToken ct);
    Task<T> WithDriverLockAsync<T>(Guid driverId, Func<DriverAggregate, Task<T>> action, CancellationToken ct);
    Task<DriverSession?> FindSessionAsync(Guid driverId, Guid sessionId, CancellationToken ct);
    Task<DriverSession?> CurrentSessionAsync(Guid driverId, CancellationToken ct);
    Task<PageResult<DriverSession>> HistoryAsync(Guid driverId, int page, int pageSize, CancellationToken ct);
    Task<IReadOnlyList<DriverSession>> SessionsOverlappingAsync(Guid driverId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct);
    Task<IReadOnlyList<SessionKey>> OpenSessionsAsync(CancellationToken ct);
    void AddSession(DriverSession session);
    void AddVehicle(DriverVehicle vehicle);
    void AddDocuments(DriverDocument documents);
    void AddAdminAudit(AdminAuditLog audit);
}
