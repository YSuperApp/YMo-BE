using YMo_BE.Entities;

namespace YMo_BE.Helpers;

public static class DriverDocumentValidation
{
    private static bool Text(params string?[] values) => values.All(value => !string.IsNullOrWhiteSpace(value));
    private static bool Files(Guid driver, params string?[] values) => values.All(value => PrivateDocumentReferences.IsOwned(driver, value));
    private static bool Dates(DateOnly? issued, DateOnly? expiry, DateOnly today) => issued is not null && expiry is not null && issued <= today && expiry >= today && expiry >= issued;

    public static bool Identity(IdentityCardData? d, Guid driver, DateOnly today) => d is not null &&
        Text(d.Number, d.FullName, d.Address) && d.DateOfBirth is not null && d.DateOfBirth < today &&
        Dates(d.IssuedDate, d.ExpiryDate, today) && Files(driver, d.FrontImageUrl, d.BackImageUrl);

    public static bool License(DrivingLicenseData? d, Guid driver, DateOnly today) => d is not null &&
        Text(d.LicenseNumber, d.LicenseClass) && Dates(d.IssuedDate, d.ExpiryDate, today) && Files(driver, d.FrontImageUrl, d.BackImageUrl);

    public static bool Registration(VehicleRegistrationData? d, Guid driver, DateOnly today) => d is not null &&
        Text(d.RegistrationNumber, d.OwnerName, d.LicensePlate, d.EngineNumber, d.ChassisNumber) &&
        d.IssuedDate is not null && d.IssuedDate <= today && Files(driver, d.FrontImageUrl, d.BackImageUrl);

    public static bool Inspection(VehicleInspectionData? d, Guid driver, DateOnly today) => d is not null &&
        Text(d.CertificateNumber) && Dates(d.InspectionDate, d.ExpiryDate, today) && Files(driver, d.DocumentUrl);

    public static bool Contract(ContractData? d, Guid driver, string version, DateTimeOffset now) => d is not null &&
        Text(d.ContractNumber) && d.Version == version && d.IsAccepted && d.SignedAt is not null &&
        d.SignedAt <= now && Files(driver, d.FileUrl);
}
