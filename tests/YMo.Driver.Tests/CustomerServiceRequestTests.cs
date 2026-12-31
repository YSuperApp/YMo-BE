using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;
using Xunit;
using YMo_BE.Data;
using YMo_BE.DTOs.Customers;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Middlewares;
using YMo_BE.Services;
using YMo_BE.Services.Customers;

namespace YMo.Driver.Tests;

public sealed class CustomerServiceRequestTests(PostgresFixture postgres):IClassFixture<PostgresFixture>
{
    private static readonly byte[] Png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aG38AAAAASUVORK5CYII=");
    private static Microsoft.AspNetCore.Http.IFormFile Image(string name="photo.png")=>new Microsoft.AspNetCore.Http.FormFile(new MemoryStream(Png),0,Png.Length,"files",name){Headers=new Microsoft.AspNetCore.Http.HeaderDictionary(),ContentType="image/png"};
    private static CreateCustomerServiceRequest Input(Guid? id=null)=>new(){RequestId=id??Guid.NewGuid(),RequestType="complaint",Topic="driver",Content="Nội dung khiếu nại hợp lệ",AttachmentCount=1,Files=[Image()]};
    private static CustomerServiceRequestService Service(AppDbContext db,MemoryRequestFiles files)=>new(db,files,TimeProvider.System,NullLogger<CustomerServiceRequestService>.Instance);

    [Fact] public async Task PersistsCustomerScopeJsonEvidenceAndRoutesToTheCorrectAdminQueue()
    {
        var owner=new CustomerIdentity("fixture",Guid.NewGuid().ToString());var files=new MemoryRequestFiles();var input=Input();await using var db=postgres.Context();
        var receipt=await Service(db,files).SubmitAsync(owner,input,default);Assert.Equal(input.RequestId,receipt.Id);Assert.Equal(1,receipt.AttachmentCount);
        var row=await db.ServiceRequests.AsNoTracking().SingleAsync(x=>x.Id==receipt.Id);Assert.Equal(owner.Subject,row.CustomerSubject);Assert.Equal("customer",row.SenderType);Assert.Equal("image/png",row.Attachments[0].GetProperty("contentType").GetString());Assert.Equal(64,row.Attachments[0].GetProperty("sha256").GetString()!.Length);
        var admin=new AdminServiceRequestService(db,TimeProvider.System);Assert.Single((await admin.ListAsync("complaint",new(){Search=receipt.Id.ToString()},default)).Items);Assert.Empty((await admin.ListAsync("support",new(){Search=receipt.Id.ToString()},default)).Items);
        var key=await admin.AttachmentKeyAsync("complaint",receipt.Id,0,default);await using var image=(await files.ReadAsync(receipt.Id,key,default)).Stream;Assert.Equal(Png,image is MemoryStream memory?memory.ToArray():[]);
    }
    [Fact] public async Task ConcurrentReplayIsIdempotentAndCrossOwnerOrChangedPayloadCannotReuseIt()
    {
        var owner=new CustomerIdentity("fixture",Guid.NewGuid().ToString());var id=Guid.NewGuid();var files=new MemoryRequestFiles();
        async Task<CustomerServiceRequestReceipt> Submit(){await using var db=postgres.Context();return await Service(db,files).SubmitAsync(owner,Input(id),default);}
        var results=await Task.WhenAll(Submit(),Submit());Assert.Equal(results[0],results[1]);Assert.Single(files.Values);
        await using var verify=postgres.Context();var service=Service(verify,files);
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.GetAsync(new(owner.Issuer,owner.Subject.ToUpperInvariant()+"other"),id,default))).StatusCode);
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.SubmitAsync(new(owner.Issuer,"other"),Input(id),default))).StatusCode);
        var changed=Input(id);changed.Content="Nội dung khác không được ghi đè";Assert.Equal(409,(await Assert.ThrowsAsync<BusinessException>(()=>service.SubmitAsync(owner,changed,default))).StatusCode);Assert.Single(files.Values);
    }
    [Fact] public async Task AcceptsOwnedBookedTripWithoutAttachmentsAndRejectsTheSameTripForAnotherOwner()
    {
        var owner=new CustomerIdentity("fixture",Guid.NewGuid().ToString());var files=new MemoryRequestFiles();await using var db=postgres.Context();var trip=DispatchDatabaseTests.Trip();
        trip.CustomerIssuer=owner.Issuer;trip.CustomerSubject=owner.Subject;trip.BookingQuoteNonce=Guid.NewGuid();trip.BookingRequestHash=new string('a',64);trip.BookingTariffVersion="fixture";trip.BookingVersion=1;trip.SeatCount=0;trip.DistanceMeters=2000;trip.DurationSeconds=300;trip.UpdatedAt=trip.CreatedAt;db.DispatchTrips.Add(trip);await db.SaveChangesAsync();
        var input=Input();input.RequestType="support";input.Topic="driver-contact";input.TripId=trip.Id;input.Files=[];input.AttachmentCount=0;
        var service=Service(db,files);var receipt=await service.SubmitAsync(owner,input,default);Assert.Equal(trip.Id,receipt.TripId);Assert.Equal(0,receipt.AttachmentCount);Assert.Empty(files.Values);
        input.RequestId=Guid.NewGuid();Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.SubmitAsync(new(owner.Issuer,"other"),input,default))).StatusCode);
    }
    [Fact] public async Task Mp4EvidenceIsSavedAsPrivateVideoMetadata()
    {
        var bytes=new byte[]{0,0,0,24,102,116,121,112,105,115,111,109};var input=Input();input.Files=[new Microsoft.AspNetCore.Http.FormFile(new MemoryStream(bytes),0,bytes.Length,"files","clip.mp4"){Headers=new Microsoft.AspNetCore.Http.HeaderDictionary(),ContentType="video/mp4"}];
        var files=new MemoryRequestFiles();await using var db=postgres.Context();await Service(db,files).SubmitAsync(new("fixture",Guid.NewGuid().ToString()),input,default);
        var row=await db.ServiceRequests.AsNoTracking().SingleAsync(x=>x.Id==input.RequestId);Assert.Equal("video",row.Attachments[0].GetProperty("type").GetString());Assert.Equal("video/mp4",row.Attachments[0].GetProperty("contentType").GetString());Assert.EndsWith(".mp4",Assert.Single(files.Values.Keys));
    }
    [Fact] public async Task RejectsForeignTripWrongTopicAndInvalidFileBeforeCreatingQueueRows()
    {
        var owner=new CustomerIdentity("fixture",Guid.NewGuid().ToString());var files=new MemoryRequestFiles();await using var db=postgres.Context();var service=Service(db,files);
        var input=Input();input.TripId=Guid.NewGuid();Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.SubmitAsync(owner,input,default))).StatusCode);
        input=Input();input.Topic="payment-help";Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.SubmitAsync(owner,input,default))).StatusCode);
        input=Input();input.Files=[];Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.SubmitAsync(owner,input,default))).StatusCode);Assert.False(await db.ServiceRequests.AnyAsync(x=>x.Id==input.RequestId));
        input=Input();input.Files=[new Microsoft.AspNetCore.Http.FormFile(new MemoryStream("<svg>invalid</svg>"u8.ToArray()),0,18,"files","fake.png"){Headers=new Microsoft.AspNetCore.Http.HeaderDictionary(),ContentType="image/png"}];Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.SubmitAsync(owner,input,default))).StatusCode);Assert.Empty(files.Values);
    }
    [Fact] public async Task FailedUploadRollsBackAndCleansOnlyNewEvidence()
    {
        var owner=new CustomerIdentity("fixture",Guid.NewGuid().ToString());var files=new MemoryRequestFiles{FailAt=2};var input=Input();input.Files.Add(Image("second.png"));input.AttachmentCount=2;await using var db=postgres.Context();
        await Assert.ThrowsAsync<IOException>(()=>Service(db,files).SubmitAsync(owner,input,default));Assert.False(await db.ServiceRequests.AnyAsync(x=>x.Id==input.RequestId));Assert.Empty(files.Values);
    }
    [Fact] public async Task AmbiguousCommitPreservesEvidenceAndCanRecoverThePersistedReceipt()
    {
        var files=new MemoryRequestFiles();var input=Input();var owner=new CustomerIdentity("fixture",Guid.NewGuid().ToString());
        await using(var db=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(postgres.ConnectionString).AddInterceptors(new LostCommitAcknowledgement()).Options))
            await Assert.ThrowsAsync<IOException>(()=>Service(db,files).SubmitAsync(owner,input,default));
        Assert.Single(files.Values);await using var verify=postgres.Context();Assert.Equal(input.RequestId,(await Service(verify,files).GetAsync(owner,input.RequestId,default)).Id);
    }
    [Fact] public async Task HttpMultipartUsesAuthenticatedOwnerAndRejectsOtherRoles()
    {
        const string issuer="customer-request-fixture",audience="customer-request-api",key="customer-requests-synthetic-key-only-1234567890";
        var files=new MemoryRequestFiles();var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=[],EnvironmentName="Development",ContentRootPath=Path.GetTempPath(),ApplicationName=typeof(YMo_BE.Controllers.Customers.CustomerServiceRequestsController).Assembly.GetName().Name});
        builder.WebHost.UseUrls("http://127.0.0.1:0");builder.Logging.ClearProviders();builder.Configuration.AddInMemoryCollection(new Dictionary<string,string?>{["CustomerJwt:SigningKey"]=key,["CustomerJwt:Issuer"]=issuer,["CustomerJwt:Audience"]=audience});builder.Services.AddCustomerAuthentication(builder.Configuration);
        builder.Services.AddDbContext<AppDbContext>(options=>options.UseNpgsql(postgres.ConnectionString));builder.Services.AddSingleton(TimeProvider.System);builder.Services.AddSingleton<IServiceRequestFileStorage>(files);builder.Services.AddScoped<CustomerServiceRequestService>();builder.Services.AddControllers();builder.Services.AddRateLimiter(options=>options.AddPolicy("customer-support",_=>RateLimitPartition.GetNoLimiter("fixture")));
        await using var app=builder.Build();app.UseMiddleware<ApiExceptionMiddleware>();app.UseAuthentication();app.UseAuthorization();app.UseRateLimiter();app.MapControllers();await app.StartAsync();
        HttpClient Client(string? subject,string role="Customer"){
            var client=new HttpClient{BaseAddress=new Uri(app.Urls.Single())};if(subject!=null){var token=new JwtSecurityToken(issuer,audience,[new Claim("sub",subject),new Claim("role",role)],DateTime.UtcNow.AddSeconds(-1),DateTime.UtcNow.AddMinutes(5),new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),SecurityAlgorithms.HmacSha256));client.DefaultRequestHeaders.Authorization=new("Bearer",new JwtSecurityTokenHandler().WriteToken(token));}return client;
        }
        var id=Guid.NewGuid();MultipartFormDataContent Form(){var form=new MultipartFormDataContent();form.Add(new StringContent(id.ToString()),"requestId");form.Add(new StringContent("support"),"requestType");form.Add(new StringContent("1"),"attachmentCount");form.Add(new StringContent("driver-contact"),"topic");form.Add(new StringContent("Nhờ hỗ trợ liên hệ tài xế."),"content");form.Add(new StringContent("forged-owner"),"customerSubject");var image=new ByteArrayContent(Png);image.Headers.ContentType=new MediaTypeHeaderValue("image/png");form.Add(image,"files","photo.png");return form;}
        using var guest=Client(null);using var driver=Client("owner","Driver");using var a=Client("owner");using var b=Client("other");
        Assert.Equal(HttpStatusCode.Unauthorized,(await guest.PostAsync("api/customer/service-requests",Form())).StatusCode);Assert.Equal(HttpStatusCode.Forbidden,(await driver.PostAsync("api/customer/service-requests",Form())).StatusCode);
        var response=await a.PostAsync("api/customer/service-requests",Form());response.EnsureSuccessStatusCode();Assert.True(response.Headers.CacheControl!.NoStore);var receipt=await response.Content.ReadFromJsonAsync<CustomerServiceRequestReceipt>();Assert.Equal(id,receipt!.Id);Assert.Equal(1,receipt.AttachmentCount);
        Assert.Equal(HttpStatusCode.OK,(await a.GetAsync($"api/customer/service-requests/{id}")).StatusCode);Assert.Equal(HttpStatusCode.NotFound,(await b.GetAsync($"api/customer/service-requests/{id}")).StatusCode);
        await using var verify=postgres.Context();Assert.Equal("owner",(await verify.ServiceRequests.SingleAsync(x=>x.Id==id)).CustomerSubject);
    }
    internal sealed class MemoryRequestFiles:IServiceRequestFileStorage
    {
        public ConcurrentDictionary<string,byte[]> Values { get; }=new();public int FailAt { get; init; }private int saves;
        public async Task SaveAsync(Guid id,string key,Stream input,CancellationToken ct){ServiceRequestFiles.ContentType(id,key);if(Interlocked.Increment(ref saves)==FailAt)throw new IOException("Synthetic storage failure");using var memory=new MemoryStream();await input.CopyToAsync(memory,ct);Values[key]=memory.ToArray();}
        public Task<StoredServiceRequestFile> ReadAsync(Guid id,string key,CancellationToken ct)=>Task.FromResult(new StoredServiceRequestFile(new MemoryStream(Values[key]),ServiceRequestFiles.ContentType(id,key)));
        public Task DeleteAsync(Guid id,string key,CancellationToken ct){Values.TryRemove(key,out _);return Task.CompletedTask;}
    }
    private sealed class LostCommitAcknowledgement:DbTransactionInterceptor
    {
        public override Task TransactionCommittedAsync(System.Data.Common.DbTransaction transaction,TransactionEndEventData eventData,CancellationToken ct=default)=>throw new IOException("Synthetic lost commit acknowledgement");
    }
}
