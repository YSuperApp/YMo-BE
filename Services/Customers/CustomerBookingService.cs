using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

// Phase06 persists a customer-owned request but intentionally does not activate matching or payments.
public sealed class CustomerBookingService(AppDbContext db, CustomerQuoteTokens quotes, DispatchGrid grid,
    IOptions<DispatchOptions> dispatch, TimeProvider clock, IHostEnvironment env, IConfiguration config)
{
    private void RequireEnabled() {
        if(!env.IsDevelopment()||!config.GetValue<bool>("CustomerBookings:Enabled"))
            throw new BusinessException("BOOKING_UNAVAILABLE","Chức năng đặt xe thử nghiệm chưa được bật.",503);
    }
    private static BusinessException Invalid()=>new("BOOKING_INVALID","Thông tin xác nhận chuyến đi không hợp lệ.",400);
    private static BusinessException Missing()=>new("TRIP_NOT_FOUND","Không tìm thấy chuyến đi.",404);
    private static BusinessException Conflict(string code,string message)=>new(code,message,409);
    private static bool Label(string? s)=>s is not null&&s.Trim().Length is >0 and <=200&&!s.Any(char.IsControl);
    private static string Hash(CreateCustomerBookingInput input) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(input)));
    private IQueryable<DispatchTrip> Owned(CustomerIdentity owner)=>db.DispatchTrips.Where(x=>
        x.CustomerIssuer==owner.Issuer&&x.CustomerSubject==owner.Subject&&x.BookingQuoteNonce!=null);

    private Task<int> LockOwner(CustomerIdentity owner,CancellationToken ct) {
        var lockKey=JsonSerializer.Serialize(new[]{"customer-booking-v1",owner.Issuer,owner.Subject});
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))",ct);
    }

    public async Task<CustomerBookingResponse> CreateAsync(CustomerIdentity owner,CreateCustomerBookingInput input,CancellationToken ct)
    {
        RequireEnabled();
        if(input.RequestId==Guid.Empty||string.IsNullOrWhiteSpace(input.QuoteId)||input.QuoteId.Length>4096||
            input.Route?.Origin is null||input.Route.Destination is null||!Label(input.PickupLabel)||!Label(input.DestinationLabel)||
            input.PaymentMethod!="cash"||input.ServiceId is not ("motorbike" or "car4" or "car7")) throw Invalid();
        var normalized=input with {PickupLabel=input.PickupLabel.Trim(),DestinationLabel=input.DestinationLabel.Trim()};
        var hash=Hash(normalized);
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        // Serialize all attempts per authenticated customer, not just the same request ID.
        await LockOwner(owner,ct);
        var existing=await db.DispatchTrips.AsNoTracking().SingleOrDefaultAsync(x=>x.CustomerIssuer==owner.Issuer&&
            x.CustomerSubject==owner.Subject&&x.RequestId==input.RequestId,ct);
        if(existing is not null) {
            // Identical retry is safe even after quote expiry/redeploy; do not retain raw quote token in DB.
            if(existing.BookingRequestHash!=hash) throw Conflict("BOOKING_REQUEST_REUSED","Mã yêu cầu đã được dùng cho hành trình khác.");
            await tx.CommitAsync(ct);return Map(existing);
        }
        if(await db.DispatchTrips.AnyAsync(x=>x.CustomerIssuer==owner.Issuer&&x.CustomerSubject==owner.Subject&&
            (x.Status==DispatchTripStatus.PendingDispatch||x.Status==DispatchTripStatus.Searching||x.Status==DispatchTripStatus.Assigned||x.Status==DispatchTripStatus.InProgress),ct))
            throw Conflict("ACTIVE_BOOKING_EXISTS","Bạn đang có một chuyến chưa kết thúc.");
        // The owner-bound ticket carries the exact route hash, trusted points, actual route metrics and fare.
        var claims=quotes.Verify(input.QuoteId,input.Route,input.ServiceId,owner);
        if(await db.DispatchTrips.AnyAsync(x=>x.BookingQuoteNonce==claims.Nonce,ct))
            throw Conflict("QUOTE_ALREADY_USED","Báo giá đã được sử dụng. Vui lòng tính lại.");
        // For manually entered addresses persist the signed route's address rather than a client alias.
        var pickup=input.Route.Origin.Address?.Trim()??normalized.PickupLabel;
        var destination=input.Route.Destination.Address?.Trim()??normalized.DestinationLabel;
        if(!Label(pickup)||!Label(destination))throw Invalid();
        var now=clock.GetUtcNow();
        var trip=new DispatchTrip {
            RequestId=input.RequestId,CustomerIssuer=owner.Issuer,CustomerSubject=owner.Subject,
            BookingQuoteNonce=claims.Nonce,BookingRequestHash=hash,BookingTariffVersion=claims.TariffVersion,BookingVersion=1,
            VehicleType=input.ServiceId=="motorbike"?VehicleType.Motorcycle:VehicleType.Car,
            SeatCount=input.ServiceId switch {"car4"=>4,"car7"=>7,_=>0},
            PickupLatitude=claims.Pickup.Latitude,PickupLongitude=claims.Pickup.Longitude,
            DestinationLatitude=claims.Destination.Latitude,DestinationLongitude=claims.Destination.Longitude,
            PickupLabel=pickup,DestinationLabel=destination,
            DistanceMeters=claims.DistanceMeters,DurationSeconds=claims.DurationSeconds,
            PickupCell=grid.Cell(claims.Pickup.Latitude,claims.Pickup.Longitude,dispatch.Value.H3Resolution),
            Status=DispatchTripStatus.PendingDispatch,CreatedAt=now,UpdatedAt=now,DispatchAt=now,
            NextAttemptAt=now,SearchUntil=now.AddSeconds(dispatch.Value.SearchLifetimeSeconds),
        };
        trip.Fare=new TripFare {TripId=trip.Id,FareAmount=claims.Amount,PaymentMethod=DispatchPayment.Cash,PaymentStatus=TripPaymentStatus.Pending};
        db.DispatchTrips.Add(trip);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
        return Map(trip);
    }

    public async Task<CustomerActiveBookingResponse> ActiveAsync(CustomerIdentity owner,CancellationToken ct) {
        RequireEnabled();
        var trip=await Owned(owner).AsNoTracking().Where(x=>x.Status==DispatchTripStatus.PendingDispatch||
            x.Status==DispatchTripStatus.Searching||x.Status==DispatchTripStatus.Assigned||x.Status==DispatchTripStatus.InProgress)
            .OrderByDescending(x=>x.CreatedAt).FirstOrDefaultAsync(ct);
        return new(trip is null?null:Map(trip));
    }
    public async Task<CustomerBookingResponse> GetAsync(CustomerIdentity owner,Guid id,CancellationToken ct) {
        RequireEnabled();
        return Map(await Owned(owner).AsNoTracking().SingleOrDefaultAsync(x=>x.Id==id,ct)??throw Missing());
    }
    public async Task<CustomerBookingResponse> CancelAsync(CustomerIdentity owner,Guid id,CancellationToken ct) {
        RequireEnabled();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await LockOwner(owner,ct);
        // Only lock this owner's new booking. Never run Driver settlement or mutate assignment/session.
        var trip=await db.DispatchTrips.FromSqlInterpolated($"SELECT * FROM \"DispatchTrips\" WHERE \"Id\"={id} AND \"CustomerIssuer\"={owner.Issuer} AND \"CustomerSubject\"={owner.Subject} AND \"BookingQuoteNonce\" IS NOT NULL FOR UPDATE")
            .SingleOrDefaultAsync(ct)??throw Missing();
        if(trip.Status==DispatchTripStatus.Cancelled){await tx.CommitAsync(ct);return Map(trip);}
        if(trip.Status!=DispatchTripStatus.PendingDispatch)throw Conflict("TRIP_CANNOT_CANCEL","Chuyến không còn ở trạng thái chờ xác nhận điều phối.");
        var now=clock.GetUtcNow();
        trip.Status=DispatchTripStatus.Cancelled;trip.CancelledBy=TripCancellationActor.Customer;
        trip.CancellationReason="Khách hàng hủy yêu cầu.";trip.EndedAt=now;trip.UpdatedAt=now;trip.BookingVersion++;
        if(trip.Fare is {PaymentStatus:TripPaymentStatus.Pending} fare)fare.PaymentStatus=TripPaymentStatus.Cancelled;
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return Map(trip);
    }
    private static CustomerBookingResponse Map(DispatchTrip trip) {
        if(trip.Fare?.FareAmount is not decimal amount||trip.DistanceMeters is not int distance||trip.DurationSeconds is not int duration||
            trip.BookingVersion<1||trip.SeatCount is null)throw new BusinessException("BOOKING_DATA_UNAVAILABLE","Thông tin chuyến đi chưa đầy đủ.",503);
        var service=trip.SeatCount switch {0=>"motorbike",4=>"car4",7=>"car7",_=>throw Invalid()};
        var status=trip.Status switch {DispatchTripStatus.PendingDispatch=>"pending-dispatch",DispatchTripStatus.Cancelled=>"cancelled",
            DispatchTripStatus.Searching=>"searching",DispatchTripStatus.Assigned=>"assigned",DispatchTripStatus.InProgress=>"in-progress",
            DispatchTripStatus.Completed=>"completed",DispatchTripStatus.Unmatched=>"unmatched",_=>"arrived"};
        return new(trip.Id,trip.TripCode,status,trip.BookingVersion,service,trip.PickupLabel,trip.DestinationLabel,distance,duration,
            checked((long)amount),CustomerFarePolicy.Currency,"cash",trip.Fare.PaymentStatus==TripPaymentStatus.Cancelled?"cancelled":
            trip.Fare.PaymentStatus==TripPaymentStatus.Paid?"paid":trip.Fare.PaymentStatus==TripPaymentStatus.Failed?"failed":"pending",trip.CreatedAt,trip.UpdatedAt);
    }
}
