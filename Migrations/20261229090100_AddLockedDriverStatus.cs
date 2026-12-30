using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddLockedDriverStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverProfiles_Status",
                table: "DriverProfiles");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverProfiles_Status",
                table: "DriverProfiles",
                sql: "\"Status\" BETWEEN 0 AND 6 AND (NOT \"IsOnline\" OR \"Status\" = 3)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverProfiles_Status",
                table: "DriverProfiles");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverProfiles_Status",
                table: "DriverProfiles",
                sql: "\"Status\" BETWEEN 0 AND 5 AND (NOT \"IsOnline\" OR \"Status\" = 3)");
        }
    }
}
