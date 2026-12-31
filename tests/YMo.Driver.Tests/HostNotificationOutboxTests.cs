using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;
public sealed class HostNotificationOutboxTests(PostgresFixture postgres):IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task TransactionalCompletionRetryLeaseAndDeadLetter()
    {
        var h=new DispatchTestHarness(postgres){HostNotifications=true};var driver=await h.Online();
        var owner=new CustomerIdentity(CustomerHostSettings.Issuer,Guid.NewGuid().ToString("D"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var route=new CustomerRouteInput(new(10.7769,106.7009),new(10.7901,106.6809),"TWO_WHEELER");
        var quote=tokens.Issue(route,new CustomerRoute("TWO_WHEELER",1500,300,"test"),"motorbike",12000,DateTimeOffset.UtcNow.AddMinutes(5),owner);
        var input=new CreateCustomerBookingInput(Guid.NewGuid(),quote.QuoteId,"motorbike",route,"Fixture pickup","Fixture destination","cash");
        await using var db=postgres.Context();
        var cfg=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{["CustomerBookings:Enabled"]="true"}).Build();
        var service=new CustomerBookingService(db,tokens,new(),Options.Create(h.Settings),h.Sessions.Clock,new DevEnvironment(),cfg,
            new DispatchBookingService(db,new(),h.Sessions.Clock,Options.Create(h.Settings),h.Events,h.Inbox,h.Sessions.Service(db)));
        var trip=await service.CreateAsync(owner,input,default);var store=new HostTripOutbox(db);
        var now=h.Sessions.Clock.GetUtcNow();
        Assert.Null(await store.ClaimAsync(now,default));
        Assert.NotNull(await h.Run(s=>s.TryOfferAsync(trip.Id,new(driver.DriverId,120,700),default)));
        await h.Run(s=>s.AcceptAsync(driver.DriverId,trip.Id,default));
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Arrived,default));
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.InProgress,default));
        Assert.Null(await store.ClaimAsync(now,default));
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Completed,default));
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Completed,default));
        var first=Assert.IsType<HostTripOutbox.Message>(await store.ClaimAsync(now,default));
        Assert.Equal(trip.Id,first.EventId);Assert.Equal(Guid.Parse(owner.Subject),first.Subject);Assert.Equal(1,first.Attempts);
        await using var otherDb=postgres.Context();var otherStore=new HostTripOutbox(otherDb);
        Assert.Null(await otherStore.ClaimAsync(now,default));
        Assert.True(await store.FinishAsync(first,HostDeliveryResult.Retry,now,default));
        Assert.Null(await otherStore.ClaimAsync(now.AddSeconds(1),default));
        var second=Assert.IsType<HostTripOutbox.Message>(await otherStore.ClaimAsync(now.AddSeconds(11),default));
        Assert.Equal(first.EventId,second.EventId);Assert.Equal(2,second.Attempts);
        Assert.False(await store.FinishAsync(first,HostDeliveryResult.Delivered,now.AddSeconds(12),default));
        var third=Assert.IsType<HostTripOutbox.Message>(await store.ClaimAsync(now.AddSeconds(72),default));
        Assert.Equal(first.EventId,third.EventId);Assert.Equal(3,third.Attempts);
        Assert.False(await otherStore.FinishAsync(second,HostDeliveryResult.Delivered,now.AddSeconds(73),default));
        Assert.True(await store.FinishAsync(third,HostDeliveryResult.PermanentFailure,now.AddSeconds(74),default));
        Assert.Null(await store.ClaimAsync(now.AddHours(1),default));
        Assert.Equal("paid",(await service.GetAsync(owner,trip.Id,default)).PaymentStatus);
    }

    [Fact]
    public async Task TransportUsesExactEndpointMinimalEnvelopeAndRetryClassification()
    {
        var key=Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+','-').Replace('/','_');
        var handler=new RecordingHandler();using var client=new HttpClient(handler);
        var transport=new HostNotificationTransport(client,new(key));
        var item=new HostTripOutbox.Message{EventId=Guid.NewGuid(),Subject=Guid.NewGuid(),OccurredAt=DateTimeOffset.UtcNow};
        handler.Status=HttpStatusCode.ServiceUnavailable;Assert.Equal(HostDeliveryResult.Retry,await transport.SendAsync(item,default));
        handler.Status=HttpStatusCode.NoContent;Assert.Equal(HostDeliveryResult.Delivered,await transport.SendAsync(item,default));
        handler.Status=HttpStatusCode.Conflict;Assert.Equal(HostDeliveryResult.PermanentFailure,await transport.SendAsync(item,default));
        Assert.Equal(HostNotificationTransport.Endpoint,handler.Uri);
        Assert.Equal("YSuper-Notification",handler.Scheme);Assert.True(handler.Key==key);
        using var json=JsonDocument.Parse(handler.Body!);var root=json.RootElement;
        Assert.Equal(item.EventId,root.GetProperty("eventId").GetGuid());
        Assert.Equal(item.EventId,root.GetProperty("correlationId").GetGuid());
        Assert.Equal(item.Subject,root.GetProperty("subject").GetGuid());
        Assert.Equal(8,root.EnumerateObject().Count());
        Assert.Equal("trip.completed",root.GetProperty("type").GetString());
    }
    private sealed class RecordingHandler:HttpMessageHandler
    {
        public HttpStatusCode Status {get;set;}
        public string? Uri,Scheme,Key,Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)
        {Uri=request.RequestUri?.AbsoluteUri;Scheme=request.Headers.Authorization?.Scheme;Key=request.Headers.Authorization?.Parameter;
            Body=await request.Content!.ReadAsStringAsync(ct);return new(Status);}
    }
    private sealed class DevEnvironment:IHostEnvironment
    {
        public string EnvironmentName{get;set;}="Development";
        public string ApplicationName{get;set;}="Test";
        public string ContentRootPath{get;set;}=Path.GetTempPath();
        public IFileProvider ContentRootFileProvider{get;set;}=new NullFileProvider();
    }
}
