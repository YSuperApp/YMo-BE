using YMo_BE.Enums;

namespace YMo_BE.Entities;

public sealed class LoginDevice
{
    public string? DeviceId { get; set; }
    public string? DeviceName { get; set; }
    public string? Platform { get; set; }
    public string? OSVersion { get; set; }
    public string? IPAddress { get; set; }
}

public sealed class VehicleImage
{
    public VehicleImageType Type { get; set; }
    public string Reference { get; set; } = "";
}

public interface IReviewedDocument
{
    DocumentStatus Status { get; set; }
    string? RejectionReason { get; set; }
}

public sealed class IdentityCardData : IReviewedDocument
{
    public string? Number { get; set; }
    public string? FullName { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public string? Address { get; set; }
    public DateOnly? IssuedDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public string? FrontImageUrl { get; set; }
    public string? BackImageUrl { get; set; }
    public DocumentStatus Status { get; set; }
    public string? RejectionReason { get; set; }
}

public sealed class VehicleRegistrationData : IReviewedDocument
{
    public string? RegistrationNumber { get; set; }
    public string? OwnerName { get; set; }
    public string? LicensePlate { get; set; }
    public string? EngineNumber { get; set; }
    public string? ChassisNumber { get; set; }
    public DateOnly? IssuedDate { get; set; }
    public string? FrontImageUrl { get; set; }
    public string? BackImageUrl { get; set; }
    public DocumentStatus Status { get; set; }
    public string? RejectionReason { get; set; }
}

public sealed class DrivingLicenseData : IReviewedDocument
{
    public string? LicenseNumber { get; set; }
    public string? LicenseClass { get; set; }
    public DateOnly? IssuedDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public string? FrontImageUrl { get; set; }
    public string? BackImageUrl { get; set; }
    public DocumentStatus Status { get; set; }
    public string? RejectionReason { get; set; }
}

public sealed class VehicleInspectionData : IReviewedDocument
{
    public string? CertificateNumber { get; set; }
    public DateOnly? InspectionDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    public string? DocumentUrl { get; set; }
    public DocumentStatus Status { get; set; }
    public string? RejectionReason { get; set; }
}

public sealed class ContractData
{
    public string? ContractNumber { get; set; }
    public string? Version { get; set; }
    public string? FileUrl { get; set; }
    public DateTimeOffset? SignedAt { get; set; }
    public bool IsAccepted { get; set; }
}

public sealed class VerificationResult
{
    public string ReferenceId { get; set; } = "";
    public DateTimeOffset VerifiedAt { get; set; }
    public bool FaceMatched { get; set; }
    public bool LivenessPassed { get; set; }
}
