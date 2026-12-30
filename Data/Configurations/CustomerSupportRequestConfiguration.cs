using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class CustomerSupportRequestConfiguration : IEntityTypeConfiguration<CustomerSupportRequest>
{
    public void Configure(EntityTypeBuilder<CustomerSupportRequest> b)
    {
        b.ToTable("CustomerSupportRequests");
        b.HasKey(x => new { x.Issuer, x.Subject, x.RequestId });
        b.Property(x => x.Issuer).HasMaxLength(256).UseCollation("C");
        b.Property(x => x.Subject).HasMaxLength(256).UseCollation("C");
        b.Property(x => x.Category).HasMaxLength(20).IsRequired();
        b.Property(x => x.Message).HasMaxLength(1000).IsRequired();
        b.HasIndex(x => new { x.Issuer, x.Subject, x.CreatedAt });
    }
}
