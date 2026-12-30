using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class RemoveDriverTopUpProviderLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DriverWalletTopUp_PaymentLinkId",
                table: "DriverWalletTopUp");

            migrationBuilder.DropColumn(
                name: "CheckoutUrl",
                table: "DriverWalletTopUp");

            migrationBuilder.DropColumn(
                name: "PaymentLinkId",
                table: "DriverWalletTopUp");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CheckoutUrl",
                table: "DriverWalletTopUp",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentLinkId",
                table: "DriverWalletTopUp",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverWalletTopUp_PaymentLinkId",
                table: "DriverWalletTopUp",
                column: "PaymentLinkId",
                unique: true);
        }
    }
}
