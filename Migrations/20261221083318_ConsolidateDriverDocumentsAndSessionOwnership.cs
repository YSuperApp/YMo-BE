using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class ConsolidateDriverDocumentsAndSessionOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DriverDocuments_DriverVehicles_VehicleId_DriverId",
                table: "DriverDocuments");

            migrationBuilder.DropForeignKey(
                name: "FK_DriverSessions_DriverVehicles_VehicleId_DriverId",
                table: "DriverSessions");

            migrationBuilder.DropIndex(
                name: "IX_DriverSessions_VehicleId_DriverId",
                table: "DriverSessions");

            migrationBuilder.DropIndex(
                name: "IX_DriverDocuments_VehicleId_DriverId",
                table: "DriverDocuments");

            migrationBuilder.DropIndex(
                name: "UX_DriverDocuments_Personal",
                table: "DriverDocuments");

            migrationBuilder.DropIndex(
                name: "UX_DriverDocuments_Vehicle",
                table: "DriverDocuments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverDocuments_Scope",
                table: "DriverDocuments");

            // Preserve the personal row ID and merge its vehicle documents before removing the duplicate row.
            migrationBuilder.Sql("""
                UPDATE "DriverDocuments" AS personal
                SET "VehicleRegistration" = vehicle."VehicleRegistration",
                    "VehicleInspection" = vehicle."VehicleInspection",
                    "CreatedAt" = LEAST(personal."CreatedAt", vehicle."CreatedAt"),
                    "UpdatedAt" = GREATEST(personal."UpdatedAt", vehicle."UpdatedAt")
                FROM "DriverDocuments" AS vehicle
                WHERE personal."DriverId" = vehicle."DriverId"
                  AND personal."VehicleId" IS NULL AND vehicle."VehicleId" IS NOT NULL;

                DELETE FROM "DriverDocuments" AS vehicle
                USING "DriverDocuments" AS personal
                WHERE personal."DriverId" = vehicle."DriverId"
                  AND personal."VehicleId" IS NULL AND vehicle."VehicleId" IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "VehicleId",
                table: "DriverSessions");

            migrationBuilder.DropColumn(
                name: "VehicleId",
                table: "DriverDocuments");

            migrationBuilder.CreateIndex(
                name: "IX_DriverDocuments_DriverId",
                table: "DriverDocuments",
                column: "DriverId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DriverDocuments_DriverId",
                table: "DriverDocuments");

            migrationBuilder.AddColumn<Guid>(
                name: "VehicleId",
                table: "DriverSessions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VehicleId",
                table: "DriverDocuments",
                type: "uuid",
                nullable: true);

            // Rollback reconstructs ownership from the driver's current vehicle.
            // Refuse an unsafe rollback when the old schema cannot represent the current data.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "DriverSessions" s LEFT JOIN "DriverVehicles" v ON v."DriverId"=s."DriverId" WHERE v."Id" IS NULL)
                       OR EXISTS (SELECT 1 FROM "DriverDocuments" d LEFT JOIN "DriverVehicles" v ON v."DriverId"=d."DriverId"
                                  WHERE (d."VehicleRegistration" IS NOT NULL OR d."VehicleInspection" IS NOT NULL) AND v."Id" IS NULL)
                    THEN RAISE EXCEPTION 'Cannot restore VehicleId without a current vehicle for all affected drivers.';
                    END IF;
                END $$;

                UPDATE "DriverSessions" AS s SET "VehicleId"=v."Id" FROM "DriverVehicles" AS v WHERE v."DriverId"=s."DriverId";
                INSERT INTO "DriverDocuments" ("Id", "DriverId", "VehicleId", "VehicleRegistration", "VehicleInspection", "CreatedAt", "UpdatedAt")
                SELECT gen_random_uuid(), d."DriverId", v."Id", d."VehicleRegistration", d."VehicleInspection", d."CreatedAt", d."UpdatedAt"
                FROM "DriverDocuments" AS d JOIN "DriverVehicles" AS v ON v."DriverId"=d."DriverId"
                WHERE d."VehicleRegistration" IS NOT NULL OR d."VehicleInspection" IS NOT NULL;
                UPDATE "DriverDocuments" SET "VehicleRegistration"=NULL, "VehicleInspection"=NULL WHERE "VehicleId" IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "VehicleId", table: "DriverSessions", type: "uuid", nullable: false,
                oldClrType: typeof(Guid), oldType: "uuid", oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverSessions_VehicleId_DriverId",
                table: "DriverSessions",
                columns: new[] { "VehicleId", "DriverId" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverDocuments_VehicleId_DriverId",
                table: "DriverDocuments",
                columns: new[] { "VehicleId", "DriverId" });

            migrationBuilder.CreateIndex(
                name: "UX_DriverDocuments_Personal",
                table: "DriverDocuments",
                column: "DriverId",
                unique: true,
                filter: "\"VehicleId\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_DriverDocuments_Vehicle",
                table: "DriverDocuments",
                column: "VehicleId",
                unique: true,
                filter: "\"VehicleId\" IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverDocuments_Scope",
                table: "DriverDocuments",
                sql: "(\"VehicleId\" IS NULL AND \"VehicleRegistration\" IS NULL AND \"VehicleInspection\" IS NULL) OR (\"VehicleId\" IS NOT NULL AND \"IdentityCard\" IS NULL AND \"DrivingLicense\" IS NULL AND \"Contract\" IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_DriverDocuments_DriverVehicles_VehicleId_DriverId",
                table: "DriverDocuments",
                columns: new[] { "VehicleId", "DriverId" },
                principalTable: "DriverVehicles",
                principalColumns: new[] { "Id", "DriverId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DriverSessions_DriverVehicles_VehicleId_DriverId",
                table: "DriverSessions",
                columns: new[] { "VehicleId", "DriverId" },
                principalTable: "DriverVehicles",
                principalColumns: new[] { "Id", "DriverId" },
                onDelete: ReferentialAction.Restrict);
        }
    }
}
