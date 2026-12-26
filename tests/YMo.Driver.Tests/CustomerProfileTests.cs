using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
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
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Middlewares;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;

public sealed class CustomerProfileTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task AdditiveMigrationIsScopedAndModelMatchesSnapshot()
    {
        var fixture = new PostgresFixture { TargetMigration = CustomerRatingInitialization.Migration };
        await fixture.InitializeAsync();
        try
        {
            await using var db = fixture.Context();
            Assert.Equal(new[]{CustomerProfileInitialization.Migration,"20261226080314_AddAdminStaffManagement",CustomerSupportInitialization.Migration}, await db.Database.GetPendingMigrationsAsync());
            Assert.Equal("unrelated-migration-pending", await CustomerProfileInitialization.MigrateAsync(db, default));
            await db.GetService<IMigrator>().MigrateAsync(CustomerProfileInitialization.Migration);
            Assert.Equal("unrelated-migration-pending", await CustomerProfileInitialization.MigrateAsync(db, default));
            Assert.Equal("unrelated-migration-pending", await CustomerSupportInitialization.MigrateAsync(db, default));
            await db.GetService<IMigrator>().MigrateAsync("20261226080314_AddAdminStaffManagement");
            Assert.Equal("ready", await CustomerSupportInitialization.MigrateAsync(db, default));
            Assert.Empty(await db.Set<CustomerProfile>().ToListAsync());
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
            var initialized = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot, designTime: true);
            var design = db.GetService<IDesignTimeModel>().Model;
            Assert.False(db.GetService<IMigrationsModelDiffer>().HasDifferences(initialized.GetRelationalModel(), design.GetRelationalModel()));
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task ProfileInitializerRefusesUnrelatedPendingMigration()
    {
        var fixture = new PostgresFixture { TargetMigration = "20261225095919_RemoveDriverTopUpQrPayload" };
        await fixture.InitializeAsync();
        try
        {
            await using var db = fixture.Context();
            var pending = (await db.Database.GetPendingMigrationsAsync()).ToArray();
            Assert.Equal("unrelated-migration-pending", await CustomerProfileInitialization.MigrateAsync(db, default));
            Assert.Equal(pending, (await db.Database.GetPendingMigrationsAsync()).ToArray());
        }
        finally { await fixture.DisposeAsync(); }
    }

    [Fact]
    public async Task HttpProfileIsOwnerScopedValidatesInputAndSupportsClear()
    {
        const string issuer = "profile-fixture", audience = "profile-fixture-api";
        const string key = "synthetic-profile-only-key-12345678901234567890";
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions {
            Args = [], EnvironmentName = "Development", ContentRootPath = Path.GetTempPath(),
            ApplicationName = typeof(YMo_BE.Controllers.Customers.CustomerProfileController).Assembly.GetName().Name
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?> {
            ["CustomerJwt:SigningKey"] = key, ["CustomerJwt:Issuer"] = issuer,
            ["CustomerJwt:Audience"] = audience, ["CustomerProfiles:Enabled"] = "true"
        });
        builder.Services.AddCustomerAuthentication(builder.Configuration);
        builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(postgres.ConnectionString));
        builder.Services.AddScoped<CustomerProfileService>();
        builder.Services.AddControllers();
        builder.Services.AddRateLimiter(o => o.AddPolicy("customer-profile", _ => RateLimitPartition.GetNoLimiter("fixture")));
        await using var app = builder.Build();
        app.UseMiddleware<ApiExceptionMiddleware>(); app.UseAuthentication(); app.UseAuthorization(); app.UseRateLimiter(); app.MapControllers();
        await app.StartAsync();
        const string path = "/api/customer/profile";
        using var guest = new HttpClient { BaseAddress = new(app.Urls.Single()) };
        HttpClient Client(string subject, string role = "Customer", string tokenIssuer = issuer)
        {
            var signed = new JwtSecurityToken(tokenIssuer, audience, [new Claim("sub", subject), new Claim("role", role)],
                DateTime.UtcNow.AddSeconds(-1), DateTime.UtcNow.AddMinutes(5),
                new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256));
            var c = new HttpClient { BaseAddress = guest.BaseAddress };
            c.DefaultRequestHeaders.Authorization = new("Bearer", new JwtSecurityTokenHandler().WriteToken(signed));
            return c;
        }
        using var a = Client("owner-a"); using var b = Client("owner-b"); using var caps = Client("Owner-a");
        using var driver = Client("owner-a", "Driver"); using var foreign = Client("owner-a", tokenIssuer:"other-issuer");
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await guest.PutAsJsonAsync(path, new {displayName="X"})).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await driver.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await foreign.GetAsync(path)).StatusCode);
        Assert.Null((await a.GetFromJsonAsync<CustomerProfileResponse>(path))!.DisplayName);
        using var saved = await a.PutAsJsonAsync(path, new {displayName="  Nguyễn Văn A  "});
        saved.EnsureSuccessStatusCode();
        Assert.True(saved.Headers.CacheControl!.NoStore);
        Assert.Equal("Nguyễn Văn A", (await saved.Content.ReadFromJsonAsync<CustomerProfileResponse>())!.DisplayName);
        Assert.Equal("Nguyễn Văn A", (await a.GetFromJsonAsync<CustomerProfileResponse>(path))!.DisplayName);
        Assert.Null((await b.GetFromJsonAsync<CustomerProfileResponse>(path))!.DisplayName);
        Assert.Null((await caps.GetFromJsonAsync<CustomerProfileResponse>(path))!.DisplayName);
        foreach (var input in new[]{"{}", "{\"displayName\":\"B\",\"subject\":\"owner-b\"}", "{\"displayName\":\"<a>\"}", "{\"displayName\":\"a\\n\"}", "{\"displayName\":\"\\u202eABC\"}", "{\"displayName\":42}"})
        {
            using var bad = await a.PutAsync(path, new StringContent(input,Encoding.UTF8,"application/json"));
            Assert.Equal(HttpStatusCode.BadRequest,bad.StatusCode);
        }
        Assert.Equal(HttpStatusCode.BadRequest,(await a.PutAsJsonAsync(path,new {displayName=new string('a',81)})).StatusCode);
        Assert.Equal("Nguyễn Văn A",(await a.GetFromJsonAsync<CustomerProfileResponse>(path))!.DisplayName);
        // Same subject in another issuer is isolated at the persistence boundary.
        await using(var db=postgres.Context())
        {
            var service = new CustomerProfileService(db,app.Environment,app.Configuration);
            Assert.Null((await service.ReadAsync(new("other-issuer","owner-a"),default)).DisplayName);
            await service.UpdateAsync(new("other-issuer","owner-a"),new(){DisplayName="Khác"},default);
        }
        var both=await Task.WhenAll(b.PutAsJsonAsync(path,new{displayName="Tên B"}),b.PutAsJsonAsync(path,new{displayName="Tên C"}));
        Assert.All(both,r=>r.EnsureSuccessStatusCode());
        Assert.Contains((await b.GetFromJsonAsync<CustomerProfileResponse>(path))!.DisplayName,new[]{"Tên B","Tên C"});
        using var cleared=await a.PutAsJsonAsync(path,new{displayName=(string?)null});
        cleared.EnsureSuccessStatusCode();
        Assert.Null((await a.GetFromJsonAsync<CustomerProfileResponse>(path))!.DisplayName);
        Assert.NotNull((await b.GetFromJsonAsync<CustomerProfileResponse>(path))!.DisplayName);
        app.Configuration["CustomerProfiles:Enabled"]="false";
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await a.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable,(await a.PutAsJsonAsync(path,new{displayName="Disabled"})).StatusCode);
    }
}
