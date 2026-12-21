using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;
using YMo_BE.Enums;

namespace YMo_BE.Data.Configurations;

public sealed class DriverSessionConfiguration : IEntityTypeConfiguration<DriverSession>
{
    public void Configure(EntityTypeBuilder<DriverSession> b)
    {
        b.ToTable("DriverSessions", t => {
            t.HasCheckConstraint("CK_DriverSessions_Totals", "\"TotalOnlineSeconds\" >= 0 AND \"CompletedTripCount\" >= 0");
            t.HasCheckConstraint("CK_DriverSessions_EndTime", "\"EndedAt\" IS NULL OR \"EndedAt\" >= \"StartedAt\"");
            t.HasCheckConstraint("CK_DriverSessions_Lifecycle", "(\"EndedAt\" IS NULL AND \"Status\" IN (1, 4) AND \"TotalOnlineSeconds\" = 0 AND \"CompletedTripCount\" = 0) OR (\"EndedAt\" IS NOT NULL AND \"Status\" IN (2, 3))");
            t.HasCheckConstraint("CK_DriverSessions_Verified", "(jsonb_typeof(\"VerificationResult\") = 'object' AND \"VerificationResult\"->'FaceMatched' = 'true'::jsonb AND \"VerificationResult\"->'LivenessPassed' = 'true'::jsonb AND jsonb_typeof(\"VerificationResult\"->'ReferenceId') = 'string' AND length(\"VerificationResult\"->>'ReferenceId') BETWEEN 1 AND 200 AND jsonb_typeof(\"VerificationResult\"->'VerifiedAt') = 'string' AND length(\"VerificationResult\"->>'VerifiedAt') > 0) IS TRUE");
        });
        b.HasKey(x => x.Id);
        b.HasIndex(x => x.DriverId).IsUnique().HasFilter("\"EndedAt\" IS NULL").HasDatabaseName("UX_DriverSessions_Open");
        b.HasIndex(x => new { x.DriverId, x.StartedAt });
        b.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Vehicle).WithMany().HasForeignKey(x => new { x.VehicleId, x.DriverId }).HasPrincipalKey(x => new { x.Id, x.DriverId }).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.VerificationResult).Jsonb().IsRequired();
        b.Property(x => x.StartedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
        b.Property(x => x.TotalOnlineSeconds).HasDefaultValue(0L);
        b.Property(x => x.CompletedTripCount).HasDefaultValue(0);
        b.Property(x => x.Status).HasDefaultValue(SessionStatus.Active).HasSentinel(SessionStatus.Active);
    }
}
