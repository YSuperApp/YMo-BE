using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;
using YMo_BE.Enums;

namespace YMo_BE.Data.Configurations;

public sealed class DriverVehicleConfiguration : IEntityTypeConfiguration<DriverVehicle>
{
    public void Configure(EntityTypeBuilder<DriverVehicle> b)
    {
        b.ToTable("DriverVehicles", t => {
            t.HasCheckConstraint("CK_DriverVehicles_Type", "\"VehicleType\" IN (1, 2)");
            t.HasCheckConstraint("CK_DriverVehicles_Status", "\"Status\" BETWEEN 0 AND 5");
            t.HasCheckConstraint("CK_DriverVehicles_Seats", "\"SeatCount\" IS NULL OR \"SeatCount\" BETWEEN 1 AND 64");
            t.HasCheckConstraint("CK_DriverVehicles_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new { x.Id, x.DriverId });
        b.HasIndex(x => x.DriverId).IsUnique();
        b.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Brand).HasMaxLength(100);
        b.Property(x => x.Color).HasMaxLength(50);
        b.Property(x => x.LicensePlate).HasMaxLength(20);
        b.Property(x => x.Images).Jsonb().IsRequired();
        b.Property(x => x.Status).HasDefaultValue(VehicleStatus.Draft);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
    }
}
