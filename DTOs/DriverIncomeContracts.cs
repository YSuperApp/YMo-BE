namespace YMo_BE.DTOs;

public sealed record DriverDailyIncomeResponse(DateOnly Date, string TimeZone, string? DriverIncomeAmount);
