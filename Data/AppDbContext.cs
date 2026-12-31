using Microsoft.EntityFrameworkCore;
using YMo_BE.Entities;
using YMo_BE.Dispatch;

namespace YMo_BE.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<SystemWallet> SystemWallets => Set<SystemWallet>();
    public DbSet<SystemWalletTransaction> SystemWalletTransactions => Set<SystemWalletTransaction>();
    public DbSet<TripPayment> TripPayments => Set<TripPayment>();
    public DbSet<ServiceRequest> ServiceRequests => Set<ServiceRequest>();
    public DbSet<DriverConsultationRequest> DriverConsultationRequests => Set<DriverConsultationRequest>();
    public DbSet<PlatformFeePolicy> PlatformFeePolicies => Set<PlatformFeePolicy>();
    public DbSet<AdminAccount> AdminAccounts => Set<AdminAccount>();
    public DbSet<AdminProfile> AdminProfiles => Set<AdminProfile>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<AdminRole> AdminRoles => Set<AdminRole>();
    public DbSet<AdminAuditLog> AdminAuditLogs => Set<AdminAuditLog>();
    public DbSet<DriverPushDevice> DriverPushDevices => Set<DriverPushDevice>();
    public DbSet<DriverPushDelivery> DriverPushDeliveries => Set<DriverPushDelivery>();
    public DbSet<DriverNotification> DriverNotifications => Set<DriverNotification>();
    public DbSet<DriverAccount> DriverAccounts => Set<DriverAccount>();
    public DbSet<DriverProfile> DriverProfiles => Set<DriverProfile>();
    public DbSet<DriverVehicle> DriverVehicles => Set<DriverVehicle>();
    public DbSet<DriverDocument> DriverDocuments => Set<DriverDocument>();
    public DbSet<DriverSession> DriverSessions => Set<DriverSession>();
    public DbSet<DriverTripPreferences> DriverTripPreferences => Set<DriverTripPreferences>();
    public DbSet<DriverBank> DriverBanks => Set<DriverBank>();
    public DbSet<DriverWallet> DriverWallets => Set<DriverWallet>();
    public DbSet<DriverWalletTopUp> DriverWalletTopUps => Set<DriverWalletTopUp>();
    public DbSet<DriverWalletTransaction> DriverWalletTransactions => Set<DriverWalletTransaction>();
    public DbSet<DriverWithdrawal> DriverWithdrawals => Set<DriverWithdrawal>();
    public DbSet<DispatchTrip> DispatchTrips => Set<DispatchTrip>();
    public DbSet<TripAssignment> TripAssignments => Set<TripAssignment>();
    public DbSet<CustomerTripRating> CustomerTripRatings => Set<CustomerTripRating>();
    public DbSet<CustomerSupportRequest> CustomerSupportRequests => Set<CustomerSupportRequest>();
    public DbSet<CustomerNotification> CustomerNotifications => Set<CustomerNotification>();
    public DbSet<CustomerPushDevice> CustomerPushDevices => Set<CustomerPushDevice>();
    public DbSet<CustomerPushDelivery> CustomerPushDeliveries => Set<CustomerPushDelivery>();
    public DbSet<TripFare> TripFares => Set<TripFare>();
    public DbSet<FareRateTier> FareRateTiers => Set<FareRateTier>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasSequence<long>("DispatchTripCodeSequence");
        modelBuilder.HasSequence<long>("DriverTopUpOrderCodeSequence").StartsAt(1000000000000).HasMax(9007199254740991);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }
}
