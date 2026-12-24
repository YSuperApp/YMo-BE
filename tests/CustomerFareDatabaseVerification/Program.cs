using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using YMo_BE.Data;
using YMo_BE.Dispatch;
using YMo_BE.Enums;
using YMo_BE.Services.Customers;

const string connection="Host=127.0.0.1;Port=55432;Database=postgres;Username=postgres;Pooling=false;SSL Mode=Disable";
var options=new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(connection).Options;
int count=0;
void Check(bool ok,string label){if(!ok)throw new Exception(label);count++;}
await using var db=new AppDbContext(options);
var migrator=db.GetService<IMigrator>();
const string previous="20261223074304_NormalizeTripSchema";
if(args.Contains("--write-script")) {
    await File.WriteAllTextAsync("/tmp/ymo-fare-migration.sql",migrator.GenerateScript(previous,CustomerFareInitialization.Migration));
    Console.WriteLine("Generated migration SQL.");return;
}
// The caller must start an isolated empty PostgreSQL-compatible test server, never a real DB.
Check(!(await db.Database.GetAppliedMigrationsAsync()).Any(),"Empty fixture only");
await migrator.MigrateAsync(CustomerFareInitialization.Migration);
Check(await CustomerBookingInitialization.MigrateAsync(db,default)=="ready","Apply known booking migration");
Check(await CustomerFareInitialization.InitializeAsync(db,default)=="insert","Migrate and insert nine rows");
Check(await CustomerFareInitialization.InitializeAsync(db,default)=="already-configured","Second run idempotent");
var active=await db.FareRateTiers.AsNoTracking().Where(x=>x.IsActive).ToListAsync();
Check(active.Count==9&&CustomerFarePolicy.Matches(active.Select(CustomerFareRates.ToTier).ToArray(),CustomerFarePolicy.Approved),"Exact DB rates");
Check((await db.Database.GetPendingMigrationsAsync()).Count()==0,"Migration history");
foreach(var seat in new[]{4,7}) Check(active.Count(x=>x.SeatCount==seat)==3,"Distinct car tiers");
Check(await db.FareRateTiers.CountAsync()==9,"No duplicate rates");
db.ChangeTracker.Clear();
var first=await db.FareRateTiers.FirstAsync(x=>x.VehicleType==VehicleType.Car&&x.SeatCount==7&&x.FromDistanceMeters==0);
first.PricePerKm=16001;await db.SaveChangesAsync();
Check(await CustomerFareInitialization.InitializeAsync(db,default)=="refuse","Unexpected rates preserved");
Check(await db.FareRateTiers.CountAsync()==9,"No accidental inserts");
first.PricePerKm=16000;await db.SaveChangesAsync();
try {
    await using var tx=await db.Database.BeginTransactionAsync();
    first.ToDistanceMeters=4000;await db.SaveChangesAsync();await tx.CommitAsync();
    throw new Exception("Expected chain violation");
} catch(PostgresException ex) when(ex.SqlState=="23514"){count++;db.ChangeTracker.Clear();}
Check(await CustomerFareInitialization.InitializeAsync(db,default)=="already-configured","Invalid discontinuity rolled back");
Console.WriteLine($"Customer fare database verification: {count} checks PASS; isolated PostgreSQL-compatible fixture only.");
