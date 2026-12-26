using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using YMo_BE.Data;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Middlewares;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;

public sealed class CustomerSupportTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task MigrationIsAdditiveAndModelMatchesSnapshot()
    {
        var fixture = new PostgresFixture {TargetMigration = CustomerProfileInitialization.Migration};
        await fixture.InitializeAsync();
        try {
            await using var db=fixture.Context();
            Assert.Equal(new[]{"20261226080314_AddAdminStaffManagement",CustomerSupportInitialization.Migration},await db.Database.GetPendingMigrationsAsync());
            var service=new CustomerSupportService(db,new Microsoft.Extensions.Hosting.Internal.HostingEnvironment{EnvironmentName="Development"},TimeProvider.System);
            var unavailable=await Assert.ThrowsAsync<BusinessException>(()=>service.ListAsync(new CustomerIdentity("fixture","owner"),default));
            Assert.Equal("SUPPORT_UNAVAILABLE",unavailable.Code);
            Assert.Equal(503,unavailable.StatusCode);
            Assert.Equal("unrelated-migration-pending",await CustomerSupportInitialization.MigrateAsync(db,default));
            await db.GetService<IMigrator>().MigrateAsync("20261226080314_AddAdminStaffManagement");
            Assert.Equal("ready",await CustomerSupportInitialization.MigrateAsync(db,default));
            Assert.Equal("ready",await CustomerSupportInitialization.MigrateAsync(db,default));
            Assert.Empty(await db.CustomerSupportRequests.ToListAsync());
            var snapshot=db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
            var initialized=db.GetService<IModelRuntimeInitializer>().Initialize(snapshot,designTime:true);
            Assert.False(db.GetService<IMigrationsModelDiffer>().HasDifferences(initialized.GetRelationalModel(),db.GetService<IDesignTimeModel>().Model.GetRelationalModel()));
        } finally {await fixture.DisposeAsync();}
    }

    [Fact]
    public async Task OwnerOnlyRequestConcurrentReplayAndRecentReceipts()
    {
        const string issuer="support-fixture",audience="support-fixture-api",key="fixture-support-only-key-12345678901234567890";
        WebApplication BuildHost(string environment) {
            var builder=WebApplication.CreateBuilder(new WebApplicationOptions {Args=[],EnvironmentName=environment,ContentRootPath=Path.GetTempPath(),
                ApplicationName=typeof(YMo_BE.Controllers.Customers.CustomerSupportController).Assembly.GetName().Name});
            builder.WebHost.UseUrls("http://127.0.0.1:0");builder.Logging.ClearProviders();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?> {["CustomerJwt:SigningKey"]=key,["CustomerJwt:Issuer"]=issuer,
                ["CustomerJwt:Audience"]=audience});
            builder.Services.AddCustomerAuthentication(builder.Configuration);
            builder.Services.AddDbContext<AppDbContext>(o=>o.UseNpgsql(postgres.ConnectionString));
            builder.Services.AddSingleton(TimeProvider.System);builder.Services.AddScoped<CustomerSupportService>();builder.Services.AddControllers();
            builder.Services.AddRateLimiter(o=>o.AddPolicy("customer-support",_=>RateLimitPartition.GetNoLimiter("fixture")));
            var host=builder.Build();
            host.UseMiddleware<ApiExceptionMiddleware>();host.UseAuthentication();host.UseAuthorization();host.UseRateLimiter();host.MapControllers();
            return host;
        }
        await using var app=BuildHost("Development");
        await app.StartAsync();
        const string path="/api/customer/support";
        using var guest=new HttpClient{BaseAddress=new(app.Urls.Single())};
        HttpClient Client(string subject,string role="Customer",Uri? baseAddress=null) {
            var signed=new JwtSecurityToken(issuer,audience,[new Claim("sub",subject),new Claim("role",role)],DateTime.UtcNow.AddSeconds(-1),DateTime.UtcNow.AddMinutes(5),
                new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),SecurityAlgorithms.HmacSha256));
            var c=new HttpClient{BaseAddress=baseAddress??guest.BaseAddress};c.DefaultRequestHeaders.Authorization=new("Bearer",new JwtSecurityTokenHandler().WriteToken(signed));return c;
        }
        using var a=Client("owner-a");using var b=Client("owner-b");using var caps=Client("Owner-a");using var driver=Client("owner-a","Driver");
        Guid ownTrip;
        await using(var seed=postgres.Context()) {
            var t=DispatchDatabaseTests.Trip();
            t.CustomerIssuer=issuer;t.CustomerSubject="owner-a";t.BookingQuoteNonce=Guid.NewGuid();
            t.BookingRequestHash=new string('a',64);t.BookingTariffVersion="fixture";t.BookingVersion=1;t.SeatCount=0;
            t.DistanceMeters=2000;t.DurationSeconds=300;t.UpdatedAt=t.CreatedAt;
            seed.DispatchTrips.Add(t);await seed.SaveChangesAsync();ownTrip=t.Id;
        }
        var id=Guid.NewGuid();var input=new {requestId=id,category="technical",message="Lỗi kỹ thuật thử nghiệm"};
        Assert.Equal(HttpStatusCode.Unauthorized,(await guest.PostAsJsonAsync(path,input)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await guest.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await driver.PostAsJsonAsync(path,input)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,(await a.PostAsJsonAsync(path,new{requestId=Guid.NewGuid(),category="trip",message="Không phải chuyến của tôi",tripId=Guid.NewGuid()})).StatusCode);
        foreach(var bad in new[]{new{requestId=Guid.Empty,category="feedback",message="Nội dung"},new{requestId=Guid.NewGuid(),category="unknown",message="Nội dung"},new{requestId=Guid.NewGuid(),category="feedback",message="a"},new{requestId=Guid.NewGuid(),category="feedback",message=new string('a',1001)}})
            Assert.Equal(HttpStatusCode.BadRequest,(await a.PostAsJsonAsync(path,bad)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await a.PostAsJsonAsync(path,new{requestId=id,category="feedback",message="Nội dung",subject="owner-b"})).StatusCode);
        var responses=await Task.WhenAll(a.PostAsJsonAsync(path,input),a.PostAsJsonAsync(path,input));
        Assert.All(responses,r=>r.EnsureSuccessStatusCode());
        var one=await responses[0].Content.ReadFromJsonAsync<CustomerSupportReceipt>();
        Assert.Equal(one,await responses[1].Content.ReadFromJsonAsync<CustomerSupportReceipt>());
        Assert.Equal(id,one!.RequestId);
        Assert.True(responses[0].Headers.CacheControl!.NoStore);
        Assert.Equal(HttpStatusCode.Conflict,(await a.PostAsJsonAsync(path,new{requestId=id,category="technical",message="Thay đổi nội dung"})).StatusCode);
        var linked=new {requestId=Guid.NewGuid(),category="trip",message="Vấn đề chuyến thử nghiệm",tripId=ownTrip};
        Assert.Equal(HttpStatusCode.NotFound,(await b.PostAsJsonAsync(path,linked)).StatusCode);
        (await a.PostAsJsonAsync(path,linked)).EnsureSuccessStatusCode();
        Assert.Equal(2,(await a.GetFromJsonAsync<CustomerSupportReceipt[]>(path))!.Length);
        Assert.Empty((await b.GetFromJsonAsync<CustomerSupportReceipt[]>(path))!);
        Assert.Empty((await caps.GetFromJsonAsync<CustomerSupportReceipt[]>(path))!);
        await using var db=postgres.Context();
        var row=await db.CustomerSupportRequests.SingleAsync(x=>x.RequestId==id);Assert.Equal(input.message,row.Message);
        Assert.Equal(ownTrip,(await db.CustomerSupportRequests.SingleAsync(x=>x.RequestId==linked.requestId)).TripId);
        await using var production=BuildHost("Production");
        await production.StartAsync();
        using var productionCustomer=Client("owner-a",baseAddress:new Uri(production.Urls.Single()));
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await productionCustomer.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await productionCustomer.PostAsJsonAsync(path,input)).StatusCode);
    }
}
