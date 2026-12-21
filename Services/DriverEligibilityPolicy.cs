using Microsoft.Extensions.Options;
using YMo_BE.DTOs;
using YMo_BE.Enums;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class DriverEligibilityPolicy(IOptions<DriverSessionOptions> options)
{
    public IReadOnlyList<BusinessIssue> Evaluate(DriverAggregate driver, DateTimeOffset now) =>
        Check(driver, now, requireActive: true, requireApproval: true, checkOpen: true);

    public IReadOnlyList<BusinessIssue> ForSubmission(DriverAggregate driver, DateTimeOffset now) =>
        Check(driver, now, requireActive: false, requireApproval: false, checkOpen: true);

    public IReadOnlyList<BusinessIssue> ForActivation(DriverAggregate driver, DateTimeOffset now) =>
        Check(driver, now, requireActive: false, requireApproval: true, checkOpen: false);

    private IReadOnlyList<BusinessIssue> Check(DriverAggregate d, DateTimeOffset now, bool requireActive, bool requireApproval, bool checkOpen)
    {
        List<BusinessIssue> issues = [];
        void Need(bool valid, string code, string message) { if (!valid) issues.Add(new(code, message)); }
        var profile = d.Profile;
        var vehicle = d.Vehicle;
        var today = DriverTime.LocalDate(now);
        if (requireActive) Need(profile.Status == DriverStatus.Active, "DRIVER_NOT_ACTIVE", "Tài xế chưa được duyệt hoặc đã bị đình chỉ.");
        Need(!string.IsNullOrWhiteSpace(profile.FullName) && !string.IsNullOrWhiteSpace(profile.AvatarUrl) &&
            profile.DateOfBirth is not null && profile.DateOfBirth < today && profile.Gender is not null &&
            Enum.IsDefined(profile.Gender.Value) && !string.IsNullOrWhiteSpace(profile.OperatingArea), "PROFILE_INCOMPLETE", "Hồ sơ cá nhân chưa đầy đủ.");
        if (checkOpen) Need(d.OpenSession is null, "SESSION_ALREADY_OPEN", "Tài xế còn phiên hoạt động chưa kết thúc.");
        Need(vehicle is not null && vehicle.DriverId == profile.Id, "VEHICLE_NOT_FOUND", "Không có phương tiện thuộc tài xế.");
        if (vehicle is not null)
        {
            if (requireApproval) Need(vehicle.Status == VehicleStatus.Approved, "VEHICLE_NOT_APPROVED", "Phương tiện chưa được phê duyệt hoặc đã bị đình chỉ.");
            Need(Enum.IsDefined(vehicle.VehicleType) && !string.IsNullOrWhiteSpace(vehicle.Brand) && !string.IsNullOrWhiteSpace(vehicle.Color) &&
                !string.IsNullOrWhiteSpace(vehicle.LicensePlate) && vehicle.SeatCount is > 0 and <= 64 && vehicle.Images.Count > 0 &&
                vehicle.Images.All(i => Enum.IsDefined(i.Type) && PrivateDocumentReferences.IsOwned(profile.Id, i.Reference)), "VEHICLE_INCOMPLETE", "Thông tin hoặc ảnh phương tiện chưa đầy đủ.");
        }
        var personal = d.PersonalDocuments;
        var documents = d.VehicleDocuments;
        Need(personal is null || personal.DriverId == profile.Id && personal.VehicleId is null, "PERSONAL_DOCUMENT_OWNERSHIP", "Giấy tờ cá nhân không đúng chủ sở hữu.");
        Need(documents is null || documents.DriverId == profile.Id && documents.VehicleId == vehicle?.Id, "VEHICLE_DOCUMENT_OWNERSHIP", "Giấy tờ phương tiện không đúng chủ sở hữu.");
        var identity = personal?.IdentityCard;
        var license = personal?.DrivingLicense;
        var registration = documents?.VehicleRegistration;
        Need(DriverDocumentValidation.Identity(identity, profile.Id, today), "IDENTITY_INVALID", "Căn cước thiếu dữ liệu, ảnh riêng tư hoặc đã hết hạn.");
        Need(DriverDocumentValidation.License(license, profile.Id, today), "LICENSE_INVALID", "Giấy phép lái xe thiếu dữ liệu hoặc đã hết hạn.");
        Need(DriverDocumentValidation.Registration(registration, profile.Id, today), "REGISTRATION_INVALID", "Đăng ký xe chưa đầy đủ hoặc không hợp lệ.");
        Need(DriverDocumentValidation.Contract(personal?.Contract, profile.Id, options.Value.ContractVersion, now), "CONTRACT_REQUIRED", "Cần chấp nhận và ký phiên bản hợp đồng hiện tại.");
        if (identity is not null)
            Need(string.Equals(identity.FullName?.Trim(), profile.FullName?.Trim(), StringComparison.OrdinalIgnoreCase) && identity.DateOfBirth == profile.DateOfBirth,
                "IDENTITY_MISMATCH", "Thông tin hồ sơ không khớp căn cước.");
        if (registration is not null && vehicle is not null)
            Need(Plate(registration.LicensePlate) == Plate(vehicle.LicensePlate), "LICENSE_PLATE_MISMATCH", "Biển số không khớp đăng ký xe.");
        if (requireApproval)
        {
            Need(identity?.Status == DocumentStatus.Approved, "IDENTITY_NOT_APPROVED", "Căn cước chưa được duyệt.");
            Need(license?.Status == DocumentStatus.Approved, "LICENSE_NOT_APPROVED", "Giấy phép lái xe chưa được duyệt.");
            Need(registration?.Status == DocumentStatus.Approved, "REGISTRATION_NOT_APPROVED", "Đăng ký xe chưa được duyệt.");
        }
        if (vehicle?.VehicleType == VehicleType.Car && options.Value.RequireCarInspection)
        {
            Need(DriverDocumentValidation.Inspection(documents?.VehicleInspection, profile.Id, today), "INSPECTION_INVALID", "Xe ô tô cần giấy đăng kiểm còn hạn.");
            if (requireApproval) Need(documents?.VehicleInspection?.Status == DocumentStatus.Approved, "INSPECTION_NOT_APPROVED", "Đăng kiểm chưa được duyệt.");
        }
        return issues;
    }

    private static string Plate(string? value) => string.Concat((value ?? "").Where(char.IsLetterOrDigit)).ToUpperInvariant();
}
