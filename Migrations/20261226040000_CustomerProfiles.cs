using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    public partial class CustomerProfiles : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomerProfiles",
                columns: table => new
                {
                    Issuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false, collation: "C"),
                    Subject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false, collation: "C"),
                    DisplayName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false)
                },
                constraints: table => table.PrimaryKey("PK_CustomerProfiles", x => new { x.Issuer, x.Subject }));
        }

        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "CustomerProfiles");
    }
}
