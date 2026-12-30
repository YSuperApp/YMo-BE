using System.Data;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Services;

public sealed class AdminTripsService(AppDbContext db,TimeProvider clock)
{
    public async Task<AdminTripPage> ListAsync(AdminTripListInput input,CancellationToken ct)
    {
        var today=DriverTime.LocalDate(clock.GetUtcNow());
        var status=input.Status?.Trim();var search=input.Search?.Trim().TrimStart('#').ToLowerInvariant();
        if(input.Page is <1 or >10000||input.PageSize is <1 or >50||input.Search?.Length>150||
            !string.IsNullOrEmpty(status)&&!Enum.GetNames<DispatchTripStatus>().Contains(status)||
            input.FromDate>input.ToDate||input.FromDate is{} from&&(from.Year<2000||from>today)||input.ToDate is{} to&&(to.Year<2000||to>today))
            throw new BusinessException("TRIP_FILTER_INVALID","Kiểm tra bộ lọc chuyến xe, ngày và phân trang.",400);
        var query=db.DispatchTrips.AsNoTracking();
        if(!string.IsNullOrEmpty(status)){var selected=Enum.Parse<DispatchTripStatus>(status);query=query.Where(t=>t.Status==selected);}
        if(input.FromDate is{} startDate){var start=DriverTime.DayBounds(startDate).Start;query=query.Where(t=>t.CreatedAt>=start);}
        if(input.ToDate is{} endDate){var end=DriverTime.DayBounds(endDate).End;query=query.Where(t=>t.CreatedAt<end);}
        if(!string.IsNullOrEmpty(search)){
            Guid? id=Guid.TryParse(search,out var parsed)?parsed:null;
            query=query.Where(t=>t.TripCode.ToLower().Contains(search)||id.HasValue&&t.Id==id||
                t.Assignments.Any(a=>db.DriverProfiles.Any(d=>d.Id==a.DriverId&&d.FullName!=null&&d.FullName.ToLower().Contains(search)))||
                db.Set<CustomerProfile>().Any(c=>c.Issuer==t.CustomerIssuer&&c.Subject==t.CustomerSubject&&c.DisplayName!=null&&c.DisplayName.ToLower().Contains(search)));
        }
        await using var transaction=await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead,ct);
        var count=await query.CountAsync(ct);
        var items=await query.OrderByDescending(t=>t.CreatedAt).ThenByDescending(t=>t.Id).Skip((input.Page-1)*input.PageSize).Take(input.PageSize)
            .Select(t=>new AdminOverviewTrip(t.Id,t.TripCode,t.VehicleType==VehicleType.Motorcycle?"bike":"car",t.Status.ToString(),
                t.Assignments.OrderByDescending(a=>a.AcceptedAt).ThenByDescending(a=>a.Id)
                    .Select(a=>db.DriverProfiles.Where(d=>d.Id==a.DriverId).Select(d=>d.FullName).FirstOrDefault()).FirstOrDefault()??"Chưa có tài xế",
                db.Set<CustomerProfile>().Where(c=>c.Issuer==t.CustomerIssuer&&c.Subject==t.CustomerSubject).Select(c=>c.DisplayName).FirstOrDefault()??"Khách hàng YMo",
                t.Fare==null?null:t.Fare.FareAmount,t.CreatedAt,t.PickupLabel,t.DestinationLabel)).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return new(items,input.Page,input.PageSize,count);
    }
}
