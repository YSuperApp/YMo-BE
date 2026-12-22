using Microsoft.EntityFrameworkCore;
using YMo_BE.Entities;

namespace YMo_BE.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<DriverAccount> DriverAccounts => Set<DriverAccount>();
    public DbSet<DriverProfile> DriverProfiles => Set<DriverProfile>();
    public DbSet<DriverVehicle> DriverVehicles => Set<DriverVehicle>();
    public DbSet<DriverDocument> DriverDocuments => Set<DriverDocument>();
    public DbSet<DriverSession> DriverSessions => Set<DriverSession>();
    public DbSet<DriverTripPreferences> DriverTripPreferences => Set<DriverTripPreferences>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
