using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

public sealed class CustomerRatingService(AppDbContext db, TimeProvider clock, IConfiguration config)
{
    private static BusinessException Unavailable()=>new("RATING_UNAVAILABLE","Chức năng đánh giá chưa khả dụng.",503);
    private static BusinessException Missing()=>new("TRIP_NOT_FOUND","Không tìm thấy chuyến đi.",404);
    private static BusinessException Conflict(string code,string message)=>new(code,message,409);
    private static CustomerTripRatingResponse Response(CustomerTripRating rating)=>new(rating.Stars,rating.Comment,rating.CreatedAt);
    private bool SubmissionsEnabled=>config.GetValue("CustomerRatings:Enabled",true);
    private async Task<bool> SchemaReadyAsync(CancellationToken ct)
    {
        // Never make a receipt depend on a rating migration that has not been applied.
        try {return (await db.Database.GetAppliedMigrationsAsync(ct)).Contains(CustomerRatingInitialization.Migration);}
        catch(DbException) {return false;}
    }
    private static bool Eligible(DispatchTrip trip,TripAssignment? assignment)=>
        trip.BookingQuoteNonce!=null && trip.Status==DispatchTripStatus.Completed && trip.EndedAt!=null &&
        assignment is {Status:TripAssignmentStatus.Completed, EndedAt:not null} &&
        trip.Fare is {PaymentMethod:DispatchPayment.Cash,PaymentStatus:TripPaymentStatus.Paid,PaidAt:not null};

    public async Task<(bool CanRate,CustomerTripRatingResponse? Rating)> ReadForReceiptAsync(DispatchTrip trip,TripAssignment? assignment,CancellationToken ct)
    {
        if(!Eligible(trip,assignment)||!await SchemaReadyAsync(ct))return (false,null);
        try {
            var existing=await db.CustomerTripRatings.AsNoTracking().SingleOrDefaultAsync(x=>x.TripId==trip.Id,ct);
            return existing is null?(SubmissionsEnabled,null):(false,Response(existing));
        } catch(DbException) {return (false,null);}
    }

    public async Task<IReadOnlyDictionary<Guid,int>> ReadStarsAsync(Guid[] tripIds,CancellationToken ct)
    {
        if(tripIds.Length==0||!await SchemaReadyAsync(ct))return new Dictionary<Guid,int>();
        try {
            return await db.CustomerTripRatings.AsNoTracking().Where(x=>tripIds.Contains(x.TripId))
                .ToDictionaryAsync(x=>x.TripId,x=>x.Stars,ct);
        } catch(DbException) {return new Dictionary<Guid,int>();}
    }

    public async Task<CustomerTripRatingResponse> SubmitAsync(CustomerIdentity owner,Guid tripId,CreateCustomerRatingInput input,CancellationToken ct)
    {
        if(!SubmissionsEnabled||!await SchemaReadyAsync(ct))throw Unavailable();
        var comment=string.IsNullOrWhiteSpace(input.Comment)?null:input.Comment.Trim();
        if(input.Stars is <1 or >5 || input.Comment?.Length>500 ||
            comment?.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t'))==true)
            throw new BusinessException("RATING_INVALID","Điểm đánh giá hoặc nhận xét không hợp lệ.",400);

        await using var tx=await db.Database.BeginTransactionAsync(ct);
        // Lock only an owner-owned row; no caller-controlled driver, fare or assignment identity.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"DispatchTrips\" WHERE \"Id\"={tripId} AND \"CustomerIssuer\"={owner.Issuer} AND \"CustomerSubject\"={owner.Subject} AND \"BookingQuoteNonce\" IS NOT NULL FOR UPDATE",ct);
        var trip=await db.DispatchTrips.AsNoTracking().Include(x=>x.Assignments).SingleOrDefaultAsync(x=>
            x.Id==tripId&&x.CustomerIssuer==owner.Issuer&&x.CustomerSubject==owner.Subject&&x.BookingQuoteNonce!=null,ct)??throw Missing();
        var completed=trip.Assignments.Where(x=>x.Status==TripAssignmentStatus.Completed).ToArray();
        var assignment=completed.Length==1?completed[0]:null;
        if(!Eligible(trip,assignment))throw Conflict("TRIP_NOT_RATABLE","Chỉ có thể đánh giá chuyến đã hoàn thành và xác nhận thanh toán.");

        var existing=await db.CustomerTripRatings.AsNoTracking().SingleOrDefaultAsync(x=>x.TripId==tripId,ct);
        if(existing!=null) {
            if(existing.Stars!=input.Stars||existing.Comment!=comment)throw Conflict("TRIP_ALREADY_RATED","Chuyến này đã được đánh giá.");
            await tx.CommitAsync(ct);return Response(existing);
        }
        var driverId=assignment!.DriverId;
        // Different trips of the same driver serialize here. Only update existing aggregate fields, never wallet/session/profile details.
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"DriverProfiles\" WHERE \"Id\"={driverId} FOR UPDATE",ct);
        var profile=await db.DriverProfiles.AsNoTracking().SingleOrDefaultAsync(x=>x.Id==driverId,ct)??throw Unavailable();
        var totals=await db.CustomerTripRatings.AsNoTracking().Where(x=>x.DriverId==driverId).GroupBy(x=>x.DriverId)
            .Select(g=>new { Count=g.LongCount(),Stars=g.Sum(x=>(decimal)x.Stars),
                LegacyCount=g.Sum(x=>(long)x.LegacyRatingCount),LegacyTotal=g.Sum(x=>x.LegacyRatingTotal) }).SingleOrDefaultAsync(ct);
        // Preserve a pre-existing aggregate once (as recorded, with its original precision), then use the exact new star sum.
        // No cumulative rounding drift, no treating the default 5.0 as a vote.
        var legacyCount=totals is null?profile.RatingCount:0;
        var legacyTotal=profile.AverageRating*legacyCount;
        var priorCount=legacyCount+(totals?.Count??0)+(totals?.LegacyCount??0);
        var priorTotal=legacyTotal+(totals?.Stars??0)+(totals?.LegacyTotal??0);
        if(totals is not null && (priorCount!=profile.RatingCount ||
            Round(priorTotal/priorCount)!=profile.AverageRating))
            throw Conflict("DRIVER_RATING_STATE_CHANGED","Điểm tài xế đang được đồng bộ. Vui lòng thử lại sau.");
        if(priorCount>=int.MaxValue)throw Unavailable();
        var count=checked((int)(priorCount+1));
        var average=Round((priorTotal+input.Stars)/count);
        var rating=new CustomerTripRating {TripId=tripId,DriverId=driverId,Stars=input.Stars,Comment=comment,
            CreatedAt=clock.GetUtcNow(),LegacyRatingCount=legacyCount,LegacyRatingTotal=legacyTotal};
        db.CustomerTripRatings.Add(rating);
        await db.SaveChangesAsync(ct);
        var updated=await db.DriverProfiles.Where(x=>x.Id==driverId).ExecuteUpdateAsync(s=>s
            .SetProperty(x=>x.AverageRating,average).SetProperty(x=>x.RatingCount,count),ct);
        if(updated!=1)throw Unavailable();
        await tx.CommitAsync(ct);
        return Response(rating);
    }
    private static decimal Round(decimal value)=>Math.Round(value,2,MidpointRounding.AwayFromZero);
}
