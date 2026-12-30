using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class AdminAuditLogConfiguration : IEntityTypeConfiguration<AdminAuditLog>
{
    public void Configure(EntityTypeBuilder<AdminAuditLog> b)
    {
        b.ToTable("AdminAuditLogs", t => {
            t.HasCheckConstraint("CK_AdminAuditLogs_Required", "length(btrim(\"Action\")) > 0 AND length(btrim(\"EntityType\")) > 0");
            t.HasCheckConstraint("CK_AdminAuditLogs_NoSecrets", "ymo_admin_audit_data_safe(\"OldData\") AND ymo_admin_audit_data_safe(\"NewData\")");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.Property(x => x.Action).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(100);
        b.Property(x => x.OldData).HasColumnType("jsonb");
        b.Property(x => x.NewData).HasColumnType("jsonb");
        b.Property(x => x.Description).HasColumnType("text");
        b.Property(x => x.IpAddress).HasColumnType("inet");
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
        b.HasIndex(x => x.AdminAccountId);
        b.HasIndex(x => x.CreatedAt);
        b.HasIndex(x => new {x.EntityType, x.EntityId});
        b.HasOne(x => x.Account).WithMany(x => x.AuditLogs).HasForeignKey(x => x.AdminAccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
