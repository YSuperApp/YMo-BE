using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
using YMo_BE.Entities;
using YMo_BE.Enums;

namespace YMo.Driver.Tests;

public sealed class DriverDatabaseTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact] public async Task IdempotentMigrationScriptCanRunTwiceWithoutChangingData()
    {
        var driver = await postgres.SeedAsync();
        await using var db = postgres.Context();
        var script = db.GetService<IMigrator>().GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
        // Script is generated solely from our checked-in migration, with no external input.
        await using var connection = new NpgsqlConnection(postgres.ConnectionString); await connection.OpenAsync();
        for (var pass = 0; pass < 2; pass++)
        {
            await using var command = new NpgsqlCommand(script, connection);
            await command.ExecuteNonQueryAsync();
        }
        Assert.NotNull(await db.DriverProfiles.FindAsync(driver.Profile.Id));
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
    [Fact] public async Task MigrationCreatesExpectedApplicationTablesAndNoModelDrift()
    {
        await using var db = postgres.Context();
        Assert.False(db.Database.HasPendingModelChanges());
        await using var connection = new NpgsqlConnection(postgres.ConnectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("SELECT tablename FROM pg_tables WHERE schemaname = 'public' AND tablename <> '__EFMigrationsHistory' ORDER BY tablename", connection);
        await using var reader = await command.ExecuteReaderAsync(); var names = new List<string>();
        while (await reader.ReadAsync()) names.Add(reader.GetString(0));
        Assert.Equal(new[] { "AdminAccounts", "AdminAuditLogs", "AdminProfiles", "AdminRoles", "CustomerProfiles", "CustomerSupportRequests", "CustomerTripRatings", "Departments", "DispatchTrips", "DriverAccounts", "DriverBank", "DriverDocuments", "DriverNotification", "DriverProfiles", "DriverPushDelivery", "DriverPushDevice", "DriverSessions",
            "DriverTripPreferences", "DriverVehicles", "DriverWallet", "DriverWalletTopUp", "DriverWalletTransaction", "DriverWithdrawal",
            "FareRateTiers", "TripAssignments", "TripFare" }, names);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
    [Fact] public async Task DatabaseRejectsDuplicateUsernameAndAccountProfile()
    {
        var d = await postgres.SeedAsync();
        await using var db = postgres.Context(); var account = await db.DriverAccounts.FindAsync(d.Profile.AccountId);
        db.DriverAccounts.Add(new() { Username = account!.Username, PasswordHash = "test" });
        await Reject(db, PostgresErrorCodes.UniqueViolation);
        db.ChangeTracker.Clear(); db.DriverProfiles.Add(new() { AccountId = d.Profile.AccountId });
        await Reject(db, PostgresErrorCodes.UniqueViolation);
    }
    [Fact] public async Task DatabaseEnforcesOnePersonalDocumentAndOneVehiclePerDriver()
    {
        var d = await postgres.SeedAsync(); await using var db = postgres.Context();
        db.DriverDocuments.Add(new() { DriverId = d.Profile.Id, CreatedAt = TestData.Now, UpdatedAt = TestData.Now });
        await Reject(db, PostgresErrorCodes.UniqueViolation);
        db.ChangeTracker.Clear();
        db.DriverVehicles.Add(new() { DriverId = d.Profile.Id, VehicleType = VehicleType.Car, CreatedAt = TestData.Now, UpdatedAt = TestData.Now });
        await Reject(db, PostgresErrorCodes.UniqueViolation);
    }
    [Fact] public async Task DocumentsRequireAnExistingDriver()
    {
        await using var db = postgres.Context();
        db.DriverDocuments.Add(new() { DriverId = Guid.NewGuid(), CreatedAt = TestData.Now, UpdatedAt = TestData.Now });
        await Reject(db, PostgresErrorCodes.ForeignKeyViolation);
    }
    [Fact] public async Task PersonalAndVehicleDocumentsShareOneRowWithoutVehicleId()
    {
        var d = await postgres.SeedAsync(); await using var db = postgres.Context();
        var documents = await db.DriverDocuments.SingleAsync(x => x.DriverId == d.Profile.Id);
        Assert.NotNull(documents.IdentityCard); Assert.NotNull(documents.VehicleRegistration);
        Assert.Null(db.Model.FindEntityType(typeof(DriverDocument))!.FindProperty("VehicleId"));
        Assert.Null(db.Model.FindEntityType(typeof(DriverSession))!.FindProperty("VehicleId"));
    }
    [Theory]
    [InlineData("UPDATE \"DriverProfiles\" SET \"AverageRating\" = 5.01 WHERE \"Id\" = @id")]
    [InlineData("UPDATE \"DriverProfiles\" SET \"RatingCount\" = -1 WHERE \"Id\" = @id")]
    [InlineData("UPDATE \"DriverProfiles\" SET \"Status\" = 0, \"IsOnline\" = true WHERE \"Id\" = @id")]
    public async Task DatabaseRejectsInvalidRatingAndOnlineStatus(string sql)
    {
        var d = await postgres.SeedAsync(); await using var connection = new NpgsqlConnection(postgres.ConnectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection); command.Parameters.AddWithValue("id", d.Profile.Id);
        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
    }
    [Fact] public async Task SessionUniqueOwnershipCountersAndVerificationConstraintsAreEnforced()
    {
        var d = await postgres.SeedAsync(); var other = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var started = await h.Start(d);
        await using var db = postgres.Context();
        DriverSession New(Guid driverId) => new() { DriverId = driverId, StartedAt = TestData.Now,
            VerificationResult = new() { ReferenceId = Guid.NewGuid().ToString(), VerifiedAt = TestData.Now, FaceMatched = true, LivenessPassed = true } };
        db.DriverSessions.Add(New(d.Profile.Id)); await Reject(db, PostgresErrorCodes.UniqueViolation);
        db.ChangeTracker.Clear(); db.DriverSessions.Add(New(Guid.NewGuid())); await Reject(db, PostgresErrorCodes.ForeignKeyViolation);
        db.ChangeTracker.Clear();
        var stored = await db.DriverSessions.FindAsync(started.SessionId); stored!.TotalOnlineSeconds = -1;
        await Reject(db, PostgresErrorCodes.CheckViolation);
        db.ChangeTracker.Clear(); stored = await db.DriverSessions.FindAsync(started.SessionId);
        stored!.Status = SessionStatus.Completed; stored.EndedAt = stored.StartedAt.AddSeconds(-1);
        await Reject(db, PostgresErrorCodes.CheckViolation);
        db.ChangeTracker.Clear(); stored = await db.DriverSessions.FindAsync(started.SessionId);
        stored!.CompletedTripCount = 1; await Reject(db, PostgresErrorCodes.CheckViolation);
        await using var connection = new NpgsqlConnection(postgres.ConnectionString); await connection.OpenAsync();
        await using var command = new NpgsqlCommand("UPDATE \"DriverSessions\" SET \"VerificationResult\" = '{}'::jsonb WHERE \"Id\" = @id", connection);
        command.Parameters.AddWithValue("id", started.SessionId);
        var invalid = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.CheckViolation, invalid.SqlState);
    }
    [Fact] public async Task ProviderReferenceCannotBeReplayedEvenWithANewServerTicket()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); h.Faces.Reference = Guid.NewGuid().ToString();
        var started = await h.Start(d); await h.Run(s => s.StopAsync(d.Profile.Id, new(started.SessionId), default));
        var request = await h.Prepare(d);
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => h.Run(s => s.StartAsync(d.Profile.Id, request, default)));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)error.InnerException!).SqlState);
        await using var db = postgres.Context();
        Assert.False((await db.DriverProfiles.FindAsync(d.Profile.Id))!.IsOnline);
        Assert.Equal(1, await db.DriverSessions.CountAsync(x => x.DriverId == d.Profile.Id));
    }
    [Fact] public async Task HeartbeatDoesNotUpdateSessionOrProfileRows()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var started = await h.Start(d);
        async Task<(string, string)> Versions()
        {
            await using var connection = new NpgsqlConnection(postgres.ConnectionString); await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT s.xmin::text, p.xmin::text FROM \"DriverSessions\" s JOIN \"DriverProfiles\" p ON s.\"DriverId\"=p.\"Id\" WHERE s.\"Id\"=@id", connection);
            command.Parameters.AddWithValue("id", started.SessionId); await using var reader = await command.ExecuteReaderAsync(); await reader.ReadAsync();
            return (reader.GetString(0), reader.GetString(1));
        }
        var before = await Versions(); h.Clock.Now = h.Clock.Now.AddSeconds(20);
        await h.Run(s => s.HeartbeatAsync(d.Profile.Id, default));
        Assert.Equal(before, await Versions());
    }
    private static async Task Reject(YMo_BE.Data.AppDbContext db, string sqlState)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        Assert.Equal(sqlState, Assert.IsType<PostgresException>(error.InnerException).SqlState);
    }
}
