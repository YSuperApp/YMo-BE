using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using YMo_BE.Data;
using Xunit;
using YMo_BE.DTOs;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverConsultationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CreateDriverConsultation Input() => new() { RequestId = Guid.NewGuid(), FullName = "Nguyễn Văn An", PhoneNumber = "+84 912 345 678", AreaCode = "hcm", VehicleType = "bike" };
    private async Task<Guid> Admin()
    {
        await using var db = postgres.Context(); var id = Guid.NewGuid();
        db.AdminAccounts.Add(new() { Id = id, Email = $"{id:N}@example.test", PasswordHash = BCrypt.Net.BCrypt.HashPassword("Synthetic-test-password!", 4), IsSuperAdmin = true, Status = YMo_BE.Enums.AdminAccountStatus.Active, CreatedAt = TestData.Now, UpdatedAt = TestData.Now });
        await db.SaveChangesAsync(); return id;
    }
    [Fact] public async Task PublicSubmissionPersistsNormalizesAndReplaysWithoutCreatingDriver()
    {
        await using var db = postgres.Context(); var service = new DriverConsultationService(db, new TestClock(TestData.Now)); var input = Input();
        var before = await db.DriverAccounts.CountAsync(); var receipt = await service.SubmitAsync(input, default);
        Assert.Equal(receipt, await service.SubmitAsync(input, default));
        var row = await db.DriverConsultationRequests.SingleAsync(x => x.Id == receipt.Id);
        Assert.Equal("0912345678", row.PhoneNumber); Assert.Equal("New", row.Status); Assert.Null(row.HandledByAdminId);
        Assert.Equal(before, await db.DriverAccounts.CountAsync());
        input.FullName = "Different Name";
        Assert.Equal(409, (await Assert.ThrowsAsync<BusinessException>(() => service.SubmitAsync(input, default))).StatusCode);
    }
    [Fact] public async Task ValidatesPublicInputAndAllowsLaterRegistrationsForSamePhone()
    {
        await using var db = postgres.Context(); var service = new DriverConsultationService(db, new TestClock(TestData.Now));
        foreach (var field in new[] { "name", "phone", "area", "vehicle", "id" })
        {
            var input = Input(); if (field == "name") input.FullName = "A"; if (field == "phone") input.PhoneNumber = "0123456789";
            if (field == "area") input.AreaCode = "unknown"; if (field == "vehicle") input.VehicleType = "truck"; if (field == "id") input.RequestId = Guid.Empty;
            Assert.Equal(400, (await Assert.ThrowsAsync<BusinessException>(() => service.SubmitAsync(input, default))).StatusCode);
        }
        Assert.NotEqual((await service.SubmitAsync(Input(), default)).Id, (await service.SubmitAsync(Input(), default)).Id);
    }
    [Fact] public async Task ClaimOwnershipAndCompletionAreEnforced()
    {
        var owner = await Admin(); var other = await Admin();
        await using var db = postgres.Context(); var service = new DriverConsultationService(db, new TestClock(TestData.Now)); var id = (await service.SubmitAsync(Input(), default)).Id;
        Assert.Equal(409, (await Assert.ThrowsAsync<BusinessException>(() => service.UpdateAsync(id, owner, new() { Note = "Called" }, default))).StatusCode);
        Assert.Equal(owner, (await service.ClaimAsync(id, owner, default)).HandledByAdminId);
        Assert.Equal(owner, (await service.ClaimAsync(id, owner, default)).HandledByAdminId);
        Assert.Equal(409, (await Assert.ThrowsAsync<BusinessException>(() => service.ClaimAsync(id, other, default))).StatusCode);
        Assert.Equal(409, (await Assert.ThrowsAsync<BusinessException>(() => service.UpdateAsync(id, other, new() { Note = "Other" }, default))).StatusCode);
        var complete = await service.UpdateAsync(id, owner, new() { Note = "Đã gọi tư vấn", Complete = true }, default);
        Assert.Equal("Completed", complete.Status); Assert.Equal(TestData.Now, complete.ConsultedAt);
        Assert.Equal(complete, await service.UpdateAsync(id, owner, new() { Note = "Đã gọi tư vấn", Complete = true }, default));
    }
    [Fact] public async Task ConcurrentClaimsHaveOneWinner()
    {
        var first = await Admin(); var second = await Admin(); Guid id;
        await using (var db = postgres.Context()) id = (await new DriverConsultationService(db, new TestClock(TestData.Now)).SubmitAsync(Input(), default)).Id;
        async Task<bool> Claim(Guid admin) { await using var db = postgres.Context(); try { await new DriverConsultationService(db, new TestClock(TestData.Now)).ClaimAsync(id, admin, default); return true; } catch (BusinessException e) when (e.StatusCode == 409) { return false; } }
        Assert.Single(await Task.WhenAll(Claim(first), Claim(second)), x => x);
    }
    [Fact] public async Task MigrationGrantsExistingCareRolesAndCanBeReverted()
    {
        var upgrade = new PostgresFixture { TargetMigration = "20261230021007_AddDriverPhoneNumber" }; await upgrade.InitializeAsync();
        try {
            await using var db = upgrade.Context();
            var department = new YMo_BE.Entities.Department { Code = "SUPPORT", Name = "Customer care", CreatedAt = TestData.Now, UpdatedAt = TestData.Now };
            var role = new YMo_BE.Entities.AdminRole { Department = department, Code = "SUPPORT_STAFF", Name = "Care staff", CreatedAt = TestData.Now, UpdatedAt = TestData.Now };
            db.AdminRoles.Add(role); await db.SaveChangesAsync();
            await db.GetService<IMigrator>().MigrateAsync(); db.ChangeTracker.Clear();
            Assert.Contains(AdminPermissionCodes.ConsultationsManage, (await db.AdminRoles.SingleAsync()).Permissions);
            await db.GetService<IMigrator>().MigrateAsync("20261230021007_AddDriverPhoneNumber"); db.ChangeTracker.Clear();
            Assert.Empty((await db.AdminRoles.SingleAsync()).Permissions);
        } finally { await upgrade.DisposeAsync(); }
    }
    [Fact] public async Task ListFiltersAndPaginates()
    {
        await using var db = postgres.Context(); var service = new DriverConsultationService(db, new TestClock(TestData.Now)); var token = "Consult " + Guid.NewGuid().ToString("N");
        for (var i = 0; i < 3; i++) { var input = Input(); input.FullName = token; await service.SubmitAsync(input, default); }
        var page = await service.ListAsync(new() { Search = token, PageSize = 2 }, default);
        Assert.Equal(3, page.TotalCount); Assert.Equal(2, page.Items.Count); Assert.Equal(3, page.NewCount);
        Assert.Single((await service.ListAsync(new() { Search = token, PageSize = 2, Page = 2 }, default)).Items);
        Assert.Empty((await service.ListAsync(new() { Search = token, Status = "Completed" }, default)).Items);
        Assert.Equal(400, (await Assert.ThrowsAsync<BusinessException>(() => service.ListAsync(new() { Status = "unknown" }, default))).StatusCode);
    }

    [Fact] public async Task ApiAcceptsLandingAndRestrictsAdminToCareSessions()
    {
        var apiDb = new PostgresFixture(); await apiDb.InitializeAsync();
        try {
        const string email = "consultation-admin@example.test", password = "Synthetic-consultation-123!";
        await using (var db = apiDb.Context()) {
            await new AdminSeeder(db, Options.Create(new AdminSeedOptions { SuperAdminEmail = email, SuperAdminPassword = password }), TimeProvider.System).SeedAsync(default);
            var care = await db.AdminRoles.SingleAsync(r => r.Code == "SUPPORT_STAFF"); Assert.Contains(AdminPermissionCodes.ConsultationsManage, care.Permissions);
            Assert.DoesNotContain(AdminPermissionCodes.ConsultationsManage, (await db.AdminRoles.SingleAsync(r => r.Code == "DRIVER_MANAGER")).Permissions);
        }
        await using var server = await ApiProcess.StartAsync(apiDb.ConnectionString);
        using var visitor = new HttpClient { BaseAddress = server.Client.BaseAddress }; visitor.DefaultRequestHeaders.Add("Origin", "http://localhost:8081");
        var input = Input(); var sent = await visitor.PostAsJsonAsync("api/public/driver-consultations", input); sent.EnsureSuccessStatusCode();
        var receipt = (await sent.Content.ReadFromJsonAsync<DriverConsultationReceipt>())!;
        Assert.True(sent.Headers.CacheControl!.NoStore); Assert.Equal(input.RequestId, receipt.Id);
        var json = JsonDocument.Parse(await sent.Content.ReadAsStringAsync()); Assert.Equal(2, json.RootElement.EnumerateObject().Count());
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await visitor.GetAsync("api/public/driver-consultations")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync("api/admin/driver-consultations")).StatusCode);
        visitor.DefaultRequestHeaders.Remove("Origin"); visitor.DefaultRequestHeaders.Add("Origin", "https://untrusted.example.test");
        Assert.Equal(HttpStatusCode.Forbidden, (await visitor.PostAsJsonAsync("api/public/driver-consultations", Input())).StatusCode);
        visitor.DefaultRequestHeaders.Remove("Origin"); visitor.DefaultRequestHeaders.Add("Origin", "http://localhost:8081");
        var limited = false; for (var i = 0; i < 7; i++) limited |= (await visitor.PostAsJsonAsync("api/public/driver-consultations", input)).StatusCode == HttpStatusCode.TooManyRequests;
        Assert.True(limited);
        using var admin = new HttpClient(new HttpClientHandler { UseCookies = false }) { BaseAddress = server.Client.BaseAddress };
        admin.DefaultRequestHeaders.Add("Origin", "http://localhost:8101"); admin.DefaultRequestHeaders.Add(AdminAuthentication.ClientHeader, "web");
        var login = await admin.PostAsJsonAsync("api/admin/auth/login", new { email, password }); login.EnsureSuccessStatusCode();
        admin.DefaultRequestHeaders.Add("Cookie", login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        await using (var db = apiDb.Context()) { var account = await db.AdminAccounts.SingleAsync(a => a.Email == email); account.IsSuperAdmin = false; account.Role = await db.AdminRoles.SingleAsync(r => r.Code == "SUPPORT_STAFF"); await db.SaveChangesAsync(); }
        var list = await admin.GetAsync("api/admin/driver-consultations"); list.EnsureSuccessStatusCode();
        Assert.True(list.Headers.CacheControl!.NoStore); Assert.Equal("true", list.Headers.GetValues("Access-Control-Allow-Credentials").Single());
        (await admin.PostAsJsonAsync($"api/admin/driver-consultations/{receipt.Id}/claim", new { })).EnsureSuccessStatusCode();
        var complete = await admin.PatchAsJsonAsync($"api/admin/driver-consultations/{receipt.Id}", new { note = "Đã gọi tư vấn", complete = true }); complete.EnsureSuccessStatusCode();
        Assert.Equal("Completed", (await complete.Content.ReadFromJsonAsync<DriverConsultationRow>())!.Status);
        await using (var db = apiDb.Context()) { var account = await db.AdminAccounts.SingleAsync(a => a.Email == email); account.Role = await db.AdminRoles.SingleAsync(r => r.Code == "DRIVER_MANAGER"); await db.SaveChangesAsync(); }
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("api/admin/driver-consultations")).StatusCode);
        admin.DefaultRequestHeaders.Remove("Cookie"); admin.DefaultRequestHeaders.Authorization = new("Bearer", server.AdminToken());
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("api/admin/driver-consultations")).StatusCode);
        } finally { await apiDb.DisposeAsync(); }
    }
}
