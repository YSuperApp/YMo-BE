using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Interfaces;

namespace YMo_BE.Dispatch;

public sealed class DatabaseDriverTripGateway(AppDbContext db) : IDriverTripGateway
{
    public async Task<DriverTripSnapshot> ReadSessionAsync(Guid driverId, Guid sessionId, CancellationToken ct) => new(
        await db.TripAssignments.AnyAsync(x => x.DriverId == driverId && x.DriverSessionId == sessionId && x.EndedAt == null, ct),
        await db.TripAssignments.CountAsync(x => x.DriverId == driverId && x.DriverSessionId == sessionId && x.Status == TripAssignmentStatus.Completed, ct));
    public Task<int> CountCompletedInPeriodAsync(Guid driverId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct) =>
        db.TripAssignments.CountAsync(x => x.DriverId == driverId && x.Status == TripAssignmentStatus.Completed && x.EndedAt >= start && x.EndedAt < end, ct);
}
