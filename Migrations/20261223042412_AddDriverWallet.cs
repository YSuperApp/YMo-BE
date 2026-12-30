using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverWallet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DriverWallet",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    Balance = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false, defaultValue: 0m),
                    HeldBalance = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false, defaultValue: 0m),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverWallet", x => x.Id);
                    table.UniqueConstraint("AK_DriverWallet_Id_DriverId", x => new { x.Id, x.DriverId });
                    table.CheckConstraint("CK_DriverWallet_Balances", "\"Balance\" >= 0 AND \"HeldBalance\" >= 0");
                    table.CheckConstraint("CK_DriverWallet_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
                    table.ForeignKey(
                        name: "FK_DriverWallet_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DriverWithdrawal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    WalletId = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    TransferReference = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    TransferImageUrl = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverWithdrawal", x => x.Id);
                    table.UniqueConstraint("AK_DriverWithdrawal_Id_WalletId", x => new { x.Id, x.WalletId });
                    table.CheckConstraint("CK_DriverWithdrawal_Evidence", "(\"Status\" = 2 AND \"CompletedAt\" IS NOT NULL AND \"TransferImageUrl\" IS NOT NULL AND length(btrim(\"TransferImageUrl\")) > 0) OR (\"Status\" <> 2 AND \"CompletedAt\" IS NULL)");
                    table.CheckConstraint("CK_DriverWithdrawal_Rejection", "\"Status\" <> 3 OR (\"Note\" IS NOT NULL AND length(btrim(\"Note\")) > 0)");
                    table.CheckConstraint("CK_DriverWithdrawal_Times", "\"UpdatedAt\" >= \"CreatedAt\" AND (\"CompletedAt\" IS NULL OR \"CompletedAt\" >= \"CreatedAt\")");
                    table.CheckConstraint("CK_DriverWithdrawal_Values", "\"Amount\" > 0 AND \"Status\" BETWEEN 0 AND 4");
                    table.ForeignKey(
                        name: "FK_DriverWithdrawal_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverWithdrawal_DriverWallet_WalletId_DriverId",
                        columns: x => new { x.WalletId, x.DriverId },
                        principalTable: "DriverWallet",
                        principalColumns: new[] { "Id", "DriverId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DriverWalletTransaction",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    WalletId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    HeldBalanceAfter = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: true),
                    WithdrawalId = table.Column<Guid>(type: "uuid", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverWalletTransaction", x => x.Id);
                    table.CheckConstraint("CK_DriverWalletTransaction_Reference", "(\"Type\" IN (3,4,5) AND \"WithdrawalId\" IS NOT NULL AND \"TripId\" IS NULL) OR (\"Type\" IN (1,2) AND \"WithdrawalId\" IS NULL AND (\"Type\" <> 1 OR \"TripId\" IS NOT NULL))");
                    table.CheckConstraint("CK_DriverWalletTransaction_Required", "length(btrim(\"IdempotencyKey\")) > 0 AND length(btrim(\"Description\")) > 0");
                    table.CheckConstraint("CK_DriverWalletTransaction_Values", "\"Type\" BETWEEN 1 AND 5 AND \"Amount\" > 0 AND \"BalanceAfter\" >= 0 AND \"HeldBalanceAfter\" >= 0");
                    table.ForeignKey(
                        name: "FK_DriverWalletTransaction_DispatchTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DispatchTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverWalletTransaction_DriverWallet_WalletId",
                        column: x => x.WalletId,
                        principalTable: "DriverWallet",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverWalletTransaction_DriverWithdrawal_WithdrawalId_Walle~",
                        columns: x => new { x.WithdrawalId, x.WalletId },
                        principalTable: "DriverWithdrawal",
                        principalColumns: new[] { "Id", "WalletId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DriverWallet_DriverId",
                table: "DriverWallet",
                column: "DriverId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTransaction_IdempotencyKey",
                table: "DriverWalletTransaction",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTransaction_TripId",
                table: "DriverWalletTransaction",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTransaction_WalletId_CreatedAt_Id",
                table: "DriverWalletTransaction",
                columns: new[] { "WalletId", "CreatedAt", "Id" },
                descending: new[] { false, true, true });

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTransaction_WithdrawalId_WalletId",
                table: "DriverWalletTransaction",
                columns: new[] { "WithdrawalId", "WalletId" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverWithdrawal_DriverId_Status_CreatedAt",
                table: "DriverWithdrawal",
                columns: new[] { "DriverId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverWithdrawal_WalletId_DriverId",
                table: "DriverWithdrawal",
                columns: new[] { "WalletId", "DriverId" });

            migrationBuilder.Sql("""
                INSERT INTO "DriverWallet" ("DriverId")
                SELECT "Id" FROM "DriverProfiles"
                ON CONFLICT ("DriverId") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DriverWalletTransaction");

            migrationBuilder.DropTable(
                name: "DriverWithdrawal");

            migrationBuilder.DropTable(
                name: "DriverWallet");
        }
    }
}
