using System.Text.Json;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class ServiceRequestTests(PostgresFixture postgres):IClassFixture<PostgresFixture>
{
    private async Task<Guid> Actor()
    {
        await using var db=postgres.Context();var id=Guid.NewGuid();
        db.AdminAccounts.Add(new(){Id=id,Email=$"{id:N}@example.test",PasswordHash=BCrypt.Net.BCrypt.HashPassword("Synthetic-password-only!",4),IsSuperAdmin=true,Status=AdminAccountStatus.Active,CreatedAt=TestData.Now,UpdatedAt=TestData.Now,
            Profile=new(){AdminAccountId=id,EmployeeCode=id.ToString("N")[..20],FullName="Staff "+id.ToString("N")[..6],CreatedAt=TestData.Now,UpdatedAt=TestData.Now}});
        await db.SaveChangesAsync();return id;
    }
    private async Task<ServiceRequest> Seed(string type="complaint")
    {
        await using var db=postgres.Context();var row=new ServiceRequest{RequestType=type,CustomerIssuer="fixture",CustomerSubject=Guid.NewGuid().ToString(),Topic="driver",Content="Nội dung yêu cầu hợp lệ",CreatedAt=TestData.Now,UpdatedAt=TestData.Now};
        db.ServiceRequests.Add(row);await db.SaveChangesAsync();return row;
    }
    [Fact] public async Task SeparatesTypesAndSenderFiltersAndPersistsJson()
    {
        var customer=await Seed();var support=await Seed("support");var driver=await postgres.SeedAsync();await using var db=postgres.Context();
        var row=new ServiceRequest{SenderType="driver",DriverId=driver.Profile.Id,RequestType="support",Topic="payment-help",Content="Hỗ trợ đối soát chuyến đi",CreatedAt=TestData.Now,UpdatedAt=TestData.Now};
        row.Attachments=JsonSerializer.SerializeToElement(new[]{new{type="image",storageKey=$"service-requests/{row.Id:D}/photo.png",fileName="photo.png",contentType="image/png",sizeBytes=512}});
        db.ServiceRequests.Add(row);await db.SaveChangesAsync();var service=new AdminServiceRequestService(db,TimeProvider.System);
        Assert.Equal(404,(await Assert.ThrowsAsync<BusinessException>(()=>service.GetAsync("support",customer.Id,default))).StatusCode);
        var filtered=await service.ListAsync("support",new(){Search=row.Id.ToString(),SenderType="driver"},default);Assert.Equal(row.Id,Assert.Single(filtered.Items).Id);
        Assert.Empty((await service.ListAsync("complaint",new(){Search=support.Id.ToString()},default)).Items);
        Assert.Equal(512,(await service.GetAsync("support",row.Id,default)).Attachments[0].GetProperty("sizeBytes").GetInt32());
    }
    [Fact] public async Task OnlyOneAdminCanClaimAndOnlyAssignedAdminCanResolve()
    {
        var row=await Seed();var a=await Actor();var b=await Actor();
        async Task<bool> Claim(Guid actor){await using var db=postgres.Context();try{await new AdminServiceRequestService(db,TimeProvider.System).ClaimAsync("complaint",row.Id,actor,new(){ExpectedVersion="1"},default);return true;}catch(BusinessException e)when(e.StatusCode==409){return false;}}
        Assert.Single(await Task.WhenAll(Claim(a),Claim(b)),x=>x);
        await using var verify=postgres.Context();var service=new AdminServiceRequestService(verify,TimeProvider.System);var detail=await service.GetAsync("complaint",row.Id,default);var owner=detail.Request.AssignedAdminId!.Value;var other=owner==a?b:a;
        var input=new UpdateServiceRequest{ExpectedVersion=detail.Request.Version,AssignedAdminId=owner,Status="resolved",Resolution="Đã xác minh và xử lý yêu cầu."};
        Assert.Equal(409,(await Assert.ThrowsAsync<BusinessException>(()=>service.UpdateAsync("complaint",row.Id,other,input,default))).StatusCode);
        var done=await service.UpdateAsync("complaint",row.Id,owner,input,default);Assert.Equal("resolved",done.Request.Status);Assert.NotNull(done.Request.ResolvedAt);Assert.Equal(2,done.History.Count);
        Assert.Equal(409,(await Assert.ThrowsAsync<BusinessException>(()=>service.UpdateAsync("complaint",row.Id,owner,input,default))).StatusCode);
    }
    [Fact] public async Task CompletionRequiresContentAndDisallowsManualAssignmentOrOtherTransitions()
    {
        var row=await Seed("support");var a=await Actor();var b=await Actor();await using var db=postgres.Context();var service=new AdminServiceRequestService(db,TimeProvider.System);
        var claimed=await service.ClaimAsync("support",row.Id,a,new(){ExpectedVersion="1"},default);
        Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.UpdateAsync("support",row.Id,a,new(){ExpectedVersion=claimed.Request.Version,AssignedAdminId=a,Status="rejected",Resolution=" "},default))).StatusCode);
        Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.UpdateAsync("support",row.Id,a,new(){ExpectedVersion=claimed.Request.Version,AssignedAdminId=b,Status="resolved",Resolution="Nội dung xử lý hợp lệ."},default))).StatusCode);
        Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.UpdateAsync("support",row.Id,a,new(){ExpectedVersion=claimed.Request.Version,Status="processing",Resolution="Chỉ lưu ghi chú."},default))).StatusCode);
        Assert.Equal(400,(await Assert.ThrowsAsync<BusinessException>(()=>service.UpdateAsync("support",row.Id,a,new(){ExpectedVersion=claimed.Request.Version,Status="resolved",Resolution=" "},default))).StatusCode);
        var resolved=await service.UpdateAsync("support",row.Id,a,new(){ExpectedVersion=claimed.Request.Version,Resolution="Đã kiểm tra và hỗ trợ khách hàng."},default);Assert.Equal("resolved",resolved.Request.Status);Assert.Equal(a,resolved.Request.AssignedAdminId);Assert.Equal("Đã kiểm tra và hỗ trợ khách hàng.",resolved.Resolution);
    }
    [Fact] public async Task DatabaseRejectsInvalidOwnerAndAttachmentShape()
    {
        var row=await Seed();await using var db=postgres.Context();
        var invalidJson="{}";
        await Assert.ThrowsAsync<Npgsql.PostgresException>(()=>db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "ServiceRequests" SET "Attachments"={invalidJson}::jsonb WHERE "Id"={row.Id}"""));
        await Assert.ThrowsAnyAsync<Exception>(()=>db.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "ServiceRequests" SET "SenderType"='driver' WHERE "Id"={row.Id}"""));
    }
    [Fact] public async Task HttpRequiresDatabaseSessionAndMatchingTypePermission()
    {
        var actor=await Actor();string email;
        await using(var db=postgres.Context())
        {
            email=(await db.AdminAccounts.SingleAsync(x=>x.Id==actor)).Email;
            await new YMo_BE.Data.AdminSeeder(db,Options.Create(new AdminSeedOptions{SuperAdminEmail=email,SuperAdminPassword="Synthetic-password-only!"}),TimeProvider.System).SeedAsync(default);
            Assert.Contains(AdminPermissionCodes.SupportManage,(await db.AdminRoles.SingleAsync(x=>x.Code=="SUPPORT_STAFF")).Permissions);
            var driverPermissions=(await db.AdminRoles.SingleAsync(x=>x.Code=="DRIVER_MANAGER")).Permissions;
            Assert.DoesNotContain(AdminPermissionCodes.SupportManage,driverPermissions);Assert.DoesNotContain(AdminPermissionCodes.ComplaintsManage,driverPermissions);
        }
        await using var server=await ApiProcess.StartAsync(postgres.ConnectionString);
        using var client=new HttpClient(new HttpClientHandler{UseCookies=false}){BaseAddress=server.Client.BaseAddress};
        client.DefaultRequestHeaders.Add("Origin","http://localhost:8101");client.DefaultRequestHeaders.Add(AdminAuthentication.ClientHeader,"web");
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("api/admin/service-requests/support")).StatusCode);
        var login=await client.PostAsJsonAsync("api/admin/auth/login",new{email,password="Synthetic-password-only!"});login.EnsureSuccessStatusCode();client.DefaultRequestHeaders.Add("Cookie",login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var list=await client.GetAsync("api/admin/service-requests/support");list.EnsureSuccessStatusCode();Assert.True(list.Headers.CacheControl!.NoStore);
        await using(var db=postgres.Context())
        {
            var role=await db.AdminRoles.SingleAsync(x=>x.Code=="SUPPORT_STAFF");role.Permissions=[AdminPermissionCodes.SupportManage];
            var account=await db.AdminAccounts.SingleAsync(x=>x.Id==actor);account.IsSuperAdmin=false;account.RoleId=role.Id;await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.OK,(await client.GetAsync("api/admin/service-requests/support")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("api/admin/service-requests/complaint")).StatusCode);
        client.DefaultRequestHeaders.Remove("Cookie");client.DefaultRequestHeaders.Authorization=new("Bearer",server.AdminToken());
        Assert.Equal(HttpStatusCode.Forbidden,(await client.GetAsync("api/admin/service-requests/support")).StatusCode);
    }
    [Fact] public async Task MigrationPreservesExistingRolesAndAddsThenRemovesOnlyNewPermissions()
    {
        const string previous="20261230065113_AddPlatformFeePolicies";
        var fixture=new PostgresFixture{TargetMigration=previous};await fixture.InitializeAsync();
        try
        {
            await using var db=fixture.Context();var department=new Department{Code="SUPPORT",Name="Chăm sóc",IsActive=true,CreatedAt=TestData.Now,UpdatedAt=TestData.Now};
            var role=new AdminRole{Department=department,Code="SUPPORT_STAFF",Name="Nhân viên",Permissions=[AdminPermissionCodes.ConsultationsManage],CreatedAt=TestData.Now,UpdatedAt=TestData.Now};db.AdminRoles.Add(role);await db.SaveChangesAsync();
            await db.Database.MigrateAsync();db.ChangeTracker.Clear();var permissions=(await db.AdminRoles.SingleAsync(x=>x.Id==role.Id)).Permissions;
            Assert.Equal(3,permissions.Count);Assert.Contains(AdminPermissionCodes.SupportManage,permissions);Assert.Contains(AdminPermissionCodes.ComplaintsManage,permissions);Assert.False(db.Database.HasPendingModelChanges());
            await db.GetService<IMigrator>().MigrateAsync(previous);db.ChangeTracker.Clear();Assert.Equal([AdminPermissionCodes.ConsultationsManage],(await db.AdminRoles.SingleAsync(x=>x.Id==role.Id)).Permissions);
        }
        finally{await fixture.DisposeAsync();}
    }
}
