using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class DriverWalletTopUpConfiguration : IEntityTypeConfiguration<DriverWalletTopUp>
{
    public void Configure(EntityTypeBuilder<DriverWalletTopUp> b)
    {
        b.ToTable("DriverWalletTopUp", t => {
            t.HasCheckConstraint("CK_DriverWalletTopUp_Amount", "\"Amount\" BETWEEN 2000 AND 999999999 AND \"OrderCode\" BETWEEN 1000000000000 AND 9007199254740991");
            t.HasCheckConstraint("CK_DriverWalletTopUp_Status", "(\"Status\" = 'Paid' AND \"PaidAt\" IS NOT NULL) OR (\"Status\" IN ('Pending','Cancelled','Expired') AND \"PaidAt\" IS NULL)");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new {x.Id, x.DriverId});
        b.HasIndex(x => new {x.DriverId, x.RequestId}).IsUnique();
        b.HasIndex(x => x.OrderCode).IsUnique();
        b.HasIndex(x => new {x.DriverId, x.CreatedAt});
        b.Property(x => x.OrderCode).HasDefaultValueSql("nextval('\"DriverTopUpOrderCodeSequence\"')");
        b.Property(x => x.Status).HasMaxLength(16);
        b.HasOne<DriverProfile>().WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
    }
}
