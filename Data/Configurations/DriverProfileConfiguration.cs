using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;
using YMo_BE.Enums;

namespace YMo_BE.Data.Configurations;

public sealed class DriverProfileConfiguration : IEntityTypeConfiguration<DriverProfile>
{
    public void Configure(EntityTypeBuilder<DriverProfile> b)
    {
        b.ToTable("DriverProfiles", t => {
            t.HasCheckConstraint("CK_DriverProfiles_Rating", "\"AverageRating\" BETWEEN 0 AND 5 AND \"RatingCount\" >= 0");
            t.HasCheckConstraint("CK_DriverProfiles_Status", "\"Status\" BETWEEN 0 AND 6 AND (NOT \"IsOnline\" OR \"Status\" = 3)");
            t.HasCheckConstraint("CK_DriverProfiles_Gender", "\"Gender\" IS NULL OR \"Gender\" BETWEEN 0 AND 3");
        });
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.AccountId).IsUnique();
        b.Property(x => x.FullName).HasMaxLength(150);
        b.Property(x => x.PhoneNumber).HasMaxLength(16);
        b.Property(x => x.AvatarUrl).HasColumnType("text");
        b.Property(x => x.DateOfBirth).HasColumnType("date");
        b.Property(x => x.OperatingArea).HasMaxLength(255);
        b.Property(x => x.Status).HasDefaultValue(DriverStatus.Draft);
        b.Property(x => x.IsOnline).HasDefaultValue(false);
        b.Property(x => x.AverageRating).HasPrecision(3, 2).HasDefaultValue(5m).HasSentinel(-1m);
        b.Property(x => x.RatingCount).HasDefaultValue(0);
    }
}
