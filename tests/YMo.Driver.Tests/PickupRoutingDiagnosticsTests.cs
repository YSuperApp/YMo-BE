using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;
using YMo_BE.Dispatch;
using YMo_BE.Helpers;

namespace YMo.Driver.Tests;

public sealed class PickupRoutingDiagnosticsTests
{
    [Theory]
    [InlineData("{\"error\":{\"details\":[{\"reason\":\"ACCESS_DENIED\"}]}}", "ACCESS_DENIED")]
    [InlineData("[{\"error\":{\"details\":[{\"reason\":\"API_KEY_SERVICE_BLOCKED\"}]}}]", "API_NOT_ALLOWED")]
    [InlineData("{\"error\":{\"details\":[{\"reason\":\"BILLING_DISABLED\"}]}}", "BILLING_DISABLED")]
    [InlineData("{\"error\":{\"details\":[{\"reason\":\"API_KEY_IP_ADDRESS_BLOCKED\"}]}}", "SOURCE_IP_BLOCKED")]
    [InlineData("{\"error\":{\"details\":[{\"reason\":\"SERVICE_DISABLED\"}]}}", "API_DISABLED")]
    [InlineData("provider-private-message", "UPSTREAM_REJECTED")]
    [InlineData("{\"error\":{\"details\":[{\"reason\":\"provider-private-message\"}]}}", "UPSTREAM_REJECTED")]
    public async Task DeniedRoutingFailsClosedAndLogsOnlyWhitelistedCategories(string body, string category)
    {
        var handler = new Handler(body); using var client = new HttpClient(handler);
        var logger = new CaptureLogger();
        var service = new GooglePickupRouting(client, Options.Create(new DispatchOptions { GoogleRoutesApiKey = "secret-test-key" }), logger);
        var presence = new DriverPresence(Guid.NewGuid(), Guid.NewGuid(), 10.7769, 106.7009, 10, TestData.Now, TestData.Now, "89659831233ffff", true);
        var error = await Assert.ThrowsAsync<BusinessException>(() => service.RoutesAsync([presence], DispatchDatabaseTests.Trip(), default));
        Assert.Equal("ROUTING_UNAVAILABLE", error.Code); Assert.Equal(503, error.StatusCode);
        Assert.Equal(category == "ACCESS_DENIED" ? 2 : 1, handler.Calls);
        Assert.Equal(handler.Calls, logger.Messages.Count);
        foreach (var message in logger.Messages)
        {
            Assert.Contains("Category=" + category, message); Assert.Contains("HttpStatus=403", message);
            foreach (var secret in new[] { "secret-test-key", "provider-private-message", "10.7769", "106.7009" })
                Assert.DoesNotContain(secret, message);
        }
    }

    private sealed class Handler(string body) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent(body) });
        }
    }

    private sealed class CaptureLogger : ILogger<GooglePickupRouting>
    {
        public List<string> Messages { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, error));
    }
}
