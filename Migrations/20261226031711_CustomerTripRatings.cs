using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class CustomerTripRatings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomerTripRatings",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    Stars = table.Column<int>(type: "integer", nullable: false),
                    Comment = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LegacyRatingCount = table.Column<int>(type: "integer", nullable: false),
                    LegacyRatingTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerTripRatings", x => x.TripId);
                    table.CheckConstraint("CK_CustomerTripRatings_Legacy", "\"LegacyRatingCount\" >= 0 AND \"LegacyRatingTotal\" BETWEEN 0 AND 5.0 * \"LegacyRatingCount\"");
                    table.CheckConstraint("CK_CustomerTripRatings_Stars", "\"Stars\" BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_CustomerTripRatings_DispatchTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DispatchTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerTripRatings_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerTripRatings_DriverId",
                table: "CustomerTripRatings",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "UX_CustomerTripRatings_LegacyDriver",
                table: "CustomerTripRatings",
                column: "DriverId",
                unique: true,
                filter: "\"LegacyRatingCount\" > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerTripRatings");
        }
    }
}
