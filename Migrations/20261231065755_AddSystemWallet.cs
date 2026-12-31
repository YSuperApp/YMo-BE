using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddSystemWallet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SystemWallet",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Balance = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false, defaultValue: 0m),
                    TripHeldBalance = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false, defaultValue: 0m),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SystemWallet", x => x.Id);
                    table.CheckConstraint("CK_SystemWallet_Balances", "\"Balance\" >= 0 AND \"TripHeldBalance\" >= 0");
                    table.CheckConstraint("CK_SystemWallet_Code", "\"Code\" = 'SYSTEM_VND'");
                    table.CheckConstraint("CK_SystemWallet_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
                });

            migrationBuilder.CreateTable(
                name: "TripPayment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    Provider = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    OrderCode = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    ProviderTransactionId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PaymentStatus = table.Column<int>(type: "integer", nullable: false),
                    FundsStatus = table.Column<int>(type: "integer", nullable: false),
                    RefundReference = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PaidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SettledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RefundedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripPayment", x => x.Id);
                    table.UniqueConstraint("AK_TripPayment_Id_TripId", x => new { x.Id, x.TripId });
                    table.CheckConstraint("CK_TripPayment_Closure", "(\"FundsStatus\" = 2) = (\"SettledAt\" IS NOT NULL) AND (\"FundsStatus\" = 4) = (\"RefundedAt\" IS NOT NULL) AND (\"FundsStatus\" <> 4 OR length(btrim(coalesce(\"RefundReference\", ''))) > 0)");
                    table.CheckConstraint("CK_TripPayment_Funds", "(\"PaymentStatus\" = 1 AND \"PaidAt\" IS NOT NULL AND \"FundsStatus\" BETWEEN 1 AND 4) OR (\"PaymentStatus\" <> 1 AND \"PaidAt\" IS NULL AND \"FundsStatus\" = 0)");
                    table.CheckConstraint("CK_TripPayment_Times", "\"UpdatedAt\" >= \"CreatedAt\" AND (\"PaidAt\" IS NULL OR \"PaidAt\" >= \"CreatedAt\") AND (\"SettledAt\" IS NULL OR \"SettledAt\" >= \"PaidAt\") AND (\"RefundedAt\" IS NULL OR \"RefundedAt\" >= \"PaidAt\")");
                    table.CheckConstraint("CK_TripPayment_Values", "\"Amount\" > 0 AND \"PaymentStatus\" BETWEEN 0 AND 3 AND \"FundsStatus\" BETWEEN 0 AND 4 AND length(btrim(\"Provider\")) > 0 AND length(btrim(\"OrderCode\")) > 0");
                    table.ForeignKey(
                        name: "FK_TripPayment_DispatchTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DispatchTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SystemWalletTransaction",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    WalletId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    BalanceChange = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    TripHeldChange = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    TripHeldBalanceAfter = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    TripPaymentId = table.Column<Guid>(type: "uuid", nullable: true),
                    DriverWalletTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReversalOfId = table.Column<Guid>(type: "uuid", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SystemWalletTransaction", x => x.Id);
                    table.CheckConstraint("CK_SystemWalletTransaction_Required", "length(btrim(\"IdempotencyKey\")) > 0 AND length(btrim(\"Description\")) > 0");
                    table.CheckConstraint("CK_SystemWalletTransaction_Type", "(\"Type\" = 1 AND \"BalanceChange\" = 0 AND \"TripHeldChange\" > 0 AND \"TripPaymentId\" IS NOT NULL AND \"DriverWalletTransactionId\" IS NULL AND \"ReversalOfId\" IS NULL) OR (\"Type\" = 2 AND \"BalanceChange\" = 0 AND \"TripHeldChange\" < 0 AND \"TripPaymentId\" IS NOT NULL AND \"DriverWalletTransactionId\" IS NOT NULL AND \"ReversalOfId\" IS NULL) OR (\"Type\" = 3 AND \"BalanceChange\" > 0 AND \"TripHeldChange\" = 0 AND \"DriverWalletTransactionId\" IS NOT NULL AND \"ReversalOfId\" IS NULL) OR (\"Type\" = 4 AND \"BalanceChange\" = 0 AND \"TripHeldChange\" < 0 AND \"TripPaymentId\" IS NOT NULL AND \"DriverWalletTransactionId\" IS NULL AND \"ReversalOfId\" IS NULL) OR (\"Type\" = 5 AND \"ReversalOfId\" IS NOT NULL)");
                    table.CheckConstraint("CK_SystemWalletTransaction_Values", "\"Type\" BETWEEN 1 AND 5 AND \"BalanceAfter\" >= 0 AND \"TripHeldBalanceAfter\" >= 0 AND (\"BalanceChange\" <> 0 OR \"TripHeldChange\" <> 0)");
                    table.ForeignKey(
                        name: "FK_SystemWalletTransaction_DispatchTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DispatchTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SystemWalletTransaction_DriverWalletTransaction_DriverWalle~",
                        column: x => x.DriverWalletTransactionId,
                        principalTable: "DriverWalletTransaction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SystemWalletTransaction_SystemWalletTransaction_ReversalOfId",
                        column: x => x.ReversalOfId,
                        principalTable: "SystemWalletTransaction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SystemWalletTransaction_SystemWallet_WalletId",
                        column: x => x.WalletId,
                        principalTable: "SystemWallet",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SystemWalletTransaction_TripPayment_TripPaymentId_TripId",
                        columns: x => new { x.TripPaymentId, x.TripId },
                        principalTable: "TripPayment",
                        principalColumns: new[] { "Id", "TripId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "SystemWallet",
                columns: new[] { "Id", "Code", "CreatedAt", "UpdatedAt" },
                values: new object[] { new Guid("aa000000-0000-0000-0000-000000000001"), "SYSTEM_VND", new DateTimeOffset(new DateTime(2026, 12, 31, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), new DateTimeOffset(new DateTime(2026, 12, 31, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });

            migrationBuilder.CreateIndex(
                name: "IX_SystemWallet_Code",
                table: "SystemWallet",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SystemWalletTransaction_DriverWalletTransactionId",
                table: "SystemWalletTransaction",
                column: "DriverWalletTransactionId",
                unique: true,
                filter: "\"DriverWalletTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SystemWalletTransaction_IdempotencyKey",
                table: "SystemWalletTransaction",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SystemWalletTransaction_ReversalOfId",
                table: "SystemWalletTransaction",
                column: "ReversalOfId",
                unique: true,
                filter: "\"ReversalOfId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SystemWalletTransaction_Sequence",
                table: "SystemWalletTransaction",
                column: "Sequence",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SystemWalletTransaction_TripId_Type",
                table: "SystemWalletTransaction",
                columns: new[] { "TripId", "Type" },
                unique: true,
                filter: "\"Type\" = 3");

            migrationBuilder.CreateIndex(
                name: "IX_SystemWalletTransaction_TripPaymentId_TripId",
                table: "SystemWalletTransaction",
                columns: new[] { "TripPaymentId", "TripId" });

            migrationBuilder.CreateIndex(
                name: "IX_SystemWalletTransaction_Type_Sequence",
                table: "SystemWalletTransaction",
                columns: new[] { "Type", "Sequence" });

            migrationBuilder.CreateIndex(
                name: "IX_SystemWalletTransaction_WalletId_Sequence",
                table: "SystemWalletTransaction",
                columns: new[] { "WalletId", "Sequence" });

            migrationBuilder.CreateIndex(
                name: "IX_TripPayment_FundsStatus_CreatedAt",
                table: "TripPayment",
                columns: new[] { "FundsStatus", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TripPayment_Provider_OrderCode",
                table: "TripPayment",
                columns: new[] { "Provider", "OrderCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TripPayment_Provider_ProviderTransactionId",
                table: "TripPayment",
                columns: new[] { "Provider", "ProviderTransactionId" },
                unique: true,
                filter: "\"ProviderTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TripPayment_TripId",
                table: "TripPayment",
                column: "TripId",
                unique: true,
                filter: "\"PaymentStatus\" = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "SystemWalletTransaction")
                       OR EXISTS (SELECT 1 FROM "TripPayment")
                       OR EXISTS (SELECT 1 FROM "SystemWallet" WHERE "Balance" <> 0 OR "TripHeldBalance" <> 0) THEN
                        RAISE EXCEPTION 'Cannot remove system wallet tables containing financial data' USING ERRCODE = '23514';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropTable(
                name: "SystemWalletTransaction");

            migrationBuilder.DropTable(
                name: "SystemWallet");

            migrationBuilder.DropTable(
                name: "TripPayment");
        }
    }
}
