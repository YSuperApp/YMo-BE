using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;

public sealed class CustomerRatingMigrationTests
{
    [Fact]
    public async Task RatingInitializerDoesNotApplySuccessorMigration()
    {
        await using var fixture=new RatingMigrationFixture("20261225095919_RemoveDriverTopUpQrPayload");
        await fixture.Start();
        await using var db=fixture.Inner.Context();
        var pending=(await db.Database.GetPendingMigrationsAsync()).ToArray();
        Assert.Equal(CustomerRatingInitialization.Migration,pending[0]);
        Assert.Contains(CustomerProfileInitialization.Migration,pending);
        Assert.Contains(CustomerSupportInitialization.Migration,pending);
        Assert.Equal("unrelated-migration-pending",await CustomerRatingInitialization.MigrateAsync(db,default));
        await db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>().MigrateAsync(CustomerRatingInitialization.Migration);
        Assert.Equal("unrelated-migration-pending",await CustomerRatingInitialization.MigrateAsync(db,default));
        Assert.Empty(await db.CustomerTripRatings.AsNoTracking().ToListAsync());
        Assert.Equal(pending.Skip(1),await db.Database.GetPendingMigrationsAsync());
    }

    [Fact]
    public async Task UnrelatedPendingMigrationIsNotApplied()
    {
        await using var fixture=new RatingMigrationFixture("20261225094413_AddDriverTopUpQrPayload");
        await fixture.Start();
        await using var db=fixture.Inner.Context();
        var before=(await db.Database.GetPendingMigrationsAsync()).ToArray();
        Assert.True(before.Length>1);
        Assert.Equal("unrelated-migration-pending",await CustomerRatingInitialization.MigrateAsync(db,default));
        Assert.Equal(before,(await db.Database.GetPendingMigrationsAsync()).ToArray());
    }

    private sealed class RatingMigrationFixture(string target):IAsyncDisposable
    {
        public PostgresFixture Inner { get; }=new(){TargetMigration=target};
        public Task Start()=>Inner.InitializeAsync();
        public async ValueTask DisposeAsync()=>await Inner.DisposeAsync();
    }
}
