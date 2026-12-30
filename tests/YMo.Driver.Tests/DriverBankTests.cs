using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;
using YMo_BE.Controllers.Drivers;
using YMo_BE.Data;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;
using YMo_BE.Services;
using YMo_BE.Migrations;

namespace YMo.Driver.Tests;

public sealed class DriverBankTests
{
    [Fact]
    public void Office_bank_catalog_has_unique_codes_names_and_logo_urls()
    {
        Assert.True(DriverBankCatalog.Banks.Count>=40);
        Assert.Equal(DriverBankCatalog.Banks.Count,DriverBankCatalog.Banks.Select(b=>b.Code).Distinct().Count());
        Assert.Contains(DriverBankCatalog.Banks,b=>b.Code=="VCB"&&b.ShortName=="Vietcombank");
        foreach(var bank in DriverBankCatalog.Banks){Assert.InRange(bank.Code.Length,1,20);Assert.InRange(bank.Name.Length,1,150);Assert.InRange(bank.ShortName.Length,1,150);Assert.StartsWith("https://cdn.vietqr.io/img/",bank.LogoUrl);Assert.EndsWith(".png",bank.LogoUrl);}
        var method=typeof(YMo_BE.Controllers.Admin.AdminDriversController).GetMethod("Banks")!;
        Assert.Equal(AdminPermissionCodes.DriversOfficeRegister,method.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
    }
    private sealed class BankRepository : IDriverBankRepository
    {
        public Guid? RequestedDriver { get; private set; }
        public DriverBank? Record { get; set; }
        public Task<DriverBank?> ReadAsync(Guid driverId, CancellationToken ct)
        {
            RequestedDriver = driverId;
            return Task.FromResult(Record?.DriverId == driverId ? Record : null);
        }
    }

    [Fact]
    public async Task Read_maps_only_the_authenticated_drivers_record_and_preserves_account_number()
    {
        var owner = Guid.NewGuid();
        var repository = new BankRepository {Record = new DriverBank {
            DriverId = owner, BankCode = "TEST", BankName = "Test Bank", AccountNumber = "00123456789",
            AccountHolderName = "TEST DRIVER", CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow
        }};
        var service = new DriverBankService(repository);
        var result = await service.GetAsync(owner, default);
        Assert.Equal(owner, repository.RequestedDriver);
        Assert.NotNull(result);
        Assert.Equal("00123456789", result.AccountNumber);
        Assert.Equal("Test Bank", result.BankName);
        Assert.Equal("TEST DRIVER", result.AccountHolderName);
        Assert.Null(await service.GetAsync(Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Empty_account_returns_204_and_controller_reads_the_driver_claim()
    {
        var owner = Guid.NewGuid();
        var repository = new BankRepository();
        var controller = new DriverBankController(new DriverBankService(repository)) {
            ControllerContext = new() {HttpContext = new DefaultHttpContext {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("driver_id", owner.ToString())], "test"))
            }}
        };
        Assert.IsType<NoContentResult>(await controller.Get(default));
        Assert.Equal(owner, repository.RequestedDriver);
    }

    [Fact]
    public void Controller_is_driver_authorized_and_exposes_only_get()
    {
        var type = typeof(DriverBankController);
        Assert.Equal(DriverAuthentication.DriverPolicy, type.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        var verbs = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>()).SelectMany(attribute => attribute.HttpMethods);
        Assert.Equal(["GET"], verbs);
    }

    [Fact]
    public void Model_uses_exact_table_unique_driver_foreign_key_and_string_account_number()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=bank_model_only;Username=unused").Options);
        var model = db.Model.FindEntityType(typeof(DriverBank))!;
        Assert.Equal("DriverBank", model.GetTableName());
        Assert.Contains(model.GetIndexes(), index => index.IsUnique && index.Properties.Single().Name == "DriverId");
        var fk = Assert.Single(model.GetForeignKeys());
        Assert.Equal(typeof(DriverProfile), fk.PrincipalEntityType.ClrType);
        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Equal(typeof(string), model.FindProperty("AccountNumber")!.ClrType);
        Assert.Equal(50, model.FindProperty("AccountNumber")!.GetMaxLength());
        Assert.Null(model.FindProperty("CreatedByAdminId"));
        Assert.Null(model.FindProperty("UpdatedByAdminId"));
    }

    [Fact]
    public async Task Missing_driver_claim_is_rejected_before_reading_bank_data()
    {
        var repository = new BankRepository();
        var controller = new DriverBankController(new DriverBankService(repository)) {
            ControllerContext = new() {HttpContext = new DefaultHttpContext()}
        };
        var error = await Assert.ThrowsAsync<BusinessException>(() => controller.Get(default));
        Assert.Equal(401, error.StatusCode);
        Assert.Null(repository.RequestedDriver);
    }

    [Fact]
    public void Migration_only_creates_the_bank_table_and_unique_index()
    {
        var operations = new AddDriverBank().UpOperations;
        Assert.Equal(2, operations.Count);
        var table = Assert.IsType<CreateTableOperation>(operations[0]);
        Assert.Equal("DriverBank", table.Name);
        Assert.Equal(8, table.Columns.Count);
        var index = Assert.IsType<CreateIndexOperation>(operations[1]);
        Assert.True(index.IsUnique);
        Assert.Equal("DriverBank", index.Table);
        Assert.Equal(["DriverId"], index.Columns);
    }
}
