using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class AdminOverviewService(AppDbContext db, TimeProvider clock)
{
    public async Task<AdminOverviewResponse> GetAsync(string range, string? date, CancellationToken ct)
    {
        var days = range switch {"today" => 1, "week" => 7, "month" => 30, _ => 0};
        if (days == 0) throw new BusinessException("RANGE_INVALID", "Khoảng thời gian phải là today, week hoặc month.", 400);
        var now = clock.GetUtcNow(); var today = DriverTime.LocalDate(now); var day = today;
        if (date is not null && (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day) ||
            day < new DateOnly(2000, 2, 1) || day > today))
            throw new BusinessException("DATE_INVALID", "Ngày phải có dạng yyyy-MM-dd, từ 2000-02-01 đến hôm nay.", 400);
        var firstDay = day.AddDays(1 - days);
        var start = DriverTime.DayBounds(firstDay).Start; var end = DriverTime.DayBounds(day).End;
        var previous = DriverTime.DayBounds(firstDay.AddDays(-days)).Start;
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var trips = db.DispatchTrips.AsNoTracking();
        var currentTrips = trips.Where(x => x.CreatedAt >= start && x.CreatedAt < end);
        var previousTrips = trips.Where(x => x.CreatedAt >= previous && x.CreatedAt < start);
        var tripCount = await currentTrips.LongCountAsync(ct); var previousTripCount = await previousTrips.LongCountAsync(ct);
        var customers = await currentTrips.Select(x => new {x.CustomerIssuer, x.CustomerSubject}).Distinct().LongCountAsync(ct);
        var previousCustomers = await previousTrips.Select(x => new {x.CustomerIssuer, x.CustomerSubject}).Distinct().LongCountAsync(ct);
        var drivers = await db.DriverProfiles.AsNoTracking().LongCountAsync(x => x.Status == DriverStatus.Active && x.IsOnline &&
            db.DriverSessions.Any(s => s.DriverId == x.Id && s.Status == SessionStatus.Active && s.EndedAt == null), ct);
        var settled = db.TripFares.AsNoTracking().Where(x => x.PaymentStatus == TripPaymentStatus.Paid && x.SettledAt != null);
        var revenue = await settled.Where(x => x.SettledAt >= start && x.SettledAt < end).SumAsync(x => x.CommissionAmount ?? 0m, ct);
        var previousRevenue = await settled.Where(x => x.SettledAt >= previous && x.SettledAt < start).SumAsync(x => x.CommissionAmount ?? 0m, ct);
        var hourly = days == 1;
        var tripBuckets = await currentTrips.GroupBy(x => hourly ? x.CreatedAt.AddHours(7).UtcDateTime.Hour : x.CreatedAt.AddHours(7).UtcDateTime.DayOfYear)
            .Select(g => new {Bucket = g.Key, Count = g.LongCount()}).ToDictionaryAsync(x => x.Bucket, x => x.Count, ct);
        var moneyBuckets = await settled.Where(x => x.SettledAt >= start && x.SettledAt < end)
            .GroupBy(x => hourly ? x.SettledAt!.Value.AddHours(7).UtcDateTime.Hour : x.SettledAt!.Value.AddHours(7).UtcDateTime.DayOfYear)
            .Select(g => new {Bucket = g.Key, Amount = g.Sum(x => x.CommissionAmount ?? 0m)}).ToDictionaryAsync(x => x.Bucket, x => x.Amount, ct);
        var chart = Enumerable.Range(0, hourly ? 24 : days).Select(index => {
            var key = hourly ? index : firstDay.AddDays(index).DayOfYear;
            var label = hourly ? $"{index:00}:00" : firstDay.AddDays(index).ToString("dd/MM", CultureInfo.InvariantCulture);
            return new AdminOverviewPoint(label, tripBuckets.GetValueOrDefault(key), moneyBuckets.GetValueOrDefault(key));
        }).ToArray();
        var counts = await currentTrips.GroupBy(x => x.VehicleType).Select(g => new {Service = g.Key, Count = g.LongCount()})
            .ToDictionaryAsync(x => x.Service, x => x.Count, ct);
        var services = new[]{VehicleType.Motorcycle, VehicleType.Car}.Select(type => new AdminOverviewServiceShare(
            type == VehicleType.Motorcycle ? "bike" : "car", counts.GetValueOrDefault(type),
            tripCount == 0 ? 0 : Math.Round(counts.GetValueOrDefault(type) * 100m / tripCount, 2))).ToArray();
        var queues = new AdminOverviewQueues(
            await db.DriverProfiles.LongCountAsync(x => x.Status == DriverStatus.Pending, ct),
            await db.DriverWithdrawals.LongCountAsync(x => x.Status == DriverWithdrawalStatus.Pending || x.Status == DriverWithdrawalStatus.Processing, ct),
            await db.CustomerSupportRequests.LongCountAsync(x => x.CreatedAt >= start && x.CreatedAt < end, ct));
        var recent = await currentTrips.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(10)
            .Select(t => new AdminOverviewTrip(t.Id, t.TripCode, t.VehicleType == VehicleType.Motorcycle ? "bike" : "car", t.Status.ToString(),
                t.Assignments.OrderByDescending(a => a.AcceptedAt).ThenByDescending(a => a.Id)
                    .Select(a => db.DriverProfiles.Where(d => d.Id == a.DriverId).Select(d => d.FullName).FirstOrDefault()).FirstOrDefault() ?? "Chưa có tài xế",
                db.Set<CustomerProfile>().Where(c => c.Issuer == t.CustomerIssuer && c.Subject == t.CustomerSubject)
                    .Select(c => c.DisplayName).FirstOrDefault() ?? "Khách hàng YMo", t.Fare == null ? null : t.Fare.FareAmount,
                t.CreatedAt, t.PickupLabel, t.DestinationLabel)).ToArrayAsync(ct);
        var activities = new List<AdminOverviewActivity>();
        var completed = await trips.Where(x => x.Status == DispatchTripStatus.Completed && x.EndedAt >= start && x.EndedAt < end)
            .OrderByDescending(x => x.EndedAt).ThenByDescending(x => x.Id).Take(10)
            .Select(x => new {x.Id, x.TripCode, x.EndedAt}).ToArrayAsync(ct);
        activities.AddRange(completed.Select(x => new AdminOverviewActivity($"trip:{x.Id}", "trip", $"Chuyến #{x.TripCode} hoàn thành", x.EndedAt!.Value)));
        var withdrawals = await db.DriverWithdrawals.AsNoTracking().Where(x => x.CreatedAt >= start && x.CreatedAt < end)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Take(10).Select(x => new {x.Id, x.Amount, x.CreatedAt}).ToArrayAsync(ct);
        activities.AddRange(withdrawals.Select(x => new AdminOverviewActivity($"withdrawal:{x.Id}", "withdrawal",
            $"Yêu cầu rút tiền {x.Amount.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))}đ", x.CreatedAt)));
        var support = await db.CustomerSupportRequests.AsNoTracking().Where(x => x.CreatedAt >= start && x.CreatedAt < end)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.RequestId).ThenBy(x => x.Issuer).ThenBy(x => x.Subject)
            .Take(10).Select(x => new {x.Issuer, x.Subject, x.RequestId, x.CreatedAt}).ToArrayAsync(ct);
        activities.AddRange(support.Select(x => new AdminOverviewActivity(
            $"support:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{x.Issuer}\0{x.Subject}\0{x.RequestId:D}")))}",
            "support", "Yêu cầu hỗ trợ từ khách hàng", x.CreatedAt)));
        await transaction.CommitAsync(ct);
        return new(range, firstDay, day, DriverTime.ZoneId, now,
            new(Metric(tripCount, previousTripCount), new(drivers, null, null), Metric(customers, previousCustomers), Metric(revenue, previousRevenue)),
            chart, services, queues, recent, activities.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id, StringComparer.Ordinal).Take(10).ToArray());
    }

    private static AdminOverviewMetric Metric(decimal value, decimal previous) => new(value, previous,
        previous == 0 ? value == 0 ? 0m : null : Math.Round((value - previous) * 100m / previous, 2));
}
