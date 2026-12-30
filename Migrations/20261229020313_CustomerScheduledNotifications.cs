using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations
{
    /// <inheritdoc />
    public partial class CustomerScheduledNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomerNotification",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerIssuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CustomerSubject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerNotification", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerNotification_DispatchTrips_TripId",
                        column: x => x.TripId,
                        principalTable: "DispatchTrips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CustomerPushDevice",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerIssuer = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    CustomerSubject = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Endpoint = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    P256dh = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Auth = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    RegisteredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerPushDevice", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CustomerPushDelivery",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    NotificationId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeviceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextAttemptAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TicketId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerPushDelivery", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerPushDelivery_CustomerNotification_NotificationId",
                        column: x => x.NotificationId,
                        principalTable: "CustomerNotification",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CustomerPushDelivery_CustomerPushDevice_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "CustomerPushDevice",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DispatchTrips_Status_ScheduledPickupAt",
                table: "DispatchTrips",
                columns: new[] { "Status", "ScheduledPickupAt" },
                filter: "\"BookingQuoteNonce\" IS NOT NULL AND \"ScheduledPickupAt\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerNotification_CustomerIssuer_CustomerSubject_Created~",
                table: "CustomerNotification",
                columns: new[] { "CustomerIssuer", "CustomerSubject", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerNotification_TripId_Kind",
                table: "CustomerNotification",
                columns: new[] { "TripId", "Kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPushDelivery_DeviceId",
                table: "CustomerPushDelivery",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPushDelivery_NotificationId_DeviceId",
                table: "CustomerPushDelivery",
                columns: new[] { "NotificationId", "DeviceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPushDelivery_Status_NextAttemptAt",
                table: "CustomerPushDelivery",
                columns: new[] { "Status", "NextAttemptAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPushDevice_CustomerIssuer_CustomerSubject",
                table: "CustomerPushDevice",
                columns: new[] { "CustomerIssuer", "CustomerSubject" });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerPushDevice_Fingerprint",
                table: "CustomerPushDevice",
                column: "Fingerprint",
                unique: true,
                filter: "\"Active\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerPushDelivery");

            migrationBuilder.DropTable(
                name: "CustomerNotification");

            migrationBuilder.DropTable(
                name: "CustomerPushDevice");

            migrationBuilder.DropIndex(
                name: "IX_DispatchTrips_Status_ScheduledPickupAt",
                table: "DispatchTrips");
        }
    }
}
