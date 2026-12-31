using System;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddServiceRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PermissionFunction(true));
            migrationBuilder.Sql("""
                UPDATE "AdminRoles" r SET "Permissions"=(SELECT jsonb_agg(DISTINCT permission) FROM jsonb_array_elements(r."Permissions" || '["support.manage","complaints.manage"]'::jsonb) AS elements(permission)), "UpdatedAt"=GREATEST(now(),r."UpdatedAt")
                FROM "Departments" d WHERE r."DepartmentId"=d."Id" AND d."Code"='SUPPORT' AND r."Code" IN ('SUPPORT_MANAGER','SUPPORT_STAFF');
                """);
            migrationBuilder.CreateTable(
                name: "ServiceRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SenderType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CustomerIssuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, collation: "C"),
                    CustomerSubject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true, collation: "C"),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: true),
                    TripId = table.Column<Guid>(type: "uuid", nullable: true),
                    Topic = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Content = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Attachments = table.Column<JsonElement>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    AssignedAdminId = table.Column<Guid>(type: "uuid", nullable: true),
                    Resolution = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceRequests", x => x.Id);
                    table.CheckConstraint("CK_ServiceRequests_Attachments", "CASE WHEN jsonb_typeof(\"Attachments\")='array' THEN jsonb_array_length(\"Attachments\")<=3 ELSE false END");
                    table.CheckConstraint("CK_ServiceRequests_Content", "length(btrim(\"Content\")) BETWEEN 5 AND 1000 AND length(btrim(\"Topic\"))>0");
                    table.CheckConstraint("CK_ServiceRequests_Sender", "(\"SenderType\"='customer' AND length(btrim(\"CustomerIssuer\"))>0 AND length(btrim(\"CustomerSubject\"))>0 AND \"CustomerIssuer\" IS NOT NULL AND \"CustomerSubject\" IS NOT NULL AND \"DriverId\" IS NULL) OR (\"SenderType\"='driver' AND \"DriverId\" IS NOT NULL AND \"CustomerIssuer\" IS NULL AND \"CustomerSubject\" IS NULL)");
                    table.CheckConstraint("CK_ServiceRequests_State", "(\"Status\"='pending' AND \"AssignedAdminId\" IS NULL AND \"ResolvedAt\" IS NULL) OR (\"Status\"='processing' AND \"AssignedAdminId\" IS NOT NULL AND \"ResolvedAt\" IS NULL) OR (\"Status\" IN ('resolved','rejected') AND \"AssignedAdminId\" IS NOT NULL AND \"ResolvedAt\" IS NOT NULL AND length(btrim(\"Resolution\"))>0)");
                    table.CheckConstraint("CK_ServiceRequests_Type", "\"RequestType\" IN ('support','complaint')");
                    table.CheckConstraint("CK_ServiceRequests_Version", "\"Version\">0 AND \"UpdatedAt\">=\"CreatedAt\" AND (\"ResolvedAt\" IS NULL OR \"ResolvedAt\">=\"CreatedAt\")");
                    table.ForeignKey(
                        name: "FK_ServiceRequests_AdminAccounts_AssignedAdminId",
                        column: x => x.AssignedAdminId,
                        principalTable: "AdminAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceRequests_DispatchTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DispatchTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceRequests_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequests_AssignedAdminId",
                table: "ServiceRequests",
                column: "AssignedAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequests_CustomerIssuer_CustomerSubject_CreatedAt",
                table: "ServiceRequests",
                columns: new[] { "CustomerIssuer", "CustomerSubject", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequests_DriverId",
                table: "ServiceRequests",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequests_RequestType_Status_CreatedAt",
                table: "ServiceRequests",
                columns: new[] { "RequestType", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequests_SenderType_DriverId_CreatedAt",
                table: "ServiceRequests",
                columns: new[] { "SenderType", "DriverId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceRequests_TripId",
                table: "ServiceRequests",
                column: "TripId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ServiceRequests");
            migrationBuilder.Sql("""UPDATE "AdminRoles" SET "Permissions"="Permissions" - 'support.manage' - 'complaints.manage', "UpdatedAt"=GREATEST(now(),"UpdatedAt") WHERE "Permissions" ?| ARRAY['support.manage','complaints.manage'];""");
            migrationBuilder.Sql(PermissionFunction(false));
        }

        private static string PermissionFunction(bool includeRequests)=>$$"""
            CREATE OR REPLACE FUNCTION ymo_admin_permissions_valid(document jsonb) RETURNS boolean
            LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE AS $$
                SELECT CASE WHEN jsonb_typeof(document)<>'array' THEN false ELSE
                    NOT EXISTS (SELECT 1 FROM jsonb_array_elements(document) AS elements(item)
                        WHERE jsonb_typeof(item)<>'string' OR item #>> '{}' NOT IN (
                            'drivers.view','drivers.documents.review','drivers.vehicles.review','drivers.review',
                            'drivers.notifications.send','drivers.office.register','consultations.manage'{{(includeRequests?",'support.manage','complaints.manage'":"")}}))
                    AND jsonb_array_length(document)=(SELECT count(DISTINCT item) FROM jsonb_array_elements(document) AS elements(item))
                END
            $$;
            """;
    }
}
