using System.ComponentModel.DataAnnotations;

namespace YMo_BE.DTOs;

// Review fields are deliberately absent. Unknown JSON input fields are rejected.
public sealed class PersonalDocumentsInput
{
    public IdentityCardInput? IdentityCard { get; set; }
    public DrivingLicenseInput? DrivingLicense { get; set; }
    public ContractInput? Contract { get; set; }
}

public sealed class VehicleDocumentsInput
{
    public VehicleRegistrationInput? VehicleRegistration { get; set; }
    public VehicleInspectionInput? VehicleInspection { get; set; }
}

public sealed class IdentityCardInput
{
    [MaxLength(64)] public string? Number { get; set; }
    [MaxLength(150)] public string? FullName { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    [MaxLength(500)] public string? Address { get; set; }
    public DateOnly? IssuedDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    [MaxLength(512)] public string? FrontImageUrl { get; set; }
    [MaxLength(512)] public string? BackImageUrl { get; set; }
}

public sealed class DrivingLicenseInput
{
    [MaxLength(64)] public string? LicenseNumber { get; set; }
    [MaxLength(30)] public string? LicenseClass { get; set; }
    public DateOnly? IssuedDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    [MaxLength(512)] public string? FrontImageUrl { get; set; }
    [MaxLength(512)] public string? BackImageUrl { get; set; }
}

public sealed class VehicleRegistrationInput
{
    [MaxLength(64)] public string? RegistrationNumber { get; set; }
    [MaxLength(150)] public string? OwnerName { get; set; }
    [MaxLength(20)] public string? LicensePlate { get; set; }
    [MaxLength(100)] public string? EngineNumber { get; set; }
    [MaxLength(100)] public string? ChassisNumber { get; set; }
    public DateOnly? IssuedDate { get; set; }
    [MaxLength(512)] public string? FrontImageUrl { get; set; }
    [MaxLength(512)] public string? BackImageUrl { get; set; }
}

public sealed class VehicleInspectionInput
{
    [MaxLength(64)] public string? CertificateNumber { get; set; }
    public DateOnly? InspectionDate { get; set; }
    public DateOnly? ExpiryDate { get; set; }
    [MaxLength(512)] public string? DocumentUrl { get; set; }
}

public sealed class ContractInput
{
    [MaxLength(100)] public string? ContractNumber { get; set; }
    [MaxLength(30)] public string? Version { get; set; }
    [MaxLength(512)] public string? FileUrl { get; set; }
    public bool IsAccepted { get; set; }
}
