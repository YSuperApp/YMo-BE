namespace YMo_BE.DTOs;

public sealed record AdminOverviewMetric(decimal Value, decimal? PreviousValue, decimal? ChangePercent);
public sealed record AdminOverviewMetrics(AdminOverviewMetric Trips, AdminOverviewMetric ActiveDrivers,
    AdminOverviewMetric ActiveCustomers, AdminOverviewMetric PlatformRevenue);
public sealed record AdminOverviewPoint(string Label, long Trips, decimal Revenue);
public sealed record AdminOverviewServiceShare(string Code, long Trips, decimal Percent);
public sealed record AdminOverviewQueues(long DriverVerifications, long Withdrawals, long SupportRequests);
public sealed record AdminOverviewTrip(Guid Id, string Code, string Service, string Status, string Driver,
    string Customer, decimal? Fare, DateTimeOffset CreatedAt, string Pickup, string Destination);
public sealed record AdminOverviewActivity(string Id, string Kind, string Title, DateTimeOffset CreatedAt);
public sealed record AdminOverviewResponse(string Range, DateOnly FromDate, DateOnly ToDate, string TimeZone,
    DateTimeOffset GeneratedAt, AdminOverviewMetrics Metrics, IReadOnlyList<AdminOverviewPoint> Chart,
    IReadOnlyList<AdminOverviewServiceShare> Services, AdminOverviewQueues Queues,
    IReadOnlyList<AdminOverviewTrip> RecentTrips, IReadOnlyList<AdminOverviewActivity> Activities);
