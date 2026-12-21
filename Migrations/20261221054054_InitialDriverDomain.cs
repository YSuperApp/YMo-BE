using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class InitialDriverDomain : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DriverAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Username = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    PasswordHash = table.Column<string>(type: "text", nullable: false),
                    LastLoginAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LastLoginDevice = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverAccounts", x => x.Id);
                    table.CheckConstraint("CK_DriverAccounts_NormalizedEmail", "\"Username\" = lower(btrim(\"Username\")) AND position('@' in \"Username\") > 1");
                });

            migrationBuilder.CreateTable(
                name: "DriverProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AccountId = table.Column<Guid>(type: "uuid", nullable: false),
                    FullName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    AvatarUrl = table.Column<string>(type: "text", nullable: true),
                    DateOfBirth = table.Column<DateOnly>(type: "date", nullable: true),
                    Gender = table.Column<int>(type: "integer", nullable: true),
                    OperatingArea = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    IsOnline = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    AverageRating = table.Column<decimal>(type: "numeric(3,2)", precision: 3, scale: 2, nullable: false, defaultValue: 0m),
                    RatingCount = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverProfiles", x => x.Id);
                    table.CheckConstraint("CK_DriverProfiles_Gender", "\"Gender\" IS NULL OR \"Gender\" BETWEEN 0 AND 3");
                    table.CheckConstraint("CK_DriverProfiles_Rating", "\"AverageRating\" BETWEEN 0 AND 5 AND \"RatingCount\" >= 0");
                    table.CheckConstraint("CK_DriverProfiles_Status", "\"Status\" BETWEEN 0 AND 5 AND (NOT \"IsOnline\" OR \"Status\" = 3)");
                    table.ForeignKey(
                        name: "FK_DriverProfiles_DriverAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "DriverAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DriverVehicles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleType = table.Column<int>(type: "integer", nullable: false),
                    Brand = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Color = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    LicensePlate = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    SeatCount = table.Column<int>(type: "integer", nullable: true),
                    Images = table.Column<string>(type: "jsonb", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverVehicles", x => x.Id);
                    table.UniqueConstraint("AK_DriverVehicles_Id_DriverId", x => new { x.Id, x.DriverId });
                    table.CheckConstraint("CK_DriverVehicles_Seats", "\"SeatCount\" IS NULL OR \"SeatCount\" BETWEEN 1 AND 64");
                    table.CheckConstraint("CK_DriverVehicles_Status", "\"Status\" BETWEEN 0 AND 5");
                    table.CheckConstraint("CK_DriverVehicles_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
                    table.CheckConstraint("CK_DriverVehicles_Type", "\"VehicleType\" IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_DriverVehicles_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DriverDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: true),
                    IdentityCard = table.Column<string>(type: "jsonb", nullable: true),
                    VehicleRegistration = table.Column<string>(type: "jsonb", nullable: true),
                    DrivingLicense = table.Column<string>(type: "jsonb", nullable: true),
                    VehicleInspection = table.Column<string>(type: "jsonb", nullable: true),
                    Contract = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverDocuments", x => x.Id);
                    table.CheckConstraint("CK_DriverDocuments_Scope", "(\"VehicleId\" IS NULL AND \"VehicleRegistration\" IS NULL AND \"VehicleInspection\" IS NULL) OR (\"VehicleId\" IS NOT NULL AND \"IdentityCard\" IS NULL AND \"DrivingLicense\" IS NULL AND \"Contract\" IS NULL)");
                    table.CheckConstraint("CK_DriverDocuments_Times", "\"UpdatedAt\" >= \"CreatedAt\"");
                    table.ForeignKey(
                        name: "FK_DriverDocuments_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverDocuments_DriverVehicles_VehicleId_DriverId",
                        columns: x => new { x.VehicleId, x.DriverId },
                        principalTable: "DriverVehicles",
                        principalColumns: new[] { "Id", "DriverId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DriverSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DriverId = table.Column<Guid>(type: "uuid", nullable: false),
                    VehicleId = table.Column<Guid>(type: "uuid", nullable: false),
                    VerificationResult = table.Column<string>(type: "jsonb", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP"),
                    EndedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TotalOnlineSeconds = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L),
                    CompletedTripCount = table.Column<int>(type: "integer", nullable: false, defaultValue: 0),
                    Status = table.Column<int>(type: "integer", nullable: false, defaultValue: 1)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverSessions", x => x.Id);
                    table.CheckConstraint("CK_DriverSessions_EndTime", "\"EndedAt\" IS NULL OR \"EndedAt\" >= \"StartedAt\"");
                    table.CheckConstraint("CK_DriverSessions_Lifecycle", "(\"EndedAt\" IS NULL AND \"Status\" IN (1, 4) AND \"TotalOnlineSeconds\" = 0 AND \"CompletedTripCount\" = 0) OR (\"EndedAt\" IS NOT NULL AND \"Status\" IN (2, 3))");
                    table.CheckConstraint("CK_DriverSessions_Totals", "\"TotalOnlineSeconds\" >= 0 AND \"CompletedTripCount\" >= 0");
                    table.CheckConstraint("CK_DriverSessions_Verified", "(jsonb_typeof(\"VerificationResult\") = 'object' AND \"VerificationResult\"->'FaceMatched' = 'true'::jsonb AND \"VerificationResult\"->'LivenessPassed' = 'true'::jsonb AND jsonb_typeof(\"VerificationResult\"->'ReferenceId') = 'string' AND length(\"VerificationResult\"->>'ReferenceId') BETWEEN 1 AND 200 AND jsonb_typeof(\"VerificationResult\"->'VerifiedAt') = 'string' AND length(\"VerificationResult\"->>'VerifiedAt') > 0) IS TRUE");
                    table.ForeignKey(
                        name: "FK_DriverSessions_DriverProfiles_DriverId",
                        column: x => x.DriverId,
                        principalTable: "DriverProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DriverSessions_DriverVehicles_VehicleId_DriverId",
                        columns: x => new { x.VehicleId, x.DriverId },
                        principalTable: "DriverVehicles",
                        principalColumns: new[] { "Id", "DriverId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DriverAccounts_Username",
                table: "DriverAccounts",
                column: "Username",
                unique: true);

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

            migrationBuilder.CreateIndex(
                name: "IX_DriverProfiles_AccountId",
                table: "DriverProfiles",
                column: "AccountId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverSessions_DriverId_StartedAt",
                table: "DriverSessions",
                columns: new[] { "DriverId", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverSessions_VehicleId_DriverId",
                table: "DriverSessions",
                columns: new[] { "VehicleId", "DriverId" });

            migrationBuilder.CreateIndex(
                name: "UX_DriverSessions_Open",
                table: "DriverSessions",
                column: "DriverId",
                unique: true,
                filter: "\"EndedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DriverVehicles_DriverId",
                table: "DriverVehicles",
                column: "DriverId",
                unique: true);

            // Defense in depth: a provider verification reference can authorize only one session.
            migrationBuilder.Sql("""
                CREATE UNIQUE INDEX "UX_DriverSessions_VerificationReference"
                ON "DriverSessions" (("VerificationResult"->>'ReferenceId'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DriverDocuments");

            migrationBuilder.DropTable(
                name: "DriverSessions");

            migrationBuilder.DropTable(
                name: "DriverVehicles");

            migrationBuilder.DropTable(
                name: "DriverProfiles");

            migrationBuilder.DropTable(
                name: "DriverAccounts");
        }
    }
}
