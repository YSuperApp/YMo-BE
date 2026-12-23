using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Repositories;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly string database = "ymo_driver_test_" + Guid.NewGuid().ToString("N");
    private readonly string adminConnection = Environment.GetEnvironmentVariable("YMO_TEST_POSTGRES") ??
        "Host=127.0.0.1;Port=55432;Database=postgres;Username=ymo_test;Pooling=false";
    public string ConnectionString { get; private set; } = "";
    public string? TargetMigration { get; init; }
    public async Task InitializeAsync()
    {
        await using var connection = new NpgsqlConnection(adminConnection);
        await connection.OpenAsync();
        await using (var command = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection)) await command.ExecuteNonQueryAsync();
        var settings = new NpgsqlConnectionStringBuilder(adminConnection) { Database = database };
        ConnectionString = settings.ConnectionString;
        await using var db = Context();
        await db.GetService<IMigrator>().MigrateAsync(TargetMigration);
    }
    public AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(ConnectionString).Options);
    public async Task DisposeAsync()
    {
        // Drop only this fixture's randomly generated database, never a caller-provided database.
        if (!database.StartsWith("ymo_driver_test_", StringComparison.Ordinal) || database.Length != 48) throw new InvalidOperationException("Unsafe test database name.");
        await using var connection = new NpgsqlConnection(adminConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", connection);
        await command.ExecuteNonQueryAsync();
    }
    internal async Task<DriverAggregate> SeedAsync(Action<DriverAggregate>? change = null)
    {
        var d = TestData.Eligible(); change?.Invoke(d);
        var account = new DriverAccount { Id = d.Profile.AccountId, Username = $"{Guid.NewGuid():N}@example.test", PasswordHash = "test-only-unused-hash", Profile = d.Profile };
        d.Profile.Account = account;
        await using var db = Context();
        db.AddRange(account, d.Profile, d.Vehicle!, d.Documents!);
        await db.SaveChangesAsync();
        return d;
    }
}

internal sealed class SessionHarness(PostgresFixture postgres)
{
    public TestClock Clock { get; } = new(TestData.Now);
    public DriverConnectionTracker Connections { get; } = new();
    public DriverSessionOptions Settings { get; } = new();
    public DriverVerificationStore Verification { get; } = new(Options.Create(new DriverSessionOptions()));
    public FakeFaceVerifier Faces { get; } = new();
    public FakeTripGateway Trips { get; } = new();
    public IDriverFaceVerifier? FaceOverride { get; set; }
    public IDriverTripGateway? TripOverride { get; set; }
    public DriverSessionService Service(AppDbContext db) => new(new DriverRepository(db), new(Options.Create(Settings)), Verification,
        FaceOverride ?? Faces, TripOverride ?? Trips, Connections, new TestEvents(), Clock, Options.Create(Settings), NullLogger<DriverSessionService>.Instance);
    public DriverProfileService Profiles(AppDbContext db) => new(new DriverRepository(db), new(Options.Create(Settings)), Service(db), Connections, Clock, Options.Create(Settings));
    public async Task<T> Run<T>(Func<DriverSessionService, Task<T>> action)
    {
        await using var db = postgres.Context(); return await action(Service(db));
    }
    public async Task Run(Func<DriverSessionService, Task> action)
    {
        await using var db = postgres.Context(); await action(Service(db));
    }
    public async Task<StartDriverSessionRequest> Prepare(DriverAggregate d)
    {
        var eligibility = await Run(s => s.EligibilityAsync(d.Profile.Id, new(d.Vehicle!.Id), default));
        Assert.True(eligibility.Eligible, string.Join(",", eligibility.Issues.Select(x => x.Code)));
        var proof = await Run(s => s.VerifyFaceAsync(d.Profile.Id, new(eligibility.RequestId!.Value, "test-provider-token"), default));
        return new(proof.RequestId, proof.VerificationToken);
    }
    public async Task<DriverSessionResponse> Start(DriverAggregate d)
    {
        var request = await Prepare(d);
        return await Run(s => s.StartAsync(d.Profile.Id, request, default));
    }
}

internal sealed class FakeFaceVerifier : IDriverFaceVerifier
{
    public bool Matches { get; set; } = true;
    public bool Liveness { get; set; } = true;
    public string? Reference { get; set; }
    public Task<FaceVerificationDecision> VerifyAsync(Guid driverId, Guid requestId, string providerToken, CancellationToken ct) =>
        Task.FromResult(new FaceVerificationDecision(driverId, requestId, Reference ?? Guid.NewGuid().ToString("N"), TestData.Now, Matches, Liveness));
}

internal sealed class FakeTripGateway : IDriverTripGateway
{
    public bool InProgress { get; set; }
    public int Completed { get; set; }
    public int DailyCompleted { get; set; }
    public DateTimeOffset? QueriedStart { get; private set; }
    public DateTimeOffset? QueriedEnd { get; private set; }
    public Task<DriverTripSnapshot> ReadSessionAsync(Guid driverId, Guid sessionId, CancellationToken ct) => Task.FromResult(new DriverTripSnapshot(InProgress, Completed));
    public Task<int> CountCompletedInPeriodAsync(Guid driverId, DateTimeOffset start, DateTimeOffset end, CancellationToken ct)
    {
        QueriedStart = start; QueriedEnd = end; return Task.FromResult(DailyCompleted);
    }
}
internal sealed class TestEvents : IDriverSessionEvents
{
    public Task ChangedAsync(Guid driverId, DriverSessionResponse session, CancellationToken ct) => Task.CompletedTask;
}
