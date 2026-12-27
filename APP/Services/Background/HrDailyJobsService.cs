using APP.Services.Hr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace APP.Services.Background;

/// <summary>
/// Runs the date-driven HR jobs every hour, so a change lands soon after midnight whenever the server was started. One job
/// failing does not stop the others, and each gets its own database context.
/// </summary>
public class HrDailyJobsService(IServiceScopeFactory scopeFactory, ILogger<HrDailyJobsService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await Run("end suspensions", (jobs, now) => jobs.EndSuspensions(now, stoppingToken), stoppingToken);
            await Run("end warnings", (jobs, now) => jobs.EndWarnings(now, stoppingToken), stoppingToken);
            await Run("update shift schedules", (jobs, now) => jobs.UpdateShiftSchedules(now, stoppingToken), stoppingToken);
            await Run("expire shift swaps", (jobs, now) => jobs.ExpireShiftSwaps(now, stoppingToken), stoppingToken);
            await Run("remind unpublished rosters", (jobs, now) => jobs.RemindUnpublishedRosters(now, stoppingToken), stoppingToken);
            await Run("remind ending training", (jobs, now) => jobs.RemindEndingTraining(now, stoppingToken), stoppingToken);
            await Run("remind contracts", (jobs, now) => jobs.RemindContracts(now, stoppingToken), stoppingToken);
            await Run("remind leavers", (jobs, now) => jobs.RemindLeavers(now, stoppingToken), stoppingToken);
            await Run("remind medical checks", (jobs, now) => jobs.RemindMedicalChecks(now, stoppingToken), stoppingToken);
            await Run("expire leave requests", (jobs, now) => jobs.ExpireLeaveRequests(now, stoppingToken), stoppingToken);
            await Run("recount leave days", (jobs, now) => jobs.RecountLeave(now, stoppingToken), stoppingToken);
            await Run("give leave days", (jobs, now) => jobs.GiveLeave(now, stoppingToken), stoppingToken);
            await Run("expire staff requisitions", (jobs, now) => jobs.ExpireStaffRequisitions(now, stoppingToken), stoppingToken);
            await Run("remind late approvals", (jobs, now) => jobs.RemindLateApprovals(now, stoppingToken), stoppingToken);

            try { await Task.Delay(TimeSpan.FromHours(1), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task Run(string name, Func<HrDailyJobs, DateTime, Task<int>> job, CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var changed = await job(scope.ServiceProvider.GetRequiredService<HrDailyJobs>(), DateTime.UtcNow);
            if (changed > 0) logger.LogInformation("HR job '{Job}' changed {Count} record(s).", name, changed);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (Exception error)
        {
            logger.LogError(error, "HR job '{Job}' failed; it runs again in an hour.", name);
        }
    }
}
