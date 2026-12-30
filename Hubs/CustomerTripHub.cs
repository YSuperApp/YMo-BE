using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Helpers;

namespace YMo_BE.Hubs;

// This hub sends only invalidations. Every snapshot and location remains on the authorized REST API.
[Authorize(Policy = CustomerAuthentication.Policy)]
public sealed class CustomerTripHub(AppDbContext db, IHostEnvironment env, IConfiguration config) : Hub
{
    private const string Subscription = "customer-trip";
    internal static string Group(Guid tripId) => $"customer-trip:{tripId:D}";

    public async Task SubscribeTrip(Guid tripId)
    {
        if (!env.IsDevelopment() || !config.GetValue<bool>("CustomerBookings:Enabled") ||
            !CustomerIdentity.TryRead(Context.User!, out var owner) || tripId == Guid.Empty)
            throw new HubException("TRIP_NOT_FOUND");
        var ct = Context.ConnectionAborted;
        // The group name isn't authority. Validate case-sensitive issuer/subject and quote-bound trip.
        if (!await db.DispatchTrips.AsNoTracking().AnyAsync(t => t.Id == tripId &&
            t.CustomerIssuer == owner!.Issuer && t.CustomerSubject == owner.Subject && t.BookingQuoteNonce != null, ct))
            throw new HubException("TRIP_NOT_FOUND");

        if (Context.Items.TryGetValue(Subscription, out var previous) && previous is Guid old && old != tripId)
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, Group(old), ct);
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(tripId), ct);
        Context.Items[Subscription] = tripId;
    }
}
