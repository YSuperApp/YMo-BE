using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using YMo_BE.Data;
namespace YMo_BE.Migrations;

// Operational SQL-owned outbox; no existing table, data, seed or role change.
[DbContext(typeof(AppDbContext))]
[Migration("20261231091000_HostNotificationOutbox")]
public sealed class HostNotificationOutbox : Migration
{
    protected override void Up(MigrationBuilder b)
    {
        b.CreateTable(name:"HostNotificationOutbox",schema:"public",columns:t=>new {
            EventId=t.Column<Guid>(type:"uuid",nullable:false),
            Subject=t.Column<Guid>(type:"uuid",nullable:false),
            OccurredAt=t.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:false),
            Attempts=t.Column<int>(type:"integer",nullable:false),
            NextAttemptAt=t.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:false),
            LeaseId=t.Column<Guid>(type:"uuid",nullable:true),
            LeaseUntil=t.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:true),
            DeliveredAt=t.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:true),
            DeadAt=t.Column<DateTimeOffset>(type:"timestamp with time zone",nullable:true)
        },constraints:t=>t.PrimaryKey("PK_HostNotificationOutbox",x=>x.EventId));
        b.CreateIndex(name:"IX_HostNotificationOutbox_Next",schema:"public",table:"HostNotificationOutbox",column:"NextAttemptAt");
    }
    protected override void Down(MigrationBuilder b)=>b.DropTable(name:"HostNotificationOutbox",schema:"public");
}
