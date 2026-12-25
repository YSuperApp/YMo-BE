using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverTripPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DriverTripPreferences",
                columns: table => new
                {
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcceptScheduledTrips = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    AutoAcceptTrips = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    AcceptCash = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    AcceptOnlinePayment = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverTripPreferences", x => x.DriverId);
                    table.ForeignKey(
                        name: "FK_DriverTripPreferences_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.Sql("""
                INSERT INTO "DriverTripPreferences" ("DriverId")
                SELECT "Id" FROM "DriverProfiles";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DriverTripPreferences");
        }
    }
}
