using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.DTOs.Customers;
using YMo_BE.Entities;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

public sealed class CustomerNotificationService(AppDbContext db,TimeProvider clock)
{
    private IQueryable<CustomerNotification> Owned(CustomerIdentity owner)=>db.CustomerNotifications.Where(x=>x.CustomerIssuer==owner.Issuer&&x.CustomerSubject==owner.Subject);
    public async Task<CustomerNotificationPage> ListAsync(CustomerIdentity owner,CancellationToken ct) {
        var query=Owned(owner).AsNoTracking();
        var items=await query.OrderByDescending(x=>x.CreatedAt).ThenByDescending(x=>x.Id).Take(50)
            .Select(x=>new CustomerNotificationItem(x.Id,x.TripId,x.Kind,x.Title,x.Body,x.CreatedAt,x.ReadAt)).ToListAsync(ct);
        return new(items,await query.CountAsync(x=>x.ReadAt==null,ct));
    }
    public async Task ReadAsync(CustomerIdentity owner,Guid id,CancellationToken ct) {
        var changed=await Owned(owner).Where(x=>x.Id==id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ReadAt,x=>x.ReadAt??clock.GetUtcNow()),ct);
        if(changed==0)throw new BusinessException("NOTIFICATION_NOT_FOUND","Không tìm thấy thông báo.",404);
    }
    public Task ReadAllAsync(CustomerIdentity owner,CancellationToken ct) {
        var now=clock.GetUtcNow();
        return Owned(owner).Where(x=>x.ReadAt==null).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.ReadAt,(DateTimeOffset?)now),ct);
    }
    public static void Validate(CustomerPushRegistration input) {
        if(input.Endpoint is null||input.Endpoint.Length>2048)throw Invalid();
        if(input.Kind=="expo") {
            if(input.P256dh!=null||input.Auth!=null||!Regex.IsMatch(input.Endpoint,@"^(ExpoPushToken|ExponentPushToken)\[[a-zA-Z0-9_-]{1,220}\]$"))throw Invalid();
            return;
        }
        if(input.Kind!="web"||!Uri.TryCreate(input.Endpoint,UriKind.Absolute,out var uri)||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!=""||uri.Fragment!="")throw Invalid();
        // Subscription endpoints are untrusted input. Only known browser push services may be contacted.
        if(uri.Host is not ("fcm.googleapis.com" or "updates.push.services.mozilla.com" or "web.push.apple.com")&&
            !uri.Host.EndsWith(".notify.windows.com",StringComparison.OrdinalIgnoreCase))throw Invalid();
        static byte[] Key(string? value,int length) {
            if(value is null||value.Length>128||!Regex.IsMatch(value,@"^[A-Za-z0-9_-]+={0,2}$"))throw Invalid();
            try{var bytes=Convert.FromBase64String(value.Replace('-','+').Replace('_','/').PadRight((value.Length+3)/4*4,'='));if(bytes.Length!=length)throw Invalid();return bytes;}
            catch(FormatException){throw Invalid();}
        }
        if(Key(input.P256dh,65)[0]!=4)throw Invalid();Key(input.Auth,16);
    }
    private static BusinessException Invalid()=>new("PUSH_DEVICE_INVALID","Thiết bị nhận thông báo không hợp lệ.",400);
    public async Task<Guid> RegisterAsync(CustomerIdentity owner,CustomerPushRegistration input,CancellationToken ct) {
        Validate(input);
        var fingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input.Kind+":"+input.Endpoint)));
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"customer-push:"+fingerprint},0))",ct);
        var device=await db.CustomerPushDevices.SingleOrDefaultAsync(x=>x.Fingerprint==fingerprint&&x.Active,ct);
        if(device!=null&&(device.CustomerIssuer!=owner.Issuer||device.CustomerSubject!=owner.Subject)) {
            device.Active=false;await db.SaveChangesAsync(ct);device=null;
        }
        var now=clock.GetUtcNow();
        if(device==null) {
            if(await db.CustomerPushDevices.CountAsync(x=>x.CustomerIssuer==owner.Issuer&&x.CustomerSubject==owner.Subject&&x.Active&&x.ExpiresAt>now,ct)>=20)
                throw new BusinessException("PUSH_DEVICE_LIMIT","Đã đạt giới hạn thiết bị nhận thông báo.",409);
            device=new(){CustomerIssuer=owner.Issuer,CustomerSubject=owner.Subject,Kind=input.Kind,Fingerprint=fingerprint,Endpoint=input.Endpoint,RegisteredAt=now};
            db.CustomerPushDevices.Add(device);
        }
        device.P256dh=input.P256dh;device.Auth=input.Auth;device.ExpiresAt=now.AddDays(30);
        await db.SaveChangesAsync(ct);await tx.CommitAsync(ct);return device.Id;
    }
    public Task RevokeAsync(CustomerIdentity owner,Guid id,CancellationToken ct)=>db.CustomerPushDevices
        .Where(x=>x.Id==id&&x.CustomerIssuer==owner.Issuer&&x.CustomerSubject==owner.Subject).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.Active,false),ct);
}
