using YMo_BE.Enums;

namespace YMo_BE.Entities;

public class DriverVehicle
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DriverId { get; set; }
    public VehicleType VehicleType { get; set; }
    public string? Brand { get; set; }
    public string? Color { get; set; }
    public string? LicensePlate { get; set; }
    public int? SeatCount { get; set; }
    public List<VehicleImage> Images { get; set; } = [];
    public VehicleStatus Status { get; set; } = VehicleStatus.Draft;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DriverProfile Driver { get; set; } = null!;
}
