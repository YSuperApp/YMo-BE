using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using YMo_BE.Data;

namespace YMo_BE.Services.Customers;

public static class CustomerSupportInitialization
{
    public const string Migration="20261226083314_CustomerSupportRequests";
    public static async Task<string> MigrateAsync(AppDbContext db,CancellationToken ct)
    {
        var pending=(await db.Database.GetPendingMigrationsAsync(ct)).ToArray();
        if(pending.Length!=0) {
            if(pending.Length!=1||pending[0]!=Migration)return "unrelated-migration-pending";
            await db.GetService<IMigrator>().MigrateAsync(Migration,ct);
        }
        return (await db.Database.GetAppliedMigrationsAsync(ct)).Contains(Migration)?"ready":"migration-unverified";
    }
    public static async Task RunIfEnabledAsync(WebApplication app)
    {
        if(!app.Environment.IsDevelopment()||!app.Configuration.GetValue<bool>("CustomerSupport:MigrateDev"))return;
        try {
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(25));
            await using var scope=app.Services.CreateAsyncScope();
            var result=await MigrateAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(),timeout.Token);
            app.Logger.LogInformation("Customer support DEV migration: {Result}",result);
        } catch(Exception) {
            app.Logger.LogWarning("Customer support DEV migration failed; inspect migration history.");
        }
    }
}
