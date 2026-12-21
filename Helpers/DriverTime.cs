namespace YMo_BE.Helpers;

public static class DriverTime
{
    public const string ZoneId = "Asia/Ho_Chi_Minh";
    public static TimeZoneInfo Zone { get; } = GetZone();
    private static TimeZoneInfo GetZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(ZoneId); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
    }

    public static DateOnly LocalDate(DateTimeOffset utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utc, Zone).DateTime);
    public static (DateTimeOffset Start, DateTimeOffset End) DayBounds(DateOnly day)
    {
        var start = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), Zone);
        var end = TimeZoneInfo.ConvertTimeToUtc(day.AddDays(1).ToDateTime(TimeOnly.MinValue), Zone);
        return (new DateTimeOffset(start), new DateTimeOffset(end));
    }

    public static long Seconds(DateTimeOffset start, DateTimeOffset end) => Math.Max(0, (long)(end - start).TotalSeconds);
    public static long OverlapSeconds(DateTimeOffset start, DateTimeOffset end, DateOnly day)
    {
        var bounds = DayBounds(day);
        return Seconds(start > bounds.Start ? start : bounds.Start, end < bounds.End ? end : bounds.End);
    }
}
