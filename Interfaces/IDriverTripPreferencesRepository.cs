using YMo_BE.Entities;

namespace YMo_BE.Interfaces;

public interface IDriverTripPreferencesRepository
{
    Task<DriverTripPreferences?> ReadAsync(Guid driverId, CancellationToken ct);
    Task SaveAsync(DriverTripPreferences preferences, CancellationToken ct);
}
