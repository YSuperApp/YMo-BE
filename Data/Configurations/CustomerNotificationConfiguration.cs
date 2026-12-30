using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Dispatch;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class CustomerNotificationConfiguration : IEntityTypeConfiguration<CustomerNotification>
{
    public void Configure(EntityTypeBuilder<CustomerNotification> b) {
        b.ToTable("CustomerNotification");b.HasKey(x=>x.Id);
        b.Property(x=>x.CustomerIssuer).HasMaxLength(256);b.Property(x=>x.CustomerSubject).HasMaxLength(256);
        b.Property(x=>x.Kind).HasMaxLength(32);b.Property(x=>x.Title).HasMaxLength(200);b.Property(x=>x.Body).HasMaxLength(1000);
        b.HasIndex(x=>new{x.TripId,x.Kind}).IsUnique();
        b.HasIndex(x=>new{x.CustomerIssuer,x.CustomerSubject,x.CreatedAt});
        b.HasOne<DispatchTrip>().WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class CustomerPushDeviceConfiguration : IEntityTypeConfiguration<CustomerPushDevice>
{
    public void Configure(EntityTypeBuilder<CustomerPushDevice> b) {
        b.ToTable("CustomerPushDevice");b.HasKey(x=>x.Id);
        b.Property(x=>x.CustomerIssuer).HasMaxLength(256);b.Property(x=>x.CustomerSubject).HasMaxLength(256);
        b.Property(x=>x.Kind).HasMaxLength(8);b.Property(x=>x.Fingerprint).HasMaxLength(64);
        b.Property(x=>x.Endpoint).HasMaxLength(2048);b.Property(x=>x.P256dh).HasMaxLength(128);b.Property(x=>x.Auth).HasMaxLength(64);
        b.HasIndex(x=>x.Fingerprint).IsUnique().HasFilter("\"Active\"");
        b.HasIndex(x=>new{x.CustomerIssuer,x.CustomerSubject});
    }
}
public sealed class CustomerPushDeliveryConfiguration : IEntityTypeConfiguration<CustomerPushDelivery>
{
    public void Configure(EntityTypeBuilder<CustomerPushDelivery> b) {
        b.ToTable("CustomerPushDelivery");b.HasKey(x=>x.Id);
        b.Property(x=>x.Status).HasMaxLength(16);b.Property(x=>x.TicketId).HasMaxLength(200);
        b.HasIndex(x=>new{x.NotificationId,x.DeviceId}).IsUnique();b.HasIndex(x=>new{x.Status,x.NextAttemptAt});
        b.HasOne<CustomerNotification>().WithMany().HasForeignKey(x=>x.NotificationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<CustomerPushDevice>().WithMany().HasForeignKey(x=>x.DeviceId).OnDelete(DeleteBehavior.Restrict);
    }
}
