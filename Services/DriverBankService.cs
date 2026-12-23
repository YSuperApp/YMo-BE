using YMo_BE.DTOs;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class DriverBankService(IDriverBankRepository repository)
{
    public async Task<DriverBankResponse?> GetAsync(Guid driverId, CancellationToken ct)
    {
        var bank = await repository.ReadAsync(driverId, ct);
        return bank is null ? null : new(bank.Id, bank.BankCode, bank.BankName, bank.AccountNumber,
            bank.AccountHolderName, bank.CreatedAt, bank.UpdatedAt);
    }
}
