using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class DriverPushDeviceConfiguration : IEntityTypeConfiguration<DriverPushDevice>
{
    public void Configure(EntityTypeBuilder<DriverPushDevice> b)
    {
        b.ToTable("DriverPushDevice"); b.HasKey(x => x.Id);
        b.Property(x => x.Token).HasMaxLength(256).IsRequired();
        b.HasIndex(x => x.Token).IsUnique().HasFilter("\"IsActive\" = TRUE");
        b.HasIndex(x => new {x.DriverId, x.IsActive});
        b.HasOne<DriverProfile>().WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
    }
}
public sealed class DriverPushDeliveryConfiguration : IEntityTypeConfiguration<DriverPushDelivery>
{
    public void Configure(EntityTypeBuilder<DriverPushDelivery> b)
    {
        b.ToTable("DriverPushDelivery"); b.HasKey(x => x.Id);
        b.Property(x => x.TicketId).HasMaxLength(200); b.Property(x => x.ErrorCode).HasMaxLength(100);
        b.HasIndex(x => new {x.NotificationId, x.DeviceId}).IsUnique();
        b.HasIndex(x => new {x.Status, x.NextAttemptAt});
        b.HasOne<DriverNotification>().WithMany().HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverPushDevice>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Restrict);
    }
}
