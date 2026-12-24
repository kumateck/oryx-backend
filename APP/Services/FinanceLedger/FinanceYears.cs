using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Opens the next financial year, and moves the profit of a finished one to retained earnings. The entry is dated on the
/// first day of the new year, so the trial balance on the last day of the old one still shows its income and cost.
/// </summary>
public sealed class FinanceYears(ApplicationDbContext db)
{
    internal static async Task<FinanceCloseYearDto> Look(ApplicationDbContext db, Guid companyId, int year, DateOnly first, DateOnly last)
    {
        var left = await ToMove(db, companyId, last);
        return new FinanceCloseYearDto
        {
            Year = year, StartDate = first, EndDate = last, ProfitToMove = -left.Sum(item => item.Balance), Moved = left.Count == 0,
            Profit = await Results(db, companyId).Where(line => line.Entry.Kind == FinanceEntryKind.Ordinary && line.Entry.Date >= first && line.Entry.Date <= last).SumAsync(line => line.Credit - line.Debit),
            Transfer = await db.FinanceEntries.AsNoTracking().Where(item => item.CompanyId == companyId && item.Kind == FinanceEntryKind.YearTransfer && item.Date == last.AddDays(1) && item.Status != FinanceEntryStatus.Rejected)
                .OrderByDescending(item => item.CreatedAt).Select(item => new FinanceEntryLinkDto { Id = item.Id, Number = item.Number, Status = item.Status }).FirstOrDefaultAsync(),
        };
    }

    /// <summary>What each income and cost account still holds of the years up to a day, less what was already moved on the next day.</summary>
    internal static async Task<List<(Guid AccountId, decimal Balance)>> ToMove(ApplicationDbContext db, Guid companyId, DateOnly last)
    {
        var next = last.AddDays(1);
        return (await Results(db, companyId).Where(line => line.Entry.Date <= last || line.Entry.Kind == FinanceEntryKind.YearTransfer && line.Entry.Date == next)
            .GroupBy(line => new { line.AccountId, line.Account.Number }).Select(group => new { group.Key.AccountId, group.Key.Number, Balance = group.Sum(line => line.Debit - line.Credit) })
            .Where(item => item.Balance != 0).ToListAsync()).OrderBy(item => item.Number, StringComparer.Ordinal).Select(item => (item.AccountId, item.Balance)).ToList();
    }

    private static IQueryable<FinanceEntryLine> Results(ApplicationDbContext db, Guid companyId) => db.FinanceEntryLines.AsNoTracking()
        .Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && (line.Account.Type == FinanceAccountType.Income || line.Account.Type == FinanceAccountType.Expense));

    /// <summary>Adds twelve months after the last one.</summary>
    public Task<Result<int>> OpenNext(Guid companyId, int year, Guid actor) =>
        FinanceLedgerWork.Write<int>(db, PermissionKeys.CanOpenFinanceYear, actor, companyId, async () =>
        {
            var last = await db.FinancePeriods.AsNoTracking().Where(item => item.CompanyId == companyId).OrderByDescending(item => item.StartDate).FirstAsync();
            // Sent again after a lost answer, it must not open one more.
            if (last.Year == year) return year;
            if (last.Year + 1 != year) return Error.Conflict("FinanceLedger.NextYear", $"The next financial year to open is the one that starts in {last.Year + 1}.");
            var start = last.EndDate.AddDays(1);
            if (start.Year > 2100) return Error.Validation("FinanceLedger.NextYear", "No financial year starts after 2100.");
            for (var month = 0; month < 12; month++)
                db.FinancePeriods.Add(new()
                {
                    Id = Guid.NewGuid(), CompanyId = companyId, Year = year, Number = month + 1, StartDate = start.AddMonths(month), EndDate = start.AddMonths(month + 1).AddDays(-1),
                });
            await db.SaveChangesAsync();
            await FinanceEvents.TryWaitingNow(db, companyId);
            return year;
        });

    /// <summary>Prepares the entry that moves the profit. It is posted when another person approves it, like any entry.</summary>
    public Task<Result<Guid>> Transfer(Guid companyId, int year, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanPrepareFinanceYearTransfer, actor, companyId, async () =>
        {
            var months = await db.FinancePeriods.AsNoTracking().Where(item => item.CompanyId == companyId && item.Year == year).OrderBy(item => item.StartDate).ToListAsync();
            if (months.Count == 0) return Error.NotFound("FinanceLedger.Year", "The financial year was not found.");
            if (months.FirstOrDefault(item => item.Status != FinancePeriodStatus.Closed) is { } open)
                return Error.Conflict("FinanceLedger.YearOpen", $"Close every month of the year first. {open.StartDate:MMMM yyyy} is open.");
            var last = months[^1].EndDate;
            var next = await db.FinancePeriods.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == companyId && item.StartDate == last.AddDays(1));
            if (next is null) return Error.Conflict("FinanceLedger.NextYear", "The entry is dated on the first day of the next financial year. Open that year first.");
            if (next.Status != FinancePeriodStatus.Open) return Error.Conflict("FinanceLedger.PeriodClosed", $"{next.StartDate:MMMM yyyy} is closed.");
            if (await db.FinanceEntries.AnyAsync(item => item.CompanyId == companyId && item.Kind == FinanceEntryKind.YearTransfer && item.Status == FinanceEntryStatus.AwaitingApproval))
                return Error.Conflict("FinanceLedger.YearTransfer", "An entry that moves the profit already waits for approval. Decide it first.");
            var left = await ToMove(db, companyId, last);
            if (left.Count == 0) return Error.Conflict("FinanceLedger.YearTransfer", "The profit of this year is already in retained earnings.");
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var retained = await db.FinanceAccounts.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == companyId && item.Role == FinanceAccountRole.RetainedEarnings);
            if (retained is null) return Error.Conflict("FinanceLedger.Role", "No open account is set for retained earnings. Choose one on the accounts page.");
            if (retained.Type != FinanceAccountType.Equity) return Error.Conflict("FinanceLedger.Role", $"{retained.Number} {retained.Name} is not an equity account, so it cannot take the profit.");
            var entry = FinanceLedgerService.Prepare(companyId, Guid.NewGuid(), next.StartDate, next.Id, $"Profit of the financial year {months[0].StartDate:MMMM yyyy} to {last:MMMM yyyy} moved to retained earnings", actor);
            entry.Kind = FinanceEntryKind.YearTransfer;
            void Line(Guid account, decimal signed) => entry.Lines.Add(new()
            {
                Id = Guid.NewGuid(), Order = entry.Lines.Count + 1, AccountId = account, CurrencyId = company.LedgerCurrencyId, CurrencyAmount = Math.Abs(signed), Debit = Math.Max(0, signed), Credit = Math.Max(0, -signed),
            });
            // Each account is brought to zero, closed ones too, because their history belongs to the year.
            foreach (var (account, balance) in left) Line(account, -balance);
            if (left.Sum(item => item.Balance) is not 0 and var net) Line(retained.Id, net);
            db.FinanceEntries.Add(entry);
            await db.SaveChangesAsync();
            return entry.Id;
        });
}
