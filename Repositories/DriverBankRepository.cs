using Microsoft.EntityFrameworkCore;
using YMo_BE.Data;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Repositories;

public sealed class DriverBankRepository(AppDbContext db) : IDriverBankRepository
{
    public async Task<DriverBank?> ReadAsync(Guid driverId, CancellationToken ct)
    {
        if (!await db.DriverProfiles.AnyAsync(x => x.Id == driverId, ct))
            throw new BusinessException("DRIVER_NOT_FOUND", "Không tìm thấy tài xế.", 404);
        return await db.DriverBanks.AsNoTracking().SingleOrDefaultAsync(x => x.DriverId == driverId, ct);
    }
}
