using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using PayOS;
using PayOS.Exceptions;
using PayOS.Models.V2.PaymentRequests;
using YMo_BE.Helpers;
using YMo_BE.DTOs;

namespace YMo_BE.Services;

public sealed class PayOsOptions
{
    public bool Enabled { get; set; }
    public string ClientId { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string ChecksumKey { get; set; } = "";
    public string PublicBaseUrl { get; set; } = "";
    public bool IsConfigured() => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ChecksumKey)
        && Uri.TryCreate(PublicBaseUrl, UriKind.Absolute, out var url) && url.Scheme == "https" && string.IsNullOrEmpty(url.UserInfo) && string.IsNullOrEmpty(url.Query) && string.IsNullOrEmpty(url.Fragment);
}

public sealed record PayOsPayment(long OrderCode, long Amount, long AmountPaid, string Status, string PaymentLinkId, string CheckoutUrl, string? QrCode = null, DriverTopUpPaymentDetails? PaymentDetails = null);
public sealed record PayOsWebhook(long OrderCode, long Amount, string PaymentLinkId, string Currency, string Code);
public interface IPayOsGateway
{
    Task<PayOsPayment> CreateAsync(long code, long amount, Guid id, CancellationToken ct);
    Task<PayOsPayment> ReadAsync(long code, CancellationToken ct);
    Task<PayOsPayment> CancelAsync(long code, CancellationToken ct);
    Task<PayOsWebhook> VerifyAsync(string raw, CancellationToken ct);
}

public sealed class PayOsGateway(HttpClient http, IOptions<PayOsOptions> options) : IPayOsGateway, IDisposable
{
    private readonly Lazy<PayOSClient> client = new(() => new(new PayOSOptions {
        ClientId = options.Value.ClientId, ApiKey = options.Value.ApiKey, ChecksumKey = options.Value.ChecksumKey,
        HttpClient = http, MaxRetries = 0, TimeoutMs = 15000, BaseUrl = "https://api-merchant.payos.vn", Logger = NullLogger.Instance
    }));
    private PayOSClient Client() => client.Value;
    public void Dispose() {if (client.IsValueCreated) client.Value.Dispose(); http.Dispose();}
    public async Task<PayOsPayment> CreateAsync(long code, long amount, Guid id, CancellationToken ct)
    {
        var client = Client(); var root = options.Value.PublicBaseUrl.TrimEnd('/');
        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds());
        try {
            var link = await client.PaymentRequests.CreateAsync(new CreatePaymentLinkRequest {
                OrderCode = code, Amount = amount, Description = $"NAP VI {code}",
                ReturnUrl = $"{root}/api/payments/payos/return?id={id:D}", CancelUrl = $"{root}/api/payments/payos/cancel?id={id:D}",
                ExpiredAt = expiresAt.ToUnixTimeSeconds()
            }, new() {CancellationToken = ct});
            if (link.Currency != "VND" || link.Amount != amount || link.OrderCode != code || !ValidCheckout(link.CheckoutUrl, link.PaymentLinkId)) throw Unavailable();
            if (!ValidQrCode(link.QrCode)) throw Unavailable();
            // Keep exact signed QR instructions, tied to the separately verified order snapshot.
            var payment = await ReadAsync(code, ct);
            if (payment.PaymentLinkId != link.PaymentLinkId || payment.Amount != amount) throw Unavailable();
            return payment with {QrCode = link.QrCode, PaymentDetails = new(link.Bin, link.AccountNumber, link.AccountName, link.Description, expiresAt)};
        } catch (Exception ex) when (ex is PayOSException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) {
            // An interrupted POST may already exist at PayOS. Reuse the server-owned order code.
            return await ReadAsync(code, ct);
        }
    }
    public async Task<PayOsPayment> ReadAsync(long code, CancellationToken ct)
    {
        try {
            var link = await Client().PaymentRequests.GetAsync(code, new() {CancellationToken = ct});
            var url = $"https://pay.payos.vn/web/{link.Id}";
            if (link.OrderCode != code || !ValidCheckout(url, link.Id)) throw Unavailable();
            return new(link.OrderCode, link.Amount, link.AmountPaid, link.Status.ToString().ToUpperInvariant(), link.Id, url);
        } catch (Exception ex) when (ex is PayOSException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) {throw Unavailable();}
    }
    public async Task<PayOsPayment> CancelAsync(long code, CancellationToken ct)
    {
        try {await Client().PaymentRequests.CancelAsync(code, "Driver left QR payment screen", new() {CancellationToken = ct});}
        catch (Exception ex) when (ex is PayOSException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested) {
            // A cancellation can race a completed bank transfer or an interrupted response.
        }
        return await ReadAsync(code, ct);
    }
    public async Task<PayOsWebhook> VerifyAsync(string raw, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try {
            var data = await Client().Webhooks.VerifyAsync(raw);
            return new(data.OrderCode, data.Amount, data.PaymentLinkId, data.Currency, data.Code);
        } catch (PayOSException) {throw new BusinessException("PAYOS_WEBHOOK_INVALID", "Chữ ký thông báo thanh toán không hợp lệ.", 400);}
    }
    public static bool ValidCheckout(string url, string id) => Guid.TryParseExact(id, "N", out _) && url == $"https://pay.payos.vn/web/{id}";
    public static bool ValidQrCode(string? value) => value is {Length: >= 16 and <= 2048} && value.StartsWith("000201", StringComparison.Ordinal)
        && value.All(c => !char.IsControl(c)) && value[^8..^4] == "6304" && value[^4..].All(Uri.IsHexDigit);
    private static BusinessException Unavailable() => new("PAYOS_UNAVAILABLE", "Chưa thể kết nối dịch vụ thanh toán. Vui lòng thử lại với giao dịch hiện tại.", 503);
}
