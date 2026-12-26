using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Dispatch;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class CustomerTripRatingConfiguration : IEntityTypeConfiguration<CustomerTripRating>
{
    public void Configure(EntityTypeBuilder<CustomerTripRating> b)
    {
        b.ToTable("CustomerTripRatings", t => {
            t.HasCheckConstraint("CK_CustomerTripRatings_Stars", "\"Stars\" BETWEEN 1 AND 5");
            t.HasCheckConstraint("CK_CustomerTripRatings_Legacy", "\"LegacyRatingCount\" >= 0 AND \"LegacyRatingTotal\" BETWEEN 0 AND 5.0 * \"LegacyRatingCount\"");
        });
        b.HasKey(x => x.TripId);
        b.HasIndex(x => x.DriverId);
        b.HasIndex(x => x.DriverId, "UX_CustomerTripRatings_LegacyDriver").IsUnique().HasFilter("\"LegacyRatingCount\" > 0");
        b.Property(x => x.Comment).HasMaxLength(500);
        b.Property(x => x.LegacyRatingTotal).HasPrecision(18,2);
        b.HasOne<DispatchTrip>().WithOne().HasForeignKey<CustomerTripRating>(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverProfile>().WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
    }
}
