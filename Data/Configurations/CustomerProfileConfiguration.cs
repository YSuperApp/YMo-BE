using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class CustomerProfileConfiguration : IEntityTypeConfiguration<CustomerProfile>
{
    public void Configure(EntityTypeBuilder<CustomerProfile> b)
    {
        b.ToTable("CustomerProfiles");
        b.HasKey(x => new { x.Issuer, x.Subject });
        b.Property(x => x.Issuer).HasMaxLength(256).UseCollation("C");
        b.Property(x => x.Subject).HasMaxLength(256).UseCollation("C");
        b.Property(x => x.DisplayName).HasMaxLength(80).IsRequired();
    }
}
