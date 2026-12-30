using System.ComponentModel.DataAnnotations;
using YMo_BE.Enums;
using YMo_BE.Services;

namespace YMo_BE.DTOs;

public sealed class AdminCreateDriverInput
{
    [Required,EmailAddress,MaxLength(100)] public string Username {get;set;}="";
    [Required,StringLength(72,MinimumLength=12)] public string Password {get;set;}="";
    [Required,StringLength(150,MinimumLength=2)] public string FullName {get;set;}="";
}
public sealed class AdminOfficeDriverInput
{
    public AdminDriverBankInput? Bank {get;set;}
    [Required] public DriverProfileInput Profile {get;set;}=new();
    [Required] public DriverVehicleInput Vehicle {get;set;}=new(){VehicleType=VehicleType.Motorcycle};
    [Required] public PersonalDocumentsInput PersonalDocuments {get;set;}=new();
    [Required] public VehicleDocumentsInput VehicleDocuments {get;set;}=new();
    [MaxLength(30000)] public string? ContractContent {get;set;}
    public DateTimeOffset? ContractSignedAt {get;set;}
}
public sealed class AdminDriverBankInput
{
    [Required,MaxLength(20)] public string BankCode {get;set;}="";
    [Required,MaxLength(50)] public string AccountNumber {get;set;}="";
    [Required,MaxLength(150)] public string AccountHolderName {get;set;}="";
}
public sealed record AdminActivateOfficeDriverInput(bool OriginalsChecked,bool SignedContractChecked);
public sealed record AdminDriverListItem(Guid Id,string Username,string? FullName,DriverStatus Status,bool IsOnline,
    string? OperatingArea,VehicleType? VehicleType,string? LicensePlate,DateTimeOffset? LastLoginAt,
    string? AvatarUrl=null,int? SeatCount=null,DateTimeOffset? JoinedAt=null,DateTimeOffset? UpdatedAt=null);
public sealed record AdminDriverListPage(IReadOnlyList<AdminDriverListItem> Items,int Page,int PageSize,int TotalCount);
public sealed record AdminDriverOfficeDetail(string Username,DriverOnboardingResponse Onboarding,bool OfficeRegistration,
    bool Editable,string ContractVersion,IReadOnlyList<BusinessIssue> Issues,DriverBankResponse? Bank=null);
