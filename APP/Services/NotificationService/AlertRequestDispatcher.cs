using APP.IRepository;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace APP.Services.NotificationService;
public class AlertRequestDispatcher(ApplicationDbContext context, IAlertRepository alerts, ILogger<AlertRequestDispatcher> logger)
{
    public const string NoRule = "NoRule";
    public const string NoRecipients = "NoRecipients";

    /// <summary>How long an alert that nobody is set up to receive waits for a rule. After that it is old news and is closed unsent.</summary>
    public static readonly TimeSpan WaitForRule = TimeSpan.FromHours(24);

    private sealed class UnaddressedAlertException(string code) : Exception(code)
    {
        public string Code => code;
    }

    /// <summary>"InvalidOperationException" is how these requests were marked before the two codes existed.</summary>
    private static bool GaveUp(AlertDispatchRequest row, DateTime now) =>
        row.CreatedAt + WaitForRule <= now && (row.LastErrorCode is NoRule or NoRecipients or nameof(InvalidOperationException));

    public async Task<bool> DispatchOne(DateTime now, CancellationToken cancellationToken)
    {
        var row = await context.Set<AlertDispatchRequest>()
            .Where(item => item.CompletedAt == null && item.NextAttemptAt <= now && (item.LeaseUntil == null || item.LeaseUntil <= now))
            .OrderBy(item => item.NextAttemptAt).ThenBy(item => item.Id).FirstOrDefaultAsync(cancellationToken);
        if (row == null) return false;
        if (GaveUp(row, now))
        {
            row.LeaseId = Guid.NewGuid(); row.LeaseUntil = null; row.CompletedAt = now;
            try { await context.SaveChangesAsync(cancellationToken); }
            catch (DbUpdateConcurrencyException) { context.ChangeTracker.Clear(); }
            return true;
        }
        row.LeaseId = Guid.NewGuid(); row.LeaseUntil = now.AddMinutes(2); row.Attempts++;
        try { await context.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateConcurrencyException) { context.ChangeTracker.Clear(); return true; }
        try
        {
            // Recipient resolution and notification/outbox creation are one PostgreSQL transaction.
            await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync(cancellationToken) : null;
            var assigned = await context.Users.Where(user => row.AssignedUserIds.Contains(user.Id) && !user.IsDisabled && user.DeletedAt == null).ToListAsync(cancellationToken);
            var configurations = await context.Alerts.Where(item => item.NotificationType == row.Type && !item.IsDisabled).ToListAsync(cancellationToken);
            var disabled = configurations.Count == 0 && await context.Alerts.AnyAsync(item => item.NotificationType == row.Type && item.IsDisabled, cancellationToken);
            if (configurations.Count == 0 && !disabled && assigned.Count == 0) throw new UnaddressedAlertException(NoRule);
            if (!disabled)
            {
                await alerts.ProcessAlert(row.Message, row.Type, row.DepartmentId, assigned, row.ShipmentDocumentId, row.RelatedEntityType, row.RelatedEntityId, row.RelatedEntityCode, row.RelatedEntityName, row.RelatedEntityStatus, row.RelatedEntityPriority);
                if ((configurations.Count == 0 || configurations.Any(item => item.AlertTypes.Count > 0)) && !context.ChangeTracker.Entries<Notification>().Any())
                    throw new UnaddressedAlertException(NoRecipients);
            }
            row.CompletedAt = DateTime.UtcNow; row.LeaseUntil = null; row.LastErrorCode = disabled ? "DisabledByConfiguration" : null;
            await context.SaveChangesAsync(cancellationToken);
            if (transaction != null) await transaction.CommitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            // Rollback may have left added notifications in the tracker. Never save those while retrying.
            context.ChangeTracker.Clear();
            var retry = await context.Set<AlertDispatchRequest>().SingleAsync(item => item.Id == row.Id, cancellationToken);
            if (retry.LeaseId != row.LeaseId) return true;
            retry.LeaseUntil = null; retry.NextAttemptAt = now.AddSeconds(Math.Min(300, Math.Pow(2, Math.Min(retry.Attempts, 8))));
            retry.LastErrorCode = error is UnaddressedAlertException unaddressed ? unaddressed.Code : error.GetType().Name[..Math.Min(100, error.GetType().Name.Length)];
            await context.SaveChangesAsync(cancellationToken);
            logger.LogWarning("Alert request {Id} attempt {Attempt} failed ({ErrorType})", retry.Id, retry.Attempts, retry.LastErrorCode);
        }
        return true;
    }
}
