using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace APP.Services.FinanceLedger;

/// <summary>Posts saved facts in the background. It does nothing while the ledger is switched off.</summary>
public sealed class FinanceEventWorker(IServiceScopeFactory scopes, IOptions<FinanceLedgerOptions> options, ILogger<FinanceEventWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                for (var posted = 0; posted < 100 && !stoppingToken.IsCancellationRequested; posted++)
                {
                    using var scope = scopes.CreateScope();
                    if (!await scope.ServiceProvider.GetRequiredService<FinanceEvents>().PostNext(DateTime.UtcNow)) break;
                }
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception error)
            {
                logger.LogError("Finance facts cannot be read ({ErrorType}); trying again", error.GetType().Name);
                try { await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken); } catch (OperationCanceledException) { break; }
            }
        }
    }
}
