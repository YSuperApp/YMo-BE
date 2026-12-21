namespace YMo_BE.Interfaces;

public sealed record DriverStoredFile(Stream Stream, string ContentType);

public interface IDriverFileStorage
{
    Task SaveAsync(Guid driverId, string key, Stream source, CancellationToken ct);
    Task<DriverStoredFile> OpenReadAsync(Guid driverId, string key, CancellationToken ct);
}
