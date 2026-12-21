using System.ComponentModel.DataAnnotations;
using YMo_BE.Entities;
using YMo_BE.Enums;

namespace YMo_BE.DTOs;

public sealed class DriverProfileInput
{
    [MaxLength(150)] public string? FullName { get; set; }
    [MaxLength(2048)] public string? AvatarUrl { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    [EnumDataType(typeof(Gender))] public Gender? Gender { get; set; }
    [MaxLength(255)] public string? OperatingArea { get; set; }
}

public sealed class DriverVehicleInput
{
    [EnumDataType(typeof(VehicleType))] public VehicleType VehicleType { get; set; }
    [MaxLength(100)] public string? Brand { get; set; }
    [MaxLength(50)] public string? Color { get; set; }
    [MaxLength(20)] public string? LicensePlate { get; set; }
    [Range(1, 64)] public int? SeatCount { get; set; }
    [MaxLength(12)] public List<VehicleImageInput> Images { get; set; } = [];
}

public sealed class VehicleImageInput
{
    [EnumDataType(typeof(VehicleImageType))] public VehicleImageType Type { get; set; }
    [Required, MaxLength(512)] public string Reference { get; set; } = "";
}

public sealed record DriverProfileResponse(Guid Id, string? FullName, string? AvatarUrl, DateOnly? DateOfBirth,
    Gender? Gender, string? OperatingArea, DriverStatus Status, bool IsOnline, decimal AverageRating, int RatingCount);
public sealed record DriverDocumentsResponse(IdentityCardData? IdentityCard, DrivingLicenseData? DrivingLicense,
    ContractData? Contract, VehicleRegistrationData? VehicleRegistration, VehicleInspectionData? VehicleInspection);
public sealed record ReviewDocumentRequest(DriverDocumentKind Kind, DocumentStatus Status, [MaxLength(1000)] string? RejectionReason);
public sealed record ReviewDriverRequest(DriverStatus Status);
public sealed record ReviewVehicleRequest(VehicleStatus Status);
