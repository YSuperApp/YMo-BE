using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverConsultationRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PermissionFunction(true));
            migrationBuilder.Sql("""
                UPDATE "AdminRoles" r SET "Permissions" = r."Permissions" || '["consultations.manage"]'::jsonb, "UpdatedAt" = GREATEST(now(), r."UpdatedAt")
                FROM "Departments" d WHERE r."DepartmentId" = d."Id" AND d."Code" = 'SUPPORT'
                    AND r."Code" IN ('SUPPORT_MANAGER','SUPPORT_STAFF') AND NOT (r."Permissions" ? 'consultations.manage');
                """);
            migrationBuilder.CreateTable(
                name: "DriverConsultationRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FullName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    PhoneNumber = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    AreaCode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    VehicleType = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    HandledByAdminId = table.Column<Guid>(type: "uuid", nullable: true),
                    Note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ConsultedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverConsultationRequests", x => x.Id);
                    table.CheckConstraint("CK_DriverConsultation_Input", "length(btrim(\"FullName\")) BETWEEN 2 AND 100 AND \"PhoneNumber\" ~ '^0[35789][0-9]{8}$' AND \"AreaCode\" IN ('hcm','hanoi','danang','other') AND \"VehicleType\" IN ('bike','car')");
                    table.CheckConstraint("CK_DriverConsultation_State", "(\"Status\" = 'New' AND \"HandledByAdminId\" IS NULL AND \"ConsultedAt\" IS NULL) OR (\"Status\" = 'InProgress' AND \"HandledByAdminId\" IS NOT NULL AND \"ConsultedAt\" IS NULL) OR (\"Status\" = 'Completed' AND \"HandledByAdminId\" IS NOT NULL AND \"ConsultedAt\" IS NOT NULL)");
                    table.CheckConstraint("CK_DriverConsultation_Times", "\"UpdatedAt\" >= \"CreatedAt\" AND (\"ConsultedAt\" IS NULL OR \"ConsultedAt\" >= \"CreatedAt\")");
                    table.ForeignKey(
                        name: "FK_DriverConsultationRequests_AdminAccounts_HandledByAdminId",
                        column: x => x.HandledByAdminId,
                        principalTable: "AdminAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DriverConsultationRequests_CreatedAt_Id",
                table: "DriverConsultationRequests",
                columns: new[] { "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverConsultationRequests_HandledByAdminId",
                table: "DriverConsultationRequests",
                column: "HandledByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverConsultationRequests_PhoneNumber",
                table: "DriverConsultationRequests",
                column: "PhoneNumber");

            migrationBuilder.CreateIndex(
                name: "IX_DriverConsultationRequests_Status_CreatedAt_Id",
                table: "DriverConsultationRequests",
                columns: new[] { "Status", "CreatedAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""UPDATE "AdminRoles" SET "Permissions" = "Permissions" - 'consultations.manage', "UpdatedAt" = GREATEST(now(), "UpdatedAt") WHERE "Permissions" ? 'consultations.manage';""");
            migrationBuilder.Sql(PermissionFunction(false));
            migrationBuilder.DropTable(
                name: "DriverConsultationRequests");
        }

        private static string PermissionFunction(bool includeConsultations) => $$"""
            CREATE OR REPLACE FUNCTION ymo_admin_permissions_valid(document jsonb) RETURNS boolean
            LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE AS $$
                SELECT CASE WHEN jsonb_typeof(document) <> 'array' THEN false ELSE
                    NOT EXISTS (
                        SELECT 1 FROM jsonb_array_elements(document) AS elements(item)
                        WHERE jsonb_typeof(item) <> 'string' OR item #>> '{}' NOT IN (
                            'drivers.view', 'drivers.documents.review', 'drivers.vehicles.review',
                            'drivers.review', 'drivers.notifications.send', 'drivers.office.register'{{(includeConsultations ? ", 'consultations.manage'" : "")}}))
                    AND jsonb_array_length(document) =
                        (SELECT count(DISTINCT item) FROM jsonb_array_elements(document) AS elements(item))
                END
            $$;
            """;
    }
}
