using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using YMo_BE.Entities;

namespace YMo_BE.Data.Configurations;

public sealed class ServiceRequestConfiguration : IEntityTypeConfiguration<ServiceRequest>
{
    public void Configure(EntityTypeBuilder<ServiceRequest> b)
    {
        b.ToTable("ServiceRequests",t=>{
            t.HasCheckConstraint("CK_ServiceRequests_Type","\"RequestType\" IN ('support','complaint')");
            t.HasCheckConstraint("CK_ServiceRequests_Sender","(\"SenderType\"='customer' AND length(btrim(\"CustomerIssuer\"))>0 AND length(btrim(\"CustomerSubject\"))>0 AND \"CustomerIssuer\" IS NOT NULL AND \"CustomerSubject\" IS NOT NULL AND \"DriverId\" IS NULL) OR (\"SenderType\"='driver' AND \"DriverId\" IS NOT NULL AND \"CustomerIssuer\" IS NULL AND \"CustomerSubject\" IS NULL)");
            t.HasCheckConstraint("CK_ServiceRequests_Content","length(btrim(\"Content\")) BETWEEN 5 AND 1000 AND length(btrim(\"Topic\"))>0");
            t.HasCheckConstraint("CK_ServiceRequests_Attachments","CASE WHEN jsonb_typeof(\"Attachments\")='array' THEN jsonb_array_length(\"Attachments\")<=3 ELSE false END");
            t.HasCheckConstraint("CK_ServiceRequests_State","(\"Status\"='pending' AND \"AssignedAdminId\" IS NULL AND \"ResolvedAt\" IS NULL) OR (\"Status\"='processing' AND \"AssignedAdminId\" IS NOT NULL AND \"ResolvedAt\" IS NULL) OR (\"Status\" IN ('resolved','rejected') AND \"AssignedAdminId\" IS NOT NULL AND \"ResolvedAt\" IS NOT NULL AND length(btrim(\"Resolution\"))>0)");
            t.HasCheckConstraint("CK_ServiceRequests_Version","\"Version\">0 AND \"UpdatedAt\">=\"CreatedAt\" AND (\"ResolvedAt\" IS NULL OR \"ResolvedAt\">=\"CreatedAt\")");
        });
        b.HasKey(x=>x.Id);
        b.Property(x=>x.RequestType).HasMaxLength(20).IsRequired();
        b.Property(x=>x.SenderType).HasMaxLength(20).IsRequired();
        b.Property(x=>x.CustomerIssuer).HasMaxLength(256).UseCollation("C");
        b.Property(x=>x.CustomerSubject).HasMaxLength(256).UseCollation("C");
        b.Property(x=>x.Topic).HasMaxLength(50).IsRequired();
        b.Property(x=>x.Content).HasMaxLength(1000).IsRequired();
        b.Property(x=>x.Attachments).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
        b.Property(x=>x.Status).HasMaxLength(20).IsRequired();
        b.Property(x=>x.Resolution).HasMaxLength(2000).IsRequired();
        b.Property(x=>x.Version).IsConcurrencyToken();
        b.HasOne(x=>x.Driver).WithMany().HasForeignKey(x=>x.DriverId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x=>x.Trip).WithMany().HasForeignKey(x=>x.TripId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x=>x.AssignedAdmin).WithMany().HasForeignKey(x=>x.AssignedAdminId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x=>new{x.RequestType,x.Status,x.CreatedAt});
        b.HasIndex(x=>new{x.SenderType,x.DriverId,x.CreatedAt});
        b.HasIndex(x=>new{x.CustomerIssuer,x.CustomerSubject,x.CreatedAt});
    }
}
