using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Entities;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;

public sealed class CustomerBookingDispatchTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DriverAvatarIsTripOwnerScopedForAssignedAndCompletedTrips(bool complete)
    {
        var h=new DispatchTestHarness(postgres);var driver=await h.Online();
        var owner=new CustomerIdentity("fixture-customer",Guid.NewGuid().ToString("N"));
        var stranger=new CustomerIdentity(owner.Issuer,Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var files=new AvatarStorage();
        await using var db=postgres.Context();
        var key=$"drivers/{driver.DriverId:D}/uploads/avatar.png";
        await db.DriverProfiles.Where(x=>x.Id==driver.DriverId).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.AvatarUrl,key));
        var service=Service(db,h,tokens,null,avatarFiles:files);
        var trip=await service.CreateAsync(owner,Input(tokens,owner),default);
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.DriverAvatarAsync(owner,trip.Id,default))).StatusCode);
        Assert.NotNull(await h.Run(s=>s.TryOfferAsync(trip.Id,new(driver.DriverId,120,700),default)));
        await h.Run(s=>s.AcceptAsync(driver.DriverId,trip.Id,default));
        if(complete){
            await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Arrived,default));
            await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.InProgress,default));
            await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Completed,default));
        }
        var detail=await service.GetAsync(owner,trip.Id,default);
        Assert.True((complete?detail.Receipt!.Driver:detail.Driver)!.HasAvatar);
        Assert.DoesNotContain(key,System.Text.Json.JsonSerializer.Serialize(detail));
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.DriverAvatarAsync(stranger,trip.Id,default))).StatusCode);
        Assert.Equal(0,files.Reads);
        Assert.Equal("data:image/png;base64,"+Convert.ToBase64String(AvatarStorage.Bytes),(await service.DriverAvatarAsync(owner,trip.Id,default)).Uri);
        Assert.Equal((driver.DriverId,key),files.LastRead);
        files.ContentType="application/pdf";
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.DriverAvatarAsync(owner,trip.Id,default))).StatusCode);
        var reads=files.Reads;
        foreach(var invalid in new string?[]{null,$"drivers/{Guid.NewGuid():D}/uploads/avatar.png",$"drivers/{driver.DriverId:D}/uploads/avatar.svg"}){
            await db.DriverProfiles.Where(x=>x.Id==driver.DriverId).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.AvatarUrl,invalid));
            Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.DriverAvatarAsync(owner,trip.Id,default))).StatusCode);
            Assert.Equal(reads,files.Reads);
        }
        await db.DriverProfiles.Where(x=>x.Id==driver.DriverId).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.AvatarUrl,"https://example.test/avatar.png"));
        Assert.Equal("https://example.test/avatar.png",(await service.DriverAvatarAsync(owner,trip.Id,default)).Uri);
        Assert.Equal(reads,files.Reads);
        if(!complete){
            await service.CancelAsync(owner,trip.Id,default);
            Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.DriverAvatarAsync(owner,trip.Id,default))).StatusCode);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    public async Task NewBookingEntersDispatchAndReachesOnlineDriver(string? legacySetting)
    {
        var h = new DispatchTestHarness(postgres); var driver = await h.Online();
        var owner = new CustomerIdentity("fixture-customer", Guid.NewGuid().ToString("N"));
        var tokens = new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var input = Input(tokens, owner);
        await using var db = postgres.Context();
        var service = Service(db, h, tokens, legacySetting);
        var trip = await service.CreateAsync(owner, input, default);
        Assert.Equal("searching", trip.Status); Assert.NotNull(trip.SearchUntil);
        var retried = await service.CreateAsync(owner, input, default);
        Assert.Equal(trip.Id, retried.Id);
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(trip.Id, new(driver.DriverId, 120, 700), default)));
        Assert.Equal(trip.Id, (await h.Run(s => s.StateAsync(driver.DriverId, default))).Offer?.Id);
    }

    [Fact] public async Task DisabledDispatchRejectsBookingWithoutPersistingPendingRequest()
    {
        var h = new DispatchTestHarness(postgres); h.Settings.Enabled = false;
        var owner = new CustomerIdentity("fixture-customer", Guid.NewGuid().ToString("N"));
        var tokens = new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db = postgres.Context();
        var service = Service(db, h, tokens, null);
        var input = Input(tokens, owner);
        var error = await Assert.ThrowsAsync<BusinessException>(() => service.CreateAsync(owner, input, default));
        Assert.Equal("DISPATCH_UNAVAILABLE", error.Code); Assert.Equal(503, error.StatusCode);
        Assert.False(await db.DispatchTrips.AnyAsync(t => t.RequestId == input.RequestId));
    }

    [Fact] public async Task RetryingHistoricalPendingBookingDoesNotDispatchIt()
    {
        var h = new DispatchTestHarness(postgres);
        var owner = new CustomerIdentity("fixture-customer", Guid.NewGuid().ToString("N"));
        var tokens = new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var input = Input(tokens, owner);
        await using (var db = postgres.Context())
        {
            var trip = await Service(db, h, tokens, null).CreateAsync(owner, input, default);
            await db.DispatchTrips.Where(t => t.Id == trip.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.Status, DispatchTripStatus.PendingDispatch));
        }
        await using var retryDb = postgres.Context();
        Assert.Equal("pending-dispatch", (await Service(retryDb, h, tokens, null).CreateAsync(owner, input, default)).Status);
    }

    [Fact] public async Task CashConfirmationAndReceiptAreAtomicOwnerScopedAndIdempotent()
    {
        var h = new DispatchTestHarness(postgres);
        var driver = await h.Online();
        var owner = new CustomerIdentity("fixture-customer", Guid.NewGuid().ToString("N"));
        var stranger = new CustomerIdentity(owner.Issuer, Guid.NewGuid().ToString("N"));
        var tokens = new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db = postgres.Context();
        var service = Service(db, h, tokens, null);
        var initial = await service.CreateAsync(owner, Input(tokens,owner), default);
        Assert.Equal("pending", initial.PaymentStatus); Assert.Null(initial.Receipt);
        Assert.Null((await service.LatestCompletedAsync(owner,default)).Trip);
        Assert.NotNull(await h.Run(s => s.TryOfferAsync(initial.Id, new(driver.DriverId, 120, 700), default)));
        await h.Run(s => s.AcceptAsync(driver.DriverId, initial.Id, default));
        await h.Run(s => s.TransitionAsync(driver.DriverId,initial.Id,DispatchTripStatus.Arrived,default));
        await h.Run(s => s.TransitionAsync(driver.DriverId,initial.Id,DispatchTripStatus.InProgress,default));
        Assert.Equal("pending",(await service.GetAsync(owner,initial.Id,default)).PaymentStatus);
        var wrong=await Assert.ThrowsAsync<BusinessException>(()=>h.Run(s=>s.TransitionAsync(Guid.NewGuid(),initial.Id,DispatchTripStatus.Completed,default)));
        Assert.Equal(404,wrong.StatusCode);
        await Task.WhenAll(h.Run(s => s.TransitionAsync(driver.DriverId,initial.Id,DispatchTripStatus.Completed,default)),
            h.Run(s => s.TransitionAsync(driver.DriverId,initial.Id,DispatchTripStatus.Completed,default)));
        var completed=await service.GetAsync(owner,initial.Id,default);
        Assert.Equal("completed",completed.Status); Assert.Equal("paid",completed.PaymentStatus); Assert.Equal(12000,completed.Amount);
        Assert.NotNull(completed.Receipt); Assert.Equal(completed.Receipt.CompletedAt,completed.Receipt.PaidAt); Assert.NotNull(completed.Receipt.Driver);
        Assert.Null(completed.Driver); Assert.Null(completed.Tracking);
        Assert.Equal(completed.Id,(await service.LatestCompletedAsync(owner,default)).Trip!.Id);
        Assert.Null((await service.LatestCompletedAsync(stranger,default)).Trip);
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.GetAsync(stranger,initial.Id,default))).StatusCode);
        var ledger=await db.DriverWalletTransactions.AsNoTracking().Where(x=>x.TripId==initial.Id).ToListAsync();
        Assert.Single(ledger); Assert.Equal(YMo_BE.Entities.DriverWalletTransactionType.PlatformFee,ledger[0].Type);
        // A legacy completed row without recorded cash confirmation remains unpaid; reading never backfills.
        await db.TripFares.Where(x=>x.TripId==initial.Id).ExecuteUpdateAsync(s=>s.SetProperty(x=>x.PaymentStatus,TripPaymentStatus.Pending).SetProperty(x=>x.PaidAt,(DateTimeOffset?)null).SetProperty(x=>x.SettledAt,(DateTimeOffset?)null));
        var legacy=await service.GetAsync(owner,initial.Id,default); Assert.Equal("pending",legacy.PaymentStatus); Assert.Null(legacy.Receipt!.PaidAt);
        await h.Run(s=>s.TransitionAsync(driver.DriverId,initial.Id,DispatchTripStatus.Completed,default));
        Assert.Equal("pending",(await service.GetAsync(owner,initial.Id,default)).PaymentStatus);
    }

    [Fact] public async Task FailedWalletPostingRollsBackCashConfirmationAndAllowsRetry()
    {
        var h=new DispatchTestHarness(postgres); var driver=await h.Online();
        var owner=new CustomerIdentity("fixture-customer",Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();
        var service=Service(db,h,tokens,null);
        var trip=await service.CreateAsync(owner,Input(tokens,owner),default);
        Assert.NotNull(await h.Run(s=>s.TryOfferAsync(trip.Id,new(driver.DriverId,120,700),default)));
        await h.Run(s=>s.AcceptAsync(driver.DriverId,trip.Id,default));
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Arrived,default));
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.InProgress,default));
        await db.TripFares.Where(x=>x.TripId==trip.Id).ExecuteUpdateAsync(x=>x.SetProperty(f=>f.PlatformSubsidyAmount,1m));
        var conflict=await Assert.ThrowsAsync<BusinessException>(()=>h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Completed,default)));
        Assert.Equal("TRIP_SUBSIDY_NOT_SUPPORTED",conflict.Code);
        var state=await service.GetAsync(owner,trip.Id,default);
        Assert.Equal("in-progress",state.Status); Assert.Equal("pending",state.PaymentStatus); Assert.Null(state.Receipt);
        Assert.Empty(await db.DriverWalletTransactions.AsNoTracking().Where(x=>x.TripId==trip.Id).ToListAsync());
        await db.TripFares.Where(x=>x.TripId==trip.Id).ExecuteUpdateAsync(x=>x.SetProperty(f=>f.PlatformSubsidyAmount,(decimal?)null));
        await h.Run(s=>s.TransitionAsync(driver.DriverId,trip.Id,DispatchTripStatus.Completed,default));
        Assert.Equal("paid",(await service.GetAsync(owner,trip.Id,default)).PaymentStatus);
    }

    [Fact] public async Task CancelledCashBookingNeverProducesPaidReceipt()
    {
        var h=new DispatchTestHarness(postgres);
        var owner=new CustomerIdentity("fixture-customer",Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();
        var service=Service(db,h,tokens,null);
        var trip=await service.CreateAsync(owner,Input(tokens,owner),default);
        var cancelled=await service.CancelAsync(owner,trip.Id,default);
        Assert.Equal("cancelled",cancelled.PaymentStatus); Assert.Null(cancelled.Receipt);
        Assert.Equal("customer",cancelled.Cancellation?.Actor); Assert.NotNull(cancelled.Cancellation?.CancelledAt);
        Assert.Null((await service.LatestCompletedAsync(owner,default)).Trip);
    }

    [Fact]
    public async Task RatingRequiresOwnedPaidCompletedTripAndIsImmutableAndRecoverable()
    {
        var h=new DispatchTestHarness(postgres); var driver=await h.Online();
        var owner=new CustomerIdentity("fixture-customer",Guid.NewGuid().ToString("N"));
        var foreign=new CustomerIdentity(owner.Issuer,Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();
        var ratings=Ratings(db,h);
        var service=Service(db,h,tokens,null,ratings);
        var trip=await service.CreateAsync(owner,Input(tokens,owner),default);
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>ratings.SubmitAsync(foreign,trip.Id,new(4),default))).StatusCode);
        Assert.Equal("TRIP_NOT_RATABLE",(await Assert.ThrowsAsync<BusinessException>(()=>ratings.SubmitAsync(owner,trip.Id,new(4),default))).Code);
        await Finish(h,driver.DriverId,trip.Id);
        var completed=await service.GetAsync(owner,trip.Id,default);
        Assert.True(completed.Receipt!.CanRate); Assert.Null(completed.Receipt.Rating);
        Assert.Equal("paid",completed.PaymentStatus);
        foreach(var bad in new [] {new CreateCustomerRatingInput(0),new(6),new(4,new string('x',501)),new(4,"bad\0comment")})
            Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>ratings.SubmitAsync(owner,trip.Id,bad,default))).StatusCode);
        // No paid timestamp -> no rating, and the receipt is still available.
        await db.TripFares.Where(t=>t.TripId==trip.Id).ExecuteUpdateAsync(x=>x.SetProperty(f=>f.PaymentStatus,TripPaymentStatus.Pending).SetProperty(f=>f.PaidAt,(DateTimeOffset?)null).SetProperty(f=>f.SettledAt,(DateTimeOffset?)null));
        Assert.False((await service.GetAsync(owner,trip.Id,default)).Receipt!.CanRate);
        Assert.Equal("TRIP_NOT_RATABLE",(await Assert.ThrowsAsync<BusinessException>(()=>ratings.SubmitAsync(owner,trip.Id,new(4),default))).Code);
        await db.TripFares.Where(t=>t.TripId==trip.Id).ExecuteUpdateAsync(x=>x.SetProperty(f=>f.PaymentStatus,TripPaymentStatus.Paid).SetProperty(f=>f.PaidAt,completed.Receipt.PaidAt));
        Assert.Equal(503,(await Assert.ThrowsAsync<BusinessException>(()=>Ratings(db,h,false).SubmitAsync(owner,trip.Id,new(4),default))).StatusCode);
        var ledgerBefore=await db.DriverWalletTransactions.CountAsync(x=>x.TripId==trip.Id);
        var saved=await ratings.SubmitAsync(owner,trip.Id,new(2,"  Fixture comment  "),default);
        Assert.Equal(2,saved.Stars);Assert.Equal("Fixture comment",saved.Comment);
        await using var retry=postgres.Context();
        Assert.Equal(saved,await Ratings(retry,h).SubmitAsync(owner,trip.Id,new(2,"Fixture comment"),default));
        Assert.Equal("TRIP_ALREADY_RATED",(await Assert.ThrowsAsync<BusinessException>(()=>Ratings(retry,h).SubmitAsync(owner,trip.Id,new(5),default))).Code);
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>Ratings(retry,h).SubmitAsync(foreign,trip.Id,new(2),default))).StatusCode);
        var recovered=(await service.LatestCompletedAsync(owner,default)).Trip!.Receipt!;
        Assert.False(recovered.CanRate);Assert.Equal(saved,recovered.Rating);
        Assert.Equal(1,await db.CustomerTripRatings.CountAsync(x=>x.TripId==trip.Id));
        var profile=await db.DriverProfiles.AsNoTracking().SingleAsync(x=>x.Id==driver.DriverId);
        Assert.Equal(1,profile.RatingCount);Assert.Equal(2m,profile.AverageRating);
        Assert.Equal(ledgerBefore,await db.DriverWalletTransactions.CountAsync(x=>x.TripId==trip.Id));
    }

    [Fact]
    public async Task RatingsAcrossTripsSerializeAndPreserveExistingAggregateWithoutRoundingDrift()
    {
        var h=new DispatchTestHarness(postgres); var driver=await h.Online();
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var owner1=new CustomerIdentity("fixture-customer",Guid.NewGuid().ToString("N"));
        var owner2=new CustomerIdentity("fixture-customer",Guid.NewGuid().ToString("N"));
        await using var db=postgres.Context();
        await db.DriverProfiles.Where(d=>d.Id==driver.DriverId).ExecuteUpdateAsync(x=>x.SetProperty(d=>d.AverageRating,4.25m).SetProperty(d=>d.RatingCount,2));
        var first=await Service(db,h,tokens,null).CreateAsync(owner1,Input(tokens,owner1),default);
        await Finish(h,driver.DriverId,first.Id);
        await using var next=postgres.Context();
        var second=await Service(next,h,tokens,null).CreateAsync(owner2,Input(tokens,owner2),default);
        await Finish(h,driver.DriverId,second.Id);
        async Task<CustomerTripRatingResponse> Submit(CustomerIdentity owner,Guid id,int stars){
            await using var context=postgres.Context();return await Ratings(context,h).SubmitAsync(owner,id,new(stars),default);
        }
        var results=await Task.WhenAll(Submit(owner1,first.Id,1),Submit(owner1,first.Id,1),Submit(owner2,second.Id,5));
        Assert.Equal(results[0],results[1]);
        var rows=await db.CustomerTripRatings.AsNoTracking().Where(x=>x.DriverId==driver.DriverId).ToListAsync();
        Assert.Equal(2,rows.Count);Assert.Equal(2,rows.Sum(x=>x.LegacyRatingCount));Assert.Equal(8.5m,rows.Sum(x=>x.LegacyRatingTotal));
        var profile=await db.DriverProfiles.AsNoTracking().SingleAsync(x=>x.Id==driver.DriverId);
        Assert.Equal(4,profile.RatingCount);Assert.Equal(3.63m,profile.AverageRating);
        // Third vote uses 14.5 historical+new stars, not 3.63*4.
        await using var thirdDb=postgres.Context();
        var third=await Service(thirdDb,h,tokens,null).CreateAsync(owner1,Input(tokens,owner1),default);
        await Finish(h,driver.DriverId,third.Id);
        await Submit(owner1,third.Id,2);
        profile=await db.DriverProfiles.AsNoTracking().SingleAsync(x=>x.Id==driver.DriverId);
        Assert.Equal(5,profile.RatingCount);Assert.Equal(3.30m,profile.AverageRating);
    }

    [Fact]
    public async Task RatingsAreEnabledByDefaultAndDisablingSubmissionsPreservesExistingReview()
    {
        var h=new DispatchTestHarness(postgres);var driver=await h.Online();
        var owner=new CustomerIdentity("fixture-customer",Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();
        var ratings=new CustomerRatingService(db,h.Sessions.Clock,new ConfigurationBuilder().Build());
        var service=Service(db,h,tokens,null,ratings);
        var trip=await service.CreateAsync(owner,Input(tokens,owner),default);
        await Finish(h,driver.DriverId,trip.Id);
        Assert.True((await service.GetAsync(owner,trip.Id,default)).Receipt!.CanRate);
        var saved=await ratings.SubmitAsync(owner,trip.Id,new(5,"  Đúng giờ  "),default);
        var disabled=Ratings(db,h,false);
        var receipt=(await Service(db,h,tokens,null,disabled).GetAsync(owner,trip.Id,default)).Receipt!;
        Assert.False(receipt.CanRate);Assert.Equal(saved,receipt.Rating);
        var history=await Service(db,h,tokens,null,disabled).HistoryAsync(owner,20,null,default);
        Assert.Equal(5,Assert.Single(history.Items).RatingStars);
        var foreign=new CustomerIdentity(owner.Issuer,Guid.NewGuid().ToString("N"));
        Assert.Empty((await service.HistoryAsync(foreign,20,null,default)).Items);
        Assert.Equal("RATING_UNAVAILABLE",(await Assert.ThrowsAsync<BusinessException>(()=>disabled.SubmitAsync(owner,trip.Id,new(5),default))).Code);
        Assert.Equal(1,await db.CustomerTripRatings.CountAsync(x=>x.TripId==trip.Id));
    }

    [Fact]
    public async Task RatingHttpInProductionValidatesOwnershipInputAndIdempotency()
    {
        const string issuer="rating-fixture",audience="rating-api",key="synthetic-rating-fixture-key-12345678901234567890";
        var h=new DispatchTestHarness(postgres);var driver=await h.Online();
        var owner=new CustomerIdentity(issuer,Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();
        var trip=await Service(db,h,tokens,null).CreateAsync(owner,Input(tokens,owner),default);
        await Finish(h,driver.DriverId,trip.Id);
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions {
            Args=[],EnvironmentName="Production",ContentRootPath=Path.GetTempPath(),
            ApplicationName=typeof(YMo_BE.Controllers.Customers.CustomerTripRatingsController).Assembly.GetName().Name
        });
        builder.WebHost.UseUrls("http://127.0.0.1:0");builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?> {
            ["CustomerJwt:SigningKey"]=key,["CustomerJwt:Issuer"]=issuer,["CustomerJwt:Audience"]=audience
        });
        builder.Services.AddCustomerAuthentication(builder.Configuration);
        builder.Services.AddDbContext<YMo_BE.Data.AppDbContext>(o=>o.UseNpgsql(postgres.ConnectionString));
        builder.Services.AddSingleton<TimeProvider>(h.Sessions.Clock);builder.Services.AddScoped<CustomerRatingService>();
        builder.Services.AddControllers().AddJsonOptions(o=>o.JsonSerializerOptions.UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow);
        builder.Services.AddRateLimiter(o=>o.AddPolicy("booking",_=>RateLimitPartition.GetNoLimiter("fixture")));
        await using var app=builder.Build();
        app.UseMiddleware<YMo_BE.Middlewares.ApiExceptionMiddleware>();app.UseAuthentication();app.UseAuthorization();app.UseRateLimiter();app.MapControllers();
        await app.StartAsync();
        using var client=new HttpClient {BaseAddress=new(app.Urls.Single())};
        var path=$"/api/customer/trips/{trip.Id}/rating";
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.PostAsJsonAsync(path,new {stars=4})).StatusCode);
        void Authenticate(string subject,string role="Customer") {
            var jwt=new JwtSecurityToken(issuer,audience,[new Claim("sub",subject),new Claim("role",role)],
                DateTime.UtcNow.AddSeconds(-1),DateTime.UtcNow.AddMinutes(5),new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),SecurityAlgorithms.HmacSha256));
            client.DefaultRequestHeaders.Authorization=new("Bearer",new JwtSecurityTokenHandler().WriteToken(jwt));
        }
        Authenticate(owner.Subject,"Driver");
        Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsJsonAsync(path,new {stars=4})).StatusCode);
        Authenticate("foreign");
        Assert.Equal(HttpStatusCode.NotFound,(await client.PostAsJsonAsync(path,new {stars=4})).StatusCode);
        Authenticate(owner.Subject);
        foreach(var input in new[]{"{}","{\"stars\":0}","{\"stars\":6}","{\"stars\":4.5}","{\"stars\":4,\"driverId\":\"fake\"}"})
            Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsync(path,new StringContent(input,Encoding.UTF8,"application/json"))).StatusCode);
        using var saved=await client.PostAsJsonAsync(path,new {stars=4,comment="  Đúng giờ  "});
        Assert.Equal(HttpStatusCode.OK,saved.StatusCode);Assert.True(saved.Headers.CacheControl!.NoStore);
        Assert.Equal("Đúng giờ",(await saved.Content.ReadFromJsonAsync<CustomerTripRatingResponse>())!.Comment);
        Assert.Equal(HttpStatusCode.OK,(await client.PostAsJsonAsync(path,new {stars=4,comment="Đúng giờ"})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsJsonAsync(path,new {stars=5})).StatusCode);
        Assert.Equal(1,await db.CustomerTripRatings.CountAsync(x=>x.TripId==trip.Id));
    }

    [Fact]
    public async Task HistoryPagesTerminalOwnedQuoteBoundTripsWithStableTimestampTieAndSafeDetail()
    {
        var h=new DispatchTestHarness(postgres);var driver=await h.Online();
        var owner=new CustomerIdentity("fixture-history",Guid.NewGuid().ToString("N"));
        var foreign=new CustomerIdentity(owner.Issuer,Guid.NewGuid().ToString("N"));
        var otherIssuer=new CustomerIdentity("another-issuer",owner.Subject);
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();
        var service=Service(db,h,tokens,null,Ratings(db,h));
        var completed=await service.CreateAsync(owner,Input(tokens,owner),default);
        await Finish(h,driver.DriverId,completed.Id);
        var cancelled=await service.CreateAsync(owner,Input(tokens,owner),default);
        await service.CancelAsync(owner,cancelled.Id,default);
        var unmatched=await service.CreateAsync(owner,Input(tokens,owner),default);
        await db.DispatchTrips.Where(t=>t.Id==unmatched.Id).ExecuteUpdateAsync(s=>s.SetProperty(t=>t.Status,DispatchTripStatus.Unmatched));
        var active=await service.CreateAsync(owner,Input(tokens,owner),default);
        var foreignTrip=await service.CreateAsync(foreign,Input(tokens,foreign),default);
        await service.CancelAsync(foreign,foreignTrip.Id,default);
        // Legacy/other flows may share customer identity, but are not quote-bound YMo customer bookings.
        var time=h.Sessions.Clock.GetUtcNow().AddMinutes(-1);
        db.DispatchTrips.Add(new DispatchTrip {RequestId=Guid.NewGuid(),CustomerIssuer=owner.Issuer,CustomerSubject=owner.Subject,
            PickupLabel="Legacy fixture A",DestinationLabel="Legacy fixture B",PickupLatitude=10,PickupLongitude=106,DestinationLatitude=11,DestinationLongitude=107,
            PickupCell="fixture",VehicleType=YMo_BE.Enums.VehicleType.Motorcycle,Status=DispatchTripStatus.Cancelled,CreatedAt=time,DispatchAt=time,
            UpdatedAt=time,NextAttemptAt=time,SearchUntil=time.AddMinutes(2)});
        await db.SaveChangesAsync();
        var ids=new[]{completed.Id,cancelled.Id,unmatched.Id};
        await db.DispatchTrips.Where(t=>ids.Contains(t.Id)).ExecuteUpdateAsync(s=>s.SetProperty(t=>t.CreatedAt,time));
        var count=await db.DispatchTrips.CountAsync();
        var first=await service.HistoryAsync(owner,1,null,default);
        Assert.Single(first.Items);Assert.NotNull(first.NextCursor);
        var second=await service.HistoryAsync(owner,1,first.NextCursor,default);
        Assert.Single(second.Items);Assert.NotNull(second.NextCursor);
        var third=await service.HistoryAsync(owner,1,second.NextCursor,default);
        Assert.Single(third.Items);Assert.Null(third.NextCursor);
        Assert.Equal(ids.OrderByDescending(x=>x),first.Items.Concat(second.Items).Concat(third.Items).Select(t=>t.Id));
        Assert.Equal(new[]{"cancelled","completed","unmatched"},first.Items.Concat(second.Items).Concat(third.Items).Select(t=>t.Status).Order());
        Assert.Single((await service.HistoryAsync(foreign,50,null,default)).Items);
        Assert.Empty((await service.HistoryAsync(otherIssuer,50,null,default)).Items);
        // Foreign cursor only changes the window, never the ownership predicate.
        Assert.All((await service.HistoryAsync(foreign,50,first.NextCursor,default)).Items,item=>Assert.Equal(foreignTrip.Id,item.Id));
        foreach(var id in new[]{active.Id,foreignTrip.Id,Guid.NewGuid()})
            Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.HistoryDetailAsync(owner,id,default))).StatusCode);
        var detail=await service.HistoryDetailAsync(owner,completed.Id,default);
        Assert.NotNull(detail.Trip.Receipt);Assert.Equal("paid",detail.Trip.PaymentStatus);
        Assert.Null(detail.Trip.Driver);Assert.Null(detail.Trip.Tracking);
        Assert.Equal(10.7769,detail.Rebook!.Pickup.Latitude);Assert.Equal(106.6809,detail.Rebook.Destination.Longitude);
        Assert.Equal("cancelled",(await service.HistoryDetailAsync(owner,cancelled.Id,default)).Trip.Status);
        Assert.Equal(count,await db.DispatchTrips.CountAsync());
    }

    [Fact]
    public async Task HistoryFiltersBeforePaginationWithVietnamDayBoundariesAndOwnerIsolation()
    {
        var h=new DispatchTestHarness(postgres);var driver=await h.Online();
        var owner=new CustomerIdentity("fixture-filter",Guid.NewGuid().ToString("N"));
        var foreign=new CustomerIdentity(owner.Issuer,Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();var service=Service(db,h,tokens,null,Ratings(db,h));
        var completed=await service.CreateAsync(owner,Input(tokens,owner),default);await Finish(h,driver.DriverId,completed.Id);
        var cancelled=new List<Guid>();
        for(var i=0;i<3;i++){var trip=await service.CreateAsync(owner,Input(tokens,owner),default);await service.CancelAsync(owner,trip.Id,default);cancelled.Add(trip.Id);}
        var foreignTrip=await service.CreateAsync(foreign,Input(tokens,foreign),default);await service.CancelAsync(foreign,foreignTrip.Id,default);
        var day=DateOnly.FromDateTime(h.Sessions.Clock.GetUtcNow().UtcDateTime).AddDays(-2);
        var start=new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue),TimeSpan.FromHours(7)).ToUniversalTime();
        var end=start.AddDays(1);
        foreach(var (id,at) in new[]{(completed.Id,start),(cancelled[0],start.AddMilliseconds(-1)),(cancelled[1],end.AddMilliseconds(-1)),(cancelled[2],end),(foreignTrip.Id,start)})
            await db.DispatchTrips.Where(t=>t.Id==id).ExecuteUpdateAsync(s=>s.SetProperty(t=>t.CreatedAt,at));
        var date=day.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
        var first=await service.HistoryAsync(owner,1,null,default,"all",date);
        Assert.Equal(cancelled[1],Assert.Single(first.Items).Id);Assert.NotNull(first.NextCursor);
        var second=await service.HistoryAsync(owner,1,first.NextCursor,default,"all",date);
        var row=Assert.Single(second.Items);Assert.Equal(completed.Id,row.Id);Assert.Null(second.NextCursor);
        Assert.True(row.DistanceMeters>0);Assert.Equal("cash",row.PaymentMethod);
        Assert.Equal(completed.Id,Assert.Single((await service.HistoryAsync(owner,20,null,default,"completed",date)).Items).Id);
        Assert.Equal(cancelled[1],Assert.Single((await service.HistoryAsync(owner,20,null,default,"cancelled",date)).Items).Id);
        Assert.Equal(3,(await service.HistoryAsync(owner,20,null,default,"cancelled",null)).Items.Count);
        Assert.Single((await service.HistoryAsync(foreign,20,null,default,"all",date)).Items);
        Assert.Equal(cancelled[0],Assert.Single((await service.HistoryAsync(owner,20,null,default,"all",day.AddDays(-1).ToString("yyyy-MM-dd"))).Items).Id);
        Assert.Empty((await service.HistoryAsync(owner,20,null,default,"all",day.AddDays(-2).ToString("yyyy-MM-dd"))).Items);
        foreach(var invalid in new[]{"COMPLETED","pending","unmatched",""})
            Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.HistoryAsync(owner,20,null,default,invalid,null))).StatusCode);
        foreach(var invalid in new[]{"2026-02-30","2026-2-1","2026-01-01T00:00:00Z","0001-01-01","9999-12-31",""})
            Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.HistoryAsync(owner,20,null,default,"all",invalid))).StatusCode);
    }

    [Fact]
    public async Task HistoryRejectsInvalidPagingAndRebookNeedsNewQuoteAndExplicitCreation()
    {
        var h=new DispatchTestHarness(postgres);var owner=new CustomerIdentity("fixture-history",Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();var service=Service(db,h,tokens,null);
        Assert.Empty((await service.HistoryAsync(owner,20,null,default)).Items);
        foreach(var limit in new[]{0,-1,51,int.MaxValue})
            Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.HistoryAsync(owner,limit,null,default))).StatusCode);
        foreach(var cursor in new[]{"","bad",new string('a',100),"9999999999999999999:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","1:00000000000000000000000000000000"})
            Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.HistoryAsync(owner,20,cursor,default))).StatusCode);
        var input=Input(tokens,owner);var trip=await service.CreateAsync(owner,input,default);
        await service.CancelAsync(owner,trip.Id,default);
        var detail=await service.HistoryDetailAsync(owner,trip.Id,default);
        Assert.NotNull(detail.Rebook);
        Assert.Null((await service.ActiveAsync(owner,default)).Trip);
        Assert.Equal("QUOTE_ALREADY_USED",(await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(owner,input with {RequestId=Guid.NewGuid()},default))).Code);
        var newInput=Input(tokens,owner);
        var rebook=await service.CreateAsync(owner,newInput,default);
        Assert.NotEqual(trip.Id,rebook.Id);Assert.Equal("searching",rebook.Status);
    }

    [Fact] public async Task CustomerScheduleRemindersAndActivationAreDurableAndIdempotent()
    {
        var h=new DispatchTestHarness(postgres);
        var owner=new CustomerIdentity("schedule-test",Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        var pickup=h.Sessions.Clock.GetUtcNow().AddHours(1);
        var input=Input(tokens,owner) with {ScheduledPickupAt=pickup};
        await using(var db=postgres.Context()) {
            var service=Service(db,h,tokens,null);
            var trip=await service.CreateAsync(owner,input,default);
            Assert.Equal("scheduled",trip.Status);Assert.Equal(pickup,trip.ScheduledPickupAt);Assert.Null(trip.SearchUntil);
            Assert.Equal(trip.Id,(await service.CreateAsync(owner,input,default)).Id);
            Assert.Equal(trip.Id,(await service.ActiveAsync(owner,default)).Trip!.Id);
            Assert.Equal("BOOKING_REQUEST_REUSED",(await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(owner,input with {ScheduledPickupAt=pickup.AddMinutes(1)},default))).Code);
            var processor=new CustomerScheduleProcessor(db,Options.Create(h.Settings),h.Sessions.Clock);
            await processor.TickAsync(default);Assert.Empty(await db.CustomerNotifications.Where(x=>x.TripId==trip.Id).ToListAsync());
            h.Sessions.Clock.Now=pickup.AddMinutes(-30);
            await processor.TickAsync(default);await processor.TickAsync(default);
            Assert.Single(await db.CustomerNotifications.Where(x=>x.TripId==trip.Id&&x.Kind=="reminder-30").ToListAsync());
            h.Sessions.Clock.Now=pickup.AddMinutes(-10);
            await processor.TickAsync(default);await processor.TickAsync(default);
            Assert.Single(await db.CustomerNotifications.Where(x=>x.TripId==trip.Id&&x.Kind=="reminder-10").ToListAsync());
            Assert.Equal("scheduled",(await service.GetAsync(owner,trip.Id,default)).Status);
        }
        h.Sessions.Clock.Now=pickup;
        // Separate service/context instances model a restarted host and concurrent workers.
        async Task Tick(){await using var db=postgres.Context();await new CustomerScheduleProcessor(db,Options.Create(h.Settings),h.Sessions.Clock).TickAsync(default);}
        await Task.WhenAll(Tick(),Tick());
        await using var verify=postgres.Context();
        var activated=await verify.DispatchTrips.SingleAsync(x=>x.RequestId==input.RequestId);
        Assert.Equal(DispatchTripStatus.Searching,activated.Status);Assert.Equal(2,activated.BookingVersion);
        Assert.Equal(pickup,activated.DispatchAt);Assert.True(activated.SearchUntil>pickup);
        Assert.Equal(12000,activated.Fare!.FareAmount);
        Assert.Single(await verify.CustomerNotifications.Where(x=>x.TripId==activated.Id&&x.Kind=="dispatched").ToListAsync());
    }

    [Fact] public async Task CustomerScheduleCancellationSuppressesRemindersAndDispatch()
    {
        var h=new DispatchTestHarness(postgres);
        var owner=new CustomerIdentity("schedule-test",Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();var service=Service(db,h,tokens,null);
        var now=h.Sessions.Clock.GetUtcNow();
        var trip=await service.CreateAsync(owner,Input(tokens,owner) with {ScheduledPickupAt=now.AddMinutes(5)},default);
        await service.CancelAsync(owner,trip.Id,default);
        h.Sessions.Clock.Now=now.AddMinutes(6);
        await new CustomerScheduleProcessor(db,Options.Create(h.Settings),h.Sessions.Clock).TickAsync(default);
        Assert.Equal("cancelled",(await service.GetAsync(owner,trip.Id,default)).Status);
        Assert.Empty(await db.CustomerNotifications.Where(x=>x.TripId==trip.Id).ToListAsync());
        foreach(var invalid in new[]{now,now.AddDays(31)})
            Assert.Equal("SCHEDULE_INVALID",(await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(owner,Input(tokens,owner) with {ScheduledPickupAt=invalid},default))).Code);
    }

    [Fact] public async Task CustomerScheduleNotificationInboxAndPushAreOwnerScopedAndRetrySafely()
    {
        var h=new DispatchTestHarness(postgres);var clock=h.Sessions.Clock;
        var owner=new CustomerIdentity("schedule-push",Guid.NewGuid().ToString("N"));
        var other=new CustomerIdentity(owner.Issuer,Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();var notifications=new CustomerNotificationService(db,clock);
        var registration=new CustomerPushRegistration("expo","ExpoPushToken["+Guid.NewGuid().ToString("N")+"]");
        var device=await notifications.RegisterAsync(owner,registration,default);
        var trip=await Service(db,h,tokens,null).CreateAsync(owner,Input(tokens,owner) with {ScheduledPickupAt=clock.Now.AddHours(1)},default);
        clock.Now=clock.Now.AddMinutes(30);
        await new CustomerScheduleProcessor(db,Options.Create(h.Settings),clock).TickAsync(default);
        var page=await notifications.ListAsync(owner,default);Assert.Single(page.Items);Assert.Equal(1,page.UnreadCount);
        Assert.Empty((await notifications.ListAsync(other,default)).Items);
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>notifications.ReadAsync(other,page.Items[0].Id,default))).StatusCode);
        var fake=new FakeCustomerPush();fake.Results.Enqueue(new("retry"));fake.Results.Enqueue(new("receipt","ticket"));
        var push=new CustomerPushProcessor(db,fake,Options.Create(new CustomerPushOptions()),clock);
        await push.TickAsync(default);await push.TickAsync(default);Assert.Equal(1,fake.Sends);
        clock.Now=clock.Now.AddSeconds(11);await push.TickAsync(default);Assert.Equal(2,fake.Sends);
        clock.Now=clock.Now.AddSeconds(16);await push.TickAsync(default);Assert.Equal(1,fake.Receipts);
        var delivery=await db.CustomerPushDeliveries.SingleAsync(x=>x.DeviceId==device);
        Assert.Equal("delivered",delivery.Status);await push.TickAsync(default);Assert.Equal(2,fake.Sends);
        await notifications.ReadAsync(owner,page.Items[0].Id,default);Assert.Equal(0,(await notifications.ListAsync(owner,default)).UnreadCount);
        var transferred=await notifications.RegisterAsync(other,registration,default);Assert.NotEqual(device,transferred);
        Assert.False((await db.CustomerPushDevices.SingleAsync(x=>x.Id==device)).Active);
        await notifications.RevokeAsync(owner,transferred,default);Assert.True((await db.CustomerPushDevices.SingleAsync(x=>x.Id==transferred)).Active);
    }

    [Fact] public async Task CustomerNotificationReadAllCoversOlderPagesAndPreservesOtherOwnersAndReadTimes()
    {
        var h=new DispatchTestHarness(postgres);var clock=h.Sessions.Clock;
        var owner=new CustomerIdentity("read-all",Guid.NewGuid().ToString("N"));
        var other=new CustomerIdentity(owner.Issuer,Guid.NewGuid().ToString("N"));
        var otherIssuer=new CustomerIdentity("other-issuer",owner.Subject);
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();
        var trip=await Service(db,h,tokens,null).CreateAsync(owner,Input(tokens,owner) with {ScheduledPickupAt=clock.Now.AddHours(1)},default);
        var rows=Enumerable.Range(0,55).Select(i=>new CustomerNotification{TripId=trip.Id,CustomerIssuer=owner.Issuer,CustomerSubject=owner.Subject,Kind="fixture-"+i,Title="Notice",Body="Body",CreatedAt=clock.Now.AddMinutes(-i),ExpiresAt=clock.Now.AddDays(1)}).ToArray();
        var oldRead=clock.Now.AddMinutes(-10);rows[0].ReadAt=oldRead;
        var foreign=new CustomerNotification{TripId=trip.Id,CustomerIssuer=other.Issuer,CustomerSubject=other.Subject,Kind="foreign",Title="Notice",Body="Body",CreatedAt=clock.Now,ExpiresAt=clock.Now.AddDays(1)};
        var issuerRow=new CustomerNotification{TripId=trip.Id,CustomerIssuer=otherIssuer.Issuer,CustomerSubject=otherIssuer.Subject,Kind="foreign-issuer",Title="Notice",Body="Body",CreatedAt=clock.Now,ExpiresAt=clock.Now.AddDays(1)};
        db.CustomerNotifications.AddRange(rows);db.CustomerNotifications.AddRange(foreign,issuerRow);await db.SaveChangesAsync();
        var service=new CustomerNotificationService(db,clock);Assert.Equal(50,(await service.ListAsync(owner,default)).Items.Count);
        await service.ReadAllAsync(owner,default);
        Assert.Equal(0,(await service.ListAsync(owner,default)).UnreadCount);
        var saved=await db.CustomerNotifications.AsNoTracking().Where(n=>n.CustomerIssuer==owner.Issuer&&n.CustomerSubject==owner.Subject).ToListAsync();
        Assert.Equal(55,saved.Count);Assert.Equal(oldRead,saved.Single(n=>n.Id==rows[0].Id).ReadAt);Assert.All(saved.Where(n=>n.Id!=rows[0].Id),n=>Assert.Equal(clock.Now,n.ReadAt));
        Assert.Equal(1,(await service.ListAsync(other,default)).UnreadCount);Assert.Equal(1,(await service.ListAsync(otherIssuer,default)).UnreadCount);
        clock.Now=clock.Now.AddMinutes(1);await service.ReadAllAsync(owner,default);
        Assert.Equal(saved.Select(n=>n.ReadAt).OrderBy(x=>x), (await db.CustomerNotifications.AsNoTracking().Where(n=>n.CustomerIssuer==owner.Issuer&&n.CustomerSubject==owner.Subject).Select(n=>n.ReadAt).ToListAsync()).OrderBy(x=>x));
    }

    [Fact] public async Task CustomerScheduleCancelledQueuedRemindersAreNeverPushedAndShortNoticeSkipsElapsedThresholds()
    {
        var h=new DispatchTestHarness(postgres);var clock=h.Sessions.Clock;
        var owner=new CustomerIdentity("schedule-push",Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();var notices=new CustomerNotificationService(db,clock);
        await notices.RegisterAsync(owner,new("expo","ExpoPushToken["+Guid.NewGuid().ToString("N")+"]"),default);
        var service=Service(db,h,tokens,null);var processor=new CustomerScheduleProcessor(db,Options.Create(h.Settings),clock);
        var trip=await service.CreateAsync(owner,Input(tokens,owner) with {ScheduledPickupAt=clock.Now.AddHours(1)},default);
        clock.Now=clock.Now.AddMinutes(30);await processor.TickAsync(default);
        await service.CancelAsync(owner,trip.Id,default);
        var fake=new FakeCustomerPush();await new CustomerPushProcessor(db,fake,Options.Create(new CustomerPushOptions()),clock).TickAsync(default);
        Assert.Equal(0,fake.Sends);Assert.Equal("skipped",(await db.CustomerPushDeliveries.SingleAsync(x=>db.CustomerNotifications.Any(n=>n.Id==x.NotificationId&&n.TripId==trip.Id))).Status);
        var shortTrip=await service.CreateAsync(owner,Input(tokens,owner) with {ScheduledPickupAt=clock.Now.AddMinutes(5)},default);
        await processor.TickAsync(default);Assert.Empty(await db.CustomerNotifications.Where(x=>x.TripId==shortTrip.Id).ToListAsync());
        clock.Now=clock.Now.AddMinutes(6);await processor.TickAsync(default);
        Assert.Equal("searching",(await service.GetAsync(owner,shortTrip.Id,default)).Status);
        Assert.Single(await db.CustomerNotifications.Where(x=>x.TripId==shortTrip.Id&&x.Kind=="dispatched").ToListAsync());
    }

    [Theory]
    [InlineData("web","http://127.0.0.1/private")]
    [InlineData("web","https://example.com/push")]
    [InlineData("web","https://fcm.googleapis.com.evil.test/push")]
    [InlineData("expo","invalid-token")]
    public void CustomerSchedulePushRegistrationRejectsUntrustedEndpoints(string kind,string endpoint)
        =>Assert.Throws<BusinessException>(()=>CustomerNotificationService.Validate(new(kind,endpoint)));

    private sealed class FakeCustomerPush : ICustomerPushTransport
    {
        public int Sends {get;private set;}public int Receipts {get;private set;}
        public Queue<CustomerPushResult> Results {get;}=new();
        public Task<CustomerPushResult> SendAsync(CustomerPushDevice device,CustomerNotification notice,CancellationToken ct){Sends++;return Task.FromResult(Results.TryDequeue(out var result)?result:new("delivered"));}
        public Task<CustomerPushResult> ReceiptAsync(string ticket,CancellationToken ct){Receipts++;return Task.FromResult(new CustomerPushResult("delivered"));}
    }

    [Fact] public async Task CustomerScheduleListFiltersOwnersStatusesAndPagesByPickupTime()
    {
        var h=new DispatchTestHarness(postgres);var owner=new CustomerIdentity("schedule-list",Guid.NewGuid().ToString("N"));
        var other=new CustomerIdentity(owner.Issuer,Guid.NewGuid().ToString("N"));
        var tokens=new CustomerQuoteTokens(new EphemeralDataProtectionProvider());
        await using var db=postgres.Context();var service=Service(db,h,tokens,null);
        var pickup=h.Sessions.Clock.GetUtcNow().AddHours(1);
        var ids=new List<Guid>();
        for(var i=0;i<3;i++) {
            var trip=await service.CreateAsync(owner,Input(tokens,owner) with {ScheduledPickupAt=pickup},default);
            await service.CancelAsync(owner,trip.Id,default);ids.Add(trip.Id);
        }
        var immediate=await service.CreateAsync(owner,Input(tokens,owner),default);await service.CancelAsync(owner,immediate.Id,default);
        var upcoming=await service.CreateAsync(owner,Input(tokens,owner) with {ScheduledPickupAt=pickup.AddHours(4)},default);
        await service.CreateAsync(other,Input(tokens,other) with {ScheduledPickupAt=pickup},default);
        var first=await service.SchedulesAsync(owner,"cancelled",2,null,default);
        Assert.Equal(1,first.UpcomingCount);Assert.Equal(3,first.CancelledCount);
        var expected=ids.OrderByDescending(x=>x).ToArray();
        Assert.Equal(expected.Take(2),first.Items.Select(x=>x.Id));Assert.NotNull(first.NextCursor);
        var second=await service.SchedulesAsync(owner,"cancelled",2,first.NextCursor,default);
        Assert.Equal(expected[2],Assert.Single(second.Items).Id);Assert.Null(second.NextCursor);
        var pending=await service.SchedulesAsync(owner,"upcoming",20,null,default);
        var item=Assert.Single(pending.Items);Assert.Equal(upcoming.Id,item.Id);Assert.Equal("scheduled",item.Status);Assert.Equal(pickup.AddHours(4),item.ScheduledPickupAt);
        var foreign=await service.SchedulesAsync(other,"cancelled",20,null,default);Assert.Empty(foreign.Items);Assert.Equal(0,foreign.CancelledCount);
        Assert.Empty((await service.SchedulesAsync(new CustomerIdentity("another-issuer",owner.Subject),"cancelled",20,null,default)).Items);
        Assert.Equal("SCHEDULE_QUERY_INVALID",(await Assert.ThrowsAsync<BusinessException>(()=>service.SchedulesAsync(owner,"all",20,null,default))).Code);
        Assert.Equal("SCHEDULE_QUERY_INVALID",(await Assert.ThrowsAsync<BusinessException>(()=>service.SchedulesAsync(owner,"upcoming",0,null,default))).Code);
    }

    private static async Task Finish(DispatchTestHarness h,Guid driverId,Guid tripId)
    {
        Assert.NotNull(await h.Run(s=>s.TryOfferAsync(tripId,new(driverId,120,700),default)));
        await h.Run(s=>s.AcceptAsync(driverId,tripId,default));
        await h.Run(s=>s.TransitionAsync(driverId,tripId,DispatchTripStatus.Arrived,default));
        await h.Run(s=>s.TransitionAsync(driverId,tripId,DispatchTripStatus.InProgress,default));
        await h.Run(s=>s.TransitionAsync(driverId,tripId,DispatchTripStatus.Completed,default));
    }
    private static CustomerRatingService Ratings(YMo_BE.Data.AppDbContext db,DispatchTestHarness h,bool enabled=true)
        =>new(db,h.Sessions.Clock,new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string,string?> {["CustomerBookings:Enabled"]="true",["CustomerRatings:Enabled"]=enabled?"true":"false"}).Build());

    private static CreateCustomerBookingInput Input(CustomerQuoteTokens tokens, CustomerIdentity owner)
    {
        var route = new CustomerRouteInput(new(10.7769, 106.7009), new(10.7901, 106.6809), "TWO_WHEELER");
        var quote = tokens.Issue(route, new CustomerRoute("TWO_WHEELER", 1500, 300, "test"), "motorbike", 12000,
            DateTimeOffset.UtcNow.AddMinutes(5), owner);
        return new(Guid.NewGuid(), quote.QuoteId, "motorbike", route, "Fixture pickup", "Fixture destination", "cash");
    }

    private static CustomerBookingService Service(YMo_BE.Data.AppDbContext db, DispatchTestHarness h, CustomerQuoteTokens tokens, string? legacySetting, CustomerRatingService? ratings=null,IDriverFileStorage? avatarFiles=null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["CustomerBookings:Enabled"] = "true", ["CustomerBookings:DispatchEnabled"] = legacySetting }).Build();
        return new(db, tokens, new(), Options.Create(h.Settings), h.Sessions.Clock, new DevEnvironment(), config,
            new DispatchBookingService(db, new(), h.Sessions.Clock, Options.Create(h.Settings), h.Events, h.Inbox, h.Sessions.Service(db)),ratings:ratings,avatarFiles:avatarFiles);
    }

    private sealed class AvatarStorage : IDriverFileStorage
    {
        public static readonly byte[] Bytes=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aG38AAAAASUVORK5CYII=");
        public int Reads {get;private set;}
        public (Guid,string)? LastRead {get;private set;}
        public string ContentType {get;set;}="image/png";
        public Task SaveAsync(Guid driverId,string key,Stream source,CancellationToken ct)=>throw new NotSupportedException();
        public Task<DriverStoredFile> OpenReadAsync(Guid driverId,string key,CancellationToken ct){Reads++;LastRead=(driverId,key);return Task.FromResult(new DriverStoredFile(new MemoryStream(Bytes),ContentType));}
    }
    private sealed class DevEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
