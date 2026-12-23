using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class NormalizeTripSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Keep the old row values transaction-locally until every relation is copied.
            migrationBuilder.Sql("""
                LOCK TABLE "DispatchTrips" IN ACCESS EXCLUSIVE MODE;
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "DispatchTrips" WHERE "DriverId" IS NOT NULL AND
                        ("AssignedAt" IS NULL OR "DriverSessionId" IS NULL OR "Status" NOT IN (1,2,3,4,5)
                         OR ("Status" IN (4,5) AND "CompletedAt" IS NULL))) THEN
                        RAISE EXCEPTION 'Trip migration needs reviewed assignment/end timestamps; no legacy rows were changed.';
                    END IF;
                END $$;
                CREATE TEMP TABLE ymo_legacy_trips ON COMMIT DROP AS SELECT * FROM "DispatchTrips";
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_DispatchTrips_DriverProfiles_DriverId",
                table: "DispatchTrips");

            migrationBuilder.DropForeignKey(
                name: "FK_DispatchTrips_DriverSessions_DriverSessionId_DriverId",
                table: "DispatchTrips");

            migrationBuilder.DropIndex(
                name: "IX_DispatchTrips_DriverId_CompletedAt",
                table: "DispatchTrips");

            migrationBuilder.DropIndex(
                name: "IX_DispatchTrips_DriverSessionId_DriverId",
                table: "DispatchTrips");

            migrationBuilder.DropIndex(
                name: "UX_DispatchTrips_ActiveDriver",
                table: "DispatchTrips");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DispatchTrips_Assignment",
                table: "DispatchTrips");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DispatchTrips_Times",
                table: "DispatchTrips");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DispatchTrips_Values",
                table: "DispatchTrips");

            migrationBuilder.DropColumn(
                name: "AssignedAt",
                table: "DispatchTrips");

            migrationBuilder.DropColumn(
                name: "DriverId",
                table: "DispatchTrips");

            migrationBuilder.DropColumn(
                name: "DriverSessionId",
                table: "DispatchTrips");

            migrationBuilder.DropColumn(
                name: "Payment",
                table: "DispatchTrips");

            migrationBuilder.RenameColumn(
                name: "CompletedAt",
                table: "DispatchTrips",
                newName: "EndedAt");

            migrationBuilder.CreateSequence(
                name: "DispatchTripCodeSequence");

            migrationBuilder.AlterColumn<short>(
                name: "VehicleType",
                table: "DispatchTrips",
                type: "smallint",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<short>(
                name: "Status",
                table: "DispatchTrips",
                type: "smallint",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AlterColumn<string>(
                name: "PickupLabel",
                table: "DispatchTrips",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(180)",
                oldMaxLength: 180);

            migrationBuilder.AlterColumn<string>(
                name: "PickupCell",
                table: "DispatchTrips",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(15)",
                oldMaxLength: 15);

            migrationBuilder.AlterColumn<string>(
                name: "DestinationLabel",
                table: "DispatchTrips",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(180)",
                oldMaxLength: 180);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "DispatchTrips",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "CancelledBy",
                table: "DispatchTrips",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DistanceMeters",
                table: "DispatchTrips",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DurationSeconds",
                table: "DispatchTrips",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PassengerNote",
                table: "DispatchTrips",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TripCode",
                table: "DispatchTrips",
                type: "character varying(30)",
                maxLength: 30,
                nullable: false,
                defaultValueSql: "'YMO-' || nextval('\"DispatchTripCodeSequence\"')::text");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "DispatchTrips",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.CreateTable(
                name: "FareRateTiers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    VehicleType = table.Column<short>(type: "smallint", nullable: false),
                    FromDistanceMeters = table.Column<int>(type: "integer", nullable: false),
                    ToDistanceMeters = table.Column<int>(type: "integer", nullable: true),
                    PricePerKm = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FareRateTiers", x => x.Id);
                    table.CheckConstraint("CK_FareRateTiers_Bounds", "\"VehicleType\" IN (1,2) AND \"FromDistanceMeters\" >= 0 AND (\"ToDistanceMeters\" IS NULL OR \"ToDistanceMeters\" > \"FromDistanceMeters\") AND \"PricePerKm\" >= 0");
                });

            migrationBuilder.CreateTable(
                name: "TripAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: true),
                    DriverSessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AcceptanceType = table.Column<short>(type: "smallint", nullable: true),
                    Status = table.Column<short>(type: "smallint", nullable: false),
                    AcceptedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ArrivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CancelledBy = table.Column<short>(type: "smallint", nullable: true),
                    CancellationReason = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripAssignments", x => x.Id);
                    table.CheckConstraint("CK_TripAssignments_Status", "\"Status\" BETWEEN 0 AND 4 AND ((\"Status\" IN (0,1,2) AND \"EndedAt\" IS NULL) OR (\"Status\" IN (3,4) AND \"EndedAt\" IS NOT NULL))");
                    table.CheckConstraint("CK_TripAssignments_Times", "\"UpdatedAt\" >= \"AcceptedAt\" AND (\"ArrivedAt\" IS NULL OR \"ArrivedAt\" >= \"AcceptedAt\") AND (\"StartedAt\" IS NULL OR \"StartedAt\" >= \"AcceptedAt\") AND (\"EndedAt\" IS NULL OR \"EndedAt\" >= \"AcceptedAt\")");
                    table.CheckConstraint("CK_TripAssignments_Values", "(\"AcceptanceType\" IS NULL OR \"AcceptanceType\" IN (0,1)) AND (\"CancelledBy\" IS NULL OR \"CancelledBy\" BETWEEN 1 AND 4)");
                    table.ForeignKey(
                        name: "FK_TripAssignments_DispatchTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DispatchTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TripAssignments_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TripAssignments_DriverSessions_DriverSessionId_DriverId",
                        columns: x => new { x.DriverSessionId, x.DriverId },
                        principalTable: "DriverSessions",
                        principalColumns: new[] { "Id", "DriverId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TripAssignments_DriverVehicles_VehicleId_DriverId",
                        columns: x => new { x.VehicleId, x.DriverId },
                        principalTable: "DriverVehicles",
                        principalColumns: new[] { "Id", "DriverId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TripFare",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    FareAmount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: true),
                    PlatformSubsidyAmount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: true),
                    PromotionId = table.Column<Guid>(type: "uuid", nullable: true),
                    CommissionRate = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    CommissionAmount = table.Column<decimal>(type: "numeric(18,0)", precision: 18, scale: 0, nullable: true),
                    PaymentMethod = table.Column<short>(type: "smallint", nullable: false),
                    PaymentStatus = table.Column<short>(type: "smallint", nullable: false, defaultValue: (short)0),
                    PaidAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    SettledAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripFare", x => x.TripId);
                    table.CheckConstraint("CK_TripFare_Amounts", "(\"FareAmount\" IS NULL OR \"FareAmount\" >= 0) AND (\"PlatformSubsidyAmount\" IS NULL OR (\"PlatformSubsidyAmount\" >= 0 AND \"FareAmount\" IS NOT NULL AND \"PlatformSubsidyAmount\" <= \"FareAmount\")) AND (\"CommissionRate\" IS NULL OR \"CommissionRate\" BETWEEN 0 AND 100) AND (\"CommissionAmount\" IS NULL OR (\"CommissionAmount\" >= 0 AND \"FareAmount\" IS NOT NULL AND \"CommissionAmount\" <= \"FareAmount\"))");
                    table.CheckConstraint("CK_TripFare_Payment", "\"PaymentMethod\" IN (0,1) AND \"PaymentStatus\" BETWEEN 0 AND 3 AND (\"PaymentStatus\" <> 1 OR \"PaidAt\" IS NOT NULL)");
                    table.CheckConstraint("CK_TripFare_Settlement", "\"SettledAt\" IS NULL OR (\"PaymentStatus\" = 1 AND \"PaidAt\" IS NOT NULL AND \"FareAmount\" IS NOT NULL AND \"PlatformSubsidyAmount\" IS NOT NULL AND \"CommissionRate\" IS NOT NULL AND \"CommissionAmount\" IS NOT NULL AND \"SettledAt\" >= \"PaidAt\")");
                    table.ForeignKey(
                        name: "FK_TripFare_DispatchTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DispatchTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DispatchTrips_CustomerIssuer_CustomerSubject_CreatedAt",
                table: "DispatchTrips",
                columns: new[] { "CustomerIssuer", "CustomerSubject", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DispatchTrips_PickupCell_CreatedAt",
                table: "DispatchTrips",
                columns: new[] { "PickupCell", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DispatchTrips_TripCode",
                table: "DispatchTrips",
                column: "TripCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FareRateTiers_VehicleType_FromDistanceMeters",
                table: "FareRateTiers",
                columns: new[] { "VehicleType", "FromDistanceMeters" },
                unique: true,
                filter: "\"IsActive\"");

            migrationBuilder.CreateIndex(
                name: "IX_TripAssignments_DriverId_AcceptedAt",
                table: "TripAssignments",
                columns: new[] { "DriverId", "AcceptedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TripAssignments_DriverSessionId_DriverId",
                table: "TripAssignments",
                columns: new[] { "DriverSessionId", "DriverId" });

            migrationBuilder.CreateIndex(
                name: "IX_TripAssignments_DriverSessionId_EndedAt",
                table: "TripAssignments",
                columns: new[] { "DriverSessionId", "EndedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TripAssignments_VehicleId_DriverId",
                table: "TripAssignments",
                columns: new[] { "VehicleId", "DriverId" });

            migrationBuilder.CreateIndex(
                name: "UX_TripAssignments_ActiveDriver",
                table: "TripAssignments",
                column: "DriverId",
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_TripAssignments_ActiveTrip",
                table: "TripAssignments",
                column: "TripId",
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_TripAssignments_CompletedTrip",
                table: "TripAssignments",
                column: "TripId",
                unique: true,
                filter: "\"Status\" = 3");
            migrationBuilder.Sql("""
                INSERT INTO "TripFare" ("TripId", "PaymentMethod", "PaymentStatus")
                SELECT "Id", "Payment"::smallint, 0 FROM ymo_legacy_trips;

                INSERT INTO "TripAssignments" ("TripId", "DriverId", "DriverSessionId", "Status", "AcceptedAt", "EndedAt", "UpdatedAt")
                SELECT "Id", "DriverId", "DriverSessionId",
                    (CASE "Status" WHEN 1 THEN 0 WHEN 2 THEN 1 WHEN 3 THEN 2 WHEN 4 THEN 3 WHEN 5 THEN 4 END)::smallint,
                    "AssignedAt", CASE WHEN "Status" IN (4,5) THEN "CompletedAt" END,
                    greatest(now(), "CreatedAt", "AssignedAt", "CompletedAt")
                FROM ymo_legacy_trips WHERE "DriverId" IS NOT NULL;

                UPDATE "DispatchTrips" t SET "Status" = CASE WHEN t."Status" = 2 THEN 1 ELSE t."Status" END,
                    "UpdatedAt" = greatest(now(), old."CreatedAt", old."AssignedAt", old."CompletedAt")
                FROM ymo_legacy_trips old WHERE old."Id" = t."Id";
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_DispatchTrips_CancelledBy",
                table: "DispatchTrips",
                sql: "\"CancelledBy\" IS NULL OR \"CancelledBy\" BETWEEN 1 AND 4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DispatchTrips_Distance",
                table: "DispatchTrips",
                sql: "(\"DistanceMeters\" IS NULL OR \"DistanceMeters\" >= 0) AND (\"DurationSeconds\" IS NULL OR \"DurationSeconds\" >= 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DispatchTrips_Times",
                table: "DispatchTrips",
                sql: "\"SearchUntil\" > \"DispatchAt\" AND \"DispatchAt\" >= \"CreatedAt\" AND \"UpdatedAt\" >= \"CreatedAt\" AND (\"EndedAt\" IS NULL OR \"EndedAt\" >= \"CreatedAt\")");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DispatchTrips_Values",
                table: "DispatchTrips",
                sql: "\"Status\" IN (0,1,3,4,5,6) AND \"VehicleType\" IN (1,2) AND length(\"PickupLabel\") > 0 AND length(\"DestinationLabel\") > 0 AND length(\"CustomerIssuer\") > 0 AND length(\"CustomerSubject\") > 0");


            // Validate the final chain at commit so an admin can replace several tiers atomically.
            migrationBuilder.Sql("""
                CREATE FUNCTION ymo_lock_fare_tiers() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    PERFORM pg_advisory_xact_lock(1945728310);
                    RETURN NULL;
                END $$;
                CREATE TRIGGER fare_tiers_write_lock BEFORE INSERT OR UPDATE OR DELETE ON "FareRateTiers"
                    FOR EACH STATEMENT EXECUTE FUNCTION ymo_lock_fare_tiers();

                CREATE FUNCTION ymo_validate_fare_tiers() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM (
                            SELECT "FromDistanceMeters" AS lower_bound, "ToDistanceMeters" AS upper_bound,
                                lag("ToDistanceMeters") OVER w AS previous_upper,
                                row_number() OVER w AS position,
                                count(*) OVER (PARTITION BY "VehicleType") AS total
                            FROM "FareRateTiers" WHERE "IsActive"
                            WINDOW w AS (PARTITION BY "VehicleType" ORDER BY "FromDistanceMeters")
                        ) tiers WHERE (position = 1 AND lower_bound <> 0)
                            OR (position > 1 AND (previous_upper IS NULL OR previous_upper <> lower_bound))
                            OR (position = total AND upper_bound IS NOT NULL)
                            OR (position < total AND upper_bound IS NULL)
                    ) THEN
                        RAISE EXCEPTION 'Active fare tiers must form a continuous chain from zero to infinity.'
                            USING ERRCODE = '23514', CONSTRAINT = 'CK_FareRateTiers_Continuous';
                    END IF;
                    RETURN NULL;
                END $$;
                CREATE CONSTRAINT TRIGGER fare_tiers_continuous AFTER INSERT OR UPDATE OR DELETE ON "FareRateTiers"
                    DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION ymo_validate_fare_tiers();
                """);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A downgrade is only lossless before any trip/rate data is created.
            migrationBuilder.Sql("""
                LOCK TABLE "DispatchTrips", "TripAssignments", "TripFare", "FareRateTiers" IN ACCESS EXCLUSIVE MODE;
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "DispatchTrips") OR EXISTS (SELECT 1 FROM "FareRateTiers") THEN
                        RAISE EXCEPTION 'Cannot collapse populated normalized trip history. Restore a reviewed backup instead.'
                            USING ERRCODE = '23514';
                    END IF;
                END $$;
                DROP TABLE "TripAssignments", "TripFare", "FareRateTiers";
                DROP FUNCTION ymo_lock_fare_tiers(), ymo_validate_fare_tiers();
                DROP INDEX "IX_DispatchTrips_CustomerIssuer_CustomerSubject_CreatedAt";
                DROP INDEX "IX_DispatchTrips_PickupCell_CreatedAt";
                DROP INDEX "IX_DispatchTrips_TripCode";
                ALTER TABLE "DispatchTrips"
                    DROP CONSTRAINT "CK_DispatchTrips_CancelledBy",
                    DROP CONSTRAINT "CK_DispatchTrips_Distance",
                    DROP CONSTRAINT "CK_DispatchTrips_Times",
                    DROP CONSTRAINT "CK_DispatchTrips_Values",
                    DROP COLUMN "CancellationReason", DROP COLUMN "CancelledBy", DROP COLUMN "DistanceMeters",
                    DROP COLUMN "DurationSeconds", DROP COLUMN "PassengerNote", DROP COLUMN "TripCode", DROP COLUMN "UpdatedAt";
                DROP SEQUENCE "DispatchTripCodeSequence";
                ALTER TABLE "DispatchTrips" RENAME COLUMN "EndedAt" TO "CompletedAt";
                ALTER TABLE "DispatchTrips"
                    ALTER COLUMN "VehicleType" TYPE integer,
                    ALTER COLUMN "Status" TYPE integer,
                    ALTER COLUMN "PickupLabel" TYPE character varying(180),
                    ALTER COLUMN "DestinationLabel" TYPE character varying(180),
                    ALTER COLUMN "PickupCell" TYPE character varying(15),
                    ADD COLUMN "AssignedAt" timestamp with time zone,
                    ADD COLUMN "DriverId" uuid,
                    ADD COLUMN "DriverSessionId" uuid,
                    ADD COLUMN "Payment" integer NOT NULL DEFAULT 0;
                CREATE INDEX "IX_DispatchTrips_DriverId_CompletedAt" ON "DispatchTrips" ("DriverId", "CompletedAt");
                CREATE INDEX "IX_DispatchTrips_DriverSessionId_DriverId" ON "DispatchTrips" ("DriverSessionId", "DriverId");
                CREATE UNIQUE INDEX "UX_DispatchTrips_ActiveDriver" ON "DispatchTrips" ("DriverId") WHERE "Status" IN (1,2,3);
                ALTER TABLE "DispatchTrips"
                    ADD CONSTRAINT "CK_DispatchTrips_Assignment" CHECK (
                        ("DriverId" IS NULL) = ("DriverSessionId" IS NULL) AND
                        ("Status" NOT IN (1,2,3,4) OR ("DriverId" IS NOT NULL AND "AssignedAt" IS NOT NULL)) AND
                        ("Status" <> 4 OR "CompletedAt" IS NOT NULL)),
                    ADD CONSTRAINT "CK_DispatchTrips_Times" CHECK (
                        "SearchUntil" > "DispatchAt" AND "DispatchAt" >= "CreatedAt" AND
                        ("CompletedAt" IS NULL OR "CompletedAt" >= "AssignedAt")),
                    ADD CONSTRAINT "CK_DispatchTrips_Values" CHECK (
                        "Status" BETWEEN 0 AND 6 AND "VehicleType" IN (1,2) AND "Payment" IN (0,1) AND
                        length("PickupLabel") > 0 AND length("DestinationLabel") > 0 AND
                        length("CustomerIssuer") > 0 AND length("CustomerSubject") > 0),
                    ADD CONSTRAINT "FK_DispatchTrips_DriverProfiles_DriverId" FOREIGN KEY ("DriverId")
                        REFERENCES "DriverProfiles" ("Id") ON DELETE RESTRICT,
                    ADD CONSTRAINT "FK_DispatchTrips_DriverSessions_DriverSessionId_DriverId" FOREIGN KEY ("DriverSessionId", "DriverId")
                        REFERENCES "DriverSessions" ("Id", "DriverId") ON DELETE RESTRICT;
                """);
        }
    }
}
