using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Dispatch;

public sealed record DispatchDemandCell(string Id, int TripCount, int WaitingCount);
public sealed record DispatchDemandResponse(DateTimeOffset GeneratedAt, int WindowMinutes, int H3Resolution,
    string CenterCell, IReadOnlyList<DispatchDemandCell> Cells);

public sealed class DispatchDemandService(AppDbContext db, DispatchGrid grid, TimeProvider clock, IOptions<DispatchOptions> settings)
{
    public const int WindowMinutes = 30;

    public async Task<DispatchDemandResponse> ReadAsync(Guid driverId, double latitude, double longitude, CancellationToken ct)
    {
        if (!DispatchGrid.Valid(latitude, longitude))
            throw new BusinessException("DEMAND_LOCATION_INVALID", "Vị trí xem nhu cầu đặt chuyến không hợp lệ.", 400);
        if (!settings.Value.Enabled)
            throw new BusinessException("DISPATCH_DISABLED", "Điều phối chuyến chưa được bật.", 503);
        var now = clock.GetUtcNow();
        var resolution = settings.Value.H3Resolution;
        var center = grid.Cell(latitude, longitude, resolution);
        var cells = grid.Disk(center, 5).ToArray();
        var vehicle = await db.DriverVehicles.AsNoTracking().Where(x => x.DriverId == driverId)
            .Select(x => (VehicleType?)x.VehicleType).SingleOrDefaultAsync(ct);
        var counts = vehicle is null ? [] : await Counts(db.DispatchTrips.AsNoTracking(), cells, vehicle.Value, now).ToArrayAsync(ct);
        return new(now, WindowMinutes, resolution, center, counts);
    }

    public static IQueryable<DispatchDemandCell> Counts(IQueryable<DispatchTrip> trips, string[] cells, VehicleType vehicle, DateTimeOffset now)
    {
        var from = now.AddMinutes(-WindowMinutes);
        return trips.Where(x => cells.Contains(x.PickupCell) && x.VehicleType == vehicle &&
                x.Status != DispatchTripStatus.Cancelled && x.Status != DispatchTripStatus.PendingDispatch && x.CreatedAt <= now && x.DispatchAt <= now &&
                (x.CreatedAt >= from || (x.Status == DispatchTripStatus.Searching && x.SearchUntil > now)))
            .GroupBy(x => x.PickupCell)
            .Select(group => new DispatchDemandCell(group.Key, group.Count(),
                group.Count(x => x.Status == DispatchTripStatus.Searching && x.SearchUntil > now)));
    }
}
