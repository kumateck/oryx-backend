using System.Globalization;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Ehs;

/// <summary>Reminders of actions that are due soon or late, by the company's EHS rules.</summary>
public sealed class EhsReminders(ApplicationDbContext db)
{
    /// <summary>
    /// Once before the due date, then again and again while it is late. The key of each reminder names the person and the due date,
    /// so running twice sends nothing twice, and a new person or date starts afresh.
    /// </summary>
    public async Task<int> RemindActions(DateTime now, CancellationToken token = default)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(token) : null;
        await EhsWork.Lock(db, "reminders");
        var rules = await EhsSetup.Rules(db);
        var today = DateTime.SpecifyKind(now.Date, DateTimeKind.Utc);
        var until = today.AddDays(rules.RemindDaysBefore);
        var due = await db.EhsActions.AsNoTracking().Include(item => item.Report).ThenInclude(item => item.Site)
            .Where(item => (item.Status == EhsActionStatus.Open || item.Status == EhsActionStatus.InProgress) && item.Report.Status == EhsReportStatus.InProgress && item.DueDate <= until).ToListAsync(token);
        var managers = rules.TellManagerWhenOverdue
            ? (await db.Employees.AsNoTracking().Where(item => item.UserId != null && item.ReportingManagerId != null).Select(item => new { Person = item.UserId.Value, Manager = item.ReportingManagerId.Value }).ToListAsync(token)).ToLookup(item => item.Person, item => item.Manager)
            : null;
        var sent = 0;
        foreach (var action in due)
        {
            var key = $"ehs-action:{action.Id}:{action.ResponsibleId}:{action.DueDate:yyyyMMdd}:";
            var before = await db.Set<AlertDispatchRequest>().Where(item => item.SourceKey.StartsWith(key)).Select(item => item.SourceKey).ToListAsync(token);
            if (action.DueDate >= today)
            {
                // Somebody who got it today was just told the date.
                if (before.Count > 0 || action.CreatedAt >= today) continue;
                EhsAlerts.Due(db, action, today, [action.ResponsibleId], key + "soon");
            }
            else
            {
                // Counted from the last one sent, so that changing the rule never causes a flood or a long silence.
                var last = before.Select(item => item[key.Length..]).Where(item => item != "soon").Select(item => DateTime.ParseExact(item, "yyyyMMdd", CultureInfo.InvariantCulture)).DefaultIfEmpty(DateTime.MinValue).Max();
                if ((today - last).TotalDays < rules.RepeatOverdueDays) continue;
                EhsAlerts.Due(db, action, today, [action.ResponsibleId, .. managers?[action.ResponsibleId] ?? []], $"{key}{today:yyyyMMdd}");
            }
            await db.SaveChangesAsync(token);
            sent++;
        }
        if (transaction is not null) await transaction.CommitAsync(token);
        return sent;
    }
}
