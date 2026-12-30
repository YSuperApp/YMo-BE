using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Helpers;
using YMo_BE.Hubs;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;

public sealed class CustomerTripHubTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task LongPollingAuthenticatesAndOnlyOwnedTripReceivesVersionedInvalidation()
    {
        const string issuer="fixture-customer-hub",audience="fixture-customer-hub-api";
        const string key="fixture-key-for-isolated-hub-test-only-1234567890123456";
        DispatchTrip Make(string subject) {
            var t=DispatchDatabaseTests.Trip();t.CustomerIssuer=issuer;t.CustomerSubject=subject;
            t.BookingQuoteNonce=Guid.NewGuid();t.BookingRequestHash=new string('a',64);t.BookingTariffVersion="fixture";
            t.BookingVersion=1;t.SeatCount=0;t.DistanceMeters=1500;t.DurationSeconds=300;t.UpdatedAt=t.CreatedAt;
            t.Fare=new TripFare{TripId=t.Id,FareAmount=12000,PaymentMethod=DispatchPayment.Cash};
            return t;
        }
        var a=Make("owner-a");var b=Make("owner-b");
        await using(var db=postgres.Context()){db.DispatchTrips.AddRange(a,b);await db.SaveChangesAsync();}
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=[],EnvironmentName="Development",ContentRootPath=Path.GetTempPath()});
        builder.Logging.ClearProviders();builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?>{
            ["CustomerJwt:SigningKey"]=key,["CustomerJwt:Issuer"]=issuer,["CustomerJwt:Audience"]=audience,["CustomerBookings:Enabled"]="true"
        });
        builder.Services.AddCustomerAuthentication(builder.Configuration);
        builder.Services.AddDbContext<AppDbContext>(o=>o.UseNpgsql(postgres.ConnectionString));
        builder.Services.AddSignalR();
        builder.Services.AddScoped<ICustomerTripEvents,CustomerTripEvents>();
        await using var app=builder.Build();app.UseAuthentication();app.UseAuthorization();
        app.MapHub<CustomerTripHub>("/hubs/customer-trips",o=>{o.Transports=HttpTransportType.LongPolling;o.CloseOnAuthenticationExpiration=true;});
        await app.StartAsync();
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct=deadline.Token;
        using var guest=new HttpClient{BaseAddress=new(app.Urls.Single())};
        const string path="/hubs/customer-trips";
        using var forbidden=await guest.PostAsync(path+"/negotiate?negotiateVersion=1",null,ct);
        Assert.Equal(HttpStatusCode.Unauthorized,forbidden.StatusCode);
        HttpClient Client(string sub,string role="Customer") {
            var signed=new JwtSecurityToken(issuer,audience,[new Claim("sub",sub),new Claim("role",role)],
                DateTime.UtcNow.AddSeconds(-1),DateTime.UtcNow.AddMinutes(5),
                new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),SecurityAlgorithms.HmacSha256));
            var c=new HttpClient{BaseAddress=guest.BaseAddress};c.DefaultRequestHeaders.Authorization=new("Bearer",new JwtSecurityTokenHandler().WriteToken(signed));return c;
        }
        using var driver=Client("not-customer","Driver");
        using var denied=await driver.PostAsync(path+"/negotiate?negotiateVersion=1",null,ct);
        Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        using var customerA=Client("owner-a");using var customerB=Client("owner-b");
        async Task<string> Connect(HttpClient client){
            using var n=await client.PostAsync(path+"/negotiate?negotiateVersion=1",null,ct);n.EnsureSuccessStatusCode();
            var data=await n.Content.ReadFromJsonAsync<JsonElement>(cancellationToken:ct);
            Assert.Single(data.GetProperty("availableTransports").EnumerateArray());
            Assert.Equal("LongPolling",data.GetProperty("availableTransports")[0].GetProperty("transport").GetString());
            var url=path+"?id="+Uri.EscapeDataString(data.GetProperty("connectionToken").GetString()!);
            using var poll=await client.GetAsync(url,ct);poll.EnsureSuccessStatusCode();
            using var handshake=await client.PostAsync(url,new StringContent("{\"protocol\":\"json\",\"version\":1}\u001e",Encoding.UTF8),ct);
            handshake.EnsureSuccessStatusCode();
            Assert.Contains("{}",await client.GetStringAsync(url,ct));
            return url;
        }
        async Task<string> Subscribe(HttpClient c,string url,Guid id,string invocation) {
            var payload=JsonSerializer.Serialize(new {type=1,invocationId=invocation,target="SubscribeTrip",arguments=new[]{id}})+"\u001e";
            using var post=await c.PostAsync(url,new StringContent(payload,Encoding.UTF8),ct);post.EnsureSuccessStatusCode();
            return await c.GetStringAsync(url,ct);
        }
        var urlA=await Connect(customerA);var urlB=await Connect(customerB);
        Assert.DoesNotContain("\"error\"",await Subscribe(customerA,urlA,a.Id,"1"));
        Assert.Contains("TRIP_NOT_FOUND",await Subscribe(customerB,urlB,a.Id,"2"));
        Assert.DoesNotContain("\"error\"",await Subscribe(customerB,urlB,b.Id,"3"));
        await using(var scope=app.Services.CreateAsyncScope()){
            var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.DispatchTrips.Where(t=>t.Id==a.Id).ExecuteUpdateAsync(s=>s.SetProperty(t=>t.BookingVersion,2),ct);
            var events=scope.ServiceProvider.GetRequiredService<ICustomerTripEvents>();
            await events.ChangedAsync(a.Id,ct);await events.ChangedAsync(b.Id,ct);
        }
        var messageA=await customerA.GetStringAsync(urlA,ct);var messageB=await customerB.GetStringAsync(urlB,ct);
        Assert.Contains("TripChanged",messageA);Assert.Contains(a.Id.ToString(),messageA);Assert.Contains("\"version\":2",messageA);
        Assert.DoesNotContain(b.Id.ToString(),messageA);
        Assert.Contains("TripChanged",messageB);Assert.Contains(b.Id.ToString(),messageB);Assert.DoesNotContain(a.Id.ToString(),messageB);
        Assert.DoesNotContain("latitude",messageA,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("customerSubject",messageA,StringComparison.OrdinalIgnoreCase);
        await customerA.DeleteAsync(urlA,ct);await customerB.DeleteAsync(urlB,ct);
        await app.StopAsync(ct);
    }
}
