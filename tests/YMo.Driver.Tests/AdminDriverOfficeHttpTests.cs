using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class AdminDriverOfficeHttpTests
{
    [Fact] public async Task ManagementAndRegistrationAreIndependentAndPrivateFilesRequireScopedAccess()
    {
        var pg=new PostgresFixture();await pg.InitializeAsync();
        var storage=Path.Combine(Path.GetTempPath(),"ymo-office-http-"+Guid.NewGuid().ToString("N"));
        try
        {
            const string password="Synthetic-office-only-123!";
            await using(var db=pg.Context())
            {
                Assert.False(db.Database.HasPendingModelChanges());
                await new AdminSeeder(db,Options.Create(new AdminSeedOptions{SuperAdminEmail="office-root@example.test",SuperAdminPassword=password}),TimeProvider.System).SeedAsync(default);
                var department=await db.Departments.SingleAsync(x=>x.Code=="DRIVER");
                foreach(var (email,permission) in new[]{("office-create@example.test",AdminPermissionCodes.DriversOfficeRegister),("office-view@example.test",AdminPermissionCodes.DriversView)})
                {
                    var role=new AdminRole{Code="OFFICE_"+Guid.NewGuid().ToString("N")[..8],Name=email,Department=department,Permissions=[permission],IsActive=true};
                    var account=new AdminAccount{Email=email,PasswordHash=BCrypt.Net.BCrypt.HashPassword(password,4),Role=role,Status=AdminAccountStatus.Active};
                    account.Profile=new(){Account=account,EmployeeCode=Guid.NewGuid().ToString("N")[..12],FullName="Office HTTP fixture"};db.AdminAccounts.Add(account);
                }
                await db.SaveChangesAsync();
            }
            var existing=await pg.SeedAsync();
            await using var api=await ApiProcess.StartAsync(pg.ConnectionString,storage);
            using var creator=await Login(api,"office-create@example.test",password);
            using var viewer=await Login(api,"office-view@example.test",password);
            var create=new{username="office-new@example.test",password,fullName="Office HTTP Driver"};
            Assert.Equal(HttpStatusCode.Forbidden,(await viewer.PostAsJsonAsync("api/admin/drivers",create)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await creator.GetAsync("api/admin/drivers")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await creator.GetAsync("api/admin/drivers/operating-areas")).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await viewer.GetAsync("api/admin/drivers/operating-areas")).StatusCode);
            var response=await creator.PostAsJsonAsync("api/admin/drivers",create);Assert.Equal(HttpStatusCode.Created,response.StatusCode);
            var draft=(await response.Content.ReadFromJsonAsync<AdminDriverOfficeDetail>())!;var id=draft.Onboarding.Profile.Id;
            using var manager=await Login(api,"office-root@example.test",password);
            Assert.Equal(HttpStatusCode.NoContent,(await manager.PostAsJsonAsync($"api/admin/drivers/{id}/notes",new{content="HTTP fixture note"})).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await manager.PutAsJsonAsync($"api/admin/drivers/{id}/record",new{fullName="Office HTTP Driver",dateOfBirth="1995-01-01",gender=1,operatingArea="Fixture"})).StatusCode);
            var updated=await manager.PutAsJsonAsync($"api/admin/drivers/{existing.Profile.Id}/record",new{fullName=existing.Profile.FullName,dateOfBirth=existing.Profile.DateOfBirth,gender=existing.Profile.Gender,operatingArea="HTTP updated area"});updated.EnsureSuccessStatusCode();
            Assert.Equal("HTTP updated area",(await updated.Content.ReadFromJsonAsync<AdminDriverOfficeDetail>())!.Onboarding.Profile.OperatingArea);
            Assert.Equal(HttpStatusCode.OK,(await viewer.GetAsync($"api/admin/drivers/{id}/summary")).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await viewer.GetAsync($"api/admin/drivers/{id}/activity")).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await viewer.GetAsync($"api/admin/drivers/{id}/trips")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await creator.GetAsync($"api/admin/drivers/{id}/summary")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await viewer.PostAsJsonAsync($"api/admin/drivers/{id}/notes",new{content="Fixture note"})).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await viewer.PutAsJsonAsync($"api/admin/drivers/{id}/record",new{fullName="Fixture",operatingArea="Fixture"})).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await creator.GetAsync($"api/admin/drivers/{id}/office")).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await viewer.GetAsync($"api/admin/drivers/{id}/record")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await viewer.GetAsync($"api/admin/drivers/{id}/office")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden,(await creator.GetAsync($"api/admin/drivers/{id}/record")).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await creator.GetAsync($"api/admin/drivers/{existing.Profile.Id}/office")).StatusCode);
            var drafts=(await creator.GetFromJsonAsync<AdminDriverListPage>("api/admin/drivers/office-drafts"))!;
            Assert.Contains(drafts.Items,x=>x.Id==id);Assert.DoesNotContain(drafts.Items,x=>x.Id==existing.Profile.Id);
            Assert.NotNull(drafts.Items.Single(x=>x.Id==id).UpdatedAt);
            await using(var db=pg.Context()){var profile=await db.DriverProfiles.SingleAsync(x=>x.Id==id);profile.OperatingArea="OfficeDraftArea";await db.SaveChangesAsync();}
            var smallDraftPage=(await creator.GetFromJsonAsync<AdminDriverListPage>("api/admin/drivers/office-drafts?pageSize=1"))!;
            Assert.Equal(1,smallDraftPage.PageSize);Assert.Single(smallDraftPage.Items);
            Assert.Empty((await creator.GetFromJsonAsync<AdminDriverListPage>("api/admin/drivers/office-drafts?operatingArea=NoSuchFixtureArea"))!.Items);
            Assert.Equal(HttpStatusCode.BadRequest,(await creator.GetAsync("api/admin/drivers/office-drafts?pageSize=51")).StatusCode);
            Assert.Equal(HttpStatusCode.OK,(await creator.GetAsync("api/admin/drivers/office-drafts/operating-areas")).StatusCode);
            Assert.Contains("OfficeDraftArea",(await creator.GetFromJsonAsync<string[]>("api/admin/drivers/office-drafts/operating-areas"))!);
            Assert.Equal(id,Assert.Single((await creator.GetFromJsonAsync<AdminDriverListPage>("api/admin/drivers/office-drafts?operatingArea=OfficeDraftArea"))!.Items).Id);
            Assert.Equal(HttpStatusCode.Forbidden,(await viewer.GetAsync("api/admin/drivers/office-drafts/operating-areas")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await viewer.GetAsync("api/admin/drivers?pageSize=1000")).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await viewer.GetAsync("api/admin/drivers?status=99")).StatusCode);
            using var body=new MultipartFormDataContent();var file=new ByteArrayContent(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jH2QAAAAASUVORK5CYII="));file.Headers.ContentType=new("image/png");body.Add(file,"file","paper.png");
            var uploaded=await creator.PostAsync($"api/admin/drivers/{id}/files",body);uploaded.EnsureSuccessStatusCode();
            var stored=(await uploaded.Content.ReadFromJsonAsync<DriverFileUploadResponse>())!;
            var fileUrl=$"api/admin/drivers/{id}/files?key={Uri.EscapeDataString(stored.Key)}";
            Assert.Equal(HttpStatusCode.OK,(await creator.GetAsync(fileUrl)).StatusCode);Assert.Equal(HttpStatusCode.OK,(await viewer.GetAsync(fileUrl)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest,(await viewer.GetAsync($"api/admin/drivers/{existing.Profile.Id}/files?key={Uri.EscapeDataString(stored.Key)}")).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await creator.GetAsync($"api/admin/drivers/{existing.Profile.Id}/files?key={Uri.EscapeDataString(stored.Key)}")).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict,(await creator.PostAsJsonAsync($"api/admin/drivers/{id}/office/activate",new{originalsChecked=false,signedContractChecked=false})).StatusCode);
            api.Client.DefaultRequestHeaders.Authorization=new AuthenticationHeaderValue("Bearer",api.AdminToken());
            Assert.Equal(HttpStatusCode.Forbidden,(await api.Client.GetAsync("api/admin/drivers")).StatusCode);
            creator.DefaultRequestHeaders.Remove("Origin");creator.DefaultRequestHeaders.Add("Origin","https://untrusted.example");
            Assert.Equal(HttpStatusCode.Forbidden,(await creator.GetAsync("api/admin/drivers/office-drafts")).StatusCode);
        }
        finally{await pg.DisposeAsync();if(Directory.Exists(storage))Directory.Delete(storage,true);}
    }
    private static async Task<HttpClient> Login(ApiProcess api,string email,string password)
    {
        var client=new HttpClient(new HttpClientHandler{UseCookies=false}){BaseAddress=api.Client.BaseAddress};
        client.DefaultRequestHeaders.Add(AdminAuthentication.ClientHeader,"web");client.DefaultRequestHeaders.Add("Origin","http://localhost:8081");
        var response=await client.PostAsJsonAsync("api/admin/auth/login",new{email,password});response.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Add("Cookie",response.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);return client;
    }
}
