using System;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddAdminStaffManagement : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Freeze this migration's allowlist; later permission additions need their own migration.
            migrationBuilder.Sql("""
                CREATE FUNCTION ymo_admin_permissions_valid(document jsonb) RETURNS boolean
                LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE AS $$
                    SELECT CASE WHEN jsonb_typeof(document) <> 'array' THEN false ELSE
                        NOT EXISTS (
                            SELECT 1 FROM jsonb_array_elements(document) AS elements(item)
                            WHERE jsonb_typeof(item) <> 'string' OR item #>> '{}' NOT IN (
                                'drivers.view', 'drivers.documents.review', 'drivers.vehicles.review',
                                'drivers.review', 'drivers.notifications.send'))
                        AND jsonb_array_length(document) =
                            (SELECT count(DISTINCT item) FROM jsonb_array_elements(document) AS elements(item))
                    END
                $$;

                CREATE FUNCTION ymo_admin_audit_data_safe(document jsonb) RETURNS boolean
                LANGUAGE plpgsql IMMUTABLE PARALLEL SAFE AS $$
                DECLARE item record; child jsonb;
                BEGIN
                    IF document IS NULL THEN RETURN true; END IF;
                    IF jsonb_typeof(document) = 'object' THEN
                        FOR item IN SELECT key, value FROM jsonb_each(document) LOOP
                            IF regexp_replace(lower(item.key), '[^a-z0-9]', '', 'g') = ANY (ARRAY[
                                'password', 'passwordhash', 'accesstoken', 'refreshtoken', 'token',
                                'authorization', 'secret', 'apikey', 'apisecret', 'clientsecret',
                                'signingkey', 'checksumkey', 'securitystamp'])
                                OR NOT public.ymo_admin_audit_data_safe(item.value) THEN RETURN false; END IF;
                        END LOOP;
                    ELSIF jsonb_typeof(document) = 'array' THEN
                        FOR child IN SELECT value FROM jsonb_array_elements(document) LOOP
                            IF NOT public.ymo_admin_audit_data_safe(child) THEN RETURN false; END IF;
                        END LOOP;
                    END IF;
                    RETURN true;
                END;
                $$;
                """);
            migrationBuilder.CreateTable(
                name: "Departments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "text", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Departments", x => x.Id);
                    table.CheckConstraint("CK_Departments_Required", "length(btrim(\"Code\")) > 0 AND length(btrim(\"Name\")) > 0");
                    table.CheckConstraint("CK_Departments_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
                });

            migrationBuilder.CreateTable(
                name: "AdminRoles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Permissions = table.Column<string>(type: "jsonb", nullable: false, defaultValueSql: "'[]'::jsonb"),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdminRoles", x => x.Id);
                    table.CheckConstraint("CK_AdminRoles_Permissions", "ymo_admin_permissions_valid(\"Permissions\")");
                    table.CheckConstraint("CK_AdminRoles_Required", "length(btrim(\"Code\")) > 0 AND length(btrim(\"Name\")) > 0");
                    table.CheckConstraint("CK_AdminRoles_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
                    table.ForeignKey(
                        name: "FK_AdminRoles_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AdminAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    Email = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsSuperAdmin = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    Status = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    LastLoginAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdminAccounts", x => x.Id);
                    table.CheckConstraint("CK_AdminAccounts_Email", "\"Email\" = lower(btrim(\"Email\")) AND position('@' in \"Email\") > 1");
                    table.CheckConstraint("CK_AdminAccounts_PasswordHash", "\"PasswordHash\" ~ '^\\$2[aby]\\$(0[4-9]|[12][0-9]|3[01])\\$[./A-Za-z0-9]{53}$'");
                    table.CheckConstraint("CK_AdminAccounts_Role", "(\"IsSuperAdmin\" AND \"RoleId\" IS NULL) OR (NOT \"IsSuperAdmin\" AND \"RoleId\" IS NOT NULL)");
                    table.CheckConstraint("CK_AdminAccounts_Status", "\"Status\" BETWEEN 0 AND 3");
                    table.CheckConstraint("CK_AdminAccounts_Times", "\"UpdatedAt\" >= \"CreatedAt\" AND (\"LastLoginAt\" IS NULL OR \"LastLoginAt\" >= \"CreatedAt\")");
                    table.ForeignKey(
                        name: "FK_AdminAccounts_AdminRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AdminRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AdminAuditLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    AdminAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    Action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    EntityType = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    EntityId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    OldData = table.Column<JsonElement>(type: "jsonb", nullable: true),
                    NewData = table.Column<JsonElement>(type: "jsonb", nullable: true),
                    Description = table.Column<string>(type: "text", nullable: true),
                    IpAddress = table.Column<IPAddress>(type: "inet", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdminAuditLogs", x => x.Id);
                    table.CheckConstraint("CK_AdminAuditLogs_NoSecrets", "ymo_admin_audit_data_safe(\"OldData\") AND ymo_admin_audit_data_safe(\"NewData\")");
                    table.CheckConstraint("CK_AdminAuditLogs_Required", "length(btrim(\"Action\")) > 0 AND length(btrim(\"EntityType\")) > 0");
                    table.ForeignKey(
                        name: "FK_AdminAuditLogs_AdminAccounts_AdminAccountId",
                        column: x => x.AdminAccountId,
                        principalTable: "AdminAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AdminProfiles",
                columns: table => new
                {
                    AdminAccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    EmployeeCode = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    FullName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    AvatarUrl = table.Column<string>(type: "text", nullable: true),
                    PhoneNumber = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: true),
                    Gender = table.Column<short>(type: "smallint", nullable: true),
                    Address = table.Column<string>(type: "text", nullable: true),
                    JoinedAt = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdminProfiles", x => x.AdminAccountId);
                    table.CheckConstraint("CK_AdminProfiles_Gender", "\"Gender\" IS NULL OR \"Gender\" BETWEEN 0 AND 3");
                    table.CheckConstraint("CK_AdminProfiles_Required", "length(btrim(\"EmployeeCode\")) > 0 AND length(btrim(\"FullName\")) > 0");
                    table.CheckConstraint("CK_AdminProfiles_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
                    table.ForeignKey(
                        name: "FK_AdminProfiles_AdminAccounts_AdminAccountId",
                        column: x => x.AdminAccountId,
                        principalTable: "AdminAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AdminAccounts_Email",
                table: "AdminAccounts",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AdminAccounts_RoleId",
                table: "AdminAccounts",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_AdminAccounts_Status",
                table: "AdminAccounts",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_AdminAuditLogs_AdminAccountId",
                table: "AdminAuditLogs",
                column: "AdminAccountId");

            migrationBuilder.CreateIndex(
                name: "IX_AdminAuditLogs_CreatedAt",
                table: "AdminAuditLogs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_AdminAuditLogs_EntityType_EntityId",
                table: "AdminAuditLogs",
                columns: new[] { "EntityType", "EntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_AdminProfiles_EmployeeCode",
                table: "AdminProfiles",
                column: "EmployeeCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AdminRoles_Code",
                table: "AdminRoles",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AdminRoles_DepartmentId",
                table: "AdminRoles",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Departments_Code",
                table: "Departments",
                column: "Code",
                unique: true);

            migrationBuilder.Sql("""
                CREATE FUNCTION ymo_admin_audit_append_only() RETURNS trigger
                LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'AdminAuditLogs is append-only.' USING ERRCODE = '23514';
                END;
                $$;
                CREATE TRIGGER "TR_AdminAuditLogs_AppendOnly"
                    BEFORE UPDATE OR DELETE ON "AdminAuditLogs"
                    FOR EACH ROW EXECUTE FUNCTION ymo_admin_audit_append_only();
                CREATE TRIGGER "TR_AdminAuditLogs_NoTruncate"
                    BEFORE TRUNCATE ON "AdminAuditLogs"
                    FOR EACH STATEMENT EXECUTE FUNCTION ymo_admin_audit_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AdminAuditLogs");

            migrationBuilder.DropTable(
                name: "AdminProfiles");

            migrationBuilder.DropTable(
                name: "AdminAccounts");

            migrationBuilder.DropTable(
                name: "AdminRoles");

            migrationBuilder.DropTable(
                name: "Departments");

            migrationBuilder.Sql("""
                DROP FUNCTION ymo_admin_audit_append_only();
                DROP FUNCTION ymo_admin_audit_data_safe(jsonb);
                DROP FUNCTION ymo_admin_permissions_valid(jsonb);
                """);
        }
    }
}
