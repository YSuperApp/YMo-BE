using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Xunit;
using YMo_BE.Data;
namespace YMo.Driver.Tests;

public sealed class HostNotificationMigrationTests
{
    [Fact]
    public async Task IncrementalMigrationScriptAppliesTwiceOnlyOnDisposablePostgres()
    {
        var raw=Environment.GetEnvironmentVariable("YMO_TEST_POSTGRES");
        Assert.Equal("true",Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var config=new NpgsqlConnectionStringBuilder(raw);
        Assert.Equal("127.0.0.1",config.Host);Assert.Equal(55432,config.Port);
        Assert.Equal("postgres",config.Database);Assert.Equal("ymo_test",config.Username);
        await using var model=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(raw).Options);
        var migrations=model.Database.GetMigrations().ToArray();
        const string target="20261231091000_HostNotificationOutbox";
        Assert.Equal(target,migrations.Last());
        var preceding=migrations[^2];
        var sql=model.GetService<IMigrator>().GenerateScript(preceding,target,MigrationsSqlGenerationOptions.Idempotent);
        Assert.Contains("CREATE TABLE",sql);Assert.Contains("HostNotificationOutbox",sql);
        Assert.DoesNotContain("DROP TABLE",sql,StringComparison.OrdinalIgnoreCase);
        var fixture=new PostgresFixture{TargetMigration=preceding};
        await fixture.InitializeAsync();
        try{
            await using var db=fixture.Context();
            Assert.False(await db.Database.SqlQueryRaw<bool>("SELECT to_regclass('public.\"HostNotificationOutbox\"') IS NOT NULL AS \"Value\"").SingleAsync());
            for(var i=0;i<2;i++){
                await db.Database.ExecuteSqlRawAsync(sql);
                Assert.Equal(migrations,(await db.Database.GetAppliedMigrationsAsync()).ToArray());
                Assert.True(await db.Database.SqlQueryRaw<bool>("SELECT to_regclass('public.\"HostNotificationOutbox\"') IS NOT NULL AS \"Value\"").SingleAsync());
            }
            var folder=Path.Combine(Environment.GetEnvironmentVariable("GITHUB_WORKSPACE")??throw new InvalidOperationException("CI workspace required"),"artifacts","phase06-host-notification");
            Directory.CreateDirectory(folder);
            var bytes=Encoding.UTF8.GetBytes(sql);var digest=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            await File.WriteAllBytesAsync(Path.Combine(folder,"host-notification.sql"),bytes);
            await File.WriteAllTextAsync(Path.Combine(folder,"SHA256SUMS"),digest+"  host-notification.sql\n");
            Console.WriteLine("PASS idempotent migration "+target+" sha256="+digest);
        }finally{await fixture.DisposeAsync();}
    }
}
