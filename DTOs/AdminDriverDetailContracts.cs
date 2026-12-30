using System.ComponentModel.DataAnnotations;
using YMo_BE.Enums;

namespace YMo_BE.DTOs;

public sealed record AdminDriverSummary(DateTimeOffset? JoinedAt,DateTimeOffset? LastLoginAt,int TotalTrips,int CompletedTrips,int CancelledTrips,
    long TotalOnlineSeconds,decimal? CompletionRate,decimal? AverageRating,int RatingCount,decimal? Balance,decimal? HeldBalance,string? BankName,string? BankAccountLast4);
public sealed record AdminDriverActivity(Guid Id,string Action,string Actor,string? Description,DateTimeOffset CreatedAt,int? Status);
public sealed class AdminDriverNoteInput{[Required,StringLength(2000)]public string Content{get;set;}="";}
public sealed class AdminDriverUpdateInput
{
    [MaxLength(32)]public string? PhoneNumber{get;set;}
    [Required,StringLength(150,MinimumLength=2)]public string FullName{get;set;}="";
    public DateOnly? DateOfBirth{get;set;}
    [EnumDataType(typeof(Gender))]public Gender Gender{get;set;}
    [Required,StringLength(255)]public string OperatingArea{get;set;}="";
}
