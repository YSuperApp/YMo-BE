using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

public sealed partial class CustomerBookingService
{
    private static BusinessException InvalidScheduleQuery()=>new("SCHEDULE_QUERY_INVALID","Bộ lọc lịch đặt xe không hợp lệ.",400);
    public async Task<CustomerSchedulePage> SchedulesAsync(CustomerIdentity owner,string status,int limit,string? cursor,CancellationToken ct)
    {
        RequireEnabled();
        if(status is not ("upcoming" or "cancelled")||limit is <1 or >50)throw InvalidScheduleQuery();
        var all=db.DispatchTrips.AsNoTracking().Where(t=>t.CustomerIssuer==owner.Issuer&&t.CustomerSubject==owner.Subject&&t.BookingQuoteNonce!=null&&t.ScheduledPickupAt!=null);
        var upcoming=all.Where(t=>t.Status==DispatchTripStatus.PendingDispatch||t.Status==DispatchTripStatus.Searching||t.Status==DispatchTripStatus.Assigned||t.Status==DispatchTripStatus.InProgress);
        var cancelled=all.Where(t=>t.Status==DispatchTripStatus.Cancelled);
        var upcomingCount=await upcoming.CountAsync(ct);var cancelledCount=await cancelled.CountAsync(ct);
        var query=status=="upcoming"?upcoming:cancelled;
        if(cursor!=null) {
            var parts=cursor.Split(':');
            if(cursor.Length>52||parts.Length!=2||!long.TryParse(parts[0],NumberStyles.None,CultureInfo.InvariantCulture,out var ticks)||
                ticks<=0||ticks>DateTimeOffset.MaxValue.Ticks||!Guid.TryParseExact(parts[1],"N",out var id)||id==Guid.Empty)throw InvalidScheduleQuery();
            var at=new DateTimeOffset(ticks,TimeSpan.Zero);
            query=status=="upcoming"?query.Where(t=>t.ScheduledPickupAt>at||t.ScheduledPickupAt==at&&t.Id.CompareTo(id)>0)
                :query.Where(t=>t.ScheduledPickupAt<at||t.ScheduledPickupAt==at&&t.Id.CompareTo(id)<0);
        }
        var ordered=status=="upcoming"?query.OrderBy(t=>t.ScheduledPickupAt).ThenBy(t=>t.Id):query.OrderByDescending(t=>t.ScheduledPickupAt).ThenByDescending(t=>t.Id);
        var rows=await ordered.Take(limit+1).Select(t=>new{t.Id,t.TripCode,t.Status,t.SeatCount,t.PickupLabel,t.DestinationLabel,t.DistanceMeters,
            t.ScheduledPickupAt,t.CreatedAt,Amount=t.Fare==null?null:t.Fare.FareAmount}).ToListAsync(ct);
        var items=rows.Take(limit).Select(r=>{
            if(r.Amount is not {} amount||amount<=0||amount>10000000000m||r.DistanceMeters is not >0||r.ScheduledPickupAt==null)
                throw new BusinessException("BOOKING_DATA_UNAVAILABLE","Thông tin lịch đặt xe chưa đầy đủ.",503);
            var service=r.SeatCount switch{0=>"motorbike",4=>"car4",7=>"car7",_=>throw InvalidScheduleQuery()};
            var state=r.Status switch{DispatchTripStatus.PendingDispatch=>"scheduled",DispatchTripStatus.Cancelled=>"cancelled",DispatchTripStatus.Searching=>"searching",DispatchTripStatus.Assigned=>"assigned",DispatchTripStatus.InProgress=>"in-progress",_=>throw InvalidScheduleQuery()};
            return new CustomerScheduleItem(r.Id,r.TripCode,state,service,r.PickupLabel,r.DestinationLabel,checked((long)amount),CustomerFarePolicy.Currency,r.DistanceMeters.Value,r.ScheduledPickupAt.Value,r.CreatedAt);
        }).ToArray();
        var next=rows.Count>limit?rows[limit-1].ScheduledPickupAt!.Value.UtcTicks.ToString(CultureInfo.InvariantCulture)+":"+rows[limit-1].Id.ToString("N"):null;
        return new(items,next,upcomingCount,cancelledCount);
    }
}
