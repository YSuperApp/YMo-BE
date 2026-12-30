using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.Dispatch;

namespace YMo_BE.Services.Customers;

public sealed class CustomerPushProcessor(AppDbContext db,ICustomerPushTransport transport,IOptions<CustomerPushOptions> options,TimeProvider clock)
{
    public async Task TickAsync(CancellationToken ct) {
        if(!options.Value.Enabled)return;
        var now=clock.GetUtcNow();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "CustomerPushDelivery" ("Id","NotificationId","DeviceId","Status","Attempts","NextAttemptAt")
            SELECT gen_random_uuid(),n."Id",d."Id",'pending',0,{now}
            FROM "CustomerNotification" n JOIN "CustomerPushDevice" d
              ON d."CustomerIssuer"=n."CustomerIssuer" AND d."CustomerSubject"=n."CustomerSubject"
            WHERE d."Active" AND d."ExpiresAt">{now} AND d."RegisteredAt"<=n."CreatedAt"
              AND n."ExpiresAt">{now} AND n."ReadAt" IS NULL
              AND NOT EXISTS (SELECT 1 FROM "CustomerPushDelivery" q WHERE q."NotificationId"=n."Id" AND q."DeviceId"=d."Id")
            ORDER BY n."CreatedAt" LIMIT 500
            ON CONFLICT ("NotificationId","DeviceId") DO NOTHING
            """,ct);
        var ids=await db.CustomerPushDeliveries.AsNoTracking().Where(x=>(x.Status=="pending"||x.Status=="receipt")&&x.NextAttemptAt<=now)
            .OrderBy(x=>x.NextAttemptAt).Take(100).Select(x=>x.Id).ToListAsync(ct);
        foreach(var id in ids)await DeliverAsync(id,ct);
    }
    private async Task DeliverAsync(Guid id,CancellationToken ct) {
        db.ChangeTracker.Clear();await using var tx=await db.Database.BeginTransactionAsync(ct);
        var delivery=await db.CustomerPushDeliveries.FromSqlInterpolated($"SELECT * FROM \"CustomerPushDelivery\" WHERE \"Id\"={id} FOR UPDATE SKIP LOCKED").SingleOrDefaultAsync(ct);
        var now=clock.GetUtcNow();
        if(delivery==null||delivery.Status is not ("pending" or "receipt")||delivery.NextAttemptAt>now)return;
        var notice=await db.CustomerNotifications.SingleAsync(x=>x.Id==delivery.NotificationId,ct);
        var device=await db.CustomerPushDevices.FromSqlInterpolated($"SELECT * FROM \"CustomerPushDevice\" WHERE \"Id\"={delivery.DeviceId} FOR UPDATE").SingleAsync(ct);
        var trip=await db.DispatchTrips.FromSqlInterpolated($"SELECT * FROM \"DispatchTrips\" WHERE \"Id\"={notice.TripId} FOR UPDATE").SingleAsync(ct);
        if(!device.Active||device.ExpiresAt<=now||notice.ExpiresAt<=now||notice.ReadAt!=null||
            device.CustomerIssuer!=notice.CustomerIssuer||device.CustomerSubject!=notice.CustomerSubject||
            trip.Status==DispatchTripStatus.Cancelled||notice.Kind.StartsWith("reminder-")&&trip.Status!=DispatchTripStatus.PendingDispatch) {
            delivery.Status="skipped";
        } else {
            var receipt=delivery.Status=="receipt";
            var result=receipt&&delivery.TicketId!=null?await transport.ReceiptAsync(delivery.TicketId,ct):await transport.SendAsync(device,notice,ct);
            delivery.Attempts++;
            if(result.Revoke)device.Active=false;
            if(result.Status=="receipt"){delivery.Status="receipt";delivery.TicketId=result.Ticket;delivery.Attempts=0;delivery.NextAttemptAt=now.AddSeconds(15);}
            else if(result.Status=="retry"&&delivery.Attempts<8) {
                delivery.NextAttemptAt=now.AddSeconds(Math.Min(300,5*Math.Pow(2,delivery.Attempts)));
            } else delivery.Status=result.Status=="delivered"?"delivered":"failed";
        }
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);
    }
}
