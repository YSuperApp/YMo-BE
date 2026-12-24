using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Services.Customers;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;
using YMo_BE.Controllers.Customers;
using YMo_BE.Middlewares;

const string connection="Host=127.0.0.1;Port=55432;Database=postgres;Username=postgres;Pooling=false;SSL Mode=Disable";
const string key="isolated-fixture-key-for-customer-bookings-123456";
const string issuer="fixture-customer",audience="fixture-audience";
var dbOptions=new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options;
int n=0;
void Check(bool ok,string label){if(!ok)throw new Exception(label);n++;}
await using(var db=new AppDbContext(dbOptions)){
    Check(!(await db.Database.GetAppliedMigrationsAsync()).Any(),"empty isolated fixture");
    await db.GetService<IMigrator>().MigrateAsync(CustomerFareInitialization.Migration);
    Check(await CustomerBookingInitialization.MigrateAsync(db,default)=="ready","booking migration");
    Check(await CustomerBookingInitialization.MigrateAsync(db,default)=="ready","migration idempotent");
    Check(!db.Database.HasPendingModelChanges(),"model snapshot matches");
    Check(await CustomerFareInitialization.InitializeAsync(db,default)=="insert","seed approved fare");
}
var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=[],EnvironmentName="Development",ContentRootPath=Path.GetTempPath()});
builder.Logging.ClearProviders();builder.Logging.AddConsole();builder.Logging.SetMinimumLevel(LogLevel.Warning);builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?>{
    ["CustomerJwt:SigningKey"]=key,["CustomerJwt:Issuer"]=issuer,["CustomerJwt:Audience"]=audience,["CustomerBookings:Enabled"]="true"
});
builder.Services.AddCustomerAuthentication(builder.Configuration);
builder.Services.AddDbContext<AppDbContext>(o=>o.UseNpgsql(connection));
builder.Services.AddCustomerPlaces(builder.Configuration);
builder.Services.AddScoped<CustomerBookingService>();
builder.Services.AddSingleton<RedisDriverPresenceStore>();
builder.Services.AddSingleton<IDriverTripInbox,RedisDriverTripInbox>();
builder.Services.AddSingleton<IDispatchEvents,FixtureDispatchEvents>();
builder.Services.AddScoped<DispatchBookingService>();
builder.Services.AddSingleton<DispatchGrid>();builder.Services.Configure<DispatchOptions>(o=>{o.RedisConnection=Environment.GetEnvironmentVariable("YMO_TEST_REDIS")??"";o.RedisPrefix="ymo:test:{presence}:"+Guid.NewGuid().ToString("N")+":";});
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
var opts=Options.Create(new CustomerPlacesOptions{Enabled=true,ApiKey="fixture-key"});
builder.Services.AddSingleton(new CustomerRouteService(new HttpClient(new RouteHandler()),opts,new(opts)));
builder.Services.AddRateLimiter(o=>o.AddFixedWindowLimiter("booking",x=>{x.PermitLimit=100;x.Window=TimeSpan.FromMinutes(1);}));
builder.Services.AddControllers().AddApplicationPart(typeof(CustomerTripsController).Assembly).AddJsonOptions(o=>o.JsonSerializerOptions.UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow);
await using var app=builder.Build();app.UseMiddleware<ApiExceptionMiddleware>();app.UseRouting();app.UseAuthentication();app.UseAuthorization();app.UseRateLimiter();app.MapControllers();await app.StartAsync();
using var guest=new HttpClient{BaseAddress=new(app.Urls.Single())};
HttpClient Client(string subject){
    var token=new JwtSecurityToken(issuer,audience,[new Claim("sub",subject),new Claim("role","Customer")],DateTime.UtcNow.AddSeconds(-5),DateTime.UtcNow.AddMinutes(10),new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),SecurityAlgorithms.HmacSha256));
    var client=new HttpClient{BaseAddress=guest.BaseAddress};
    client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",new JwtSecurityTokenHandler().WriteToken(token));return client;
}
using var a=Client("fixture-a");using var b=Client("fixture-b");
const string trips="/api/customer/trips";
var input=new CustomerRouteInput(new(10.8,106.7),new(10.85,106.75),"DRIVE");
async Task<CustomerQuote> Quote(HttpClient c){
    var response=await c.PostAsJsonAsync("/api/customer/quotes/preview",input);
    Check(response.IsSuccessStatusCode,"preview successful");
    var body=await response.Content.ReadFromJsonAsync<CustomerQuoteResponse>();
    Check(body?.Quotes.Count==2&&body.Quotes[0].Amount==82000&&body.Quotes[1].Amount==94000,"approved prices");
    return body!.Quotes[0];
}
CreateCustomerBookingInput Request(CustomerQuote q)=>new(Guid.NewGuid(),q.QuoteId,q.ServiceId,input,"Fixture pickup","Fixture destination","cash");
var guestQuote=await Quote(guest);
var q=await Quote(a);var req=Request(q);
Check((await guest.PostAsJsonAsync(trips,req)).StatusCode==HttpStatusCode.Unauthorized,"guest forbidden");
var rejectedGuest=await a.PostAsJsonAsync(trips,Request(guestQuote));
Check(rejectedGuest.StatusCode==HttpStatusCode.Conflict,"guest quote not bookable");
Check((await b.PostAsJsonAsync(trips,req)).StatusCode==HttpStatusCode.Conflict,"wrong owner rejected");
Check((await a.PostAsJsonAsync(trips,req with {ServiceId="car7"})).StatusCode==HttpStatusCode.Conflict,"service mismatch");
Check((await a.PostAsJsonAsync(trips,req with {Route=input with {Destination=new(10.9,106.9)}})).StatusCode==HttpStatusCode.Conflict,"route mismatch");
Check((await a.PostAsJsonAsync(trips,req with {PaymentMethod="online"})).StatusCode==HttpStatusCode.BadRequest,"online not supported");
Check((await a.PostAsJsonAsync(trips,new{req.RequestId,req.QuoteId,req.Route,req.ServiceId,req.PickupLabel,req.DestinationLabel,req.PaymentMethod,amount=1})).StatusCode==HttpStatusCode.BadRequest,"client fare rejected");
var both=await Task.WhenAll(a.PostAsJsonAsync(trips,req),a.PostAsJsonAsync(trips,req));
Check(both.All(x=>x.StatusCode==HttpStatusCode.Created),"concurrent retry identical");
var first=await both[0].Content.ReadFromJsonAsync<CustomerBookingResponse>();var second=await both[1].Content.ReadFromJsonAsync<CustomerBookingResponse>();
Check(first?.Id==second?.Id&&first?.TripCode.StartsWith("YMO-")==true&&first.Status=="pending-dispatch"&&first.Version==1&&first.Amount==82000&&first.PaymentStatus=="pending","created exact pending fare and idempotent");
var id=first!.Id;
Check((await a.PostAsJsonAsync(trips,req with {PickupLabel="changed label"})).StatusCode==HttpStatusCode.Conflict,"same request id different payload");
var fresh=await Quote(a);
Check((await a.PostAsJsonAsync(trips,Request(fresh))).StatusCode==HttpStatusCode.Conflict,"one active trip");
Check((await a.GetFromJsonAsync<CustomerActiveBookingResponse>(trips+"/active"))?.Trip?.Id==id,"active fetch");
Check((await a.GetFromJsonAsync<CustomerBookingResponse>(trips+"/"+id))?.Id==id,"detail fetch");
Check((await b.GetAsync(trips+"/"+id)).StatusCode==HttpStatusCode.NotFound,"foreign detail hidden");
Check((await b.PostAsync(trips+"/"+id+"/cancel",null)).StatusCode==HttpStatusCode.NotFound,"foreign cancel hidden");
Check((await b.GetFromJsonAsync<CustomerActiveBookingResponse>(trips+"/active"))?.Trip is null,"other active hidden");
await using(var db=new AppDbContext(dbOptions)){
    var row=await db.DispatchTrips.SingleAsync();
    Check(row.Status==DispatchTripStatus.PendingDispatch&&row.SeatCount==4&&row.Fare?.FareAmount==82000&&row.Fare.PaymentStatus==TripPaymentStatus.Pending,"DB row and fare exact");
    Check(await db.TripAssignments.CountAsync()==0,"never assigned driver");
}
var cancels=await Task.WhenAll(a.PostAsync(trips+"/"+id+"/cancel",null),a.PostAsync(trips+"/"+id+"/cancel",null));
Check(cancels.All(x=>x.IsSuccessStatusCode),"concurrent cancels");
foreach(var response in cancels){
    var row=await response.Content.ReadFromJsonAsync<CustomerBookingResponse>();
    Check(row?.Status=="cancelled"&&row.Version==2&&row.PaymentStatus=="cancelled","cancelled exactly once");
}
Check((await a.GetFromJsonAsync<CustomerActiveBookingResponse>(trips+"/active"))?.Trip is null,"no active after cancel");
Check((await a.PostAsJsonAsync(trips,req with {RequestId=Guid.NewGuid()})).StatusCode==HttpStatusCode.Conflict,"quote nonce cannot be reused");
var retry=await a.PostAsJsonAsync(trips,req);
Check((await retry.Content.ReadFromJsonAsync<CustomerBookingResponse>())?.Status=="cancelled","cancelled idempotent retry");
var after=await a.PostAsJsonAsync(trips,Request(fresh));
Check(after.StatusCode==HttpStatusCode.Created,"new quote/new trip after cancellation");
await app.StopAsync();
Console.WriteLine($"Customer booking verification: {n} PASS (isolated PostgreSQL, synthetic route and JWT; no live write).");
sealed class RouteHandler:HttpMessageHandler{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){
      Content=new StringContent("{\"routes\":[{\"distanceMeters\":6000,\"duration\":\"800s\",\"polyline\":{\"encodedPolyline\":\"_p~iF~ps|U_ulLnnqC_mqNvxq`@\"}}]}",Encoding.UTF8,"application/json")
    });
}

sealed class FixtureDispatchEvents : IDispatchEvents { public Task ChangedAsync(Guid driverId,CancellationToken ct)=>Task.CompletedTask; }
