using Microsoft.Extensions.Options;
using YMo_BE.Helpers;

namespace YMo_BE.Dispatch;

public sealed class DispatchWorker(IServiceScopeFactory scopes, IOptions<DispatchOptions> options,
    ILogger<DispatchWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = options.Value.SweepSeconds;
            try
            {
                if (options.Value.Enabled)
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<DispatchMatcher>().TickAsync(stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (BusinessException ex) { logger.LogWarning("Dispatch cycle deferred: Code={Code} HttpStatus={HttpStatus}", ex.Code, ex.StatusCode); delay = 15; }
            catch (Exception) { logger.LogWarning("Dispatch cycle deferred; dependencies are unavailable."); delay = 15; }
            try { await Task.Delay(TimeSpan.FromSeconds(delay), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
