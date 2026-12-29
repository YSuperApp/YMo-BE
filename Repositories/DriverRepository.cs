using System.Data;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Services;

namespace YMo_BE.Repositories;

public sealed class DriverRepository(AppDbContext db) : IDriverRepository
{
    public async Task<DriverAggregate?> ReadAsync(Guid driverId, CancellationToken ct)
    {
        var profile = await db.DriverProfiles.AsNoTracking().SingleOrDefaultAsync(x => x.Id == driverId, ct);
        return profile is null ? null : await AggregateAsync(profile, false, ct);
    }

    public async Task<T> WithDriverLockAsync<T>(Guid driverId, Func<DriverAggregate, Task<T>> action, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var profile = await db.DriverProfiles.FromSqlInterpolated($"SELECT * FROM \"DriverProfiles\" WHERE \"Id\" = {driverId} FOR UPDATE")
            .SingleOrDefaultAsync(ct) ?? throw new BusinessException("DRIVER_NOT_FOUND", "Không tìm thấy tài xế.", 404);
        var aggregate = await AggregateAsync(profile, true, ct);
        var reviewState = DriverNotificationFactory.ReviewState(aggregate);
        var result = await action(aggregate);
        if (reviewState != DriverNotificationFactory.ReviewState(aggregate)) DriverNotificationFactory.ProfileChanged(db, aggregate);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private async Task<DriverAggregate> AggregateAsync(DriverProfile profile, bool tracking, CancellationToken ct)
    {
        IQueryable<DriverVehicle> vehicles = db.DriverVehicles;
        IQueryable<DriverDocument> documents = db.DriverDocuments;
        IQueryable<DriverSession> sessions = db.DriverSessions;
        if (!tracking) { vehicles = vehicles.AsNoTracking(); documents = documents.AsNoTracking(); sessions = sessions.AsNoTracking(); }
        var vehicle = await vehicles.SingleOrDefaultAsync(x => x.DriverId == profile.Id, ct);
        var docs = await documents.Where(x => x.DriverId == profile.Id).ToListAsync(ct);
        var open = await sessions.SingleOrDefaultAsync(x => x.DriverId == profile.Id && x.EndedAt == null, ct);
        profile.Vehicle = vehicle;
        if (open is not null) open.Driver = profile;
        return new(profile, vehicle, docs.SingleOrDefault(), open);
    }

    private IQueryable<DriverSession> Sessions => db.DriverSessions.AsNoTracking().Include(x => x.Driver).ThenInclude(x => x.Vehicle);
    public Task<DriverSession?> FindSessionAsync(Guid driverId, Guid sessionId, CancellationToken ct) =>
        Sessions.SingleOrDefaultAsync(x => x.DriverId == driverId && x.Id == sessionId, ct);
    public Task<DriverSession?> CurrentSessionAsync(Guid driverId, CancellationToken ct) =>
        Sessions.SingleOrDefaultAsync(x => x.DriverId == driverId && x.EndedAt == null, ct);
    public async Task<PageResult<DriverSession>> HistoryAsync(Guid driverId, int page, int pageSize, CancellationToken ct)
    {
        var query = Sessions.Where(x => x.DriverId == driverId);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.StartedAt).ThenByDescending(x => x.Id)
            .Skip(checked((page - 1) * pageSize)).Take(pageSize).ToListAsync(ct);
        return new(items, page, pageSize, count);
    }
    public async Task<IReadOnlyList<DriverSession>> SessionsOverlappingAsync(Guid driverId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct) =>
        await Sessions.Where(x => x.DriverId == driverId && x.StartedAt < end && (x.EndedAt == null || x.EndedAt > start)).ToListAsync(ct);
    public async Task<IReadOnlyList<SessionKey>> OpenSessionsAsync(CancellationToken ct) =>
        await db.DriverSessions.AsNoTracking().Where(x => x.EndedAt == null).Select(x => new SessionKey(x.DriverId, x.Id)).ToListAsync(ct);
    public void AddSession(DriverSession session) => db.DriverSessions.Add(session);
    public void AddVehicle(DriverVehicle vehicle) => db.DriverVehicles.Add(vehicle);
    public void AddDocuments(DriverDocument documents) => db.DriverDocuments.Add(documents);
    public void AddAdminAudit(AdminAuditLog audit) => db.AdminAuditLogs.Add(audit);
}
