using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using YMo_BE.Helpers;

namespace YMo_BE.Data;

public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        LocalEnvironment.Load(Directory.GetCurrentDirectory());
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Host=127.0.0.1;Database=ymo_driver_design;Username=postgres";
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options);
    }
}
