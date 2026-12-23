using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class DriverBankConfiguration : IEntityTypeConfiguration<DriverBank>
{
    public void Configure(EntityTypeBuilder<DriverBank> b)
    {
        b.ToTable("DriverBank", table => {
            table.HasCheckConstraint("CK_DriverBank_Required", "length(btrim(\"BankCode\")) > 0 AND length(btrim(\"BankName\")) > 0 AND length(btrim(\"AccountNumber\")) > 0 AND length(btrim(\"AccountHolderName\")) > 0");
            table.HasCheckConstraint("CK_DriverBank_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.HasIndex(x => x.DriverId).IsUnique();
        b.HasOne<DriverProfile>().WithOne().HasForeignKey<DriverBank>(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.BankCode).HasMaxLength(20).IsRequired();
        b.Property(x => x.BankName).HasMaxLength(150).IsRequired();
        b.Property(x => x.AccountNumber).HasMaxLength(50).IsRequired();
        b.Property(x => x.AccountHolderName).HasMaxLength(150).IsRequired();
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
    }
}
