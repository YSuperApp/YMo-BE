using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    public partial class CustomerFareSeatTiers : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Narrow additive change: preserve old and inactive rows as SeatCount=0.
            // Do not modify the Driver vehicle enum, trips, or any other table.
            migrationBuilder.AddColumn<int>(
                name: "SeatCount", table: "FareRateTiers", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddCheckConstraint(
                name: "CK_FareRateTiers_SeatCount", table: "FareRateTiers",
                sql: "\"VehicleType\" = 1 AND \"SeatCount\" = 0 OR \"VehicleType\" = 2 AND \"SeatCount\" IN (0,4,7)");
            migrationBuilder.DropIndex(name: "IX_FareRateTiers_VehicleType_FromDistanceMeters", table: "FareRateTiers");
            migrationBuilder.CreateIndex(name: "IX_FareRateTiers_VehicleType_SeatCount_FromDistanceMeters",
                table: "FareRateTiers", columns: new[] { "VehicleType", "SeatCount", "FromDistanceMeters" },
                unique: true, filter: "\"IsActive\"");
            migrationBuilder.Sql(ContinuousValidation("\"VehicleType\", \"SeatCount\""));
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Dropping the class discriminator after class-specific data exists is lossy.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM "FareRateTiers" WHERE "SeatCount" <> 0) THEN
                        RAISE EXCEPTION 'Cannot remove fare class while class-specific rates exist.';
                    END IF;
                END $$;
                """);
            migrationBuilder.Sql(ContinuousValidation("\"VehicleType\""));
            migrationBuilder.DropIndex(name: "IX_FareRateTiers_VehicleType_SeatCount_FromDistanceMeters", table: "FareRateTiers");
            migrationBuilder.DropCheckConstraint(name: "CK_FareRateTiers_SeatCount", table: "FareRateTiers");
            migrationBuilder.DropColumn(name: "SeatCount", table: "FareRateTiers");
            migrationBuilder.CreateIndex(name: "IX_FareRateTiers_VehicleType_FromDistanceMeters", table: "FareRateTiers",
                columns: new[] { "VehicleType", "FromDistanceMeters" }, unique: true, filter: "\"IsActive\"");
        }

        private static string ContinuousValidation(string partition) => $$"""
            CREATE OR REPLACE FUNCTION ymo_validate_fare_tiers() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM (
                        SELECT "FromDistanceMeters" AS lower_bound, "ToDistanceMeters" AS upper_bound,
                            lag("ToDistanceMeters") OVER w AS previous_upper,
                            row_number() OVER w AS position,
                            count(*) OVER (PARTITION BY {{partition}}) AS total
                        FROM "FareRateTiers" WHERE "IsActive"
                        WINDOW w AS (PARTITION BY {{partition}} ORDER BY "FromDistanceMeters")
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
            """;
    }
}
