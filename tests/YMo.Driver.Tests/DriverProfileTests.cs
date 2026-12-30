using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YMo_BE.DTOs;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class DriverProfileTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Theory]
    [InlineData("090 123 4567","0901234567")]
    [InlineData("+84 (90) 123-4567","+84901234567")]
    [InlineData("",null)]
    public void PhoneNormalizationPreservesPhoneDigits(string input,string? expected)=>Assert.Equal(expected,DriverPhoneNumber.Normalize(input));
    [Theory]
    [InlineData("abc")]
    [InlineData("123")]
    [InlineData("+1234567890123456")]
    [InlineData("090\n1234567")]
    public void MalformedPhoneIsRejected(string input)=>Assert.Equal("PHONE_NUMBER_INVALID",Assert.Throws<BusinessException>(()=>DriverPhoneNumber.Normalize(input)).Code);
    [Fact] public async Task DriverProfilePhoneUpdateIsScopedAndReturnedByOnboarding()
    {
        var d=await postgres.SeedAsync(x=>x.Profile.Status=DriverStatus.Draft);var h=new SessionHarness(postgres);
        await using var db=postgres.Context();var service=h.Profiles(db);
        var saved=await service.UpdateAsync(d.Profile.Id,new(){PhoneNumber="+84 901 234 567"},default);
        Assert.Equal("+84901234567",saved.PhoneNumber);
        Assert.Equal(saved.PhoneNumber,(await service.GetAsync(d.Profile.Id,default)).Profile.PhoneNumber);
        await service.UpdateAsync(d.Profile.Id,new(){OperatingArea="Updated"},default);
        Assert.Equal(saved.PhoneNumber,(await service.GetAsync(d.Profile.Id,default)).Profile.PhoneNumber);
    }
    [Fact] public void ClientCannotInjectReviewStatusIntoDocumentOrProfile()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<PersonalDocumentsInput>("""{"identityCard":{"status":1}}""", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DriverProfileInput>("""{"status":3,"isOnline":true}""", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<StartDriverSessionRequest>("""{"driverId":"00000000-0000-0000-0000-000000000001","faceMatched":true}""", options));
    }
    [Fact] public void DriverIdentityMustComeFromValidatedClaim()
    {
        Assert.Throws<BusinessException>(() => new ClaimsPrincipal(new ClaimsIdentity()).DriverId());
        var id = Guid.NewGuid(); var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("driver_id", id.ToString())]));
        Assert.Equal(id, user.DriverId());
    }
    [Fact] public async Task DocumentReviewIsSeparateAndJsonChangesArePersisted()
    {
        var d = await postgres.SeedAsync(x => x.Profile.Status = DriverStatus.Pending); var h = new SessionHarness(postgres);
        await using (var db = postgres.Context())
            await h.Profiles(db).ReviewDocumentAsync(d.Profile.Id, new(DriverDocumentKind.IdentityCard, DocumentStatus.RequiresUpdate, "Ảnh mờ"), default);
        await using var read = postgres.Context(); var personal = await read.DriverDocuments.SingleAsync(x => x.DriverId == d.Profile.Id);
        Assert.Equal(DocumentStatus.RequiresUpdate, personal.IdentityCard!.Status); Assert.Equal("Ảnh mờ", personal.IdentityCard.RejectionReason);
        Assert.Equal(DocumentStatus.Approved, personal.DrivingLicense!.Status);
        Assert.Equal(DriverStatus.RequiresUpdate, (await read.DriverProfiles.FindAsync(d.Profile.Id))!.Status);
    }
    [Fact] public async Task DriverCannotSubmitPublicDocumentsOrEditAnActiveProfile()
    {
        var d = await postgres.SeedAsync(x => x.Profile.Status = DriverStatus.Draft); var h = new SessionHarness(postgres);
        await using var db = postgres.Context();
        await Assert.ThrowsAsync<BusinessException>(() => h.Profiles(db).PersonalDocumentsAsync(d.Profile.Id,
            new() { IdentityCard = new() { FrontImageUrl = "https://example.test/public-id.png" } }, default));
        await using var update = postgres.Context(); (await update.DriverProfiles.FindAsync(d.Profile.Id))!.Status = DriverStatus.Active; await update.SaveChangesAsync();
        await Assert.ThrowsAsync<BusinessException>(() => h.Profiles(db).UpdateAsync(d.Profile.Id, new() { FullName = "Changed" }, default));
    }
    [Fact] public async Task IncompleteProfileCannotBeSubmittedAndInvalidDocumentCannotBeApproved()
    {
        var d = await postgres.SeedAsync(x => { x.Profile.Status = DriverStatus.Draft; x.Profile.FullName = null; x.Documents!.IdentityCard!.ExpiryDate = new(2020, 1, 1); });
        var h = new SessionHarness(postgres); await using var db = postgres.Context();
        await Assert.ThrowsAsync<BusinessException>(() => h.Profiles(db).SubmitAsync(d.Profile.Id, default));
        await Assert.ThrowsAsync<BusinessException>(() => h.Profiles(db).ReviewDocumentAsync(d.Profile.Id, new(DriverDocumentKind.IdentityCard, DocumentStatus.Approved, null), default));
    }
    [Fact] public async Task SuspendingDriverFencesDispatchWithoutCancellingAnOngoingTrip()
    {
        var d = await postgres.SeedAsync(); var h = new SessionHarness(postgres); var session = await h.Start(d); h.Trips.InProgress = true;
        await using (var db = postgres.Context()) await h.Profiles(db).ReviewDriverAsync(d.Profile.Id, new(DriverStatus.Suspended), default);
        await using var read = postgres.Context(); var driver = await read.DriverProfiles.FindAsync(d.Profile.Id);
        var stored = await read.DriverSessions.FindAsync(session.SessionId);
        Assert.Equal(DriverStatus.Suspended, driver!.Status); Assert.False(driver.IsOnline);
        Assert.Equal(SessionStatus.Closing, stored!.Status); Assert.Null(stored.EndedAt);
    }
}
