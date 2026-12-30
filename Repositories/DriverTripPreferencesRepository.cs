using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Repositories;

public sealed class DriverTripPreferencesRepository(AppDbContext db) : IDriverTripPreferencesRepository
{
    public async Task<DriverTripPreferences?> ReadAsync(Guid driverId, CancellationToken ct)
    {
        if (!await db.DriverProfiles.AnyAsync(x => x.Id == driverId, ct))
            throw new BusinessException("DRIVER_NOT_FOUND", "Không tìm thấy tài xế.", 404);
        return await db.DriverTripPreferences.AsNoTracking().SingleOrDefaultAsync(x => x.DriverId == driverId, ct);
    }

    public async Task SaveAsync(DriverTripPreferences p, CancellationToken ct)
    {
        // One parameterized statement also serializes concurrent first saves for the same owner.
        var count = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "DriverTripPreferences" ("DriverId", "AcceptScheduledTrips", "AutoAcceptTrips", "AcceptCash", "AcceptOnlinePayment")
            SELECT "Id", {p.AcceptScheduledTrips}, {p.AutoAcceptTrips}, {p.AcceptCash}, {p.AcceptOnlinePayment}
            FROM "DriverProfiles" WHERE "Id" = {p.DriverId}
            ON CONFLICT ("DriverId") DO UPDATE SET
                "AcceptScheduledTrips" = EXCLUDED."AcceptScheduledTrips", "AutoAcceptTrips" = EXCLUDED."AutoAcceptTrips",
                "AcceptCash" = EXCLUDED."AcceptCash", "AcceptOnlinePayment" = EXCLUDED."AcceptOnlinePayment"
            """, ct);
        if (count == 0) throw new BusinessException("DRIVER_NOT_FOUND", "Không tìm thấy tài xế.", 404);
    }
}
