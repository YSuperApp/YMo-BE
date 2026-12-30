using YMo_BE.Entities;

namespace YMo_BE.Interfaces;

public interface IDriverBankRepository
{
    Task<DriverBank?> ReadAsync(Guid driverId, CancellationToken ct);
}
