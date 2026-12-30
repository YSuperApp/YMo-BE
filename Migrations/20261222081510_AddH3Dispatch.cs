using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddH3Dispatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_DriverSessions_Id_DriverId",
                table: "DriverSessions",
                columns: new[] { "Id", "DriverId" });

            migrationBuilder.CreateTable(
                name: "DispatchTrips",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerIssuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CustomerSubject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    PickupLatitude = table.Column<double>(type: "double precision", nullable: false),
                    PickupLongitude = table.Column<double>(type: "double precision", nullable: false),
                    DestinationLatitude = table.Column<double>(type: "double precision", nullable: false),
                    DestinationLongitude = table.Column<double>(type: "double precision", nullable: false),
                    PickupLabel = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    DestinationLabel = table.Column<string>(type: "character varying(180)", maxLength: 180, nullable: false),
                    PickupCell = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    VehicleType = table.Column<int>(type: "integer", nullable: false),
                    Payment = table.Column<int>(type: "integer", nullable: false),
                    ScheduledPickupAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DispatchAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    SearchUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: true),
                    DriverSessionId = table.Column<Guid>(type: "uuid", nullable: true),
                    AssignedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DispatchTrips", x => x.Id);
                    table.CheckConstraint("CK_DispatchTrips_Assignment", "(\"DriverId\" IS NULL) = (\"DriverSessionId\" IS NULL) AND (\"Status\" NOT IN (1,2,3,4) OR (\"DriverId\" IS NOT NULL AND \"AssignedAt\" IS NOT NULL)) AND (\"Status\" <> 4 OR \"CompletedAt\" IS NOT NULL)");
                    table.CheckConstraint("CK_DispatchTrips_Coordinates", "\"PickupLatitude\" BETWEEN -90 AND 90 AND \"PickupLongitude\" BETWEEN -180 AND 180 AND \"DestinationLatitude\" BETWEEN -90 AND 90 AND \"DestinationLongitude\" BETWEEN -180 AND 180");
                    table.CheckConstraint("CK_DispatchTrips_Times", "\"SearchUntil\" > \"DispatchAt\" AND \"DispatchAt\" >= \"CreatedAt\" AND (\"CompletedAt\" IS NULL OR \"CompletedAt\" >= \"AssignedAt\")");
                    table.CheckConstraint("CK_DispatchTrips_Values", "\"Status\" BETWEEN 0 AND 6 AND \"VehicleType\" IN (1,2) AND \"Payment\" IN (0,1) AND length(\"PickupLabel\") > 0 AND length(\"DestinationLabel\") > 0 AND length(\"CustomerIssuer\") > 0 AND length(\"CustomerSubject\") > 0");
                    table.ForeignKey(
                        name: "FK_DispatchTrips_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DispatchTrips_DriverSessions_DriverSessionId_DriverId",
                        columns: x => new { x.DriverSessionId, x.DriverId },
                        principalTable: "DriverSessions",
                        principalColumns: new[] { "Id", "DriverId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DispatchOffers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PickupEtaSeconds = table.Column<int>(type: "integer", nullable: false),
                    PickupDistanceMeters = table.Column<int>(type: "integer", nullable: false),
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

            migrationBuilder.CreateIndex(
                name: "IX_DispatchTrips_CustomerIssuer_CustomerSubject_RequestId",
                table: "DispatchTrips",
                columns: new[] { "CustomerIssuer", "CustomerSubject", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DispatchTrips_DriverId_CompletedAt",
                table: "DispatchTrips",
                columns: new[] { "DriverId", "CompletedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DispatchTrips_DriverSessionId_DriverId",
                table: "DispatchTrips",
                columns: new[] { "DriverSessionId", "DriverId" });

            migrationBuilder.CreateIndex(
                name: "IX_DispatchTrips_Status_NextAttemptAt",
                table: "DispatchTrips",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "UX_DispatchTrips_ActiveDriver",
                table: "DispatchTrips",
                column: "DriverId",
                unique: true,
                filter: "\"Status\" IN (1,2,3)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DispatchOffers");

            migrationBuilder.DropTable(
                name: "DispatchTrips");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_DriverSessions_Id_DriverId",
                table: "DriverSessions");
        }
    }
}
