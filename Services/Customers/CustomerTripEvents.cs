using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Hubs;

namespace YMo_BE.Services.Customers;

public interface ICustomerTripEvents
{
    Task ChangedAsync(Guid tripId, CancellationToken ct);
}

public sealed record CustomerTripChanged(Guid TripId, int Version);

public sealed class CustomerTripEvents(AppDbContext db, IHubContext<CustomerTripHub> hub,
    ILogger<CustomerTripEvents> logger) : ICustomerTripEvents
{
    // Called only after commit. Delivery is best effort; REST is the durable recovery path.
    public async Task ChangedAsync(Guid tripId, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            var version = await db.DispatchTrips.AsNoTracking()
                .Where(t => t.Id == tripId && t.BookingQuoteNonce != null)
                .Select(t => (int?)t.BookingVersion).SingleOrDefaultAsync(deadline.Token);
            if (version is > 0)
                await hub.Clients.Group(CustomerTripHub.Group(tripId)).SendAsync("TripChanged",
                    new CustomerTripChanged(tripId, version.Value), deadline.Token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || deadline.IsCancellationRequested)
        {
            logger.LogWarning("Customer trip invalidation deferred to REST refresh.");
        }
    }
}
