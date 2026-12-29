using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Entities;

namespace YMo_BE.Services.Customers;

public sealed class CustomerScheduleProcessor(AppDbContext db,IOptions<DispatchOptions> options,TimeProvider clock)
{
    public async Task TickAsync(CancellationToken ct)
    {
        if(!options.Value.Enabled)return;
        var now=clock.GetUtcNow();var ten=now.AddMinutes(10);var thirty=now.AddMinutes(30);
        var ids=await db.DispatchTrips.AsNoTracking().Where(t=>t.Status==DispatchTripStatus.PendingDispatch&&t.BookingQuoteNonce!=null&&t.ScheduledPickupAt!=null&&
            (t.ScheduledPickupAt<=now ||
            t.ScheduledPickupAt<=ten&&t.CreatedAt<=t.ScheduledPickupAt.Value.AddMinutes(-10)&&!db.CustomerNotifications.Any(n=>n.TripId==t.Id&&n.Kind=="reminder-10") ||
            t.ScheduledPickupAt>ten&&t.ScheduledPickupAt<=thirty&&t.CreatedAt<=t.ScheduledPickupAt.Value.AddMinutes(-30)&&!db.CustomerNotifications.Any(n=>n.TripId==t.Id&&n.Kind=="reminder-30")))
            .OrderBy(t=>t.ScheduledPickupAt).Select(t=>t.Id).Take(100).ToListAsync(ct);
        foreach(var id in ids)await ProcessAsync(id,ct);
    }
    private async Task ProcessAsync(Guid id,CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        // The same trip row lock is used by cancellation; all state/event writes commit together.
        var trip=await db.DispatchTrips.FromSqlInterpolated($"SELECT * FROM \"DispatchTrips\" WHERE \"Id\"={id} FOR UPDATE")
            .SingleOrDefaultAsync(ct);
        if(trip is not {Status:DispatchTripStatus.PendingDispatch,ScheduledPickupAt:{} pickup,BookingQuoteNonce:not null})return;
        var now=clock.GetUtcNow();
        if(now>=pickup) {
            trip.Status=DispatchTripStatus.Searching;trip.DispatchAt=now;trip.NextAttemptAt=now;
            trip.SearchUntil=now.AddSeconds(options.Value.SearchLifetimeSeconds);trip.UpdatedAt=now;
            CustomerBookingVersion.Advance(trip);
            await NotifyAsync(trip,"dispatched","Đến giờ đặt xe","YMo đang tự động tìm tài xế cho chuyến xe đã đặt lịch của bạn.",now,now.AddMinutes(15),ct);
        }
        else if(now>=pickup.AddMinutes(-10)&&trip.CreatedAt<=pickup.AddMinutes(-10))
            await NotifyAsync(trip,"reminder-10","Còn 10 phút đến giờ đặt xe","Chuyến xe đã đặt lịch sẽ được tự động gửi tìm tài xế khi đến giờ đón. Bạn có thể xem hoặc hủy lịch trong YMo.",now,pickup,ct);
        else if(now>=pickup.AddMinutes(-30)&&now<pickup.AddMinutes(-10)&&trip.CreatedAt<=pickup.AddMinutes(-30))
            await NotifyAsync(trip,"reminder-30","Còn 30 phút đến giờ đặt xe","Bạn có lịch đón xe sau khoảng 30 phút. Vui lòng kiểm tra điểm đón và thời gian trong YMo.",now,pickup.AddMinutes(-10),ct);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
    private async Task NotifyAsync(DispatchTrip trip,string kind,string title,string body,DateTimeOffset now,DateTimeOffset expires,CancellationToken ct)
    {
        if(await db.CustomerNotifications.AnyAsync(n=>n.TripId==trip.Id&&n.Kind==kind,ct))return;
        db.CustomerNotifications.Add(new(){TripId=trip.Id,CustomerIssuer=trip.CustomerIssuer,CustomerSubject=trip.CustomerSubject,
            Kind=kind,Title=title,Body=body,CreatedAt=now,ExpiresAt=expires});
    }
}

public sealed class CustomerScheduleWorker(IServiceScopeFactory scopes,IHostEnvironment env,IConfiguration config,ILogger<CustomerScheduleWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested) {
            try {
                if(env.IsDevelopment()&&config.GetValue<bool>("CustomerBookings:Enabled")) {
                    await using var scope=scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<CustomerScheduleProcessor>().TickAsync(stoppingToken);
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception){log.LogWarning("Customer schedule/notification cycle deferred; dependencies unavailable.");}
            try{await Task.Delay(TimeSpan.FromSeconds(5),stoppingToken);}catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
        }
    }
}

// Push provider timeouts must never delay a scheduled trip entering dispatch.
public sealed class CustomerPushWorker(IServiceScopeFactory scopes,IHostEnvironment env,IConfiguration config,ILogger<CustomerPushWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        while(!stoppingToken.IsCancellationRequested) {
            try {
                if(env.IsDevelopment()&&config.GetValue<bool>("CustomerBookings:Enabled")) {
                    await using var scope=scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<CustomerPushProcessor>().TickAsync(stoppingToken);
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception){log.LogWarning("Customer push cycle deferred; delivery remains queued.");}
            try{await Task.Delay(TimeSpan.FromSeconds(5),stoppingToken);}catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
        }
    }
}
