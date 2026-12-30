using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Dispatch;

public sealed class TripAssignmentConfiguration : IEntityTypeConfiguration<TripAssignment>
{
    public void Configure(EntityTypeBuilder<TripAssignment> b)
    {
        b.ToTable("TripAssignments", t => {
            t.HasCheckConstraint("CK_TripAssignments_Status", "\"Status\" BETWEEN 0 AND 4 AND ((\"Status\" IN (0,1,2) AND \"EndedAt\" IS NULL) OR (\"Status\" IN (3,4) AND \"EndedAt\" IS NOT NULL))");
            t.HasCheckConstraint("CK_TripAssignments_Values", "(\"AcceptanceType\" IS NULL OR \"AcceptanceType\" IN (0,1)) AND (\"CancelledBy\" IS NULL OR \"CancelledBy\" BETWEEN 1 AND 4)");
            t.HasCheckConstraint("CK_TripAssignments_Times", "\"UpdatedAt\" >= \"AcceptedAt\" AND (\"ArrivedAt\" IS NULL OR \"ArrivedAt\" >= \"AcceptedAt\") AND (\"StartedAt\" IS NULL OR \"StartedAt\" >= \"AcceptedAt\") AND (\"EndedAt\" IS NULL OR \"EndedAt\" >= \"AcceptedAt\")");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.HasOne(x => x.Trip).WithMany(x => x.Assignments).HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverProfile>().WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverSession>().WithMany().HasForeignKey(x => new {x.DriverSessionId, x.DriverId})
            .HasPrincipalKey(x => new {x.Id, x.DriverId}).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverVehicle>().WithMany().HasForeignKey(x => new {x.VehicleId, x.DriverId})
            .HasPrincipalKey(x => new {x.Id, x.DriverId}).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.TripId, "UX_TripAssignments_ActiveTrip").IsUnique().HasFilter("\"EndedAt\" IS NULL");
        b.HasIndex(x => x.DriverId).IsUnique().HasFilter("\"EndedAt\" IS NULL").HasDatabaseName("UX_TripAssignments_ActiveDriver");
        b.HasIndex(x => x.TripId, "UX_TripAssignments_CompletedTrip").IsUnique().HasFilter("\"Status\" = 3");
        b.HasIndex(x => new {x.DriverId, x.AcceptedAt});
        b.HasIndex(x => new {x.DriverSessionId, x.EndedAt});
        b.Property(x => x.Status).HasConversion<short>();
        b.Property(x => x.AcceptanceType).HasConversion<short>();
        b.Property(x => x.CancelledBy).HasConversion<short>();
        b.Property(x => x.CancellationReason).HasColumnType("text");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
    }
}

public sealed class TripFareConfiguration : IEntityTypeConfiguration<TripFare>
{
    public void Configure(EntityTypeBuilder<TripFare> b)
    {
        b.ToTable("TripFare", t => {
            t.HasCheckConstraint("CK_TripFare_Amounts", "(\"FareAmount\" IS NULL OR \"FareAmount\" >= 0) AND (\"PlatformSubsidyAmount\" IS NULL OR (\"PlatformSubsidyAmount\" >= 0 AND \"FareAmount\" IS NOT NULL AND \"PlatformSubsidyAmount\" <= \"FareAmount\")) AND (\"CommissionRate\" IS NULL OR \"CommissionRate\" BETWEEN 0 AND 100) AND (\"CommissionAmount\" IS NULL OR (\"CommissionAmount\" >= 0 AND \"FareAmount\" IS NOT NULL AND \"CommissionAmount\" <= \"FareAmount\"))");
            t.HasCheckConstraint("CK_TripFare_Payment", "\"PaymentMethod\" IN (0,1) AND \"PaymentStatus\" BETWEEN 0 AND 3 AND (\"PaymentStatus\" <> 1 OR \"PaidAt\" IS NOT NULL)");
            t.HasCheckConstraint("CK_TripFare_Settlement", "\"SettledAt\" IS NULL OR (\"PaymentStatus\" = 1 AND \"PaidAt\" IS NOT NULL AND \"FareAmount\" IS NOT NULL AND \"PlatformSubsidyAmount\" IS NOT NULL AND \"CommissionRate\" IS NOT NULL AND \"CommissionAmount\" IS NOT NULL AND \"SettledAt\" >= \"PaidAt\")");
        });
        b.HasKey(x => x.TripId);
        b.Property(x => x.FareAmount).HasPrecision(18, 0);
        b.Property(x => x.PlatformSubsidyAmount).HasPrecision(18, 0);
        b.Property(x => x.CommissionAmount).HasPrecision(18, 0);
        b.Property(x => x.CommissionRate).HasPrecision(5, 2);
        b.HasOne<YMo_BE.Entities.PlatformFeePolicy>().WithMany().HasForeignKey(x => x.PlatformFeePolicyId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.PaymentMethod).HasConversion<short>();
        b.Property(x => x.PaymentStatus).HasConversion<short>().HasDefaultValue(TripPaymentStatus.Pending);
    }
}

public sealed class FareRateTierConfiguration : IEntityTypeConfiguration<FareRateTier>
{
    public void Configure(EntityTypeBuilder<FareRateTier> b)
    {
        b.ToTable("FareRateTiers", t => {
            t.HasCheckConstraint("CK_FareRateTiers_SeatCount", "\"VehicleType\" = 1 AND \"SeatCount\" = 0 OR \"VehicleType\" = 2 AND \"SeatCount\" IN (0,4,7)");
            t.HasCheckConstraint("CK_FareRateTiers_Bounds", "\"VehicleType\" IN (1,2) AND \"FromDistanceMeters\" >= 0 AND (\"ToDistanceMeters\" IS NULL OR \"ToDistanceMeters\" > \"FromDistanceMeters\") AND \"PricePerKm\" >= 0");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.Property(x => x.VehicleType).HasConversion<short>();
        b.Property(x => x.PricePerKm).HasPrecision(18, 0);
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        b.HasIndex(x => new {x.VehicleType, x.SeatCount, x.FromDistanceMeters}).IsUnique().HasFilter("\"IsActive\"");
    }
}
