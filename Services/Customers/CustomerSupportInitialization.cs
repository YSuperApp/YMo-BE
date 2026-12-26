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
    // Schema changes are applied explicitly by the database deployment workflow,
    // not by the application startup path.
}
