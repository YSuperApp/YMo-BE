using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

public sealed partial class CustomerBookingService
{
    private static BusinessException InvalidHistory()=>new("HISTORY_INVALID","Tham số lịch sử chuyến không hợp lệ.",400);
    private IQueryable<DispatchTrip> HistoryQuery(CustomerIdentity owner)=>Owned(owner).AsNoTracking().Where(t=>
        t.Status==DispatchTripStatus.Completed||t.Status==DispatchTripStatus.Cancelled||t.Status==DispatchTripStatus.Unmatched);

    // Stable keyset uses the DB timestamp's full precision and primary key; never offset or trust a cursor for ownership.
    private static (DateTimeOffset At,Guid Id) ParseCursor(string value)
    {
        if(value.Length>52)throw InvalidHistory();
        var parts=value.Split(':');
        if(parts.Length!=2||!long.TryParse(parts[0],NumberStyles.None,CultureInfo.InvariantCulture,out var ticks)
           ||ticks<=0||ticks>DateTimeOffset.MaxValue.Ticks||!Guid.TryParseExact(parts[1],"N",out var id)||id==Guid.Empty)
            throw InvalidHistory();
        return (new DateTimeOffset(ticks,TimeSpan.Zero),id);
    }
    public async Task<CustomerTripHistoryPage> HistoryAsync(CustomerIdentity owner,int limit,string? cursor,CancellationToken ct)
    {
        RequireEnabled();
        if(limit is <1 or >50)throw InvalidHistory();
        var query=HistoryQuery(owner);
        if(cursor is not null)
        {
            var (at,id)=ParseCursor(cursor);
            query=query.Where(t=>t.CreatedAt<at||(t.CreatedAt==at&&t.Id.CompareTo(id)<0));
        }
        // Projection avoids loading collections, profile data and receipt/rating queries for each list entry.
        var rows=await query.OrderByDescending(t=>t.CreatedAt).ThenByDescending(t=>t.Id).Take(limit+1)
            .Select(t=>new { t.Id,t.TripCode,t.Status,t.SeatCount,t.PickupLabel,t.DestinationLabel,t.CreatedAt,
                Amount=t.Fare==null?null:t.Fare.FareAmount,
                Payment=t.Fare==null?(TripPaymentStatus?)null:t.Fare.PaymentStatus }).ToListAsync(ct);
        var items=rows.Take(limit).Select(r=>{
            if(r.Amount is not decimal amount||amount<=0||amount>10000000000m||r.Payment is null)
                throw new BusinessException("BOOKING_DATA_UNAVAILABLE","Thông tin chuyến đi chưa đầy đủ.",503);
            var service=r.SeatCount switch {0=>"motorbike",4=>"car4",7=>"car7",_=>throw InvalidHistory()};
            var status=r.Status switch {DispatchTripStatus.Completed=>"completed",DispatchTripStatus.Cancelled=>"cancelled",DispatchTripStatus.Unmatched=>"unmatched",_=>throw InvalidHistory()};
            var payment=r.Payment switch {TripPaymentStatus.Paid=>"paid",TripPaymentStatus.Cancelled=>"cancelled",TripPaymentStatus.Failed=>"failed",_=>"pending"};
            return new CustomerHistoryItem(r.Id,r.TripCode,status,service,r.PickupLabel,r.DestinationLabel,checked((long)amount),
                CustomerFarePolicy.Currency,payment,r.CreatedAt);
        }).ToArray();
        var next=rows.Count>limit?rows[limit-1].CreatedAt.UtcTicks.ToString(CultureInfo.InvariantCulture)+":"+rows[limit-1].Id.ToString("N"):null;
        return new(items,next);
    }
    public async Task<CustomerHistoryDetail> HistoryDetailAsync(CustomerIdentity owner,Guid id,CancellationToken ct)
    {
        RequireEnabled();
        var trip=await HistoryQuery(owner).SingleOrDefaultAsync(t=>t.Id==id,ct)??throw Missing();
        // Return prior stops only on this authenticated, terminal detail; recomputation and explicit confirmation are required.
        static bool Valid(double lat,double lng)=>double.IsFinite(lat)&&double.IsFinite(lng)&&lat is >=-90 and <=90&&lng is >=-180 and <=180;
        CustomerRebookStops? rebook=Valid(trip.PickupLatitude,trip.PickupLongitude)&&Valid(trip.DestinationLatitude,trip.DestinationLongitude)&&
            (trip.PickupLatitude!=trip.DestinationLatitude||trip.PickupLongitude!=trip.DestinationLongitude)
            ?new(new(trip.PickupLatitude,trip.PickupLongitude),new(trip.DestinationLatitude,trip.DestinationLongitude)):null;
        return new(await MapAsync(trip,ct),rebook);
    }
}
