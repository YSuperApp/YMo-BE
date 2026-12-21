namespace YMo_BE.Entities;

public class DriverDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DriverId { get; set; }
    public Guid? VehicleId { get; set; }
    public IdentityCardData? IdentityCard { get; set; }
    public VehicleRegistrationData? VehicleRegistration { get; set; }
    public DrivingLicenseData? DrivingLicense { get; set; }
    public VehicleInspectionData? VehicleInspection { get; set; }
    public ContractData? Contract { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DriverProfile Driver { get; set; } = null!;
    public DriverVehicle? Vehicle { get; set; }
}
