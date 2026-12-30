using Microsoft.Extensions.Options;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed record DriverVehicleResponse(Guid Id, VehicleType VehicleType, string? Brand, string? Color,
    string? LicensePlate, int? SeatCount, VehicleStatus Status);
public sealed record DriverOnboardingResponse(DriverProfileResponse Profile, DriverVehicleResponse? Vehicle, DriverDocumentsResponse Documents);

public sealed class DriverProfileService(IDriverRepository repository, DriverEligibilityPolicy policy,
    IDriverSessionService sessions, IDriverConnectionTracker connections, TimeProvider clock, IOptions<DriverSessionOptions> options)
{
    public async Task<DriverOnboardingResponse> GetAsync(Guid driverId, CancellationToken ct) =>
        Map(await repository.ReadAsync(driverId, ct) ?? throw new BusinessException("DRIVER_NOT_FOUND", "Không tìm thấy tài xế.", 404));

    public Task<DriverProfileResponse> UpdateAsync(Guid driverId, DriverProfileInput input, CancellationToken ct) =>
        repository.WithDriverLockAsync(driverId, d => {
            Editable(d);
            if(input.PhoneNumber is not null)d.Profile.PhoneNumber=DriverPhoneNumber.Normalize(input.PhoneNumber);
            if (input.DateOfBirth >= DriverTime.LocalDate(clock.GetUtcNow())) throw new BusinessException("BIRTH_DATE_INVALID", "Ngày sinh phải ở quá khứ.", 400);
            if (input.AvatarUrl is { } avatar && !PrivateDocumentReferences.IsOwned(driverId, avatar) &&
                !(Uri.TryCreate(avatar, UriKind.Absolute, out var url) && url.Scheme == "https"))
                throw new BusinessException("AVATAR_INVALID", "Ảnh đại diện cần storage key riêng hoặc URL HTTPS.", 400);
            d.Profile.FullName = input.FullName?.Trim(); d.Profile.AvatarUrl = input.AvatarUrl;
            d.Profile.DateOfBirth = input.DateOfBirth; d.Profile.Gender = input.Gender; d.Profile.OperatingArea = input.OperatingArea?.Trim();
            return Task.FromResult(Profile(d.Profile));
        }, ct);

    public Task<DriverVehicleResponse> VehicleAsync(Guid driverId, DriverVehicleInput input, CancellationToken ct) =>
        repository.WithDriverLockAsync(driverId, d => {
            Editable(d);
            if (!Enum.IsDefined(input.VehicleType)) throw new BusinessException("VEHICLE_TYPE_INVALID", "Loại phương tiện không hợp lệ.", 400);
            var vehicle = d.Vehicle ?? new DriverVehicle { DriverId = driverId, CreatedAt = clock.GetUtcNow() };
            vehicle.VehicleType = input.VehicleType; vehicle.Brand = input.Brand?.Trim(); vehicle.Color = input.Color?.Trim();
            vehicle.LicensePlate = input.LicensePlate?.Trim(); vehicle.SeatCount = input.SeatCount;
            vehicle.Status = VehicleStatus.Draft; vehicle.UpdatedAt = clock.GetUtcNow();
            if (d.Vehicle is null) repository.AddVehicle(vehicle);
            return Task.FromResult(Vehicle(vehicle));
        }, ct);

    public Task<DriverDocumentsResponse> PersonalDocumentsAsync(Guid driverId, PersonalDocumentsInput input, CancellationToken ct) =>
        repository.WithDriverLockAsync(driverId, d => {
            Editable(d);
            var doc = d.Documents ?? new DriverDocument { DriverId = driverId, CreatedAt = clock.GetUtcNow() };
            if (input.IdentityCard is { } identity)
            {
                Validate(driverId, identity.FrontImageUrl, identity.BackImageUrl);
                doc.IdentityCard = new() { Number = identity.Number, FullName = identity.FullName, DateOfBirth = identity.DateOfBirth,
                    Address = identity.Address, IssuedDate = identity.IssuedDate, ExpiryDate = identity.ExpiryDate,
                    FrontImageUrl = identity.FrontImageUrl, BackImageUrl = identity.BackImageUrl, Status = DocumentStatus.Pending };
            }
            if (input.DrivingLicense is { } license)
            {
                Validate(driverId, license.FrontImageUrl, license.BackImageUrl);
                doc.DrivingLicense = new() { LicenseNumber = license.LicenseNumber, LicenseClass = license.LicenseClass,
                    IssuedDate = license.IssuedDate, ExpiryDate = license.ExpiryDate, FrontImageUrl = license.FrontImageUrl,
                    BackImageUrl = license.BackImageUrl, Status = DocumentStatus.Pending };
            }
            if (input.Contract is { } contract)
            {
                Validate(driverId, contract.FileUrl);
                doc.Contract = new() { ContractNumber = contract.ContractNumber, Version = contract.Version, FileUrl = contract.FileUrl,
                    IsAccepted = contract.IsAccepted, SignedAt = contract.IsAccepted ? clock.GetUtcNow() : null };
            }
            doc.UpdatedAt = clock.GetUtcNow();
            if (d.Documents is null) repository.AddDocuments(doc);
            return Task.FromResult(Documents(doc));
        }, ct);

    public Task<DriverDocumentsResponse> VehicleDocumentsAsync(Guid driverId, VehicleDocumentsInput input, CancellationToken ct) =>
        repository.WithDriverLockAsync(driverId, d => {
            Editable(d);
            if (d.Vehicle is null) throw new BusinessException("VEHICLE_REQUIRED", "Cần đăng ký phương tiện trước.", 409);
            var doc = d.Documents ?? new DriverDocument { DriverId = driverId, CreatedAt = clock.GetUtcNow() };
            if (input.VehicleRegistration is { } registration)
            {
                Validate(driverId, registration.FrontImageUrl, registration.BackImageUrl);
                doc.VehicleRegistration = new() { RegistrationNumber = registration.RegistrationNumber, OwnerName = registration.OwnerName,
                    LicensePlate = registration.LicensePlate, EngineNumber = registration.EngineNumber, ChassisNumber = registration.ChassisNumber,
                    IssuedDate = registration.IssuedDate, FrontImageUrl = registration.FrontImageUrl, BackImageUrl = registration.BackImageUrl,
                    Status = DocumentStatus.Pending };
            }
            if (input.VehicleInspection is { } inspection)
            {
                Validate(driverId, inspection.DocumentUrl);
                doc.VehicleInspection = new() { CertificateNumber = inspection.CertificateNumber, InspectionDate = inspection.InspectionDate,
                    ExpiryDate = inspection.ExpiryDate, DocumentUrl = inspection.DocumentUrl, Status = DocumentStatus.Pending };
            }
            doc.UpdatedAt = clock.GetUtcNow();
            if (d.Documents is null) repository.AddDocuments(doc);
            return Task.FromResult(Documents(doc));
        }, ct);

    public Task<DriverProfileResponse> SubmitAsync(Guid driverId, CancellationToken ct) =>
        repository.WithDriverLockAsync(driverId, d => {
            Editable(d);
            RequireNoIssues(policy.ForSubmission(d, clock.GetUtcNow()));
            d.Profile.Status = DriverStatus.Pending;
            d.Vehicle!.Status = VehicleStatus.Pending; d.Vehicle.UpdatedAt = clock.GetUtcNow();
            return Task.FromResult(Profile(d.Profile));
        }, ct);

    public async Task<DriverDocumentsResponse> ReviewDocumentAsync(Guid driverId, ReviewDocumentRequest input, CancellationToken ct,Guid? actor=null)
    {
        var result = await repository.WithDriverLockAsync(driverId, d => {
            if(d.Profile.Status==DriverStatus.Locked)throw new BusinessException("DRIVER_ACCOUNT_LOCKED","Cần mở khóa tài khoản trước khi xét duyệt lại giấy tờ.",409);
            if (input.Status is not (DocumentStatus.Approved or DocumentStatus.Rejected or DocumentStatus.RequiresUpdate))
                throw new BusinessException("REVIEW_STATUS_INVALID", "Trạng thái xét duyệt không hợp lệ.", 400);
            if (input.Status != DocumentStatus.Approved && string.IsNullOrWhiteSpace(input.RejectionReason))
                throw new BusinessException("REVIEW_REASON_REQUIRED", "Cần lý do từ chối hoặc yêu cầu bổ sung.", 400);
            var today = DriverTime.LocalDate(clock.GetUtcNow());
            IReviewedDocument? document = input.Kind switch {
                DriverDocumentKind.IdentityCard => d.Documents?.IdentityCard,
                DriverDocumentKind.DrivingLicense => d.Documents?.DrivingLicense,
                DriverDocumentKind.VehicleRegistration => d.Documents?.VehicleRegistration,
                DriverDocumentKind.VehicleInspection => d.Documents?.VehicleInspection,
                _ => null
            };
            if (document is null) throw new BusinessException("DOCUMENT_NOT_FOUND", "Không tìm thấy giấy tờ.", 404);
            var valid = input.Kind switch {
                DriverDocumentKind.IdentityCard => DriverDocumentValidation.Identity(d.Documents?.IdentityCard, driverId, today),
                DriverDocumentKind.DrivingLicense => DriverDocumentValidation.License(d.Documents?.DrivingLicense, driverId, today),
                DriverDocumentKind.VehicleRegistration => DriverDocumentValidation.Registration(d.Documents?.VehicleRegistration, driverId, today),
                DriverDocumentKind.VehicleInspection => DriverDocumentValidation.Inspection(d.Documents?.VehicleInspection, driverId, today),
                _ => false
            };
            if (input.Status == DocumentStatus.Approved && !valid) throw new BusinessException("DOCUMENT_INVALID", "Giấy tờ chưa đầy đủ hoặc không hợp lệ.", 409);
            document.Status = input.Status; document.RejectionReason = input.Status == DocumentStatus.Approved ? null : input.RejectionReason?.Trim();
            d.Documents!.UpdatedAt = clock.GetUtcNow();
            AuditReview(actor,driverId,"driver.document.review",(int)input.Status);
            if (input.Status != DocumentStatus.Approved) { Block(d); d.Profile.Status = DriverStatus.RequiresUpdate; }
            return Task.FromResult(Documents(d.Documents));
        }, ct);
        if (input.Status != DocumentStatus.Approved) await sessions.SuspendAsync(driverId, ct);
        return result;
    }

    public async Task<DriverVehicleResponse> ReviewVehicleAsync(Guid driverId, ReviewVehicleRequest input, CancellationToken ct,Guid? actor=null)
    {
        var result = await repository.WithDriverLockAsync(driverId, d => {
            if(d.Profile.Status==DriverStatus.Locked)throw new BusinessException("DRIVER_ACCOUNT_LOCKED","Cần mở khóa tài khoản trước khi xét duyệt lại phương tiện.",409);
            var vehicle = d.Vehicle ?? throw new BusinessException("VEHICLE_NOT_FOUND", "Không tìm thấy phương tiện.", 404);
            if (input.Status is not (VehicleStatus.Approved or VehicleStatus.RequiresUpdate or VehicleStatus.Rejected or VehicleStatus.Suspended))
                throw new BusinessException("REVIEW_STATUS_INVALID", "Trạng thái xét duyệt không hợp lệ.", 400);
            if (input.Status == VehicleStatus.Approved)
            {
                var issues = policy.ForSubmission(d, clock.GetUtcNow());
                RequireNoIssues(issues.Where(x => x.Code.StartsWith("VEHICLE_") || x.Code is "REGISTRATION_INVALID" or "INSPECTION_INVALID" or "LICENSE_PLATE_MISMATCH").ToList());
                if (d.Documents?.VehicleRegistration?.Status != DocumentStatus.Approved ||
                    vehicle.VehicleType == VehicleType.Car && options.Value.RequireCarInspection && d.Documents?.VehicleInspection?.Status != DocumentStatus.Approved)
                    throw new BusinessException("VEHICLE_DOCUMENTS_NOT_APPROVED", "Cần duyệt giấy tờ phương tiện trước.", 409);
            }
            else { Block(d); d.Profile.Status = input.Status == VehicleStatus.Suspended ? DriverStatus.Suspended : DriverStatus.RequiresUpdate; }
            vehicle.Status = input.Status; vehicle.UpdatedAt = clock.GetUtcNow();
            AuditReview(actor,driverId,"driver.vehicle.review",(int)input.Status);
            return Task.FromResult(Vehicle(vehicle));
        }, ct);
        if (input.Status != VehicleStatus.Approved) await sessions.SuspendAsync(driverId, ct);
        return result;
    }

    public async Task<DriverProfileResponse> ReviewDriverAsync(Guid driverId, ReviewDriverRequest input, CancellationToken ct,Guid? actor=null)
    {
        var result = await repository.WithDriverLockAsync(driverId, d => {
            if (input.Status is not (DriverStatus.Active or DriverStatus.RequiresUpdate or DriverStatus.Rejected or DriverStatus.Suspended or DriverStatus.Locked))
                throw new BusinessException("REVIEW_STATUS_INVALID", "Trạng thái xét duyệt không hợp lệ.", 400);
            if (input.Status == DriverStatus.Active)
            {
                if (d.Profile.Status == DriverStatus.Draft) throw new BusinessException("SUBMISSION_REQUIRED", "Tài xế chưa gửi hồ sơ xét duyệt.", 409);
                RequireNoIssues(policy.ForActivation(d, clock.GetUtcNow()));
            }
            else Block(d);
            d.Profile.Status = input.Status;
            AuditReview(actor,driverId,"driver.account.review",(int)input.Status);
            return Task.FromResult(Profile(d.Profile));
        }, ct);
        if (input.Status != DriverStatus.Active) await sessions.SuspendAsync(driverId, ct);
        return result;
    }

    private void AuditReview(Guid? actor,Guid driver,string action,int status)
    {
        if(actor is{} id&&id!=Guid.Empty)repository.AddAdminAudit(new(){AdminAccountId=id,EntityType="DriverProfile",EntityId=driver.ToString(),Action=action,NewData=System.Text.Json.JsonSerializer.SerializeToElement(new{status}),CreatedAt=clock.GetUtcNow()});
    }
    private void Block(DriverAggregate d)
    {
        d.Profile.IsOnline = false;
        if (d.OpenSession is { } session)
        {
            session.Status = SessionStatus.Closing;
            connections.Closing(session.Id, new(SessionStatus.Terminated, clock.GetUtcNow()));
        }
    }
    private static void Editable(DriverAggregate d)
    {
        if (d.OpenSession is not null || d.Profile.Status is not (DriverStatus.Draft or DriverStatus.RequiresUpdate or DriverStatus.Rejected))
            throw new BusinessException("PROFILE_NOT_EDITABLE", "Chỉ sửa hồ sơ nháp hoặc hồ sơ được yêu cầu bổ sung, khi không còn phiên mở.", 409);
    }
    private static void Validate(Guid id, params string?[] references) { foreach (var reference in references) PrivateDocumentReferences.ValidateOptional(id, reference); }
    private static void RequireNoIssues(IReadOnlyList<BusinessIssue> issues)
    {
        if (issues.Count != 0) throw new BusinessException(issues[0].Code, issues[0].Message, 409);
    }
    private static DriverProfileResponse Profile(DriverProfile p) => new(p.Id, p.FullName, p.AvatarUrl, p.DateOfBirth, p.Gender, p.OperatingArea, p.Status, p.IsOnline, p.AverageRating, p.RatingCount,p.PhoneNumber);
    private static DriverVehicleResponse Vehicle(DriverVehicle v) => new(v.Id, v.VehicleType, v.Brand, v.Color, v.LicensePlate, v.SeatCount, v.Status);
    private static DriverDocumentsResponse Documents(DriverDocument? d) => new(d?.IdentityCard, d?.DrivingLicense, d?.Contract, d?.VehicleRegistration, d?.VehicleInspection);
    private static DriverOnboardingResponse Map(DriverAggregate d) => new(Profile(d.Profile), d.Vehicle is null ? null : Vehicle(d.Vehicle), Documents(d.Documents));
}
