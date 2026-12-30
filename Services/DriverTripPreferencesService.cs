using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class DriverTripPreferencesService(IDriverTripPreferencesRepository repository)
{
    public async Task<DriverTripPreferencesResponse> GetAsync(Guid driverId, CancellationToken ct) =>
        Map(await repository.ReadAsync(driverId, ct) ?? new DriverTripPreferences { DriverId = driverId });

    public async Task<DriverTripPreferencesResponse> UpdateAsync(Guid driverId, DriverTripPreferencesInput input, CancellationToken ct)
    {
        var p = new DriverTripPreferences { DriverId = driverId, AcceptScheduledTrips = input.AcceptScheduledTrips,
            AutoAcceptTrips = input.AutoAcceptTrips, AcceptCash = input.AcceptCash, AcceptOnlinePayment = input.AcceptOnlinePayment };
        await repository.SaveAsync(p, ct);
        return Map(p);
    }

    private static DriverTripPreferencesResponse Map(DriverTripPreferences p) =>
        new(p.AcceptScheduledTrips, p.AutoAcceptTrips, p.AcceptCash, p.AcceptOnlinePayment);
}
