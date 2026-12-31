namespace YMo_BE.Interfaces;

public sealed record StoredServiceRequestFile(Stream Stream,string ContentType);
public interface IServiceRequestFileStorage
{
    Task SaveAsync(Guid requestId,string key,Stream input,CancellationToken ct);
    Task<StoredServiceRequestFile> ReadAsync(Guid requestId,string key,CancellationToken ct);
    Task DeleteAsync(Guid requestId,string key,CancellationToken ct);
}
