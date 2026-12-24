using Microsoft.EntityFrameworkCore;
using System.Data.Common;
using YMo_BE.Data;
using YMo_BE.DTOs.Customers;
using YMo_BE.Enums;

namespace YMo_BE.Services.Customers;

public interface ICustomerFareRates
{
    Task<CustomerFareSchedule> GetAsync(CancellationToken ct);
}

// Read-only reuse of the existing shared FareRateTiers table. No database writes or migration.
public sealed class CustomerFareRates(AppDbContext db, IHostEnvironment env, ILogger<CustomerFareRates> logger) : ICustomerFareRates
{
    public async Task<CustomerFareSchedule> GetAsync(CancellationToken ct)
    {
        try {
            var rows=await db.FareRateTiers.AsNoTracking().Where(x=>x.IsActive).OrderBy(x=>x.VehicleType)
                .ThenBy(x=>x.FromDistanceMeters).Take(129).ToListAsync(ct);
            var active=rows.Select(x=>new CustomerFareTier(x.VehicleType==VehicleType.Motorcycle?"motorcycle":x.VehicleType==VehicleType.Car?"car":"unknown",
                x.FromDistanceMeters,x.ToDistanceMeters,x.PricePerKm)).ToArray();
            return CustomerFarePolicy.Resolve(active,env.IsDevelopment());
        } catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException) {
            logger.LogWarning("Customer fare schedule unavailable.");
            return new("unavailable","database-unavailable",CustomerFarePolicy.Currency,[]);
        }
    }
}
