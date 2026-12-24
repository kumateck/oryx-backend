using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Compares what production labour cost in posted payrolls with the approved rates and with what batches took. It only reads:
/// rates, batches and cost schedules stay as they are.
/// </summary>
public sealed class FinanceLabourCosts(ApplicationDbContext db)
{
    public async Task<Result<FinanceLabourCostDto>> Compare(Guid companyId, DateOnly from, DateOnly to, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (from.Day != 1 || to != to.AddDays(1 - to.Day).AddMonths(1).AddDays(-1) || to < from || to.DayNumber - from.DayNumber > 3 * 366)
            return Error.Validation("FinanceLedger.Months", "Choose whole months, at most three years.");
        var company = await db.FinanceCompanies.AsNoTracking().Include(item => item.LedgerCurrency).SingleAsync(item => item.Id == companyId);
        var rates = await db.FinanceProductionRates.AsNoTracking().Where(item => item.CompanyId == companyId && item.Kind == FinanceProductionCost.Labour && item.Status == FinanceDecision.Approved && item.FromDate <= to).ToListAsync();
        FinanceProductionRate RateOn(string centre, DateOnly day) => rates.Where(item => string.Equals(item.WorkCentre, centre, StringComparison.OrdinalIgnoreCase) && item.FromDate <= day).MaxBy(item => item.FromDate);

        // An entry counts in the month it is dated in, and its reversal takes it back in the month of the reversal.
        var posted = await db.FinanceEntries.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceEntryStatus.Posted && item.Event != null && item.Date <= to
                && (item.Event.Type == FinanceEventType.PayrollApproved || item.Event.Type == FinanceEventType.BatchCharged))
            .Select(item => new { item.Id, item.Date, item.EventId, item.Event.Type, item.Event.Stock, Reversed = db.FinanceEntries.Where(other => other.ReversesEntryId == item.Id && other.Status == FinanceEntryStatus.Posted).Select(other => (DateOnly?)other.Date).FirstOrDefault() }).ToListAsync();
        int Sign(DateOnly date, DateOnly? reversed) => (date >= from ? 1 : 0) - (reversed >= from && reversed <= to ? 1 : 0);

        var rows = new Dictionary<string, FinanceLabourCostRowDto>(StringComparer.OrdinalIgnoreCase);
        FinanceLabourCostRowDto Row(string centre) => rows.TryGetValue(centre ?? "", out var row) ? row : rows[centre ?? ""] = new() { WorkCentre = centre };
        var paid = posted.Where(item => item.Type == FinanceEventType.PayrollApproved && Sign(item.Date, item.Reversed) != 0).ToDictionary(item => item.Id);
        var facts = paid.Values.Select(item => item.EventId).ToList(); var entries = paid.Keys.ToList();
        var payrolls = await db.FinancePayrolls.AsNoTracking().Where(item => item.CompanyId == companyId && facts.Contains(item.EventId)).ToListAsync();
        var lines = await db.FinanceEntryLines.AsNoTracking().Where(line => entries.Contains(line.EntryId) && line.Account.Role == FinanceAccountRole.LabourPool).Select(line => new { line.EntryId, line.AccountId, line.Note, Amount = line.Debit - line.Credit }).ToListAsync();
        foreach (var line in lines)
        {
            var entry = paid[line.EntryId];
            var cost = payrolls.FirstOrDefault(item => item.EventId == entry.EventId)?.Costs.FirstOrDefault(item => item.AccountId == line.AccountId && FinancePayrolls.Note(item) == line.Note);
            Row(cost?.WorkCentre).Actual += Sign(entry.Date, entry.Reversed) * line.Amount;
        }
        foreach (var entry in posted.Where(item => item.Type == FinanceEventType.BatchCharged && Sign(item.Date, item.Reversed) != 0))
            foreach (var hours in (entry.Stock?.Hours ?? []).Where(item => item.Kind == FinanceProductionCost.Labour))
            {
                if (RateOn(hours.WorkCentre?.Trim(), entry.Date) is not { } rate) continue;
                var row = Row(rate.WorkCentre);
                row.Hours += Sign(entry.Date, entry.Reversed) * hours.Hours;
                row.Charged += Sign(entry.Date, entry.Reversed) * Math.Round(rate.MonthlyCost * hours.Hours / rate.NormalHours, company.LedgerDecimals, MidpointRounding.AwayFromZero);
            }
        foreach (var centre in rates.Select(item => item.WorkCentre).Distinct(StringComparer.OrdinalIgnoreCase)) Row(centre);
        foreach (var row in rows.Values)
        {
            row.ActualHourly = row.Hours > 0 ? Math.Round(row.Actual / row.Hours, 4) : null;
            if (row.WorkCentre is null) continue;
            var months = new List<decimal?>();
            for (var month = from; month <= to; month = month.AddMonths(1)) months.Add(RateOn(row.WorkCentre, month.AddMonths(1).AddDays(-1))?.MonthlyCost);
            row.Planned = months.Any(item => item is null) ? null : months.Sum();
        }
        return new FinanceLabourCostDto
        {
            From = from, To = to, Currency = new() { Id = company.LedgerCurrency.Id, Name = company.LedgerCurrency.Name, Symbol = company.LedgerCurrency.Symbol },
            Rows = rows.Values.OrderBy(item => item.WorkCentre is null).ThenBy(item => item.WorkCentre, StringComparer.OrdinalIgnoreCase).ToList(), Actual = rows.Values.Sum(item => item.Actual), Charged = rows.Values.Sum(item => item.Charged),
            Ledger = await db.FinanceEntryLines.Where(line => line.Account.CompanyId == companyId && line.Account.Role == FinanceAccountRole.LabourPool && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= to).SumAsync(line => line.Debit - line.Credit),
        };
    }
}
