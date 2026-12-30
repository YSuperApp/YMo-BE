using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class DriverTripPreferencesConfiguration : IEntityTypeConfiguration<DriverTripPreferences>
{
    public void Configure(EntityTypeBuilder<DriverTripPreferences> b)
    {
        b.ToTable("DriverTripPreferences");
        b.HasKey(x => x.DriverId);
        b.HasOne<DriverProfile>().WithOne().HasForeignKey<DriverTripPreferences>(x => x.DriverId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.AcceptScheduledTrips).HasDefaultValue(true).HasSentinel(true);
        b.Property(x => x.AutoAcceptTrips).HasDefaultValue(false);
        b.Property(x => x.AcceptCash).HasDefaultValue(true).HasSentinel(true);
        b.Property(x => x.AcceptOnlinePayment).HasDefaultValue(true).HasSentinel(true);
    }
}
