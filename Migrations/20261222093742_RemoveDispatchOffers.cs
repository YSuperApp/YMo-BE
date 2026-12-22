using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class RemoveDispatchOffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DispatchOffers");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DispatchOffers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PickupDistanceMeters = table.Column<int>(type: "integer", nullable: false),
                    PickupEtaSeconds = table.Column<int>(type: "integer", nullable: false),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DispatchOffers", x => x.Id);
                    table.CheckConstraint("CK_DispatchOffers_Values", "\"Status\" BETWEEN 0 AND 4 AND \"ExpiresAt\" > \"CreatedAt\" AND \"PickupEtaSeconds\" >= 0 AND \"PickupDistanceMeters\" >= 0");
                    table.ForeignKey(
                        name: "FK_DispatchOffers_DispatchTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DispatchTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DispatchOffers_DriverSessions_SessionId_DriverId",
                        columns: x => new { x.SessionId, x.DriverId },
                        principalTable: "DriverSessions",
                        principalColumns: new[] { "Id", "DriverId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DispatchOffers_SessionId_DriverId",
                table: "DispatchOffers",
                columns: new[] { "SessionId", "DriverId" });

            migrationBuilder.CreateIndex(
                name: "IX_DispatchOffers_Status_ExpiresAt",
                table: "DispatchOffers",
                columns: new[] { "Status", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DispatchOffers_TripId_DriverId",
                table: "DispatchOffers",
                columns: new[] { "TripId", "DriverId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_DispatchOffers_PendingDriver",
                table: "DispatchOffers",
                column: "DriverId",
                unique: true,
                filter: "\"Status\" = 0");

            migrationBuilder.CreateIndex(
                name: "UX_DispatchOffers_PendingTrip",
                table: "DispatchOffers",
                column: "TripId",
                unique: true,
                filter: "\"Status\" = 0");
        }
    }
}
