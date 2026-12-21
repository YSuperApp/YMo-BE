using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class DriverDocumentConfiguration : IEntityTypeConfiguration<DriverDocument>
{
    public void Configure(EntityTypeBuilder<DriverDocument> b)
    {
        b.ToTable("DriverDocuments", t => {
            t.HasCheckConstraint("CK_DriverDocuments_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
        });
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.DriverId).IsUnique();
        b.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.IdentityCard).Jsonb();
        b.Property(x => x.VehicleRegistration).Jsonb();
        b.Property(x => x.DrivingLicense).Jsonb();
        b.Property(x => x.VehicleInspection).Jsonb();
        b.Property(x => x.Contract).Jsonb();
        b.Property(x => x.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
    }
}
