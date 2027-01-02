using YMo_BE.DTOs.Customers;
using YMo_BE.Enums;
using YMo_BE.Helpers;

namespace YMo_BE.Services.Customers;

// Commercial rules supplied by the project owner, 24 December 2026.
// Thresholds are marginal bands, not the price of the entire trip.
public static class CustomerFarePolicy
{
    public const string Currency = "VND";
    public const string Version = "2026-12-24-v2-class-progressive-min2km";
    public const int MinimumBillableDistanceMeters = 2000;
    public static IReadOnlyList<CustomerFareTier> Approved { get; } = Array.AsReadOnly(new CustomerFareTier[] {
        new("motorcycle",0,5000,6000), new("motorcycle",5000,15000,5500), new("motorcycle",15000,null,5000),
        new("car4",0,5000,14000), new("car4",5000,15000,12000), new("car4",15000,null,10000),
        new("car7",0,5000,16000), new("car7",5000,15000,14000), new("car7",15000,null,12000)
    });
    // Only this exact historic schedule may be replaced by the explicit DEV initializer.
    public static IReadOnlyList<CustomerFareTier> Previous { get; } = Array.AsReadOnly(new CustomerFareTier[] {
        new("motorcycle",0,5000,5000), new("motorcycle",5000,null,10000),
        new("car",0,5000,12000), new("car",5000,15000,15000), new("car",15000,null,13000)
    });
    public static bool Matches(IReadOnlyList<CustomerFareTier> actual,IReadOnlyList<CustomerFareTier> expected) =>
        actual.OrderBy(x=>x.Vehicle,StringComparer.Ordinal).ThenBy(x=>x.FromDistanceMeters)
        .SequenceEqual(expected.OrderBy(x=>x.Vehicle,StringComparer.Ordinal).ThenBy(x=>x.FromDistanceMeters));
    public static string SeedAction(IReadOnlyList<CustomerFareTier> active) =>
        Matches(active,Approved)?"already-configured":active.Count==0?"insert":Matches(active,Previous)?"replace-previous":"refuse";

    public static string? ServiceFor(VehicleType type, int? seats) => type switch {
        VehicleType.Motorcycle => "motorbike",
        VehicleType.Car when seats == 4 => "car4",
        VehicleType.Car when seats == 7 => "car7",
        _ => null
    };
    public static string[] ServicesFor(string mode) => mode switch {
        "TWO_WHEELER" => ["motorbike"], "DRIVE" => ["car4","car7"], _ => []
    };
    public static string? VehicleFor(string service) => service switch {
        "motorbike" => "motorcycle", "car4" => "car4", "car7" => "car7", _ => null
    };

    public static CustomerFareSchedule Resolve(IReadOnlyList<CustomerFareTier> active, bool allowDevDefault)
    {
        // Do not overwrite or silently mix an existing tariff with the owner-approved one.
        if (active.Count == 0 && allowDevDefault) return new("available","approved-dev-default",Currency,Approved);
        if (IsValidSchedule(active))
            return new("available","database",Currency,active);
        return new("unavailable",active.Count==0?"not-configured":"tariff-mismatch",Currency,[]);
    }

    public static bool IsValidSchedule(IReadOnlyList<CustomerFareTier>? tiers)
    {
        if(tiers is null||tiers.Count is <3 or >36||tiers.Any(x=>x is null||x.Vehicle is not ("motorcycle" or "car4" or "car7")||
            x.FromDistanceMeters is <0 or >10000000||x.ToDistanceMeters is <=0 or >10000000||
            x.PricePerKm is <=0 or >1000000||decimal.Truncate(x.PricePerKm)!=x.PricePerKm))return false;
        foreach(var vehicle in new[]{"motorcycle","car4","car7"}) {
            var bands=tiers.Where(x=>x.Vehicle==vehicle).OrderBy(x=>x.FromDistanceMeters).ToArray();
            if(bands.Length is <1 or >12)return false;
            var from=0;
            for(var i=0;i<bands.Length;i++) {
                var band=bands[i];
                if(band.FromDistanceMeters!=from||(i==bands.Length-1)!=(band.ToDistanceMeters is null)||
                    band.ToDistanceMeters is int to&&to<=from)return false;
                from=band.ToDistanceMeters??from;
            }
        }
        return true;
    }

    public static long Calculate(string service, int distanceMeters, CustomerFareSchedule schedule)
    {
        var vehicle=VehicleFor(service);
        if (vehicle is null || distanceMeters <= 0 || distanceMeters > 10000000 ||
            schedule.Status!="available" || schedule.Currency!=Currency) throw Invalid();
        distanceMeters=Math.Max(distanceMeters,MinimumBillableDistanceMeters);
        var tiers=schedule.Tiers.Where(x=>x.Vehicle==vehicle).OrderBy(x=>x.FromDistanceMeters).ToArray();
        int previous=0; decimal total=0;
        if(tiers.Length==0) throw Invalid();
        for(int i=0;i<tiers.Length;i++) {
            var tier=tiers[i]; bool last=i==tiers.Length-1;
            if(tier.FromDistanceMeters!=previous || (last != (tier.ToDistanceMeters is null)) ||
                tier.PricePerKm<=0 || tier.PricePerKm>1000000 || (tier.ToDistanceMeters is int max && max<=previous)) throw Invalid();
            int meters=Math.Max(0,Math.Min(distanceMeters,tier.ToDistanceMeters??distanceMeters)-tier.FromDistanceMeters);
            total+=meters*tier.PricePerKm/1000m;
            previous=tier.ToDistanceMeters??previous;
        }
        return checked((long)Math.Round(total,0,MidpointRounding.AwayFromZero));
    }
    private static BusinessException Invalid()=>new("FARE_UNAVAILABLE","Chưa thể tính giá chuyến đi.",503);
}
