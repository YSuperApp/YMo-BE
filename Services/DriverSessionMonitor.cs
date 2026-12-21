using Microsoft.Extensions.Options;
using YMo_BE.Helpers;
using YMo_BE.Interfaces;

namespace YMo_BE.Services;

public sealed class DriverSessionMonitor(IServiceScopeFactory scopes, IOptions<DriverSessionOptions> options,
    ILogger<DriverSessionMonitor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.SweepIntervalSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var repository = scope.ServiceProvider.GetRequiredService<IDriverRepository>();
                    var keys = await repository.OpenSessionsAsync(stoppingToken);
                    foreach (var key in keys)
                    {
                        try
                        {
                            await using var driverScope = scopes.CreateAsyncScope();
                            await driverScope.ServiceProvider.GetRequiredService<IDriverSessionService>().SweepAsync(key.DriverId, key.SessionId, stoppingToken);
                        }
                        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                        catch (Exception ex) { logger.LogWarning("Session sweep failed ({ErrorType})", ex.GetType().Name); }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                catch (Exception ex) { logger.LogWarning("Session monitor unavailable ({ErrorType})", ex.GetType().Name); }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
