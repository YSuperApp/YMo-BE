using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class DriverIncomeService(AppDbContext db, TimeProvider clock)
{
    public async Task<DriverDailyIncomeResponse> TodayAsync(Guid driverId, CancellationToken ct)
    {
        var day = DriverTime.LocalDate(clock.GetUtcNow());
        var (start, end) = DriverTime.DayBounds(day);
        var totals = await db.TripAssignments.AsNoTracking()
            .Where(x => x.DriverId == driverId && x.Status == TripAssignmentStatus.Completed &&
                x.Trip.Status == DispatchTripStatus.Completed && x.EndedAt >= start && x.EndedAt < end)
            .GroupBy(x => 1)
            .Select(g => new {
                Amount = g.Sum(x => (x.Trip.Fare!.FareAmount - x.Trip.Fare.CommissionAmount) ?? 0m),
                Missing = g.Count(x => x.Trip.Fare == null || x.Trip.Fare.FareAmount == null || x.Trip.Fare.CommissionAmount == null)
            }).SingleOrDefaultAsync(ct);
        return new(day, DriverTime.ZoneId, totals is { Missing: > 0 } ? null :
            (totals?.Amount ?? 0m).ToString("0", CultureInfo.InvariantCulture));
    }
}
