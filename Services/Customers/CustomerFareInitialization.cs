using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Enums;

namespace YMo_BE.Services.Customers;

// Run only with an explicit DEV operator switch. No public mutation endpoint or production startup write.
public static class CustomerFareInitialization
{
    public const string Migration = "20261224031000_CustomerFareSeatTiers";
    public static async Task<string> InitializeAsync(AppDbContext db, CancellationToken ct)
    {
        var pending=(await db.Database.GetPendingMigrationsAsync(ct)).ToArray();
        if (pending.Length!=0) {
            // Never apply unrelated pending migrations automatically.
            if(pending.Length!=1 || pending[0]!=Migration) return "unrelated-migration-pending";
            await db.GetService<IMigrator>().MigrateAsync(Migration,ct);
        }
        if (!(await db.Database.GetAppliedMigrationsAsync(ct)).Contains(Migration))
            return "migration-unverified";

        await using var tx=await db.Database.BeginTransactionAsync(ct);
        // Same lock as the table's existing statement trigger, before reading current rates.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(1945728310)",ct);
        var active=await db.FareRateTiers.Where(x=>x.IsActive).Take(129).ToListAsync(ct);
        var action=CustomerFarePolicy.SeedAction(active.Select(CustomerFareRates.ToTier).ToArray());
        if(action is "already-configured" or "refuse") {
            await tx.CommitAsync(ct);
            return action;
        }

        var now=DateTimeOffset.UtcNow;
        // Preserve the old rows as inactive history rather than deleting or overwriting their price.
        foreach(var old in active) { old.IsActive=false;old.UpdatedAt=now; }
        await db.SaveChangesAsync(ct);
        foreach(var tier in CustomerFarePolicy.Approved) {
            db.FareRateTiers.Add(new FareRateTier {
                VehicleType=tier.Vehicle=="motorcycle"?VehicleType.Motorcycle:VehicleType.Car,
                SeatCount=tier.Vehicle switch {"car4"=>4,"car7"=>7,_=>0},
                FromDistanceMeters=tier.FromDistanceMeters,ToDistanceMeters=tier.ToDistanceMeters,
                PricePerKm=tier.PricePerKm,IsActive=true,UpdatedAt=now
            });
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return action;
    }

    public static async Task RunIfEnabledAsync(WebApplication app)
    {
        if(!app.Environment.IsDevelopment() || !app.Configuration.GetValue<bool>("CustomerFareRates:InitializeDev"))
            return;
        try {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            await using var scope=app.Services.CreateAsyncScope();
            var result=await InitializeAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(),timeout.Token);
            app.Logger.LogInformation("Customer fare DEV initialization result: {Result}",result);
        } catch(Exception) {
            // Keep the core route/API available. Read path fails closed if schema/data is not valid.
            // No exception details or connection strings in logs.
            app.Logger.LogWarning("Customer fare DEV initialization failed; inspect the schema and approved rates.");
        }
    }
}
