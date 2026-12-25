using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class DriverTripHistoryService(AppDbContext db)
{
    public async Task<DriverTripHistoryResponse> ReadAsync(Guid driverId, DriverTripHistoryInput input, CancellationToken ct)
    {
        if (input.Page is < 1 or > 10000 || input.PageSize is < 1 or > 50 ||
            input.Status is not ("all" or "completed" or "cancelled")) throw InvalidFilter();
        var query = db.TripAssignments.AsNoTracking().Where(x => x.DriverId == driverId && x.EndedAt != null &&
            (x.Status == TripAssignmentStatus.Completed || x.Status == TripAssignmentStatus.Cancelled));
        if (input.Status != "all")
        {
            var status = input.Status == "completed" ? TripAssignmentStatus.Completed : TripAssignmentStatus.Cancelled;
            query = query.Where(x => x.Status == status);
        }
        if (input.Date is not null)
        {
            if (!DateOnly.TryParseExact(input.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                date.Year is < 2000 or > 9998) throw InvalidFilter();
            var (start, end) = DriverTime.DayBounds(date);
            query = query.Where(x => x.EndedAt >= start && x.EndedAt < end);
        }
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.EndedAt).ThenByDescending(x => x.Id)
            .Skip((input.Page - 1) * input.PageSize).Take(input.PageSize)
            .Include(x => x.Trip).ThenInclude(x => x.Fare).ToListAsync(ct);
        return new(items.Select(Map).ToArray(), input.Page, input.PageSize, count, (long)input.Page * input.PageSize < count);
    }

    private static DriverTripHistoryItem Map(TripAssignment assignment)
    {
        var trip = assignment.Trip;
        return new(assignment.Id, trip.Id, trip.TripCode,
            assignment.Status == TripAssignmentStatus.Completed ? "completed" : "cancelled", assignment.EndedAt!.Value,
            trip.PickupLabel, trip.DestinationLabel, trip.VehicleType, trip.SeatCount, trip.DistanceMeters,
            trip.Fare?.FareAmount?.ToString("0", CultureInfo.InvariantCulture), trip.Fare?.PaymentMethod, assignment.CancellationReason);
    }
    private static BusinessException InvalidFilter() => new("TRIP_HISTORY_FILTER_INVALID", "Bộ lọc lịch sử chuyến đi không hợp lệ.", 400);
}
