using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Dispatch;

public sealed class DispatchTripConfiguration : IEntityTypeConfiguration<DispatchTrip>
{
    public void Configure(EntityTypeBuilder<DispatchTrip> b)
    {
        b.ToTable("DispatchTrips", t => {
            t.HasCheckConstraint("CK_DispatchTrips_Coordinates", "\"PickupLatitude\" BETWEEN -90 AND 90 AND \"PickupLongitude\" BETWEEN -180 AND 180 AND \"DestinationLatitude\" BETWEEN -90 AND 90 AND \"DestinationLongitude\" BETWEEN -180 AND 180");
            t.HasCheckConstraint("CK_DispatchTrips_Values", "\"Status\" BETWEEN 0 AND 6 AND \"VehicleType\" IN (1,2) AND \"Payment\" IN (0,1) AND length(\"PickupLabel\") > 0 AND length(\"DestinationLabel\") > 0 AND length(\"CustomerIssuer\") > 0 AND length(\"CustomerSubject\") > 0");
            t.HasCheckConstraint("CK_DispatchTrips_Times", "\"SearchUntil\" > \"DispatchAt\" AND \"DispatchAt\" >= \"CreatedAt\" AND (\"CompletedAt\" IS NULL OR \"CompletedAt\" >= \"AssignedAt\")");
            t.HasCheckConstraint("CK_DispatchTrips_Assignment", "(\"DriverId\" IS NULL) = (\"DriverSessionId\" IS NULL) AND (\"Status\" NOT IN (1,2,3,4) OR (\"DriverId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL)) AND (\"Status\" <> 4 OR \"CompletedAt\" IS NOT NULL)");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.CustomerIssuer).HasMaxLength(256); b.Property(x => x.CustomerSubject).HasMaxLength(256);
        b.Property(x => x.PickupLabel).HasMaxLength(180); b.Property(x => x.DestinationLabel).HasMaxLength(180);
        b.Property(x => x.PickupCell).HasMaxLength(15);
        b.HasIndex(x => new { x.CustomerIssuer, x.CustomerSubject, x.RequestId }).IsUnique();
        b.HasIndex(x => new { x.Status, x.NextAttemptAt });
        b.HasIndex(x => new { x.DriverId, x.CompletedAt });
        b.HasIndex(x => x.DriverId).IsUnique().HasFilter("\"Status\" IN (1,2,3)").HasDatabaseName("UX_DispatchTrips_ActiveDriver");
        b.HasOne<DriverProfile>().WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverSession>().WithMany().HasForeignKey(x => new { x.DriverSessionId, x.DriverId })
            .HasPrincipalKey(x => new { x.Id, x.DriverId }).OnDelete(DeleteBehavior.Restrict);
    }
}
