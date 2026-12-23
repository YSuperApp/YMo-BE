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
            t.HasCheckConstraint("CK_DispatchTrips_Values", "\"Status\" IN (0,1,3,4,5,6) AND \"VehicleType\" IN (1,2) AND length(\"PickupLabel\") > 0 AND length(\"DestinationLabel\") > 0 AND length(\"CustomerIssuer\") > 0 AND length(\"CustomerSubject\") > 0");
            t.HasCheckConstraint("CK_DispatchTrips_Times", "\"SearchUntil\" > \"DispatchAt\" AND \"DispatchAt\" >= \"CreatedAt\" AND \"UpdatedAt\" >= \"CreatedAt\" AND (\"EndedAt\" IS NULL OR \"EndedAt\" >= \"CreatedAt\")");
            t.HasCheckConstraint("CK_DispatchTrips_Distance", "(\"DistanceMeters\" IS NULL OR \"DistanceMeters\" >= 0) AND (\"DurationSeconds\" IS NULL OR \"DurationSeconds\" >= 0)");
            t.HasCheckConstraint("CK_DispatchTrips_CancelledBy", "\"CancelledBy\" IS NULL OR \"CancelledBy\" BETWEEN 1 AND 4");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.TripCode).HasMaxLength(30).HasDefaultValueSql("'YMO-' || nextval('\"DispatchTripCodeSequence\"')::text").HasSentinel("");
        b.HasIndex(x => x.TripCode).IsUnique();
        b.Property(x => x.VehicleType).HasConversion<short>();
        b.Property(x => x.Status).HasConversion<short>();
        b.Property(x => x.CancelledBy).HasConversion<short>();
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.CustomerIssuer).HasMaxLength(256); b.Property(x => x.CustomerSubject).HasMaxLength(256);
        b.Property(x => x.PickupLabel).HasColumnType("text"); b.Property(x => x.DestinationLabel).HasColumnType("text");
        b.Property(x => x.PassengerNote).HasColumnType("text");
        b.Property(x => x.CancellationReason).HasColumnType("text");
        b.Property(x => x.PickupCell).HasMaxLength(20);
        b.HasIndex(x => new { x.CustomerIssuer, x.CustomerSubject, x.RequestId }).IsUnique();
        b.HasIndex(x => new { x.Status, x.NextAttemptAt });
        b.HasIndex(x => new {x.CustomerIssuer, x.CustomerSubject, x.CreatedAt});
        b.HasIndex(x => new {x.PickupCell, x.CreatedAt});
        b.HasOne(x => x.Fare).WithOne().HasForeignKey<TripFare>(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.Navigation(x => x.Fare).AutoInclude();
    }
}
