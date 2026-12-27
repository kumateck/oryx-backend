using APP.Services.Ehs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace APP.Services.Background;

/// <summary>Looks every hour which EHS reminders the day needs, so they go out soon after midnight whenever the server was started. None is sent twice.</summary>
public class EhsRemindersService(IServiceScopeFactory scopeFactory, ILogger<EhsRemindersService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var reminders = scope.ServiceProvider.GetRequiredService<EhsReminders>();
                var sent = await reminders.RemindActions(DateTime.UtcNow, stoppingToken) + await reminders.RemindInspections(DateTime.UtcNow, stoppingToken)
                    + await reminders.RemindAudits(DateTime.UtcNow, stoppingToken)
                    + await reminders.RemindLicences(DateTime.UtcNow, stoppingToken) + await reminders.RemindChecks(DateTime.UtcNow, stoppingToken);
                if (sent > 0) logger.LogInformation("{Count} EHS reminder(s) queued.", sent);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error) { logger.LogError(error, "The EHS reminders failed; they run again in an hour."); }

            try { await Task.Delay(TimeSpan.FromHours(1), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }
}
