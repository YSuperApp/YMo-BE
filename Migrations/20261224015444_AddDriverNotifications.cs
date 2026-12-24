using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DriverNotification",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<short>(type: "smallint", nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TripId = table.Column<Guid>(type: "uuid", nullable: true),
                    WalletTransactionId = table.Column<Guid>(type: "uuid", nullable: true),
                    WithdrawalId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverNotification", x => x.Id);
                    table.CheckConstraint("CK_DriverNotification_Content", "length(btrim(\"Title\")) > 0 AND length(btrim(\"Body\")) > 0 AND length(btrim(\"IdempotencyKey\")) > 0");
                    table.CheckConstraint("CK_DriverNotification_Time", "(\"ReadAt\" IS NULL OR \"ReadAt\" >= \"CreatedAt\") AND (\"ExpiresAt\" IS NULL OR \"ExpiresAt\" > \"CreatedAt\")");
                    table.CheckConstraint("CK_DriverNotification_Type", "\"Type\" BETWEEN 1 AND 6");
                    table.ForeignKey(
                        name: "FK_DriverNotification_DispatchTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DispatchTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverNotification_DriverAccounts_DriverAccountId",
                        column: x => x.DriverAccountId,
                        principalTable: "DriverAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverNotification_DriverWalletTransaction_WalletTransactio~",
                        column: x => x.WalletTransactionId,
                        principalTable: "DriverWalletTransaction",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverNotification_DriverWithdrawal_WithdrawalId",
                        column: x => x.WithdrawalId,
                        principalTable: "DriverWithdrawal",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DriverNotification_DriverAccountId_CreatedAt_Id",
                table: "DriverNotification",
                columns: new[] { "DriverAccountId", "CreatedAt", "Id" },
                descending: new[] { false, true, true },
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DriverNotification_IdempotencyKey",
                table: "DriverNotification",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverNotification_TripId",
                table: "DriverNotification",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverNotification_Unpublished",
                table: "DriverNotification",
                column: "CreatedAt",
                filter: "\"PublishedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DriverNotification_Unread",
                table: "DriverNotification",
                columns: new[] { "DriverAccountId", "CreatedAt" },
                filter: "\"ReadAt\" IS NULL AND \"DeletedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DriverNotification_WalletTransactionId",
                table: "DriverNotification",
                column: "WalletTransactionId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverNotification_WithdrawalId",
                table: "DriverNotification",
                column: "WithdrawalId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DriverNotification");
        }
    }
}
