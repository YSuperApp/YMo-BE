using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using YMo_BE.Data;

namespace YMo_BE.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261229090000_AddDriverOfficeRegistrationPermission")]
public sealed class AddDriverOfficeRegistrationPermission : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)=>migrationBuilder.Sql(Function(includeOffice:true));
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$ BEGIN
                IF EXISTS (SELECT 1 FROM "AdminRoles" WHERE "Permissions" ? 'drivers.office.register') THEN
                    RAISE EXCEPTION 'Remove drivers.office.register from admin roles before reverting this migration.';
                END IF;
            END $$;
            """);
        migrationBuilder.Sql(Function(includeOffice:false));
    }
    private static string Function(bool includeOffice)=>$$"""
        CREATE OR REPLACE FUNCTION ymo_admin_permissions_valid(document jsonb) RETURNS boolean
        LANGUAGE sql IMMUTABLE STRICT PARALLEL SAFE AS $$
            SELECT CASE WHEN jsonb_typeof(document) <> 'array' THEN false ELSE
                NOT EXISTS (
                    SELECT 1 FROM jsonb_array_elements(document) AS elements(item)
                    WHERE jsonb_typeof(item) <> 'string' OR item #>> '{}' NOT IN (
                        'drivers.view', 'drivers.documents.review', 'drivers.vehicles.review',
                        'drivers.review', 'drivers.notifications.send'{{(includeOffice ? ", 'drivers.office.register'" : "")}}))
                AND jsonb_array_length(document) =
                    (SELECT count(DISTINCT item) FROM jsonb_array_elements(document) AS elements(item))
            END
        $$;
        """;
}
