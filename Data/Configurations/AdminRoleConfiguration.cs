using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class AdminRoleConfiguration : IEntityTypeConfiguration<AdminRole>
{
    public void Configure(EntityTypeBuilder<AdminRole> b)
    {
        b.ToTable("AdminRoles", t => {
            t.HasCheckConstraint("CK_AdminRoles_Required", "length(btrim(\"Code\")) > 0 AND length(btrim(\"Name\")) > 0");
            t.HasCheckConstraint("CK_AdminRoles_Permissions", "ymo_admin_permissions_valid(\"Permissions\")");
            t.HasCheckConstraint("CK_AdminRoles_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.Property(x => x.Code).HasMaxLength(50).IsRequired();
        b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Permissions).Jsonb().IsRequired().HasDefaultValueSql("'[]'::jsonb");
        b.Property(x => x.IsActive).HasDefaultValue(true).HasSentinel(true);
        b.HasIndex(x => x.DepartmentId);
        b.HasOne(x => x.Department).WithMany(x => x.Roles).HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
    }
}
