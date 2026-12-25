using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PayOS;
using PayOS.Models.V2.PaymentRequests;
using Xunit;
using YMo_BE.Helpers;
using YMo_BE.Services;

namespace YMo.Driver.Tests;

public sealed class DriverTopUpGatewayTests
{
    private static readonly PayOsOptions Settings = new() {Enabled = true, ClientId = "test-client", ApiKey = "test-api", ChecksumKey = "test-checksum", PublicBaseUrl = "https://api.example.test"};
    [Fact] public async Task Raw_webhook_signature_is_verified_by_the_official_sdk()
    {
        using var http = new HttpClient(); var gateway = new PayOsGateway(http, Options.Create(Settings));
        var data = new Dictionary<string, object> {
            ["orderCode"] = 1000000000000L, ["amount"] = 50000, ["description"] = "NAP VI", ["accountNumber"] = "123456",
            ["reference"] = "test-reference", ["transactionDateTime"] = "2026-12-25 10:00:00", ["currency"] = "VND",
            ["paymentLinkId"] = "11111111111141118111111111111111", ["code"] = "00", ["desc"] = "success",
            ["counterAccountBankId"] = "", ["counterAccountBankName"] = "", ["counterAccountName"] = "", ["counterAccountNumber"] = "", ["virtualAccountName"] = "", ["virtualAccountNumber"] = ""
        };
        using var client = new PayOSClient(Settings.ClientId, Settings.ApiKey, Settings.ChecksumKey);
        var signature = client.Crypto.CreateSignatureFromObject(data, Settings.ChecksumKey);
        string Body() => JsonSerializer.Serialize(new {code = "00", desc = "success", success = true, data, signature});
        Assert.Equal(50000, (await gateway.VerifyAsync(Body(), default)).Amount);
        data["amount"] = 90000;
        var error = await Assert.ThrowsAsync<BusinessException>(() => gateway.VerifyAsync(Body(), default)); Assert.Equal(400, error.StatusCode);
        await Assert.ThrowsAsync<BusinessException>(() => gateway.VerifyAsync("{", default));
    }
    [Fact] public async Task Interrupted_create_recovers_the_same_order_without_a_second_order_code()
    {
        var handler = new RecoveryHandler(); using var http = new HttpClient(handler);
        var result = await new PayOsGateway(http, Options.Create(Settings)).CreateAsync(1000000000000L, 50000, Guid.NewGuid(), default);
        Assert.Equal(1000000000000L, result.OrderCode); Assert.Equal("PENDING", result.Status);
        Assert.Equal(new[] {"POST", "GET"}, handler.Methods);
    }
    [Fact] public void Checkout_origin_is_fixed_and_enabled_configuration_requires_https()
    {
        Assert.True(Settings.IsConfigured());
        Assert.False(new PayOsOptions {ClientId = "x", ApiKey = "x", ChecksumKey = "x", PublicBaseUrl = "http://example.test"}.IsConfigured());
        Assert.False(PayOsGateway.ValidCheckout("https://evil.test/web/11111111111141118111111111111111", "11111111111141118111111111111111"));
    }
    private sealed class RecoveryHandler : HttpMessageHandler
    {
        public List<string> Methods {get;} = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Methods.Add(request.Method.Method);
            Assert.Equal("api-merchant.payos.vn", request.RequestUri!.Host);
            if (request.Method == HttpMethod.Post) throw new HttpRequestException("Simulated interrupted response");
            var data = new PaymentLink {
                Id = "11111111111141118111111111111111", OrderCode = 1000000000000L, Amount = 50000, AmountPaid = 0,
                AmountRemaining = 50000, Status = Enum.Parse<PaymentLinkStatus>("PENDING", true), CreatedAt = "2026-12-25T00:00:00Z", Transactions = []
            };
            using var signer = new PayOSClient(Settings.ClientId, Settings.ApiKey, Settings.ChecksumKey);
            var signature = signer.Crypto.CreateSignatureFromObject(data, Settings.ChecksumKey);
            var json = JsonSerializer.Serialize(new {code = "00", desc = "success", data, signature});
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {Content = new StringContent(json, Encoding.UTF8, "application/json")});
        }
    }
}
