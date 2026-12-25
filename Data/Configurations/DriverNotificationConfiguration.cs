using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Dispatch;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class DriverNotificationConfiguration : IEntityTypeConfiguration<DriverNotification>
{
    public void Configure(EntityTypeBuilder<DriverNotification> b)
    {
        b.ToTable("DriverNotification", t => {
            t.HasCheckConstraint("CK_DriverNotification_Type", "\"Type\" BETWEEN 1 AND 6");
            t.HasCheckConstraint("CK_DriverNotification_Content", "length(btrim(\"Title\")) > 0 AND length(btrim(\"Body\")) > 0 AND length(btrim(\"IdempotencyKey\")) > 0");
            t.HasCheckConstraint("CK_DriverNotification_Time", "(\"ReadAt\" IS NULL OR \"ReadAt\" >= \"CreatedAt\") AND (\"ExpiresAt\" IS NULL OR \"ExpiresAt\" > \"CreatedAt\")");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Type).HasColumnType("smallint");
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Body).HasMaxLength(5000).IsRequired();
        b.Property(x => x.IdempotencyKey).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.IdempotencyKey).IsUnique();
        b.HasIndex(x => new { x.DriverAccountId, x.CreatedAt, x.Id }).IsDescending(false, true, true).HasFilter("\"DeletedAt\" IS NULL");
        b.HasIndex(x => new { x.DriverAccountId, x.CreatedAt }).HasDatabaseName("IX_DriverNotification_Unread")
            .HasFilter("\"ReadAt\" IS NULL AND \"DeletedAt\" IS NULL");
        b.HasIndex(x => x.CreatedAt).HasDatabaseName("IX_DriverNotification_Unpublished").HasFilter("\"PublishedAt\" IS NULL");
        b.HasOne<DriverAccount>().WithMany().HasForeignKey(x => x.DriverAccountId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DispatchTrip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverWalletTransaction>().WithMany().HasForeignKey(x => x.WalletTransactionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverWithdrawal>().WithMany().HasForeignKey(x => x.WithdrawalId).OnDelete(DeleteBehavior.Restrict);
    }
}
