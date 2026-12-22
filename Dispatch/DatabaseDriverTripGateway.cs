using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Interfaces;

namespace YMo_BE.Dispatch;

public sealed class DatabaseDriverTripGateway(AppDbContext db) : IDriverTripGateway
{
    public async Task<DriverTripSnapshot> ReadSessionAsync(Guid driverId, Guid sessionId, CancellationToken ct) => new(
        await db.DispatchTrips.AnyAsync(x => x.DriverId == driverId && x.DriverSessionId == sessionId &&
            (x.Status == DispatchTripStatus.Assigned || x.Status == DispatchTripStatus.Arrived || x.Status == DispatchTripStatus.InProgress), ct),
        await db.DispatchTrips.CountAsync(x => x.DriverId == driverId && x.DriverSessionId == sessionId && x.Status == DispatchTripStatus.Completed, ct));
    public Task<int> CountCompletedInPeriodAsync(Guid driverId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct) =>
        db.DispatchTrips.CountAsync(x => x.DriverId == driverId && x.Status == DispatchTripStatus.Completed && x.CompletedAt >= start && x.CompletedAt < end, ct);
}
