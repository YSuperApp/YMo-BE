using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Dispatch;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class SystemWalletConfiguration : IEntityTypeConfiguration<SystemWallet>
{
    public void Configure(EntityTypeBuilder<SystemWallet> b)
    {
        b.ToTable("SystemWallet", t => {
            t.HasCheckConstraint("CK_SystemWallet_Code", "\"Code\" = 'SYSTEM_VND'");
            t.HasCheckConstraint("CK_SystemWallet_Balances", "\"Balance\" >= 0 AND \"TripHeldBalance\" >= 0");
            t.HasCheckConstraint("CK_SystemWallet_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
        });
        b.HasKey(x => x.Id); b.HasIndex(x => x.Code).IsUnique();
        b.Property(x => x.Code).HasMaxLength(30);
        b.Property(x => x.Balance).HasPrecision(18, 0).HasDefaultValue(0m);
        b.Property(x => x.TripHeldBalance).HasPrecision(18, 0).HasDefaultValue(0m);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
        b.HasData(new SystemWallet {Id = SystemWallet.MainId, CreatedAt = DateTimeOffset.Parse("2026-12-31T00:00:00Z"), UpdatedAt = DateTimeOffset.Parse("2026-12-31T00:00:00Z")});
    }
}

public sealed class TripPaymentConfiguration : IEntityTypeConfiguration<TripPayment>
{
    public void Configure(EntityTypeBuilder<TripPayment> b)
    {
        b.ToTable("TripPayment", t => {
            t.HasCheckConstraint("CK_TripPayment_Values", "\"Amount\" > 0 AND \"PaymentStatus\" BETWEEN 0 AND 3 AND \"FundsStatus\" BETWEEN 0 AND 4 AND length(btrim(\"Provider\")) > 0 AND length(btrim(\"OrderCode\")) > 0");
            t.HasCheckConstraint("CK_TripPayment_Funds", "(\"PaymentStatus\" = 1 AND \"PaidAt\" IS NOT NULL AND \"FundsStatus\" BETWEEN 1 AND 4) OR (\"PaymentStatus\" <> 1 AND \"PaidAt\" IS NULL AND \"FundsStatus\" = 0)");
            t.HasCheckConstraint("CK_TripPayment_Closure", "(\"FundsStatus\" = 2) = (\"SettledAt\" IS NOT NULL) AND (\"FundsStatus\" = 4) = (\"RefundedAt\" IS NOT NULL) AND (\"FundsStatus\" <> 4 OR length(btrim(coalesce(\"RefundReference\", ''))) > 0)");
            t.HasCheckConstraint("CK_TripPayment_Times", "\"UpdatedAt\" >= \"CreatedAt\" AND (\"PaidAt\" IS NULL OR \"PaidAt\" >= \"CreatedAt\") AND (\"SettledAt\" IS NULL OR \"SettledAt\" >= \"PaidAt\") AND (\"RefundedAt\" IS NULL OR \"RefundedAt\" >= \"PaidAt\")");
        });
        b.HasKey(x => x.Id); b.HasAlternateKey(x => new {x.Id, x.TripId});
        b.HasOne<DispatchTrip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Amount).HasPrecision(18, 0);
        b.Property(x => x.Provider).HasMaxLength(40); b.Property(x => x.OrderCode).HasMaxLength(150);
        b.Property(x => x.ProviderTransactionId).HasMaxLength(200); b.Property(x => x.RefundReference).HasMaxLength(200);
        b.HasIndex(x => new {x.Provider, x.OrderCode}).IsUnique();
        b.HasIndex(x => new {x.Provider, x.ProviderTransactionId}).IsUnique().HasFilter("\"ProviderTransactionId\" IS NOT NULL");
        b.HasIndex(x => x.TripId).IsUnique().HasFilter("\"PaymentStatus\" = 1");
        b.HasIndex(x => new {x.FundsStatus, x.CreatedAt});
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()"); b.Property(x => x.UpdatedAt).HasDefaultValueSql("now()");
    }
}

public sealed class SystemWalletTransactionConfiguration : IEntityTypeConfiguration<SystemWalletTransaction>
{
    public void Configure(EntityTypeBuilder<SystemWalletTransaction> b)
    {
        b.ToTable("SystemWalletTransaction", t => {
            t.HasCheckConstraint("CK_SystemWalletTransaction_Values", "\"Type\" BETWEEN 1 AND 5 AND \"BalanceAfter\" >= 0 AND \"TripHeldBalanceAfter\" >= 0 AND (\"BalanceChange\" <> 0 OR \"TripHeldChange\" <> 0)");
            t.HasCheckConstraint("CK_SystemWalletTransaction_Required", "length(btrim(\"IdempotencyKey\")) > 0 AND length(btrim(\"Description\")) > 0");
            t.HasCheckConstraint("CK_SystemWalletTransaction_Type", "(\"Type\" = 1 AND \"BalanceChange\" = 0 AND \"TripHeldChange\" > 0 AND \"TripPaymentId\" IS NOT NULL AND \"DriverWalletTransactionId\" IS NULL AND \"ReversalOfId\" IS NULL) OR (\"Type\" = 2 AND \"BalanceChange\" = 0 AND \"TripHeldChange\" < 0 AND \"TripPaymentId\" IS NOT NULL AND \"DriverWalletTransactionId\" IS NOT NULL AND \"ReversalOfId\" IS NULL) OR (\"Type\" = 3 AND \"BalanceChange\" > 0 AND \"TripHeldChange\" = 0 AND \"DriverWalletTransactionId\" IS NOT NULL AND \"ReversalOfId\" IS NULL) OR (\"Type\" = 4 AND \"BalanceChange\" = 0 AND \"TripHeldChange\" < 0 AND \"TripPaymentId\" IS NOT NULL AND \"DriverWalletTransactionId\" IS NULL AND \"ReversalOfId\" IS NULL) OR (\"Type\" = 5 AND \"ReversalOfId\" IS NOT NULL)");
        });
        b.HasKey(x => x.Id); b.Property(x => x.Sequence).UseIdentityByDefaultColumn();
        b.HasIndex(x => x.Sequence).IsUnique(); b.HasIndex(x => x.IdempotencyKey).IsUnique();
        b.HasIndex(x => x.DriverWalletTransactionId).IsUnique().HasFilter("\"DriverWalletTransactionId\" IS NOT NULL");
        b.HasIndex(x => x.ReversalOfId).IsUnique().HasFilter("\"ReversalOfId\" IS NOT NULL");
        b.HasIndex(x => new {x.TripId, x.Type}).IsUnique().HasFilter("\"Type\" = 3");
        b.HasIndex(x => new {x.WalletId, x.Sequence}); b.HasIndex(x => new {x.Type, x.Sequence});
        b.HasOne<SystemWallet>().WithMany().HasForeignKey(x => x.WalletId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DispatchTrip>().WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<TripPayment>().WithMany().HasForeignKey(x => new {x.TripPaymentId, x.TripId}).HasPrincipalKey(x => new {x.Id, x.TripId}).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DriverWalletTransaction>().WithMany().HasForeignKey(x => x.DriverWalletTransactionId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<SystemWalletTransaction>().WithMany().HasForeignKey(x => x.ReversalOfId).OnDelete(DeleteBehavior.Restrict);
        foreach (var name in new[] {nameof(SystemWalletTransaction.BalanceChange), nameof(SystemWalletTransaction.TripHeldChange), nameof(SystemWalletTransaction.BalanceAfter), nameof(SystemWalletTransaction.TripHeldBalanceAfter)}) b.Property<decimal>(name).HasPrecision(18, 0);
        b.Property(x => x.IdempotencyKey).HasMaxLength(150); b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.CreatedAt).HasDefaultValueSql("now()");
    }
}
