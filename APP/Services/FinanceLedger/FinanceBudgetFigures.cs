using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Budget beside what was really posted. The actual figures are the posted lines of the ledger and nothing else.</summary>
public sealed class FinanceBudgetFigures(ApplicationDbContext db)
{
    private static readonly Error WrongMonths = Error.Validation("FinanceLedger.BudgetMonths", "Choose months from 1 to 12, the first not after the last.");

    /// <summary>Income and costs account by account, for some months of a year. The budget and forecast of the whole year stand beside them.</summary>
    /// <param name="own">Only the cost centres this person manages.</param>
    public async Task<Result<FinanceBudgetComparisonDto>> Compare(Guid companyId, int year, int fromMonth, int toMonth, Guid? costCentreId, bool own, Guid actor)
    {
        if (fromMonth < 1 || toMonth > 12 || fromMonth > toMonth) return WrongMonths;
        var scope = await Scope(companyId, year, costCentreId, own, actor);
        if (scope.IsFailure) return scope.Error;
        var (years, centres) = scope.Value;
        var figures = await Load(companyId, year, years, centres);
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && (item.Type == FinanceAccountType.Income || item.Type == FinanceAccountType.Expense)).ToListAsync();
        var names = await db.FinanceCostCentres.AsNoTracking().Where(item => item.CompanyId == companyId).ToDictionaryAsync(item => item.Id, item => item.Code + " " + item.Name);
        var answer = new FinanceBudgetComparisonDto
        {
            Year = year, StartDate = years.Start(year), FromMonth = fromMonth, ToMonth = toMonth, Currency = await Currency(companyId),
            Original = Link(figures.Original), Current = Link(figures.Current), Forecast = Link(figures.Forecast),
            CostCentres = centres is null ? [] : centres.Select(id => names[id]).Order(StringComparer.Ordinal).ToList(),
        };
        var totals = new Dictionary<FinanceAccountType, FinanceBudgetRowDto>();
        foreach (var type in new[] { FinanceAccountType.Income, FinanceAccountType.Expense })
        {
            var name = type == FinanceAccountType.Income ? "Income" : "Costs";
            var rows = accounts.Where(item => item.Type == type).OrderBy(item => item.Number, StringComparer.Ordinal).Select(account =>
            {
                var parts = figures.Keys.Where(key => key.Account == account.Id).Select(key =>
                    Fill(new FinanceBudgetCentreRowDto { CostCentreId = key.Centre, Label = key.Centre is { } id ? names[id] : "No cost centre" }, figures, key, type, fromMonth, toMonth)).OrderBy(item => item.CostCentreId is null).ThenBy(item => item.Label, StringComparer.Ordinal).ToList();
                if (parts.Count == 0) return null;
                return Add(new FinanceBudgetRowDto
                {
                    Kind = FinanceStatementRowKind.Account, AccountId = account.Id, Number = account.Number, Label = account.Name,
                    NotBudgeted = !figures.InBudget.Contains(account.Id), Centres = parts.Count == 1 && parts[0].CostCentreId is null ? [] : parts,
                }, parts);
            }).OfType<FinanceBudgetRowDto>().Where(row => row.Centres.Count > 0 || !row.NotBudgeted || row.Actual != 0 || row.Committed != 0 || row.YearForecast is not null and not 0).ToList();
            totals[type] = Add(new FinanceBudgetRowDto { Kind = FinanceStatementRowKind.Total, Label = $"Total {name.ToLowerInvariant()}" }, rows);
            if (rows.Count == 0) continue;
            answer.Rows.Add(new() { Kind = FinanceStatementRowKind.Heading, Label = name });
            answer.Rows.AddRange(rows);
            answer.Rows.Add(totals[type]);
        }
        var (income, costs) = (totals[FinanceAccountType.Income], totals[FinanceAccountType.Expense]);
        answer.Rows.Add(new()
        {
            Kind = FinanceStatementRowKind.Calculated, Label = "Income less costs", Original = income.Original - costs.Original, Budget = income.Budget - costs.Budget, Actual = income.Actual - costs.Actual,
            Committed = income.Committed - costs.Committed, Difference = income.Difference + costs.Difference, YearBudget = income.YearBudget - costs.YearBudget,
            YearForecast = figures.Forecast is null ? null : (income.YearForecast ?? 0) - (costs.YearForecast ?? 0),
        });
        return answer;
    }

    /// <summary>One account month by month, with the days of each month, so its entries can be opened.</summary>
    public async Task<Result<FinanceBudgetMonthsDto>> Months(Guid companyId, int year, Guid accountId, Guid? costCentreId, bool withoutCostCentre, bool own, Guid actor)
    {
        var scope = await Scope(companyId, year, costCentreId, own, actor);
        if (scope.IsFailure) return scope.Error;
        var (years, centres) = scope.Value;
        var account = await db.FinanceAccounts.AsNoTracking().Where(item => item.Id == accountId && item.CompanyId == companyId).Select(FinanceLedgerSetupService.AccountRow).FirstOrDefaultAsync();
        if (account is null || !FinanceBudgets.IsPlanned(account.Type)) return FinanceLedgerSetupService.NoAccount;
        var figures = await Load(companyId, year, years, centres);
        var keys = figures.Keys.Where(key => key.Account == accountId && (!withoutCostCentre || key.Centre is null)).ToList();
        var months = Enumerable.Range(1, 12).Select(month =>
        {
            var row = Add(new FinanceBudgetFiguresDto(), keys.Select(key => Fill(new FinanceBudgetFiguresDto(), figures, key, account.Type, month, month)));
            var start = years.Start(year).AddMonths(month - 1);
            return new FinanceBudgetMonthDto
            {
                From = start, To = start.AddMonths(1).AddDays(-1), Original = row.Original, Budget = row.Budget, Actual = row.Actual, Committed = row.Committed, Difference = row.Difference,
                Forecast = figures.Forecast is null ? null : keys.Sum(key => figures.Forecasts.GetValueOrDefault(key)?[month - 1] ?? 0),
            };
        }).ToList();
        return new FinanceBudgetMonthsDto
        {
            Account = account, Currency = await Currency(companyId), Months = months,
            Total = new()
            {
                From = months[0].From, To = months[^1].To, Original = months.Sum(item => item.Original), Budget = months.Sum(item => item.Budget), Actual = months.Sum(item => item.Actual),
                Committed = months.Sum(item => item.Committed), Difference = months.Sum(item => item.Difference), Forecast = figures.Forecast is null ? null : months.Sum(item => item.Forecast),
            },
        };
    }

    /// <summary>
    /// What was posted on each income and cost account and cost centre in the twelve months from a day. Income and costs are both above zero.
    /// The entry that moves the profit of the year before is on the first day, and is neither income nor cost of this one.
    /// </summary>
    internal static async Task<Dictionary<(Guid Account, Guid? Centre), decimal[]>> Actuals(ApplicationDbContext db, Guid companyId, DateOnly start, HashSet<Guid> centres = null)
    {
        var end = start.AddYears(1);
        var lines = db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Kind != FinanceEntryKind.YearTransfer && line.Entry.Date >= start && line.Entry.Date < end
            && (line.Account.Type == FinanceAccountType.Income || line.Account.Type == FinanceAccountType.Expense));
        if (centres is not null) lines = lines.Where(line => line.CostCentreId != null && centres.Contains(line.CostCentreId.Value));
        var sums = await lines.GroupBy(line => new { line.AccountId, line.Account.Type, line.CostCentreId, line.Entry.Date.Year, line.Entry.Date.Month })
            .Select(group => new { group.Key, Net = group.Sum(line => line.Debit - line.Credit) }).ToListAsync();
        return ByMonth(sums.Select(item => ((item.Key.AccountId, item.Key.CostCentreId), (item.Key.Year - start.Year) * 12 + item.Key.Month - start.Month, item.Key.Type == FinanceAccountType.Income ? -item.Net : item.Net)));
    }

    /// <summary>What is still held for requests and orders expected in those months.</summary>
    internal static async Task<Dictionary<(Guid Account, Guid? Centre), decimal[]>> Committed(ApplicationDbContext db, Guid companyId, DateOnly start, HashSet<Guid> centres = null)
    {
        var end = start.AddYears(1);
        var rows = db.FinanceCommitments.AsNoTracking().Where(item => item.CompanyId == companyId && item.AccountId != null && item.Date >= start && item.Date < end);
        if (centres is not null) rows = rows.Where(item => item.CostCentreId != null && centres.Contains(item.CostCentreId.Value));
        var sums = await rows.GroupBy(item => new { item.AccountId, item.CostCentreId, item.Date.Year, item.Date.Month }).Select(group => new { group.Key, Open = group.Sum(item => item.Amount) }).ToListAsync();
        return ByMonth(sums.Select(item => ((item.Key.AccountId!.Value, item.Key.CostCentreId), (item.Key.Year - start.Year) * 12 + item.Key.Month - start.Month, item.Open)));
    }

    private static Dictionary<(Guid, Guid?), decimal[]> ByMonth(IEnumerable<((Guid, Guid?) Key, int Month, decimal Amount)> sums)
    {
        var found = new Dictionary<(Guid, Guid?), decimal[]>();
        foreach (var (key, month, amount) in sums)
        {
            if (!found.TryGetValue(key, out var months)) found[key] = months = new decimal[12];
            months[month] += amount;
        }
        return found;
    }

    /// <summary>The year is one the company can plan, and the cost centres are ones this person may see. No centres means all of them.</summary>
    private async Task<Result<(FinanceBudgetYears Years, HashSet<Guid> Centres)>> Scope(Guid companyId, int year, Guid? costCentreId, bool own, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var years = await FinanceBudgetYears.Of(db, companyId);
        if (!years.Has(year)) return Error.Validation("FinanceLedger.BudgetYear", $"Choose a year from {years.First} to {years.Last}.");
        if (!own && costCentreId is null) return (years, null);
        var centres = (await db.FinanceCostCentres.Where(item => item.CompanyId == companyId && (!own || item.ManagerId == actor) && (costCentreId == null || item.Id == costCentreId)).Select(item => item.Id).ToListAsync()).ToHashSet();
        if (centres.Count > 0) return (years, centres);
        return Error.NotFound("FinanceLedger.CostCentre", own && costCentreId is null ? "You are not the manager of a cost centre in this company." : "The cost centre was not found.");
    }

    private sealed class Figures
    {
        public FinanceBudget Original, Current, Forecast;
        public Dictionary<(Guid Account, Guid? Centre), IReadOnlyList<decimal>> Originals, Budgets, Forecasts;
        public Dictionary<(Guid Account, Guid? Centre), decimal[]> Actuals, Committed;
        public HashSet<Guid> InBudget;
        public List<(Guid Account, Guid? Centre)> Keys;
    }

    private async Task<Figures> Load(Guid companyId, int year, FinanceBudgetYears years, HashSet<Guid> centres)
    {
        async Task<Dictionary<(Guid Account, Guid? Centre), IReadOnlyList<decimal>>> Lines(FinanceBudget budget) => budget is null ? [] :
            (await db.FinanceBudgetLines.AsNoTracking().Where(line => line.BudgetId == budget.Id).Select(line => new { line.AccountId, line.CostCentreId, line.Months }).ToListAsync())
                .Where(line => centres is null || line.CostCentreId is { } id && centres.Contains(id)).ToDictionary(line => (line.AccountId, line.CostCentreId), line => (IReadOnlyList<decimal>)line.Months);
        var found = new Figures
        {
            Original = await FinanceBudgets.Original(db, companyId, year), Current = await FinanceBudgets.Current(db, companyId, year), Forecast = await FinanceBudgets.Newest(db, companyId, year, forecast: true),
            Actuals = await Actuals(db, companyId, years.Start(year), centres), Committed = await Committed(db, companyId, years.Start(year), centres),
        };
        (found.Originals, found.Budgets, found.Forecasts) = (await Lines(found.Original), await Lines(found.Current), await Lines(found.Forecast));
        found.InBudget = found.Budgets.Keys.Select(key => key.Account).ToHashSet();
        found.Keys = found.Originals.Keys.Union(found.Budgets.Keys).Union(found.Forecasts.Keys).Union(found.Actuals.Keys).Union(found.Committed.Keys).ToList();
        return found;
    }

    private static T Fill<T>(T row, Figures figures, (Guid, Guid?) key, FinanceAccountType type, int from, int to) where T : FinanceBudgetFiguresDto
    {
        decimal Sum(IReadOnlyList<decimal> months) => months is null ? 0 : months.Skip(from - 1).Take(to - from + 1).Sum();
        (row.Original, row.Budget, row.Actual, row.Committed) = (Sum(figures.Originals.GetValueOrDefault(key)), Sum(figures.Budgets.GetValueOrDefault(key)), Sum(figures.Actuals.GetValueOrDefault(key)), Sum(figures.Committed.GetValueOrDefault(key)));
        row.Difference = type == FinanceAccountType.Income ? row.Actual - row.Budget : row.Budget - row.Actual;
        row.YearBudget = figures.Budgets.GetValueOrDefault(key)?.Sum() ?? 0;
        row.YearForecast = figures.Forecast is null ? null : figures.Forecasts.GetValueOrDefault(key)?.Sum() ?? 0;
        return row;
    }

    private static T Add<T>(T total, IEnumerable<FinanceBudgetFiguresDto> parts) where T : FinanceBudgetFiguresDto
    {
        foreach (var part in parts)
        {
            total.Original += part.Original; total.Budget += part.Budget; total.Actual += part.Actual; total.Committed += part.Committed; total.Difference += part.Difference; total.YearBudget += part.YearBudget;
            if (part.YearForecast is { } forecast) total.YearForecast = (total.YearForecast ?? 0) + forecast;
        }
        return total;
    }

    private static FinanceBudgetLinkDto Link(FinanceBudget budget) => budget is null ? null : new() { Id = budget.Id, Number = budget.Number, Name = budget.Name };

    private Task<FinanceOptionDto> Currency(Guid companyId) => db.FinanceCompanies.Where(item => item.Id == companyId)
        .Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync();
}
