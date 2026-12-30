using YMo_BE.Data;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

// The reserved demo dataset has no assigned trips. Other drivers need a real Trips adapter.
public sealed class DemoDriverTripGateway(IDriverRepository repository) : IDriverTripGateway
{
    public async Task<DriverTripSnapshot> ReadSessionAsync(Guid driverId, Guid sessionId, CancellationToken ct)
    {
        RequireDemoDriver(driverId);
        if (await repository.FindSessionAsync(driverId, sessionId, ct) is null)
            throw new BusinessException("SESSION_NOT_FOUND", "Không tìm thấy phiên của tài xế.", 404);
        return new(false, 0);
    }

    public Task<int> CountCompletedInPeriodAsync(Guid driverId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        RequireDemoDriver(driverId);
        return Task.FromResult(0);
    }

    private static void RequireDemoDriver(Guid driverId)
    {
        if (driverId != DriverDemoSeeder.DriverId)
            throw new BusinessException("TRIP_INTEGRATION_UNAVAILABLE", "Chưa kết nối dữ liệu chuyến đi để chốt phiên và thống kê.", 503);
    }
}
