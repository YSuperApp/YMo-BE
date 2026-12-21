using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class DriverAccountConfiguration : IEntityTypeConfiguration<DriverAccount>
{
    public void Configure(EntityTypeBuilder<DriverAccount> b)
    {
        b.ToTable("DriverAccounts", t => t.HasCheckConstraint("CK_DriverAccounts_NormalizedEmail", "\"Username\" = lower(btrim(\"Username\")) AND position('@' in \"Username\") > 1"));
        b.HasKey(x => x.Id);
        b.Property(x => x.Username).HasMaxLength(100).IsRequired();
        b.HasIndex(x => x.Username).IsUnique();
        b.Property(x => x.PasswordHash).HasColumnType("text").IsRequired();
        b.Property(x => x.LastLoginAt).HasColumnType("timestamp with time zone");
        b.Property(x => x.LastLoginDevice).Jsonb();
        b.HasOne(x => x.Profile).WithOne(x => x.Account).HasForeignKey<DriverProfile>(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }
}
