namespace YMo_BE.DTOs;

public sealed class AdminTripListInput
{
    public int Page {get;set;}=1;
    public int PageSize {get;set;}=20;
    public string? Search {get;set;}
    public string? Status {get;set;}
    public DateOnly? FromDate {get;set;}
    public DateOnly? ToDate {get;set;}
}
public sealed record AdminTripPage(IReadOnlyList<AdminOverviewTrip> Items,int Page,int PageSize,int TotalCount);
