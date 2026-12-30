using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformFeePolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "PlatformFeePolicyId",
                table: "TripFare",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlatformFeePolicies",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RatePercent = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    Note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedByAdminId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformFeePolicies", x => x.Id);
                    table.CheckConstraint("CK_PlatformFeePolicies_Rate", "\"RatePercent\" BETWEEN 0 AND 100");
                    table.ForeignKey(
                        name: "FK_PlatformFeePolicies_AdminAccounts_CreatedByAdminId",
                        column: x => x.CreatedByAdminId,
                        principalTable: "AdminAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TripFare_PlatformFeePolicyId",
                table: "TripFare",
                column: "PlatformFeePolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformFeePolicies_CreatedByAdminId",
                table: "PlatformFeePolicies",
                column: "CreatedByAdminId");

            migrationBuilder.AddForeignKey(
                name: "FK_TripFare_PlatformFeePolicies_PlatformFeePolicyId",
                table: "TripFare",
                column: "PlatformFeePolicyId",
                principalTable: "PlatformFeePolicies",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.Sql("""
                INSERT INTO "PlatformFeePolicies" ("RatePercent","Note","CreatedAt") VALUES (25,'Khởi tạo từ mức phí hiện tại',now());
                UPDATE "TripFare" SET "CommissionRate" = 25 WHERE "CommissionRate" IS NULL AND "CommissionAmount" IS NULL;
                CREATE FUNCTION ymo_platform_fee_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN RAISE EXCEPTION 'Platform fee policy history is append-only.' USING ERRCODE = '23514'; END $$;
                CREATE TRIGGER "TR_PlatformFeePolicies_AppendOnly" BEFORE UPDATE OR DELETE ON "PlatformFeePolicies"
                    FOR EACH ROW EXECUTE FUNCTION ymo_platform_fee_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TripFare_PlatformFeePolicies_PlatformFeePolicyId",
                table: "TripFare");

            migrationBuilder.DropTable(
                name: "PlatformFeePolicies");
            migrationBuilder.Sql("DROP FUNCTION ymo_platform_fee_append_only();");

            migrationBuilder.DropIndex(
                name: "IX_TripFare_PlatformFeePolicyId",
                table: "TripFare");

            migrationBuilder.DropColumn(
                name: "PlatformFeePolicyId",
                table: "TripFare");
        }
    }
}
