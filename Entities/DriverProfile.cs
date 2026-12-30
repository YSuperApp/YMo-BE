using YMo_BE.Enums;

namespace YMo_BE.Entities;

public class DriverProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    public string? FullName { get; set; }
    public string? PhoneNumber { get; set; }
    public string? AvatarUrl { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public Gender? Gender { get; set; }
    public string? OperatingArea { get; set; }
    public DriverStatus Status { get; set; } = DriverStatus.Draft;
    public bool IsOnline { get; set; }
    public decimal AverageRating { get; set; } = 5m;
    public int RatingCount { get; set; }
    public DriverAccount Account { get; set; } = null!;
    public DriverVehicle? Vehicle { get; set; }
}
