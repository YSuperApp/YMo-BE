using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class AdminProfileConfiguration : IEntityTypeConfiguration<AdminProfile>
{
    public void Configure(EntityTypeBuilder<AdminProfile> b)
    {
        b.ToTable("AdminProfiles", t => {
            t.HasCheckConstraint("CK_AdminProfiles_Required", "length(btrim(\"EmployeeCode\")) > 0 AND length(btrim(\"FullName\")) > 0");
            t.HasCheckConstraint("CK_AdminProfiles_Gender", "\"Gender\" IS NULL OR \"Gender\" BETWEEN 0 AND 3");
            t.HasCheckConstraint("CK_AdminProfiles_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
        });
        b.HasKey(x => x.AdminAccountId);
        b.Property(x => x.AdminAccountId).ValueGeneratedNever();
        b.HasOne(x => x.Account).WithOne(x => x.Profile).HasForeignKey<AdminProfile>(x => x.AdminAccountId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.EmployeeCode).HasMaxLength(30).IsRequired();
        b.HasIndex(x => x.EmployeeCode).IsUnique();
        b.Property(x => x.FullName).HasMaxLength(150).IsRequired();
        b.Property(x => x.AvatarUrl).HasColumnType("text");
        b.Property(x => x.PhoneNumber).HasMaxLength(20);
        b.Property(x => x.DateOfBirth).HasColumnType("date");
        b.Property(x => x.Gender).HasConversion<short>();
        b.Property(x => x.Address).HasColumnType("text");
        b.Property(x => x.JoinedAt).HasColumnType("date");
        b.Property(x => x.CreatedAt).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
        b.Property(x => x.UpdatedAt).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
    }
}
