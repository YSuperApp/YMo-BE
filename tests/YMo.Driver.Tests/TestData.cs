using YMo_BE.Entities;
using YMo_BE.Enums;
using YMo_BE.Interfaces;

namespace YMo.Driver.Tests;

internal static class TestData
{
    public static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-21T10:00:00Z");
    public static DriverAggregate Eligible()
    {
        var id = Guid.NewGuid();
        var key = $"drivers/{id:D}/documents/test.png";
        var profile = new DriverProfile { Id = id, AccountId = Guid.NewGuid(), FullName = "Nguyen Van A", AvatarUrl = "https://example.test/avatar.png", DateOfBirth = new DateOnly(1995, 1, 1), Gender = Gender.Male, OperatingArea = "Ho Chi Minh", Status = DriverStatus.Active };
        var vehicle = new DriverVehicle { DriverId = id, VehicleType = VehicleType.Motorcycle, Brand = "Honda", Color = "Black", LicensePlate = "59A1-12345", SeatCount = 2, Status = VehicleStatus.Approved, CreatedAt = Now, UpdatedAt = Now };
        var personal = new DriverDocument { DriverId = id, CreatedAt = Now, UpdatedAt = Now,
            IdentityCard = new() { Number = "test-id", FullName = profile.FullName, DateOfBirth = profile.DateOfBirth, Address = "Test address", IssuedDate = new(2020, 1, 1), ExpiryDate = new(2035, 1, 1), FrontImageUrl = key, BackImageUrl = key, Status = DocumentStatus.Approved },
            DrivingLicense = new() { LicenseNumber = "test-license", LicenseClass = "A1", IssuedDate = new(2020, 1, 1), ExpiryDate = new(2035, 1, 1), FrontImageUrl = key, BackImageUrl = key, Status = DocumentStatus.Approved },
            Contract = new() { ContractNumber = "test-contract", Version = "1.0", FileUrl = key, SignedAt = Now.AddDays(-1), IsAccepted = true },
            VehicleRegistration = new() { RegistrationNumber = "test-registration", OwnerName = profile.FullName, LicensePlate = vehicle.LicensePlate, EngineNumber = "engine", ChassisNumber = "chassis", IssuedDate = new(2020, 1, 1), FrontImageUrl = key, BackImageUrl = key, Status = DocumentStatus.Approved } };
        return new(profile, vehicle, personal, null);
    }
}

internal sealed class TestClock(DateTimeOffset initial) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = initial;
    public override DateTimeOffset GetUtcNow() => Now;
}
