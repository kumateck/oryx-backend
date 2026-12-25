using APP.Services.Authorization;
using APP.Services.NotificationService;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Costs paid ahead: what is left of them on a day, and the job that makes a part of each an expense every month.</summary>
public sealed class FinancePrepaidCosts(ApplicationDbContext db, FinanceEvents events)
{
    public async Task<Result<Paginateable<List<FinancePrepaidCostDto>>>> List(Guid companyId, DateOnly asOf, bool usedToo, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var items = db.FinancePrepaidCosts.AsNoTracking().Where(item => item.CompanyId == companyId).Select(item => new
        {
            Item = item,
            First = db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.PrepaidCost && move.ItemId == item.Id).Min(move => (DateOnly?)move.Entry.Date),
            Total = db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.PrepaidCost && move.ItemId == item.Id && move.Entry.Event.SourceKey.StartsWith("expense:") && move.Amount > 0).Sum(move => move.Amount),
            Left = db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.PrepaidCost && move.ItemId == item.Id && move.Entry.Date <= asOf).Sum(move => move.Amount),
        }).Where(row => row.First <= asOf && (row.Left != 0 || usedToo && row.Item.Line.Document.Status != FinanceExpenseStatus.Reversed));
        return await FinanceLedgerPages.Of(items.OrderBy(row => row.Item.FirstMonth).ThenBy(row => row.Item.Line.Document.Number).ThenBy(row => row.Item.Line.Order).Select(row => new FinancePrepaidCostDto
        {
            Id = row.Item.Id, Name = row.Item.Line.Description, Supplier = row.Item.Line.Document.PartyName, DocumentId = row.Item.Line.DocumentId, Document = row.Item.Line.Document.Document,
            Account = row.Item.Line.Account.Number + " " + row.Item.Line.Account.Name, Project = row.Item.Line.Project == null ? null : row.Item.Line.Project.Code, FirstMonth = row.Item.FirstMonth, Months = row.Item.Months,
            Total = row.Total, Used = row.Total - row.Left, Left = row.Left, IsStopped = row.Item.StoppedAt != null,
        }), page, pageSize);
    }

    /// <summary>
    /// Saves the facts of every month that has ended, for all companies, and returns how many. Each month has one fact however often
    /// this runs. A month is dated on its last day, or on the last change of the cost when that came later, such as a bill that arrived late.
    /// </summary>
    public async Task<int> Release(DateOnly today)
    {
        var due = await db.FinancePrepaidCosts.AsNoTracking().Where(item => item.StoppedAt == null && item.FirstMonth <= today
            && db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.PrepaidCost && move.ItemId == item.Id).Sum(move => move.Amount) > 0).Select(item => new { item.Id, item.CompanyId }).ToListAsync();
        var saved = 0;
        foreach (var one in due)
        {
            var done = await FinanceLedgerWork.Locked<int>(db, one.CompanyId, async () =>
            {
                // Read again under the lock: it may have been ended or taken back meanwhile.
                var item = await db.FinancePrepaidCosts.AsNoTracking().Include(row => row.Line).ThenInclude(line => line.Document).FirstOrDefaultAsync(row => row.Id == one.Id && row.StoppedAt == null);
                if (item is null) return 0;
                var months = $"prepaid:{item.Id}:";
                var known = (await db.FinanceEvents.Where(fact => fact.CompanyId == item.CompanyId && fact.SourceKey.StartsWith(months)).Select(fact => fact.SourceKey).ToListAsync()).ToHashSet();
                var last = await db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.PrepaidCost && move.ItemId == item.Id).MaxAsync(move => move.Entry.Date);
                var (now, count) = (DateTime.UtcNow, 0);
                for (var month = 1; month <= item.Months; month++)
                {
                    var end = item.FirstMonth.AddMonths(month).AddDays(-1);
                    if (end > today) break;
                    var source = FinancePrepaidCost.Source(item.Id, month);
                    if (known.Contains(source)) continue;
                    if (await events.Record(new FinanceEvent
                    {
                        CompanyId = item.CompanyId, Type = FinanceEventType.PrepaidCostUsed, SourceKey = source, EffectKey = source, Date = end > last ? end : last, Reference = item.Line.Document.Document,
                        Description = $"{item.Line.Description}: month {month} of {item.Months}", CreatedAt = now.AddMilliseconds(month), NextAttemptAt = now.AddMilliseconds(month), CreatedById = item.Line.Document.DecidedById ?? item.Line.Document.CreatedById,
                    })) count++;
                }
                return count;
            });
            if (done.IsSuccess) saved += done.Value;
        }
        return saved;
    }

    /// <summary>Tells people about advances they should have accounted for, once in every reminder time. Returns how many reminders were made.</summary>
    public async Task<int> Remind(DateOnly today)
    {
        var late = await db.FinanceExpenseDocuments.AsNoTracking().IgnoreAutoIncludes().Include(item => item.Employee)
            .Where(item => item.Kind == FinanceExpenseKind.Advance && item.Status == FinanceExpenseStatus.Approved && item.PaidOn != null && item.DueDate < today).ToListAsync();
        var alerts = new AlertRequestStager(db);
        var sent = 0;
        foreach (var advance in late)
        {
            if (await FinanceExpensePosting.Advance(db, advance.CompanyId, advance.Id) is not { Open: not 0 } open) continue;
            var every = (await FinanceExpenseSetup.SettingsOf(db, advance.CompanyId, today)).ReminderDays;
            var key = $"staff-advance:{advance.Id}:{(today.DayNumber - advance.DueDate!.Value.DayNumber - 1) / every}";
            if (await db.Set<AlertDispatchRequest>().AnyAsync(item => item.SourceKey == key)) continue;
            var number = FinanceExpenseDocument.NumberOf(advance.Kind, advance.Number);
            var to = await db.Users.Where(user => user.Id == advance.Employee.UserId && !user.IsDisabled).ToListAsync();
            var name = $"{advance.Employee.FirstName} {advance.Employee.LastName}";
            // Someone without an account is told by the people who look after advances in this company.
            var mine = to.Count > 0;
            if (!mine) to = await PermissionHolders.Query(db, [PermissionKeys.CanViewFinanceStaffAdvances]).Where(user => db.FinanceCompanyMembers.Any(member => member.CompanyId == advance.CompanyId && member.UserId == user.Id)).ToListAsync();
            if (to.Count == 0) continue;
            var currency = await db.Currencies.Where(item => item.Id == advance.CurrencyId).Select(item => item.Symbol).FirstOrDefaultAsync();
            alerts.Stage($"{(mine ? "Your" : $"{name}'s")} advance {number} should have been accounted for by {advance.DueDate:d MMMM yyyy}. {currency} {open.CurrencyOpen:#,##0.00} is left. Claim what was spent or give back the rest.",
                NotificationType.StaffAdvanceDue, users: to, sourceKey: key, relatedEntityType: "FinanceStaffAdvance", relatedEntityId: advance.Id, relatedEntityCode: number, relatedEntityName: name);
            sent++;
        }
        await db.SaveChangesAsync();
        return sent;
    }
}
