using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;
using YMo_BE.Enums;

namespace YMo_BE.Data.Configurations;

public sealed class AdminAccountConfiguration : IEntityTypeConfiguration<AdminAccount>
{
    public void Configure(EntityTypeBuilder<AdminAccount> b)
    {
        b.ToTable("AdminAccounts", t => {
            t.HasCheckConstraint("CK_AdminAccounts_Email", "\"Email\" = lower(btrim(\"Email\")) AND position('@' in \"Email\") > 1");
            t.HasCheckConstraint("CK_AdminAccounts_Role", "(\"IsSuperAdmin\" AND \"RoleId\" IS NULL) OR (NOT \"IsSuperAdmin\" AND \"RoleId\" IS NOT NULL)");
            t.HasCheckConstraint("CK_AdminAccounts_Status", "\"Status\" BETWEEN 0 AND 3");
            t.HasCheckConstraint("CK_AdminAccounts_PasswordHash", "\"PasswordHash\" ~ '^\\$2[aby]\\$(0[4-9]|[12][0-9]|3[01])\\$[./A-Za-z0-9]{53}$'");
            t.HasCheckConstraint("CK_AdminAccounts_Times", "\"UpdatedAt\" >= \"CreatedAt\" AND (\"LastLoginAt\" IS NULL OR \"LastLoginAt\" >= \"CreatedAt\")");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.Property(x => x.Email).HasMaxLength(255).IsRequired();
        b.HasIndex(x => x.Email).IsUnique();
        b.Property(x => x.PasswordHash).HasColumnType("text").IsRequired();
        b.Property(x => x.IsSuperAdmin).HasDefaultValue(false);
        b.Property(x => x.Status).HasConversion<short>().HasDefaultValue(AdminAccountStatus.PendingActivation);
        b.HasIndex(x => x.RoleId);
        b.HasIndex(x => x.Status);
        b.HasOne(x => x.Role).WithMany(x => x.Accounts).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.LastLoginAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
    }
}
