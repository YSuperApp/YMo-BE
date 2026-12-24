using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using YMo_BE.Controllers.Customers;
using YMo_BE.DTOs.Customers;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Middlewares;
using YMo_BE.Services.Customers;

static class Verify {
    static int checks;
    static void Check(bool condition,string label){if(!condition)throw new Exception(label);checks++;}
    static void Reject(Action action,string code){try{action();throw new Exception("Expected rejection");}catch(BusinessException ex){Check(ex.Code==code,"Safe rejection");}}
    static readonly CustomerFareSchedule Schedule=CustomerFarePolicy.Resolve(CustomerFarePolicy.Approved,false);
    static readonly CustomerRouteInput Input=new(new(10.8,106.7),new(10.81,106.71),"DRIVE");
    static readonly CustomerRoute Route=new("DRIVE",6000,800,"_p~iF~ps|U_ulLnnqC_mqNvxq`@");
    public static async Task Main(){
        Check(Schedule.Source=="database"&&Schedule.Status=="available","Existing agreed rates");
        Check(CustomerFarePolicy.Resolve([],true).Source=="approved-dev-default","Explicit empty DEV fallback");
        Check(CustomerFarePolicy.Resolve([],false).Status=="unavailable","No prod fallback");
        Check(CustomerFarePolicy.Resolve([..CustomerFarePolicy.Approved.Take(4)],true).Source=="tariff-mismatch","Partial rates fail closed");
        Check(CustomerFarePolicy.Resolve([..CustomerFarePolicy.Approved.Select((tier,i)=>i==1?tier with {PricePerKm=9000}:tier)],true).Status=="unavailable","Mismatch never overwritten");
        foreach(var (meters,bike,car) in new (int,long,long)[] {
            (1,5,12),(999,4995,11988),(4999,24995,59988),(5000,25000,60000),(5001,25010,60015),
            (6000,35000,75000),(14999,124990,209985),(15000,125000,210000),(15001,125010,210013),(20000,175000,275000)}) {
            Check(CustomerFarePolicy.Calculate("motorbike",meters,Schedule)==bike,$"Bike {meters}");
            Check(CustomerFarePolicy.Calculate("car4",meters,Schedule)==car,$"Car4 {meters}");
            Check(CustomerFarePolicy.Calculate("car7",meters,Schedule)==car,$"Car7 {meters}");
        }
        Check(CustomerFarePolicy.ServiceFor(VehicleType.Motorcycle,null)=="motorbike","Motorcycle type");
        Check(CustomerFarePolicy.ServiceFor(VehicleType.Car,4)=="car4","4 seats exact");
        Check(CustomerFarePolicy.ServiceFor(VehicleType.Car,7)=="car7","7 seats exact");
        foreach(int? seats in new int?[]{null,3,5,6,8,0})Check(CustomerFarePolicy.ServiceFor(VehicleType.Car,seats)==null,"No ambiguous car capacity");
        foreach(var bad in new[]{0,-1,10000001})Reject(()=>CustomerFarePolicy.Calculate("car4",bad,Schedule),"FARE_UNAVAILABLE");
        Reject(()=>CustomerFarePolicy.Calculate("fake",1000,Schedule),"FARE_UNAVAILABLE");
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());var expiry=DateTimeOffset.UtcNow.AddMinutes(5);
        var quote=tokens.Issue(Input,Route,"car4",75000,expiry);
        var verified=tokens.Verify(quote.QuoteId,Input,"car4"); Check(verified.Amount==75000&&verified.Currency=="VND"&&verified.DistanceMeters==6000,"Token authentic");
        Reject(()=>tokens.Verify(quote.QuoteId,Input,"car7"),"QUOTE_INVALID_OR_EXPIRED");
        Reject(()=>tokens.Verify(quote.QuoteId,Input with {Destination=new(10.9,106.9)},"car4"),"QUOTE_INVALID_OR_EXPIRED");
        var changed=quote.QuoteId.ToCharArray();changed[changed.Length/2]=changed[changed.Length/2]=='A'?'B':'A';
        Reject(()=>tokens.Verify(new string(changed),Input,"car4"),"QUOTE_INVALID_OR_EXPIRED");
        var expired=tokens.Issue(Input,Route,"car4",75000,DateTimeOffset.UtcNow.AddSeconds(-1));
        Reject(()=>tokens.Verify(expired.QuoteId,Input,"car4"),"QUOTE_INVALID_OR_EXPIRED");
        Reject(()=>new CustomerQuoteTokens(new EphemeralDataProtectionProvider()).Verify(quote.QuoteId,Input,"car4"),"QUOTE_INVALID_OR_EXPIRED");
        var provider=new Handler();var options=Options.Create(new CustomerPlacesOptions{Enabled=true,ApiKey="fixture-key"});
        var routes=new CustomerRouteService(new HttpClient(provider),options,new(options));var rates=new Rates(Schedule);
        var service=new CustomerQuoteService(routes,rates,tokens,TimeProvider.System);
        var result=await service.PreviewAsync(Input,default);
        Check(result.Route?.DistanceMeters==6000&&result.Quotes.Count==2&&result.Quotes.All(x=>x.Amount==75000),"Actual provider distance determines both car fares");
        Check(provider.Calls==1&&rates.Calls==1&&result.Quotes[0].QuoteId!=result.Quotes[1].QuoteId,"One provider call for both car classes, distinct tokens");
        var bikeQuote=await service.PreviewAsync(Input with {TravelMode="TWO_WHEELER"},default);
        Check(bikeQuote.Quotes.Count==1&&bikeQuote.Quotes[0].Amount==35000,"Bike price based on route distance");
        rates.Schedule=new("unavailable","tariff-mismatch","VND",[]);
        var missing=await service.PreviewAsync(Input,default);
        Check(missing.Route is not null&&missing.Quotes.Count==0&&missing.FareStatus=="unavailable","Route remains available on tariff mismatch");
        provider.NoRoute=true;
        var calls=rates.Calls;
        var noRoute=await service.PreviewAsync(Input,default);
        Check(noRoute.Route==null&&noRoute.Quotes.Count==0&&rates.Calls==calls,"No price for no route");
        provider.NoRoute=false;rates.Schedule=Schedule;
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=[],EnvironmentName="Development",ContentRootPath=Path.GetTempPath()});
        builder.Logging.ClearProviders();builder.WebHost.UseUrls("http://127.0.0.1:0");builder.Services.AddCustomerPlaces(builder.Configuration);
        builder.Services.RemoveAll<ICustomerFareRates>();builder.Services.AddSingleton<ICustomerFareRates>(rates);
        builder.Services.AddSingleton(routes);builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddControllers().AddApplicationPart(typeof(CustomerQuotesController).Assembly).AddJsonOptions(o=>o.JsonSerializerOptions.UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow);
        await using var app=builder.Build();app.UseMiddleware<ApiExceptionMiddleware>();app.MapControllers();await app.StartAsync();
        using var client=new HttpClient{BaseAddress=new(app.Urls.Single())};
        var http=await client.PostAsJsonAsync("/api/customer/quotes/preview",Input);
        Check(http.IsSuccessStatusCode&&http.Headers.CacheControl?.NoStore==true,"Quote HTTP and no-store");
        var parsed=await http.Content.ReadFromJsonAsync<CustomerQuoteResponse>();
        Check(parsed?.Quotes.Count==2&&parsed.Quotes[0].Amount==75000,"JSON contract");
        calls=provider.Calls;
        var tampered=await client.PostAsJsonAsync("/api/customer/quotes/preview",new {origin=Input.Origin,destination=Input.Destination,travelMode=Input.TravelMode,amount=1,distanceMeters=1});
        Check(tampered.StatusCode==HttpStatusCode.BadRequest&&provider.Calls==calls,"Client-supplied prices/distances rejected before provider");
        var fare=await client.GetFromJsonAsync<CustomerFareSchedule>("/api/customer/quotes/rates");
        Check(fare?.Tiers.Count==5&&fare.Source=="database","Read-only rate endpoint");
        await app.StopAsync();Console.WriteLine($"Customer quote verification: {checks} checks PASS; synthetic Google, no database writes.");
    }
    sealed class Rates(CustomerFareSchedule schedule):ICustomerFareRates {
        public CustomerFareSchedule Schedule=schedule;public int Calls;
        public Task<CustomerFareSchedule> GetAsync(CancellationToken ct){Calls++;return Task.FromResult(Schedule);}
    }
    sealed class Handler:HttpMessageHandler {
        public int Calls;public bool NoRoute;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct) {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(NoRoute?"{\"routes\":[]}":"{\"routes\":[{\"distanceMeters\":6000,\"duration\":\"800s\",\"polyline\":{\"encodedPolyline\":\"_p~iF~ps|U_ulLnnqC_mqNvxq`@\"}}]}",Encoding.UTF8,"application/json")});
        }
    }
}
