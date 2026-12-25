using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Dispatch;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class DriverWalletConfiguration : IEntityTypeConfiguration<DriverWallet>
{
    public void Configure(EntityTypeBuilder<DriverWallet> b)
    {
        b.ToTable("DriverWallet", t => {
            t.HasCheckConstraint("CK_DriverWallet_Balances", "\"HeldBalance\" >= 0");
            t.HasCheckConstraint("CK_DriverWallet_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new {x.Id, x.DriverId});
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.HasIndex(x => x.DriverId).IsUnique();
        b.HasOne<DriverProfile>().WithOne().HasForeignKey<DriverWallet>(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Balance).HasPrecision(18, 0).HasDefaultValue(0m);
        b.Property(x => x.HeldBalance).HasPrecision(18, 0).HasDefaultValue(0m);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
    }
}

public sealed class DriverWithdrawalConfiguration : IEntityTypeConfiguration<DriverWithdrawal>
{
    public void Configure(EntityTypeBuilder<DriverWithdrawal> b)
    {
        b.ToTable("DriverWithdrawal", t => {
            t.HasCheckConstraint("CK_DriverWithdrawal_Values", "\"Amount\" > 0 AND \"Status\" BETWEEN 0 AND 4");
            t.HasCheckConstraint("CK_DriverWithdrawal_Times", "\"UpdatedAt\" >= \"CreatedAt\" AND (\"CompletedAt\" IS NULL OR \"CompletedAt\" >= \"CreatedAt\")");
            t.HasCheckConstraint("CK_DriverWithdrawal_Evidence", "(\"Status\" = 2 AND \"CompletedAt\" IS NOT NULL AND \"TransferImageUrl\" IS NOT NULL AND length(btrim(\"TransferImageUrl\")) > 0) OR (\"Status\" <> 2 AND \"CompletedAt\" IS NULL)");
            t.HasCheckConstraint("CK_DriverWithdrawal_Rejection", "\"Status\" <> 3 OR (\"Note\" IS NOT NULL AND length(btrim(\"Note\")) > 0)");
        });
        b.HasKey(x => x.Id);
        b.HasAlternateKey(x => new {x.Id, x.WalletId});
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.HasOne<DriverWallet>().WithMany().HasForeignKey(x => new {x.WalletId, x.DriverId})
            .HasPrincipalKey(x => new {x.Id, x.DriverId}).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverProfile>().WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new {x.DriverId, x.Status, x.CreatedAt});
        b.Property(x => x.Amount).HasPrecision(18, 0);
        b.Property(x => x.Status).HasDefaultValue(DriverWithdrawalStatus.Pending);
        b.Property(x => x.TransferReference).HasMaxLength(150);
        b.Property(x => x.TransferImageUrl).HasMaxLength(2048);
        b.Property(x => x.Note).HasMaxLength(1000);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
    }
}

public sealed class DriverWalletTransactionConfiguration : IEntityTypeConfiguration<DriverWalletTransaction>
{
    public void Configure(EntityTypeBuilder<DriverWalletTransaction> b)
    {
        b.ToTable("DriverWalletTransaction", t => {
            t.HasCheckConstraint("CK_DriverWalletTransaction_Values", "\"Type\" BETWEEN 1 AND 6 AND \"Amount\" > 0 AND \"HeldBalanceAfter\" >= 0");
            t.HasCheckConstraint("CK_DriverWalletTransaction_Required", "length(btrim(\"IdempotencyKey\")) > 0 AND length(btrim(\"Description\")) > 0");
            t.HasCheckConstraint("CK_DriverWalletTransaction_Reference", "(\"TopUpId\" IS NULL AND ((\"Type\" IN (3,4,5) AND \"WithdrawalId\" IS NOT NULL AND \"TripId\" IS NULL) OR (\"Type\" IN (1,2) AND \"WithdrawalId\" IS NULL AND (\"Type\" <> 1 OR \"TripId\" IS NOT NULL)))) OR (\"Type\" = 6 AND \"TopUpId\" IS NOT NULL AND \"TripId\" IS NULL AND \"WithdrawalId\" IS NULL)");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).HasDefaultValueSql("gen_random_uuid()");
        b.Property(x => x.Sequence).UseIdentityByDefaultColumn();
        b.HasIndex(x => x.Sequence).IsUnique();
        b.HasOne<DriverWallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverWithdrawal>().WithMany().HasForeignKey(x => new {x.WithdrawalId, x.WalletId})
            .HasPrincipalKey(x => new {x.Id, x.WalletId}).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DispatchTrip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.IdempotencyKey).IsUnique();
        b.HasOne<DriverWalletTopUp>().WithMany().HasForeignKey(x => x.TopUpId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.TopUpId).IsUnique();
        b.HasIndex(x => new {x.WalletId, x.CreatedAt, x.Id}).IsDescending(false, true, true);
        b.Property(x => x.Amount).HasPrecision(18, 0);
        b.Property(x => x.BalanceAfter).HasPrecision(18, 0);
        b.Property(x => x.HeldBalanceAfter).HasPrecision(18, 0);
        b.Property(x => x.IdempotencyKey).HasMaxLength(150).IsRequired();
        b.Property(x => x.Description).HasMaxLength(500).IsRequired();
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
    }
}
