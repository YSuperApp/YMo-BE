using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

public sealed record HostNotificationOptions(string ServiceKey)
{
    public static HostNotificationOptions? Load(IConfiguration c)
    {
        if(!c.GetValue<bool>("HostNotifications:Dev:Enabled"))return null;
        var host=CustomerHostSettings.Load(c);
        var key=c["HostNotifications:Dev:ServiceKey"];
        if(host is null||!CustomerHostSettings.Opaque(key)||key==host.ServiceKey||key==host.BffKey)
            throw new InvalidOperationException("Exact DEV host and independent notification key required.");
        return new(key!);
    }
}
public enum HostDeliveryResult { Delivered, Retry, PermanentFailure }

public sealed class HostNotificationTransport(HttpClient http,HostNotificationOptions settings)
{
    public const string Endpoint="https://ysuper-be-dev.onrender.com/api/internal/v1/notifications/ymo";
    public async Task<HostDeliveryResult> SendAsync(HostTripOutbox.Message item,CancellationToken ct)
    {
        using var request=new HttpRequestMessage(HttpMethod.Post,Endpoint);
        request.Headers.Authorization=new AuthenticationHeaderValue("YSuper-Notification",settings.ServiceKey);
        request.Content=new StringContent(JsonSerializer.Serialize(new {
            eventId=item.EventId,source="ymo",type="trip.completed",issuer=CustomerHostSettings.Issuer,
            subject=item.Subject,occurredAt=item.OccurredAt.ToUniversalTime(),correlationId=item.EventId,version=1
        }),Encoding.UTF8,"application/json");
        try
        {
            using var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(response.StatusCode==HttpStatusCode.NoContent)return HostDeliveryResult.Delivered;
            return response.StatusCode==HttpStatusCode.TooManyRequests||response.StatusCode==HttpStatusCode.RequestTimeout||
                (int)response.StatusCode>=500?HostDeliveryResult.Retry:HostDeliveryResult.PermanentFailure;
        }
        catch(HttpRequestException){return HostDeliveryResult.Retry;}
        catch(OperationCanceledException) when(!ct.IsCancellationRequested){return HostDeliveryResult.Retry;}
    }
}
public sealed class HostNotificationWorker(IServiceScopeFactory scopes,ILogger<HostNotificationWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested)
        {
            try{
                await using var scope=scopes.CreateAsyncScope();
                var store=scope.ServiceProvider.GetRequiredService<HostTripOutbox>();
                var item=await store.ClaimAsync(DateTimeOffset.UtcNow,stoppingToken);
                if(item is not null){
                    var result=await scope.ServiceProvider.GetRequiredService<HostNotificationTransport>().SendAsync(item,stoppingToken);
                    var saved=await store.FinishAsync(item,result,DateTimeOffset.UtcNow,stoppingToken);
                    if(!saved||result==HostDeliveryResult.PermanentFailure||
                        (result==HostDeliveryResult.Retry&&item.Attempts>=HostTripOutbox.MaxAttempts))
                        logger.LogWarning("Host notification reconciliation pending.");
                }
            }catch(OperationCanceledException)when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception){logger.LogWarning("Host notification delivery deferred.");}
            await Task.Delay(TimeSpan.FromSeconds(5),stoppingToken);
        }
    }
}
