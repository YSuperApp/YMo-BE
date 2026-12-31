using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

public sealed class HostTripOutbox(AppDbContext db)
{
    public const int MaxAttempts=6;
    public sealed class Message
    {
        public Guid EventId {get;set;}
        public Guid Subject {get;set;}
        public DateTimeOffset OccurredAt {get;set;}
        public int Attempts {get;set;}
        public Guid? LeaseId {get;set;}
    }

    // Called only within the existing trip/driver/wallet transaction. No network or external credential here.
    public async Task EnqueueCompletionAsync(DispatchTrip trip,DateTimeOffset now,CancellationToken ct)
    {
        if(trip.BookingQuoteNonce is null||trip.Status!=DispatchTripStatus.Completed||trip.EndedAt is null||
            trip.CustomerIssuer!=CustomerHostSettings.Issuer||!CustomerHostSettings.Subject(trip.CustomerSubject))return;
        if(db.Database.CurrentTransaction is null)throw new InvalidOperationException("Transaction required.");
        var user=Guid.ParseExact(trip.CustomerSubject,"D");var at=DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO public."HostNotificationOutbox" ("EventId","Subject","OccurredAt","Attempts","NextAttemptAt")
            VALUES ({trip.Id},{user},{at},0,{at}) ON CONFLICT ("EventId") DO NOTHING
            """,ct);
    }

    public async Task<Message?> ClaimAsync(DateTimeOffset now,CancellationToken ct)
    {
        now=now.ToUniversalTime();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        // Expired final lease (worker died) and stale events are durable dead letters, not lost or retried indefinitely.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE public."HostNotificationOutbox" SET "DeadAt"={now},"LeaseId"=NULL,"LeaseUntil"=NULL
            WHERE "DeliveredAt" IS NULL AND "DeadAt" IS NULL AND ("LeaseUntil" IS NULL OR "LeaseUntil"<={now})
              AND ("Attempts">={MaxAttempts} OR "OccurredAt"<{now.AddDays(-7)})
            """,ct);
        var rows=await db.Database.SqlQuery<Message>($"""
            SELECT "EventId","Subject","OccurredAt","Attempts","LeaseId" FROM public."HostNotificationOutbox"
            WHERE "DeliveredAt" IS NULL AND "DeadAt" IS NULL AND "Attempts"<{MaxAttempts}
              AND "NextAttemptAt"<={now} AND ("LeaseUntil" IS NULL OR "LeaseUntil"<={now})
            ORDER BY "NextAttemptAt","EventId" LIMIT 1 FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct);
        var item=rows.SingleOrDefault();
        if(item is not null)
        {
            item.LeaseId=Guid.NewGuid();item.Attempts++;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."HostNotificationOutbox" SET "LeaseId"={item.LeaseId},"LeaseUntil"={now.AddSeconds(60)},"Attempts"={item.Attempts}
                WHERE "EventId"={item.EventId}
                """,ct);
        }
        await tx.CommitAsync(ct);return item;
    }

    public async Task<bool> FinishAsync(Message item,HostDeliveryResult result,DateTimeOffset now,CancellationToken ct)
    {
        if(item.LeaseId is null)return false;
        now=now.ToUniversalTime();
        if(result==HostDeliveryResult.Delivered)
            return await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."HostNotificationOutbox" SET "DeliveredAt"={now},"LeaseId"=NULL,"LeaseUntil"=NULL
                WHERE "EventId"={item.EventId} AND "LeaseId"={item.LeaseId} AND "DeliveredAt" IS NULL AND "DeadAt" IS NULL
                """,ct)==1;
        if(result==HostDeliveryResult.PermanentFailure || item.Attempts>=MaxAttempts)
            return await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE public."HostNotificationOutbox" SET "DeadAt"={now},"LeaseId"=NULL,"LeaseUntil"=NULL
                WHERE "EventId"={item.EventId} AND "LeaseId"={item.LeaseId} AND "DeliveredAt" IS NULL AND "DeadAt" IS NULL
                """,ct)==1;
        var next=now.AddSeconds(10*Math.Pow(2,Math.Clamp(item.Attempts-1,0,5)));
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE public."HostNotificationOutbox" SET "NextAttemptAt"={next},"LeaseId"=NULL,"LeaseUntil"=NULL
            WHERE "EventId"={item.EventId} AND "LeaseId"={item.LeaseId} AND "DeliveredAt" IS NULL AND "DeadAt" IS NULL
            """,ct)==1;
    }
}
