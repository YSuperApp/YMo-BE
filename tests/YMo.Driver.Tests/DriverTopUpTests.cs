using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.DTOs;
using YMo_BE.Entities;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverTopUpTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private readonly FakePayOs gateway = new();
    private DriverTopUpService Service(YMo_BE.Data.AppDbContext db) => new(db, gateway, Options.Create(new PayOsOptions {Enabled = true}), TimeProvider.System);

    [Fact] public async Task Leaving_qr_cancels_provider_order_without_any_wallet_credit()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; await using var db = postgres.Context(); var service = Service(db);
        var intent = await service.CreateAsync(driver, new(Guid.NewGuid(), 50000), default);
        var cancelled = await service.CancelAsync(driver, intent.Id, default);
        Assert.Equal("Cancelled", cancelled.Status); Assert.Equal(1, gateway.CancelCalls);
        Assert.Empty(await db.DriverWalletTransactions.Where(x => x.TopUpId == intent.Id).ToArrayAsync());
        Assert.Equal("Cancelled", (await service.CancelAsync(driver, intent.Id, default)).Status);
        Assert.Equal(1, gateway.CancelCalls);
    }

    [Fact] public async Task Cancellation_of_another_driver_order_is_rejected()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; await using var db = postgres.Context(); var service = Service(db);
        var intent = await service.CreateAsync(driver, new(Guid.NewGuid(), 50000), default);
        var error = await Assert.ThrowsAsync<BusinessException>(() => service.CancelAsync(Guid.NewGuid(), intent.Id, default));
        Assert.Equal(404, error.StatusCode); Assert.Equal(0, gateway.CancelCalls);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Payment_before_or_during_cancellation_is_credited_once(bool during)
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; await using var db = postgres.Context(); var service = Service(db);
        var intent = await service.CreateAsync(driver, new(Guid.NewGuid(), 50000), default);
        gateway.Paid = !during; gateway.PayOnCancel = during;
        Assert.Equal("Paid", (await service.CancelAsync(driver, intent.Id, default)).Status);
        Assert.Equal("Paid", (await service.CancelAsync(driver, intent.Id, default)).Status);
        Assert.Equal(during ? 1 : 0, gateway.CancelCalls);
        Assert.Single(await db.DriverWalletTransactions.Where(x => x.TopUpId == intent.Id).ToArrayAsync());
        Assert.Equal(50000, (await db.DriverWallets.SingleAsync(x => x.DriverId == driver)).Balance);
    }

    [Fact] public async Task Partial_transfer_is_not_cancelled_and_is_not_reported_as_paid()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; await using var db = postgres.Context(); var service = Service(db);
        var intent = await service.CreateAsync(driver, new(Guid.NewGuid(), 50000), default);
        gateway.AmountPaidOverride = 10000;
        var error = await Assert.ThrowsAsync<BusinessException>(() => service.CancelAsync(driver, intent.Id, default));
        Assert.Equal("TOP_UP_PARTIALLY_PAID", error.Code); Assert.Equal(0, gateway.CancelCalls);
        Assert.Equal("Pending", (await db.DriverWalletTopUps.AsNoTracking().SingleAsync(x => x.Id == intent.Id)).Status);
        Assert.Empty(await db.DriverWalletTransactions.Where(x => x.TopUpId == intent.Id).ToArrayAsync());
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task Failed_or_unconfirmed_provider_cancellation_remains_pending_and_retryable(bool refused)
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; await using var db = postgres.Context(); var service = Service(db);
        var intent = await service.CreateAsync(driver, new(Guid.NewGuid(), 50000), default);
        gateway.FailCancel = !refused; gateway.RefuseCancel = refused;
        await Assert.ThrowsAsync<BusinessException>(() => service.CancelAsync(driver, intent.Id, default));
        Assert.Equal("Pending", (await db.DriverWalletTopUps.AsNoTracking().SingleAsync(x => x.Id == intent.Id)).Status);
        gateway.FailCancel = false; gateway.RefuseCancel = false;
        Assert.Equal("Cancelled", (await service.CancelAsync(driver, intent.Id, default)).Status);
    }

    [Fact] public async Task Qr_payload_is_transient_and_not_returned_by_status_only_reads()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; await using var db = postgres.Context(); var service = Service(db);
        gateway.CreateQr = "0002010102126304ABCD";
        var created = await service.CreateAsync(driver, new(Guid.NewGuid(), 50000), default);
        Assert.Equal(gateway.CreateQr, created.QrCode);
        Assert.Equal("TEST MERCHANT", created.PaymentDetails?.AccountName);
        var restored = await service.ReadAsync(driver, created.Id, default);
        Assert.Null(restored.QrCode);
        Assert.Null(restored.PaymentDetails);
        Assert.Null(db.Model.FindEntityType(typeof(DriverWalletTopUp))!.FindProperty("QrCode"));
        gateway.Paid = true;
        var paid = await service.ReadAsync(driver, created.Id, default);
        Assert.Null(paid.QrCode); Assert.Null(paid.PaymentDetails);
    }

    [Fact] public async Task Invalid_qr_instructions_cannot_be_returned_or_credit_wallet()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; await using var db = postgres.Context(); var service = Service(db);
        var request = new CreateDriverTopUpRequest(Guid.NewGuid(), 50000);
        gateway.CreateQr = "0002010102126304ABCD"; var intent = await service.CreateAsync(driver, request, default);
        gateway.CreateQr = "https://example.test/not-a-transfer";
        await Assert.ThrowsAsync<BusinessException>(() => service.CreateAsync(driver, request, default));
        Assert.Null((await service.ReadAsync(driver, intent.Id, default)).QrCode);
        Assert.Empty(await db.DriverWalletTransactions.Where(x => x.TopUpId == intent.Id).ToArrayAsync());
    }

    [Fact] public async Task Top_up_model_does_not_persist_provider_link_or_checkout_url()
    {
        using var db = postgres.Context();
        var entity = db.Model.FindEntityType(typeof(DriverWalletTopUp))!;
        Assert.Null(entity.FindProperty("PaymentLinkId"));
        Assert.Null(entity.FindProperty("CheckoutUrl"));
        await db.Database.OpenConnectionAsync();
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'public' AND table_name = 'DriverWalletTopUp'";
        Assert.Equal(8, Convert.ToInt32(await command.ExecuteScalarAsync()));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact] public async Task Checkout_is_resolved_by_order_code_without_storing_or_recreating_existing_link()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; await using var db = postgres.Context(); var service = Service(db);
        var created = await service.CreateAsync(driver, new(Guid.NewGuid(), 50000), default);
        var read = await service.ReadAsync(driver, created.Id, default);
        Assert.NotNull(read.CheckoutUrl); Assert.Equal(created.CheckoutUrl, read.CheckoutUrl); Assert.Equal(1, gateway.CreateCalls);
        gateway.Paid = true;
        var paid = await service.ReadAsync(driver, created.Id, default);
        Assert.Equal("Paid", paid.Status); Assert.Null(paid.CheckoutUrl);
        Assert.Equal("Paid", (await service.ReadAsync(driver, created.Id, default)).Status);
        Assert.Equal(1, gateway.CreateCalls);
    }

    [Fact] public async Task Removing_cached_provider_fields_preserves_existing_top_up_intents()
    {
        var legacy = new PostgresFixture {TargetMigration = "20261225085133_AddDriverPayOsTopUps"};
        await legacy.InitializeAsync();
        try {
            var driver = (await legacy.SeedAsync()).Profile.Id;
            await using var db = legacy.Context();
            var intent = new DriverWalletTopUp {DriverId = driver, RequestId = Guid.NewGuid(), Amount = 50000, CreatedAt = DateTimeOffset.UtcNow};
            // Old schema predates the QR payload column.
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"DriverWalletTopUp\" (\"Id\", \"DriverId\", \"RequestId\", \"Amount\", \"Status\", \"CreatedAt\") VALUES ({intent.Id}, {driver}, {intent.RequestId}, {intent.Amount}, {intent.Status}, {intent.CreatedAt})");
            intent.OrderCode = await db.DriverWalletTopUps.Where(x => x.Id == intent.Id).Select(x => x.OrderCode).SingleAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE \"DriverWalletTopUp\" SET \"PaymentLinkId\" = {"11111111111141118111111111111111"}, \"CheckoutUrl\" = {"https://pay.payos.vn/web/11111111111141118111111111111111"} WHERE \"Id\" = {intent.Id}");
            await db.GetService<IMigrator>().MigrateAsync();
            var stored = await db.DriverWalletTopUps.AsNoTracking().SingleAsync();
            Assert.Equal(intent.Id, stored.Id); Assert.Equal(intent.OrderCode, stored.OrderCode); Assert.Equal(50000, stored.Amount);
            Assert.Equal("Pending", stored.Status); Assert.Empty(await db.DriverWalletTransactions.ToArrayAsync());
            Assert.False(db.Database.HasPendingModelChanges());
        } finally {await legacy.DisposeAsync();}
    }

    [Fact] public async Task Retry_reuses_order_and_amount_changes_conflict()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; var request = new CreateDriverTopUpRequest(Guid.NewGuid(), 50000);
        await using var db = postgres.Context(); var service = Service(db);
        var first = await service.CreateAsync(driver, request, default);
        var retry = await service.CreateAsync(driver, request, default);
        Assert.Equal(first.Id, retry.Id); Assert.Equal("Pending", first.Status);
        var error = await Assert.ThrowsAsync<BusinessException>(() => service.CreateAsync(driver, request with {Amount = 100000}, default));
        Assert.Equal(409, error.StatusCode);
    }

    [Fact] public async Task Concurrent_confirmation_credits_once_including_negative_wallet()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id;
        await using (var db = postgres.Context()) {
            db.DriverWallets.Add(new() {DriverId = driver, Balance = -10000, HeldBalance = 123, CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow}); await db.SaveChangesAsync();
        }
        Guid id;
        await using (var db = postgres.Context()) id = (await Service(db).CreateAsync(driver, new(Guid.NewGuid(), 50000), default)).Id;
        gateway.Paid = true;
        await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ => {await using var db = postgres.Context(); return await Service(db).ReadAsync(driver, id, default);}));
        await using var verify = postgres.Context(); var wallet = await verify.DriverWallets.SingleAsync(x => x.DriverId == driver);
        Assert.Equal(40000, wallet.Balance); Assert.Equal(123, wallet.HeldBalance);
        var entry = await verify.DriverWalletTransactions.SingleAsync(x => x.TopUpId == id);
        Assert.Equal(DriverWalletTransactionType.TopUp, entry.Type); Assert.Equal(50000, entry.Amount); Assert.Equal(40000, entry.BalanceAfter);
    }

    [Fact] public async Task Wrong_owner_and_mismatched_provider_amount_never_credit()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id;
        await using var db = postgres.Context(); var service = Service(db);
        var topUp = await service.CreateAsync(driver, new(Guid.NewGuid(), 50000), default);
        await Assert.ThrowsAsync<BusinessException>(() => service.ReadAsync(Guid.NewGuid(), topUp.Id, default));
        gateway.Paid = true; gateway.AmountOverride = 1;
        await Assert.ThrowsAsync<BusinessException>(() => service.ReadAsync(driver, topUp.Id, default));
        Assert.False(await db.DriverWalletTransactions.AnyAsync(x => x.TopUpId == topUp.Id));
    }

    [Theory] [InlineData(0)] [InlineData(1999)] [InlineData(1000000000)]
    public async Task Invalid_amount_does_not_create_intent(long amount)
    {
        await using var db = postgres.Context();
        await Assert.ThrowsAsync<BusinessException>(() => Service(db).CreateAsync(Guid.NewGuid(), new(Guid.NewGuid(), amount), default));
    }

    [Fact] public async Task Failed_provider_creation_leaves_a_recoverable_intent()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; var request = new CreateDriverTopUpRequest(Guid.NewGuid(), 50000);
        await using var db = postgres.Context(); gateway.FailCreate = true;
        await Assert.ThrowsAsync<BusinessException>(() => Service(db).CreateAsync(driver, request, default));
        var stored = await db.DriverWalletTopUps.AsNoTracking().SingleAsync(x => x.DriverId == driver);
        Assert.Equal("Pending", stored.Status); gateway.FailCreate = false;
        var restored = await Service(db).ReadAsync(driver, stored.Id, default);
        Assert.Equal(stored.Id, restored.Id); Assert.NotNull(restored.CheckoutUrl);
        Assert.Equal(1, await db.DriverWalletTopUps.CountAsync(x => x.DriverId == driver));
    }

    [Fact] public async Task Webhook_and_poll_race_create_one_deposit_and_one_notification()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id;
        Guid id; long code;
        await using (var db = postgres.Context()) {
            id = (await Service(db).CreateAsync(driver, new(Guid.NewGuid(), 50000), default)).Id;
            code = (await db.DriverWalletTopUps.FindAsync(id))!.OrderCode;
        }
        gateway.Paid = true; gateway.Webhook = new(code, 50000, code.ToString("x32"), "VND", "00");
        await Task.WhenAll(Enumerable.Range(0, 6).Select(async i => {
            await using var db = postgres.Context(); if (i % 2 == 0) await Service(db).WebhookAsync("verified-fixture", default); else await Service(db).ReadAsync(driver, id, default);
        }));
        await using var verify = postgres.Context();
        Assert.Single(await verify.DriverWalletTransactions.Where(x => x.TopUpId == id).ToArrayAsync());
        Assert.Single(await verify.DriverNotifications.Where(x => x.IdempotencyKey == $"top-up:{id:D}").ToArrayAsync());
        Assert.Equal(50000, (await verify.DriverWallets.SingleAsync(x => x.DriverId == driver)).Balance);
        gateway.Webhook = new(123, 3000, "sample", "VND", "00"); await Service(verify).WebhookAsync("signed-registration-sample", default);
    }

    [Fact] public async Task Partial_or_wrong_webhook_link_cannot_credit_and_paid_can_follow_cancelled()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; await using var db = postgres.Context(); var service = Service(db);
        var topUp = await service.CreateAsync(driver, new(Guid.NewGuid(), 50000), default);
        gateway.Paid = true; gateway.AmountPaidOverride = 1000;
        await Assert.ThrowsAsync<BusinessException>(() => service.ReadAsync(driver, topUp.Id, default));
        gateway.AmountPaidOverride = null;
        var code = (await db.DriverWalletTopUps.FindAsync(topUp.Id))!.OrderCode;
        gateway.Webhook = new(code, 50000, Guid.NewGuid().ToString("N"), "VND", "00");
        await Assert.ThrowsAsync<BusinessException>(() => service.WebhookAsync("wrong-link-fixture", default));
        gateway.Paid = false; gateway.StatusOverride = "CANCELLED";
        Assert.Equal("Cancelled", (await service.ReadAsync(driver, topUp.Id, default)).Status);
        gateway.StatusOverride = null; gateway.Paid = true;
        Assert.Equal("Paid", (await service.ReadAsync(driver, topUp.Id, default)).Status);
    }

    [Fact] public async Task Individual_partial_webhooks_credit_only_after_provider_reports_full_payment()
    {
        var driver = (await postgres.SeedAsync()).Profile.Id; await using var db = postgres.Context(); var service = Service(db);
        var topUp = await service.CreateAsync(driver, new(Guid.NewGuid(), 50000), default);
        var code = (await db.DriverWalletTopUps.FindAsync(topUp.Id))!.OrderCode;
        gateway.Webhook = new(code, 20000, code.ToString("x32"), "VND", "00"); gateway.AmountPaidOverride = 20000;
        await service.WebhookAsync("verified-partial-fixture", default);
        Assert.False(await db.DriverWalletTransactions.AnyAsync(x => x.TopUpId == topUp.Id));
        gateway.Paid = true; gateway.AmountPaidOverride = 50000; gateway.Webhook = gateway.Webhook with {Amount = 30000};
        await service.WebhookAsync("verified-final-transfer-fixture", default);
        Assert.Equal(50000, (await db.DriverWalletTransactions.SingleAsync(x => x.TopUpId == topUp.Id)).Amount);
    }

    private sealed class FakePayOs : IPayOsGateway
    {
        public bool Paid, FailCreate, PayOnCancel, FailCancel, RefuseCancel; public int CreateCalls, CancelCalls; public long? AmountOverride, AmountPaidOverride; public string? StatusOverride, CreateQr; public PayOsWebhook? Webhook;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<long, long> orders = new();
        public async Task<PayOsPayment> CreateAsync(long code, long amount, Guid id, CancellationToken ct) {
            CreateCalls++;
            if (FailCreate) throw new BusinessException("PAYOS_UNAVAILABLE", "test-only unavailable", 503);
            orders.TryAdd(code, amount); return (await ReadAsync(code, ct)) with {QrCode = CreateQr,
                PaymentDetails = CreateQr is null ? null : new("970422", "113366668888", "TEST MERCHANT", $"NAP VI {code}", DateTimeOffset.UtcNow.AddMinutes(30))};
        }
        public Task<PayOsPayment> ReadAsync(long code, CancellationToken ct) {
            if (!orders.TryGetValue(code, out var amount)) throw new BusinessException("PAYOS_UNAVAILABLE", "test-only missing provider order", 503);
            return Task.FromResult(new PayOsPayment(code, AmountOverride ?? amount, AmountPaidOverride ?? (Paid ? amount : 0),
                StatusOverride ?? (Paid ? "PAID" : "PENDING"), code.ToString("x32"), $"https://pay.payos.vn/web/{code:x32}"));
        }
        public Task<PayOsWebhook> VerifyAsync(string raw, CancellationToken ct) => Task.FromResult(Webhook!);
        public Task<PayOsPayment> CancelAsync(long code, CancellationToken ct) {
            CancelCalls++;
            if (FailCancel) throw new BusinessException("PAYOS_UNAVAILABLE", "test cancellation unavailable", 503);
            if (PayOnCancel) Paid = true;
            else if (!RefuseCancel) StatusOverride = "CANCELLED";
            return ReadAsync(code, ct);
        }
    }
}
