using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverTopUpQrPayload : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "QrCode",
                table: "DriverWalletTopUp",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "QrCode",
                table: "DriverWalletTopUp");
        }
    }
}
