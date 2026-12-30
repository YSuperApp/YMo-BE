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

// Read-only quote path; data initialization is a separate, explicit DEV operation.
public sealed class CustomerFareRates(AppDbContext db, IHostEnvironment env, ILogger<CustomerFareRates> logger) : ICustomerFareRates
{
    public static CustomerFareTier ToTier(YMo_BE.Dispatch.FareRateTier x) =>
        new(x.VehicleType==VehicleType.Motorcycle && x.SeatCount==0?"motorcycle":
            x.VehicleType==VehicleType.Car ? x.SeatCount switch { 4=>"car4", 7=>"car7", 0=>"car", _=>"unknown" } : "unknown",
            x.FromDistanceMeters,x.ToDistanceMeters,x.PricePerKm);

    public async Task<CustomerFareSchedule> GetAsync(CancellationToken ct)
    {
        try {
            var rows=await db.FareRateTiers.AsNoTracking().Where(x=>x.IsActive).OrderBy(x=>x.VehicleType)
                .ThenBy(x=>x.SeatCount).ThenBy(x=>x.FromDistanceMeters).Take(129).ToListAsync(ct);
            var active=rows.Select(ToTier).ToArray();
            return CustomerFarePolicy.Resolve(active,env.IsDevelopment());
        } catch (Exception ex) when (ex is DbException or InvalidOperationException or TimeoutException) {
            logger.LogWarning("Customer fare schedule unavailable.");
            return new("unavailable","database-unavailable",CustomerFarePolicy.Currency,[]);
        }
    }
}
