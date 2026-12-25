using System.Globalization;
using DOMAIN.Entities.Ehs;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Ehs;

/// <summary>Reminders of actions, inspections and audits that are due soon or late, by the company's EHS rules.</summary>
public sealed class EhsReminders(ApplicationDbContext db)
{
    public Task<int> RemindActions(DateTime now, CancellationToken token = default) => Remind("action", now, async until =>
        (await db.EhsActions.AsNoTracking().Include(item => item.Report).ThenInclude(item => item.Site).Include(item => item.Inspection).ThenInclude(item => item.Sites).ThenInclude(item => item.Site).AsSplitQuery()
            .Where(item => (item.Status == EhsActionStatus.Open || item.Status == EhsActionStatus.InProgress) && item.DueDate <= until
                && (item.Report != null && item.Report.Status == EhsReportStatus.InProgress || item.Inspection != null && item.Inspection.Status == EhsInspectionStatus.Submitted)).ToListAsync(token))
        .Select(item => new Work(item.Id, item.ResponsibleId, item.DueDate, item.CreatedAt, (today, people, key) => { EhsAlerts.Due(db, item, today, people, key); return Task.CompletedTask; })), token);

    /// <summary>Inspections the inspector has not submitted.</summary>
    public Task<int> RemindInspections(DateTime now, CancellationToken token = default) => Remind(EhsInspectionKind.Inspection, "inspection", now, token);

    /// <summary>Audits the lead auditor has not submitted. Only the lead can, so the team is not reminded.</summary>
    public Task<int> RemindAudits(DateTime now, CancellationToken token = default) => Remind(EhsInspectionKind.Audit, "audit", now, token);

    private Task<int> Remind(EhsInspectionKind kind, string name, DateTime now, CancellationToken token) => Remind(name, now, async until =>
        (await db.EhsInspections.Include(item => item.Sites).Where(item => item.Kind == kind && (item.Status == EhsInspectionStatus.Assigned || item.Status == EhsInspectionStatus.InProgress) && item.DueDate <= until).ToListAsync(token))
        .Select(item => new Work(item.Id, item.InspectorId, item.DueDate, item.CreatedAt, (today, people, key) => EhsAlerts.Due(db, item, today, people, key))), token);

    private sealed record Work(Guid Id, Guid Person, DateTime DueDate, DateTime CreatedAt, Func<DateTime, List<Guid>, string, Task> Tell);

    /// <summary>
    /// Once before the due date, then again and again while it is late. The key of each reminder names the person and the due date,
    /// so running twice sends nothing twice, and a new person or date starts afresh.
    /// </summary>
    private async Task<int> Remind(string kind, DateTime now, Func<DateTime, Task<IEnumerable<Work>>> find, CancellationToken token)
    {
        await using var transaction = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(token) : null;
        await EhsWork.Lock(db, "reminders");
        var rules = await EhsSetup.Rules(db);
        var today = DateTime.SpecifyKind(now.Date, DateTimeKind.Utc);
        var due = await find(today.AddDays(rules.RemindDaysBefore));
        var managers = rules.TellManagerWhenOverdue
            ? (await db.Employees.AsNoTracking().Where(item => item.UserId != null && item.ReportingManagerId != null).Select(item => new { Person = item.UserId.Value, Manager = item.ReportingManagerId.Value }).ToListAsync(token)).ToLookup(item => item.Person, item => item.Manager)
            : null;
        var sent = 0;
        foreach (var work in due)
        {
            var key = $"ehs-{kind}:{work.Id}:{work.Person}:{work.DueDate:yyyyMMdd}:";
            var before = await db.Set<AlertDispatchRequest>().Where(item => item.SourceKey.StartsWith(key)).Select(item => item.SourceKey).ToListAsync(token);
            if (work.DueDate >= today)
            {
                // Somebody who got it today was just told the date.
                if (before.Count > 0 || work.CreatedAt >= today) continue;
                await work.Tell(today, [work.Person], key + "soon");
            }
            else
            {
                // Counted from the last one sent, so that changing the rule never causes a flood or a long silence.
                var last = before.Select(item => item[key.Length..]).Where(item => item != "soon").Select(item => DateTime.ParseExact(item, "yyyyMMdd", CultureInfo.InvariantCulture)).DefaultIfEmpty(DateTime.MinValue).Max();
                if ((today - last).TotalDays < rules.RepeatOverdueDays) continue;
                await work.Tell(today, [work.Person, .. managers?[work.Person] ?? []], $"{key}{today:yyyyMMdd}");
            }
            await db.SaveChangesAsync(token);
            sent++;
        }
        if (transaction is not null) await transaction.CommitAsync(token);
        return sent;
    }
}
