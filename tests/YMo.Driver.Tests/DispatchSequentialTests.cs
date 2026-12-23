using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class DispatchSequentialTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact] public async Task OnlyCurrentRecipientCanAcceptAfterDeclineMovesToNextDriver()
    {
        var h = new DispatchTestHarness(postgres); var a = await h.Online(); var b = await h.Online(); var trip = await h.Book();
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(a.DriverId, 80, 400), default)));
        Assert.Null(await h.Run(s => s.TryOfferAsync(trip.Id, new(b.DriverId, 90, 500), default)));
        await using (var scope = postgres.Context()) await h.Service(scope).DeclineAsync(a.DriverId, trip.Id, default);
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(b.DriverId, 90, 500), default)));
        async Task<bool> Accept(Guid driver)
        {
            try { await h.Run(s => s.AcceptAsync(driver, trip.Id, default)); return true; }
            catch (BusinessException e) when (e.StatusCode == 409) { return false; }
        }
        var results = await Task.WhenAll(Accept(a.DriverId), Accept(b.DriverId));
        Assert.Single(results, accepted => accepted);
        await using var db = postgres.Context();
        var stored = await db.DispatchTrips.SingleAsync(x => x.Id == trip.Id);
        Assert.Equal(b.DriverId, (await db.TripAssignments.SingleAsync(x => x.TripId == stored.Id && x.EndedAt == null)).DriverId);
        Assert.Null((await h.Run(s => s.StateAsync(a.DriverId, default))).Offer);
        Assert.Null((await h.Run(s => s.StateAsync(b.DriverId, default))).Offer);
        Assert.Null(db.Model.FindEntityType("YMo_BE.Dispatch.DispatchOffer"));
    }
}
