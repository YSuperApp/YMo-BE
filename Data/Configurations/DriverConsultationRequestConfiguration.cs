using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class DriverConsultationRequestConfiguration : IEntityTypeConfiguration<DriverConsultationRequest>
{
    public void Configure(EntityTypeBuilder<DriverConsultationRequest> b)
    {
        b.ToTable("DriverConsultationRequests", t => {
            t.HasCheckConstraint("CK_DriverConsultation_State", "(\"Status\" = 'New' AND \"HandledByAdminId\" IS NULL AND \"ConsultedAt\" IS NULL) OR (\"Status\" = 'InProgress' AND \"HandledByAdminId\" IS NOT NULL AND \"ConsultedAt\" IS NULL) OR (\"Status\" = 'Completed' AND \"HandledByAdminId\" IS NOT NULL AND \"ConsultedAt\" IS NOT NULL)");
            t.HasCheckConstraint("CK_DriverConsultation_Input", "length(btrim(\"FullName\")) BETWEEN 2 AND 100 AND \"PhoneNumber\" ~ '^0[35789][0-9]{8}$' AND \"AreaCode\" IN ('hcm','hanoi','danang','other') AND \"VehicleType\" IN ('bike','car')");
            t.HasCheckConstraint("CK_DriverConsultation_Times", "\"UpdatedAt\" >= \"CreatedAt\" AND (\"ConsultedAt\" IS NULL OR \"ConsultedAt\" >= \"CreatedAt\")");
        });
        b.HasKey(x => x.Id); b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.FullName).HasMaxLength(100).IsRequired();
        b.Property(x => x.PhoneNumber).HasMaxLength(16).IsRequired();
        b.Property(x => x.AreaCode).HasMaxLength(20).IsRequired();
        b.Property(x => x.VehicleType).HasMaxLength(10).IsRequired();
        b.Property(x => x.Status).HasMaxLength(20).IsRequired();
        b.Property(x => x.Note).HasMaxLength(2000).IsRequired();
        b.HasOne(x => x.HandledByAdmin).WithMany().HasForeignKey(x => x.HandledByAdminId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.Status, x.CreatedAt, x.Id });
        b.HasIndex(x => new { x.CreatedAt, x.Id });
        b.HasIndex(x => x.PhoneNumber);
    }
}
