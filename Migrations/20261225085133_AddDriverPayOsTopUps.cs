using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverPayOsTopUps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverWalletTransaction_Reference",
                table: "DriverWalletTransaction");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverWalletTransaction_Values",
                table: "DriverWalletTransaction");

            migrationBuilder.CreateSequence(
                name: "DriverTopUpOrderCodeSequence",
                startValue: 1000000000000L,
                maxValue: 9007199254740991L);

            migrationBuilder.AddColumn<Guid>(
                name: "TopUpId",
                table: "DriverWalletTransaction",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DriverWalletTopUp",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrderCode = table.Column<long>(type: "bigint", nullable: false, defaultValueSql: "nextval('\"DriverTopUpOrderCodeSequence\"')"),
                    Amount = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    PaymentLinkId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CheckoutUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PaidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverWalletTopUp", x => x.Id);
                    table.UniqueConstraint("AK_DriverWalletTopUp_Id_DriverId", x => new { x.Id, x.DriverId });
                    table.CheckConstraint("CK_DriverWalletTopUp_Amount", "\"Amount\" BETWEEN 2000 AND 999999999 AND \"OrderCode\" BETWEEN 1000000000000 AND 9007199254740991");
                    table.CheckConstraint("CK_DriverWalletTopUp_Status", "(\"Status\" = 'Paid' AND \"PaidAt\" IS NOT NULL) OR (\"Status\" IN ('Pending','Cancelled','Expired') AND \"PaidAt\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_DriverWalletTopUp_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTransaction_TopUpId",
                table: "DriverWalletTransaction",
                column: "TopUpId",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverWalletTransaction_Reference",
                table: "DriverWalletTransaction",
                sql: "(\"TopUpId\" IS NULL AND ((\"Type\" IN (3,4,5) AND \"WithdrawalId\" IS NOT NULL AND \"TripId\" IS NULL) OR (\"Type\" IN (1,2) AND \"WithdrawalId\" IS NULL AND (\"Type\" <> 1 OR \"TripId\" IS NOT NULL)))) OR (\"Type\" = 6 AND \"TopUpId\" IS NOT NULL AND \"TripId\" IS NULL AND \"WithdrawalId\" IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverWalletTransaction_Values",
                table: "DriverWalletTransaction",
                sql: "\"Type\" BETWEEN 1 AND 6 AND \"Amount\" > 0 AND \"HeldBalanceAfter\" >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTopUp_DriverId_CreatedAt",
                table: "DriverWalletTopUp",
                columns: new[] { "DriverId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTopUp_DriverId_RequestId",
                table: "DriverWalletTopUp",
                columns: new[] { "DriverId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTopUp_OrderCode",
                table: "DriverWalletTopUp",
                column: "OrderCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTopUp_PaymentLinkId",
                table: "DriverWalletTopUp",
                column: "PaymentLinkId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DriverWalletTransaction_DriverWalletTopUp_TopUpId",
                table: "DriverWalletTransaction",
                column: "TopUpId",
                principalTable: "DriverWalletTopUp",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT 1 FROM \"DriverWalletTopUp\") THEN RAISE EXCEPTION 'Cannot downgrade while wallet top-up records exist; preserve payment audit history.'; END IF; END $$;");
            migrationBuilder.DropForeignKey(
                name: "FK_DriverWalletTransaction_DriverWalletTopUp_TopUpId",
                table: "DriverWalletTransaction");

            migrationBuilder.DropTable(
                name: "DriverWalletTopUp");

            migrationBuilder.DropIndex(
                name: "IX_DriverWalletTransaction_TopUpId",
                table: "DriverWalletTransaction");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverWalletTransaction_Reference",
                table: "DriverWalletTransaction");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverWalletTransaction_Values",
                table: "DriverWalletTransaction");

            migrationBuilder.DropColumn(
                name: "TopUpId",
                table: "DriverWalletTransaction");

            migrationBuilder.DropSequence(
                name: "DriverTopUpOrderCodeSequence");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverWalletTransaction_Reference",
                table: "DriverWalletTransaction",
                sql: "(\"Type\" IN (3,4,5) AND \"WithdrawalId\" IS NOT NULL AND \"TripId\" IS NULL) OR (\"Type\" IN (1,2) AND \"WithdrawalId\" IS NULL AND (\"Type\" <> 1 OR \"TripId\" IS NOT NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverWalletTransaction_Values",
                table: "DriverWalletTransaction",
                sql: "\"Type\" BETWEEN 1 AND 5 AND \"Amount\" > 0 AND \"HeldBalanceAfter\" >= 0");
        }
    }
}
