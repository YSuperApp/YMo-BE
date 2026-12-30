using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using WebPush;
using WebPush.Model;
using YMo_BE.Entities;
using YMo_BE.DTOs.Customers;

namespace YMo_BE.Services.Customers;

public sealed class CustomerPushOptions
{
    public bool Enabled {get;set;}=true;
    public string? ExpoAccessToken {get;set;}
    public string? VapidPublicKey {get;set;}
    public string? VapidPrivateKey {get;set;}
    public string? VapidSubject {get;set;}
    public bool WebReady=>Enabled&&!string.IsNullOrWhiteSpace(VapidPublicKey)&&!string.IsNullOrWhiteSpace(VapidPrivateKey)&&!string.IsNullOrWhiteSpace(VapidSubject);
}
public sealed record CustomerPushResult(string Status,string? Ticket=null,bool Revoke=false);
public interface ICustomerPushTransport
{
    Task<CustomerPushResult> SendAsync(CustomerPushDevice device,CustomerNotification notice,CancellationToken ct);
    Task<CustomerPushResult> ReceiptAsync(string ticket,CancellationToken ct);
}
public sealed class CustomerPushTransport(HttpClient http,IOptions<CustomerPushOptions> options,TimeProvider clock) : ICustomerPushTransport
{
    public async Task<CustomerPushResult> SendAsync(CustomerPushDevice device,CustomerNotification notice,CancellationToken ct) {
        if(!options.Value.Enabled)return new("retry");
        if(device.Kind=="expo")return await ExpoAsync("send",new {
            to=device.Endpoint,title=notice.Title,body=notice.Body,sound="default",channelId="customer_bookings",priority="high",
            ttl=Math.Max(1,(int)Math.Min(600,(notice.ExpiresAt-clock.GetUtcNow()).TotalSeconds)),
            data=new{tripId=notice.TripId,notificationId=notice.Id},collapseId=notice.Id.ToString(),
        },null,ct);
        if(!options.Value.WebReady)return new("retry");
        CustomerNotificationService.Validate(new(device.Kind,device.Endpoint,device.P256dh,device.Auth));
        try {
            using var client=new WebPushClient(http);
            var payload=JsonSerializer.Serialize(new {title=notice.Title,body=notice.Body,tag=notice.Id.ToString(),url="/schedule"});
            await client.SendNotificationAsync(new PushSubscription(device.Endpoint,device.P256dh,device.Auth),payload,
                new Dictionary<string,object>{{"vapidDetails",new VapidDetails(options.Value.VapidSubject,options.Value.VapidPublicKey,options.Value.VapidPrivateKey)},
                    {"TTL",Math.Max(1,(int)Math.Min(600,(notice.ExpiresAt-clock.GetUtcNow()).TotalSeconds))}},ct);
            return new("delivered");
        }
        catch(WebPushException ex) when(ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound){return new("failed",Revoke:true);}
        catch(WebPushException ex) when((int)ex.StatusCode==429||(int)ex.StatusCode>=500){return new("retry");}
        catch(WebPushException){return new("failed");}
        catch(HttpRequestException){return new("retry");}
        catch(ArgumentException){return new("failed");}
        catch(InvalidEncryptionDetailsException){return new("failed",Revoke:true);}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return new("retry");}
    }
    public Task<CustomerPushResult> ReceiptAsync(string ticket,CancellationToken ct)=>ExpoAsync("getReceipts",new{ids=new[]{ticket}},ticket,ct);
    private async Task<CustomerPushResult> ExpoAsync(string action,object payload,string? ticket,CancellationToken ct) {
        try {
            using var request=new HttpRequestMessage(HttpMethod.Post,"https://exp.host/--/api/v2/push/"+action){Content=JsonContent.Create(payload)};
            if(!string.IsNullOrWhiteSpace(options.Value.ExpoAccessToken))request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",options.Value.ExpoAccessToken);
            using var response=await http.SendAsync(request,ct);
            if(!response.IsSuccessStatusCode)return new((int)response.StatusCode>=500||(int)response.StatusCode==429?"retry":"failed");
            using var json=await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct),cancellationToken:ct);
            if(!json.RootElement.TryGetProperty("data",out var data))return new("retry");
            if(ticket!=null){if(!data.TryGetProperty(ticket,out data))return new("retry");}
            else if(data.ValueKind==JsonValueKind.Array&&data.GetArrayLength()>0)data=data[0];
            if(data.TryGetProperty("status",out var status)&&status.GetString()=="ok") {
                if(ticket!=null)return new("delivered");
                if(data.TryGetProperty("id",out var id)&&id.GetString() is {} value&&value.Length<=200)return new("receipt",value);
                return new("retry");
            }
            var error=data.TryGetProperty("details",out var details)&&details.TryGetProperty("error",out var code)?code.GetString():null;
            return new(error=="MessageRateExceeded"?"retry":"failed",Revoke:error=="DeviceNotRegistered");
        }
        catch(HttpRequestException){return new("retry");}
        catch(JsonException){return new("retry");}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return new("retry");}
    }
}
