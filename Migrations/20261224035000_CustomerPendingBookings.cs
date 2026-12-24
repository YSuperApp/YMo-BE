using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace YMo_BE.Migrations;

public partial class CustomerPendingBookings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Additive metadata to the existing shared trip; no Driver/assignment/session columns.
        migrationBuilder.AddColumn<int>("SeatCount","DispatchTrips","integer",nullable:true);
        migrationBuilder.AddColumn<Guid>("BookingQuoteNonce","DispatchTrips","uuid",nullable:true);
        migrationBuilder.AddColumn<string>("BookingRequestHash","DispatchTrips","character varying(64)",maxLength:64,nullable:true);
        migrationBuilder.AddColumn<string>("BookingTariffVersion","DispatchTrips","character varying(100)",maxLength:100,nullable:true);
        migrationBuilder.AddColumn<int>("BookingVersion","DispatchTrips","integer",nullable:false,defaultValue:0);
        migrationBuilder.DropCheckConstraint("CK_DispatchTrips_Values","DispatchTrips");
        migrationBuilder.AddCheckConstraint("CK_DispatchTrips_Values","DispatchTrips","\"Status\" IN (0,1,3,4,5,6,7) AND \"VehicleType\" IN (1,2) AND length(\"PickupLabel\") > 0 AND length(\"DestinationLabel\") > 0 AND length(\"CustomerIssuer\") > 0 AND length(\"CustomerSubject\") > 0");
        migrationBuilder.AddCheckConstraint("CK_DispatchTrips_CustomerBooking","DispatchTrips","(\"BookingQuoteNonce\" IS NULL AND \"BookingRequestHash\" IS NULL AND \"BookingTariffVersion\" IS NULL AND \"SeatCount\" IS NULL AND \"BookingVersion\" = 0 AND \"Status\" <> 7) OR (\"BookingQuoteNonce\" IS NOT NULL AND \"BookingRequestHash\" IS NOT NULL AND char_length(\"BookingRequestHash\") = 64 AND \"BookingTariffVersion\" IS NOT NULL AND \"BookingVersion\" >= 1 AND \"SeatCount\" IS NOT NULL AND ((\"VehicleType\" = 1 AND \"SeatCount\" = 0) OR (\"VehicleType\" = 2 AND \"SeatCount\" IN (4,7))) AND \"DistanceMeters\" IS NOT NULL AND \"DistanceMeters\" > 0 AND \"DurationSeconds\" IS NOT NULL AND \"DurationSeconds\" > 0)");
        migrationBuilder.CreateIndex("IX_DispatchTrips_BookingQuoteNonce","DispatchTrips","BookingQuoteNonce",unique:true,filter:"\"BookingQuoteNonce\" IS NOT NULL");
        migrationBuilder.CreateIndex("UX_DispatchTrips_ActiveCustomerBooking","DispatchTrips",new[]{"CustomerIssuer","CustomerSubject"},
            unique:true,filter:"\"BookingQuoteNonce\" IS NOT NULL AND \"Status\" IN (0,1,3,7)");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never silently discard trip metadata or change a pending trip into a live dispatch.
        migrationBuilder.Sql("""
            DO $$ BEGIN
                IF EXISTS(SELECT 1 FROM "DispatchTrips" WHERE "BookingQuoteNonce" IS NOT NULL OR "Status"=7) THEN
                    RAISE EXCEPTION 'Customer bookings exist; rollback would lose booking data.';
                END IF;
            END $$;
            """);
        migrationBuilder.DropIndex("IX_DispatchTrips_BookingQuoteNonce","DispatchTrips");
        migrationBuilder.DropIndex("UX_DispatchTrips_ActiveCustomerBooking","DispatchTrips");
        migrationBuilder.DropCheckConstraint("CK_DispatchTrips_CustomerBooking","DispatchTrips");
        migrationBuilder.DropCheckConstraint("CK_DispatchTrips_Values","DispatchTrips");
        migrationBuilder.AddCheckConstraint("CK_DispatchTrips_Values","DispatchTrips","\"Status\" IN (0,1,3,4,5,6) AND \"VehicleType\" IN (1,2) AND length(\"PickupLabel\") > 0 AND length(\"DestinationLabel\") > 0 AND length(\"CustomerIssuer\") > 0 AND length(\"CustomerSubject\") > 0");
        migrationBuilder.DropColumn("BookingVersion","DispatchTrips");
        migrationBuilder.DropColumn("BookingTariffVersion","DispatchTrips");
        migrationBuilder.DropColumn("BookingRequestHash","DispatchTrips");
        migrationBuilder.DropColumn("BookingQuoteNonce","DispatchTrips");
        migrationBuilder.DropColumn("SeatCount","DispatchTrips");
    }
}
