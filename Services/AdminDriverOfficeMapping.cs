using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed partial class AdminDriverOfficeService
{
    private void Apply(DriverAggregate d,AdminOfficeDriverInput input)
    {
        var p=input.Profile;var id=d.Profile.Id;var now=clock.GetUtcNow();
        if(p.PhoneNumber is not null)d.Profile.PhoneNumber=DriverPhoneNumber.Normalize(p.PhoneNumber);
        if(p.DateOfBirth>=DriverTime.LocalDate(now)||p.Gender.HasValue&&!Enum.IsDefined(p.Gender.Value)||!Enum.IsDefined(input.Vehicle.VehicleType)||input.ContractSignedAt>now)throw Invalid("Ngày sinh, ngày ký hoặc loại phương tiện không hợp lệ.");
        var personal=input.PersonalDocuments;var vehicleDocs=input.VehicleDocuments;
        PrivateDocumentReferences.ValidateOptional(id,p.AvatarUrl,personal.IdentityCard?.FrontImageUrl,personal.IdentityCard?.BackImageUrl,personal.DrivingLicense?.FrontImageUrl,personal.DrivingLicense?.BackImageUrl,
            personal.Contract?.FileUrl,vehicleDocs.VehicleRegistration?.FrontImageUrl,vehicleDocs.VehicleRegistration?.BackImageUrl,vehicleDocs.VehicleInspection?.DocumentUrl);
        if(input.ContractContent?.Length>30000)throw Invalid("Nội dung hợp đồng tối đa 30.000 ký tự.");
        d.Profile.Status=DriverStatus.Draft;
        d.Profile.FullName=p.FullName?.Trim();d.Profile.AvatarUrl=p.AvatarUrl;d.Profile.DateOfBirth=p.DateOfBirth;d.Profile.Gender=p.Gender;d.Profile.OperatingArea=p.OperatingArea?.Trim();
        var v=d.Vehicle??new DriverVehicle{DriverId=id,CreatedAt=now};var vi=input.Vehicle;
        v.VehicleType=vi.VehicleType;v.Brand=vi.Brand?.Trim();v.Color=vi.Color?.Trim();v.LicensePlate=vi.LicensePlate?.Trim();v.SeatCount=vi.SeatCount;v.Status=VehicleStatus.Draft;v.UpdatedAt=now;
        if(d.Vehicle==null)drivers.AddVehicle(v);
        var docs=d.Documents??new DriverDocument{DriverId=id,CreatedAt=now};
        if(personal.IdentityCard is{} i)docs.IdentityCard=new(){Number=i.Number?.Trim(),FullName=i.FullName?.Trim(),DateOfBirth=i.DateOfBirth,Address=i.Address?.Trim(),IssuedDate=i.IssuedDate,ExpiryDate=i.ExpiryDate,FrontImageUrl=i.FrontImageUrl,BackImageUrl=i.BackImageUrl,Status=DocumentStatus.Pending};
        if(personal.DrivingLicense is{} l)docs.DrivingLicense=new(){LicenseNumber=l.LicenseNumber?.Trim(),LicenseClass=l.LicenseClass?.Trim(),IssuedDate=l.IssuedDate,ExpiryDate=l.ExpiryDate,FrontImageUrl=l.FrontImageUrl,BackImageUrl=l.BackImageUrl,Status=DocumentStatus.Pending};
        if(vehicleDocs.VehicleRegistration is{} r)docs.VehicleRegistration=new(){RegistrationNumber=r.RegistrationNumber?.Trim(),OwnerName=r.OwnerName?.Trim(),LicensePlate=r.LicensePlate?.Trim(),EngineNumber=r.EngineNumber?.Trim(),ChassisNumber=r.ChassisNumber?.Trim(),IssuedDate=r.IssuedDate,FrontImageUrl=r.FrontImageUrl,BackImageUrl=r.BackImageUrl,Status=DocumentStatus.Pending};
        docs.VehicleInspection=vi.VehicleType==VehicleType.Motorcycle?null:vehicleDocs.VehicleInspection is{} e?new(){CertificateNumber=e.CertificateNumber?.Trim(),InspectionDate=e.InspectionDate,ExpiryDate=e.ExpiryDate,DocumentUrl=e.DocumentUrl,Status=DocumentStatus.Pending}:docs.VehicleInspection;
        if(personal.Contract is{} c)docs.Contract=new(){ContractNumber=c.ContractNumber?.Trim(),Version=c.Version,FileUrl=c.FileUrl,Content=input.ContractContent,IsAccepted=c.IsAccepted,SignedAt=c.IsAccepted?input.ContractSignedAt:null};
        docs.UpdatedAt=now;if(d.Documents==null)drivers.AddDocuments(docs);
    }
}
