using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace APP.Services.FinanceLedger;

/// <summary>Once an hour: prepaid costs of months that ended, and reminders of late advances. It does nothing while the ledger is switched off.</summary>
public sealed class FinanceExpenseWorker(IServiceScopeFactory scopes, IOptions<FinanceLedgerOptions> options, ILogger<FinanceExpenseWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            await Run("prepaid costs", (costs, today) => costs.Release(today));
            await Run("late advances", (costs, today) => costs.Remind(today));
            try { await Task.Delay(TimeSpan.FromHours(1), stoppingToken); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task Run(string name, Func<FinancePrepaidCosts, DateOnly, Task<int>> job)
    {
        try
        {
            using var scope = scopes.CreateScope();
            await job(scope.ServiceProvider.GetRequiredService<FinancePrepaidCosts>(), DateOnly.FromDateTime(DateTime.UtcNow));
        }
        catch (Exception error) { logger.LogError(error, "Finance job '{Job}' failed; it runs again in an hour", name); }
    }
}
