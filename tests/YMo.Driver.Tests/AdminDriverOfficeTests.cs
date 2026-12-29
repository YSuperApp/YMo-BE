using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Data;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Repositories;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class AdminDriverOfficeTests(PostgresFixture postgres):IClassFixture<PostgresFixture>
{
    private static readonly TestClock Clock=new(TestData.Now);
    private static AdminDriverOfficeService Service(AppDbContext db,bool missingFiles=false)=>new(db,new DriverRepository(db),new DriverEligibilityPolicy(Options.Create(new DriverSessionOptions())),new Files(missingFiles),Options.Create(new DriverSessionOptions()),Clock);
    private static async Task<Guid> Admin(AppDbContext db){var a=new AdminAccount{Email=Guid.NewGuid().ToString("N")+"@example.test",PasswordHash=BCrypt.Net.BCrypt.HashPassword("Synthetic-only-123!",4),IsSuperAdmin=true,Status=AdminAccountStatus.Active,CreatedAt=Clock.Now,UpdatedAt=Clock.Now};db.AdminAccounts.Add(a);await db.SaveChangesAsync();return a.Id;}
    [Fact] public async Task CreateBuildsRealDraftAccountWalletPreferencesAndAuditWithoutIssuingLogin()
    {
        await using var db=postgres.Context();var actor=await Admin(db);var service=Service(db);var email=Guid.NewGuid().ToString("N")+"@example.test";
        var result=await service.CreateAsync(actor,new(){Username=" "+email.ToUpperInvariant()+" ",Password="Synthetic-driver-only!",FullName="Office Driver"},default);
        Assert.Equal(email,result.Username);Assert.Equal(DriverStatus.Draft,result.Onboarding.Profile.Status);Assert.False(result.Onboarding.Profile.IsOnline);Assert.True(result.OfficeRegistration);
        var id=result.Onboarding.Profile.Id;var account=await db.DriverAccounts.AsNoTracking().SingleAsync(a=>a.Username==email);
        Assert.Null(account.LastLoginAt);Assert.True(BCrypt.Net.BCrypt.Verify("Synthetic-driver-only!",account.PasswordHash));
        Assert.True(await db.DriverWallets.AnyAsync(x=>x.DriverId==id));Assert.True(await db.DriverTripPreferences.AnyAsync(x=>x.DriverId==id));Assert.False(await db.DriverSessions.AnyAsync(x=>x.DriverId==id));
        Assert.True(await db.AdminAuditLogs.AnyAsync(x=>x.AdminAccountId==actor&&x.EntityId==id.ToString()&&x.Action=="driver.office.create"));
        Assert.Equal(409,(await Assert.ThrowsAsync<BusinessException>(()=>service.CreateAsync(actor,new(){Username=email,Password="Synthetic-driver-only!",FullName="Duplicate"},default))).StatusCode);
        Assert.Contains((await service.ListAsync(email,null,null,1,20,default,true)).Items,x=>x.Id==id);
        Assert.DoesNotContain((await service.ListAsync(email,null,null,1,20,default)).Items,x=>x.Id==id);
    }
    [Fact] public async Task ActivationRequiresCompleteFilesAndSignedOriginalsAndLeavesFailedDraftUnchanged()
    {
        await using var db=postgres.Context();var actor=await Admin(db);var service=Service(db);
        var detail=await service.CreateAsync(actor,new(){Username=Guid.NewGuid().ToString("N")+"@example.test",Password="Synthetic-driver-only!",FullName="Office Driver"},default);
        var id=detail.Onboarding.Profile.Id;
        await Assert.ThrowsAsync<BusinessException>(()=>service.ActivateAsync(actor,id,new(false,false),default));
        await Assert.ThrowsAsync<BusinessException>(()=>service.ActivateAsync(actor,id,new(true,true),default));
        Assert.Equal(DriverStatus.Draft,(await service.DetailAsync(id,default)).Onboarding.Profile.Status);
        Assert.False(await db.AdminAuditLogs.AnyAsync(x=>x.EntityId==id.ToString()&&x.Action=="driver.office.activate"));
    }
    [Fact] public async Task CompletedOfficePaperworkActivatesAtomicallyAndCannotBeEditedAfterwards()
    {
        await using var db=postgres.Context();var actor=await Admin(db);var service=Service(db);
        var draft=await service.CreateAsync(actor,new(){Username=Guid.NewGuid().ToString("N")+"@example.test",Password="Synthetic-driver-only!",FullName="Office Driver"},default);
        var id=draft.Onboarding.Profile.Id;var input=Complete(id);
        var saved=await service.SaveAsync(actor,id,input,default);Assert.Equal(input.ContractContent,saved.Onboarding.Documents.Contract!.Content);Assert.Equal(DriverStatus.Draft,saved.Onboarding.Profile.Status);
        var active=await service.ActivateAsync(actor,id,new(true,true),default);
        Assert.Equal(DriverStatus.Active,active.Onboarding.Profile.Status);Assert.False(active.Onboarding.Profile.IsOnline);Assert.False(active.Editable);
        Assert.Equal(VehicleStatus.Approved,active.Onboarding.Vehicle!.Status);Assert.Equal(DocumentStatus.Approved,active.Onboarding.Documents.IdentityCard!.Status);
        Assert.False(await db.DriverSessions.AnyAsync(x=>x.DriverId==id));
        await service.ActivateAsync(actor,id,new(true,true),default);Assert.Equal(1,await db.AdminAuditLogs.CountAsync(x=>x.EntityId==id.ToString()&&x.Action=="driver.office.activate"));
        await Assert.ThrowsAsync<BusinessException>(()=>service.SaveAsync(actor,id,input,default));
        var auth=new DriverAuthService(db,Clock,Options.Create(new DriverJwtOptions{SigningKey=new string('x',64)}));
        Assert.Equal(id,(await auth.LoginAsync(new(){Username=draft.Username,Password="Synthetic-driver-only!"},null,default)).DriverId);
    }
    [Fact] public async Task ForeignFilesAndMissingStoredFilesDoNotPartiallyApprovePaperwork()
    {
        await using var db=postgres.Context();var actor=await Admin(db);var service=Service(db);
        var draft=await service.CreateAsync(actor,new(){Username=Guid.NewGuid().ToString("N")+"@example.test",Password="Synthetic-driver-only!",FullName="Office Driver"},default);
        var id=draft.Onboarding.Profile.Id;var input=Complete(id);input.Profile.AvatarUrl=$"drivers/{Guid.NewGuid():D}/uploads/avatar.png";
        Assert.Equal("INVALID_PRIVATE_REFERENCE",(await Assert.ThrowsAsync<BusinessException>(()=>service.SaveAsync(actor,id,input,default))).Code);
        input=Complete(id);await service.SaveAsync(actor,id,input,default);
        await Assert.ThrowsAsync<BusinessException>(()=>Service(db,true).ActivateAsync(actor,id,new(true,true),default));
        var current=await service.DetailAsync(id,default);Assert.Equal(DriverStatus.Draft,current.Onboarding.Profile.Status);Assert.Equal(DocumentStatus.Pending,current.Onboarding.Documents.IdentityCard!.Status);Assert.Equal(VehicleStatus.Draft,current.Onboarding.Vehicle!.Status);
    }
    [Fact] public async Task CarsRequireInspectionAndNonOfficeDriversCannotUseCreationWorkflow()
    {
        await using var db=postgres.Context();var actor=await Admin(db);var service=Service(db);
        var existing=await postgres.SeedAsync();
        await Assert.ThrowsAsync<BusinessException>(()=>service.SaveAsync(actor,existing.Profile.Id,Complete(existing.Profile.Id),default));
        var draft=await service.CreateAsync(actor,new(){Username=Guid.NewGuid().ToString("N")+"@example.test",Password="Synthetic-driver-only!",FullName="Office Driver"},default);
        var id=draft.Onboarding.Profile.Id;var input=Complete(id);input.Vehicle.VehicleType=VehicleType.Car;input.Vehicle.SeatCount=4;
        var saved=await service.SaveAsync(actor,id,input,default);Assert.NotEmpty(saved.Issues);
        await Assert.ThrowsAsync<BusinessException>(()=>service.ActivateAsync(actor,id,new(true,true),default));
        input.VehicleDocuments.VehicleInspection=new(){CertificateNumber="Synthetic-Inspection",InspectionDate=new(2025,1,1),ExpiryDate=new(2035,1,1),DocumentUrl=input.Profile.AvatarUrl};
        await service.SaveAsync(actor,id,input,default);
        Assert.Equal(DriverStatus.Active,(await service.ActivateAsync(actor,id,new(true,true),default)).Onboarding.Profile.Status);
        Assert.DoesNotContain((await service.ListAsync(null,null,null,1,20,default,true)).Items,x=>x.Id==id||x.Id==existing.Profile.Id);
    }
    [Fact] public async Task LockedAccountIsDistinctFromSuspensionBlocksLoginAndCanBeRestoredAfterReview()
    {
        await using var db=postgres.Context();var actor=await Admin(db);var service=Service(db);
        var draft=await service.CreateAsync(actor,new(){Username=Guid.NewGuid().ToString("N")+"@example.test",Password="Synthetic-driver-only!",FullName="Office Driver"},default);
        var id=draft.Onboarding.Profile.Id;await service.SaveAsync(actor,id,Complete(id),default);await service.ActivateAsync(actor,id,new(true,true),default);
        var harness=new SessionHarness(postgres);var profiles=harness.Profiles(db);
        var locked=await profiles.ReviewDriverAsync(id,new((DriverStatus)6),default);
        Assert.Equal(6,(int)locked.Status);Assert.False(locked.IsOnline);
        Assert.Contains((await service.ListAsync(draft.Username,(DriverStatus)6,null,1,20,default)).Items,x=>x.Id==id);
        var auth=new DriverAuthService(db,Clock,Options.Create(new DriverJwtOptions{SigningKey=new string('x',64)}));
        var error=await Assert.ThrowsAsync<BusinessException>(()=>auth.LoginAsync(new(){Username=draft.Username,Password="Synthetic-driver-only!"},null,default));
        Assert.Equal("DRIVER_ACCOUNT_LOCKED",error.Code);
        await Assert.ThrowsAsync<BusinessException>(()=>profiles.ReviewDocumentAsync(id,new(DriverDocumentKind.IdentityCard,DocumentStatus.RequiresUpdate,"Fixture review"),default));
        await Assert.ThrowsAsync<BusinessException>(()=>profiles.ReviewVehicleAsync(id,new(VehicleStatus.RequiresUpdate),default));
        Assert.Equal(6,(int)(await service.DetailAsync(id,default)).Onboarding.Profile.Status);
        await profiles.ReviewDriverAsync(id,new(DriverStatus.Suspended),default);
        Assert.Equal(DriverStatus.Suspended,(await auth.LoginAsync(new(){Username=draft.Username,Password="Synthetic-driver-only!"},null,default)).Status);
        await profiles.ReviewDriverAsync(id,new(DriverStatus.Active),default);
        Assert.Equal(DriverStatus.Active,(await auth.LoginAsync(new(){Username=draft.Username,Password="Synthetic-driver-only!"},null,default)).Status);
    }
    [Fact] public async Task LockingDriverFencesAnOpenSessionWithoutCancellingAnOngoingTrip()
    {
        var driver=await postgres.SeedAsync();var harness=new SessionHarness(postgres);var session=await harness.Start(driver);harness.Trips.InProgress=true;
        await using(var db=postgres.Context())await harness.Profiles(db).ReviewDriverAsync(driver.Profile.Id,new(DriverStatus.Locked),default);
        await using var read=postgres.Context();var profile=await read.DriverProfiles.FindAsync(driver.Profile.Id);var stored=await read.DriverSessions.FindAsync(session.SessionId);
        Assert.Equal(DriverStatus.Locked,profile!.Status);Assert.False(profile.IsOnline);Assert.Equal(SessionStatus.Closing,stored!.Status);Assert.Null(stored.EndedAt);
    }
    [Fact] public async Task ManagementAreaFiltersAndTableMetadataReflectSavedRecords()
    {
        await using var db=postgres.Context();var actor=await Admin(db);var service=Service(db);var email=Guid.NewGuid().ToString("N")+"@example.test";
        var draft=await service.CreateAsync(actor,new(){Username=email,Password="Synthetic-driver-only!",FullName="Office Driver"},default);
        var id=draft.Onboarding.Profile.Id;var input=Complete(id);input.Profile.OperatingArea="Area-"+Guid.NewGuid().ToString("N");
        await service.SaveAsync(actor,id,input,default);await service.ActivateAsync(actor,id,new(true,true),default);
        var result=await service.ListAsync(email,null,null,1,10,default,operatingArea:input.Profile.OperatingArea);
        var row=Assert.Single(result.Items);Assert.Equal(10,result.PageSize);Assert.Equal(input.Profile.AvatarUrl,row.AvatarUrl);Assert.Equal(2,row.SeatCount);Assert.Equal(Clock.Now,row.JoinedAt);
        Assert.Empty((await service.ListAsync(email,null,null,1,10,default,operatingArea:"Other-fixture-area")).Items);
        Assert.Contains(input.Profile.OperatingArea,await service.OperatingAreasAsync(default));
    }
    private static AdminOfficeDriverInput Complete(Guid id)
    {
        var key=$"drivers/{id:D}/uploads/paper.png";
        return new(){Profile=new(){FullName="Office Driver",AvatarUrl=key,DateOfBirth=new(1995,1,1),Gender=Gender.Male,OperatingArea="Ho Chi Minh"},
            Vehicle=new(){VehicleType=VehicleType.Motorcycle,Brand="Honda",Color="Black",LicensePlate="59-A1 12345",SeatCount=2},
            PersonalDocuments=new(){IdentityCard=new(){Number="Synthetic-ID",FullName="Office Driver",DateOfBirth=new(1995,1,1),Address="Office fixture address",IssuedDate=new(2020,1,1),ExpiryDate=new(2035,1,1),FrontImageUrl=key,BackImageUrl=key},
                DrivingLicense=new(){LicenseNumber="Synthetic-License",LicenseClass="A1",IssuedDate=new(2020,1,1),ExpiryDate=new(2035,1,1),FrontImageUrl=key,BackImageUrl=key},Contract=new(){ContractNumber="OFFICE-TEST",Version="1.0",FileUrl=key,IsAccepted=true}},
            VehicleDocuments=new(){VehicleRegistration=new(){RegistrationNumber="Synthetic-Reg",OwnerName="Office Driver",LicensePlate="59-A1 12345",EngineNumber="Synthetic-Engine",ChassisNumber="Synthetic-Chassis",IssuedDate=new(2020,1,1),FrontImageUrl=key,BackImageUrl=key}},ContractContent="Prepared office contract fixture",ContractSignedAt=Clock.Now.AddHours(-1)};
    }
    private sealed class Files(bool missing=false):IDriverFileStorage
    {
        public Task SaveAsync(Guid id,string key,Stream content,CancellationToken ct)=>Task.CompletedTask;
        public Task<DriverStoredFile> OpenReadAsync(Guid id,string key,CancellationToken ct){PrivateDocumentReferences.ValidateOptional(id,key);if(missing)throw new FileNotFoundException();return Task.FromResult(new DriverStoredFile(new MemoryStream([1]),"image/png"));}
    }
}
