using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class PlatformFeePolicyConfiguration : IEntityTypeConfiguration<PlatformFeePolicy>
{
    public void Configure(EntityTypeBuilder<PlatformFeePolicy> b)
    {
        b.ToTable("PlatformFeePolicies",t=>t.HasCheckConstraint("CK_PlatformFeePolicies_Rate","\"RatePercent\" BETWEEN 0 AND 100"));
        b.HasKey(x=>x.Id);b.Property(x=>x.Id).UseIdentityByDefaultColumn();
        b.Property(x=>x.RatePercent).HasPrecision(5,2);
        b.Property(x=>x.Note).HasMaxLength(500).IsRequired();
        b.HasOne(x=>x.CreatedByAdmin).WithMany().HasForeignKey(x=>x.CreatedByAdminId).OnDelete(DeleteBehavior.Restrict);
    }
}
