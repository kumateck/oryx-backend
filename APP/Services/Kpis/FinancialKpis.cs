using APP.Services.FinanceLedger;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Reports.Kpis;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static DOMAIN.Entities.FinanceLedger.FinanceStatementGroup;
using static DOMAIN.Entities.Reports.Kpis.KpiBetter;
using static DOMAIN.Entities.Reports.Kpis.KpiUnit;

namespace APP.Services.Kpis;

/// <summary>
/// The financial ratios of one company, from posted entries only, so they agree with its profit and loss and balance sheet.
/// See docs/kpi-reports.md for every definition.
/// </summary>
public sealed class FinancialKpis(ApplicationDbContext db, FinanceOpenItems items)
{
    internal const string Revenues = "Revenue", Growth = "RevenueGrowth", GrossMargin = "GrossMargin", OperatingMargin = "OperatingMargin", Ebitda = "EbitdaMargin", NetMargin = "NetMargin",
        CostRatio = "OperatingCostRatio", QualityLosses = "QualityLosses", Roa = "ReturnOnAssets", Roe = "ReturnOnEquity", CurrentRatio = "CurrentRatio", QuickRatio = "QuickRatio", CashRatio = "CashRatio",
        WorkingCapital = "WorkingCapital", Dso = "DaysSales", Dio = "DaysInventory", Dpo = "DaysPayables", CashCycle = "CashCycle", AssetTurnover = "AssetTurnover", OverdueIn = "OverdueReceivables",
        OverdueOut = "OverduePayables", DebtToEquity = "DebtToEquity", NetDebt = "NetDebtToEbitda", InterestCover = "InterestCover";

    private const string Profit = "Profitability", Liquidity = "Liquidity", Efficiency = "Working capital and efficiency", Solvency = "Debt and solvency";
    private const string Ifrs = "IFRS 18 profit and loss categories", Practice = "Standard financial ratio";

    private static readonly KpiDefinition[] Definitions =
    [
        new(Revenues, Profit, "Revenue", Money, Higher, null, null, "Revenue of the period", Ifrs),
        new(Growth, Profit, "Revenue growth", Percent, Higher, "Change in revenue", "Revenue of the earlier period", "(Revenue − earlier revenue) ÷ earlier revenue", Practice),
        new(GrossMargin, Profit, "Gross profit margin", Percent, Higher, "Gross profit", "Revenue", "Gross profit ÷ revenue", Practice),
        new(OperatingMargin, Profit, "Operating profit margin", Percent, Higher, "Operating profit", "Revenue", "Operating profit ÷ revenue", Ifrs),
        new(Ebitda, Profit, "EBITDA margin", Percent, Higher, "Operating profit before depreciation", "Revenue", "(Operating profit + depreciation and amortisation) ÷ revenue", Practice),
        new(NetMargin, Profit, "Net profit margin", Percent, Higher, "Profit for the period", "Revenue", "Profit for the period ÷ revenue", Practice),
        new(CostRatio, Profit, "Operating cost ratio", Percent, Lower, "Operating expenses", "Revenue", "Operating expenses ÷ revenue", Practice),
        new(QualityLosses, Profit, "Quality losses", Percent, Lower, "Quality losses", "Cost of sales", "Quality losses ÷ cost of sales", "Cost of poor quality (part of it)"),
        new(Roa, Profit, "Return on assets, per year", Percent, Higher, "Profit, per year", "Average assets", "Profit × 365 ÷ days ÷ average assets", Practice),
        new(Roe, Profit, "Return on equity, per year", Percent, Higher, "Profit, per year", "Average equity", "Profit × 365 ÷ days ÷ average equity", Practice),
        new(CurrentRatio, Liquidity, "Current ratio", Times, Higher, "Current assets", "Current liabilities", "Current assets ÷ current liabilities", Practice),
        new(QuickRatio, Liquidity, "Quick ratio", Times, Higher, "Current assets without stock and prepaid costs", "Current liabilities", "(Current assets − stock − prepaid costs) ÷ current liabilities", Practice),
        new(CashRatio, Liquidity, "Cash ratio", Times, Higher, "Cash and bank", "Current liabilities", "Cash and bank ÷ current liabilities", Practice),
        new(WorkingCapital, Liquidity, "Working capital", Money, Neither, null, null, "Current assets − current liabilities", Practice),
        new(Dso, Efficiency, "Days sales outstanding", Days, Lower, "Average owed by customers", "Revenue", "Average owed by customers ÷ revenue × days", Practice),
        new(Dio, Efficiency, "Days inventory outstanding", Days, Lower, "Average stock", "Cost of sales", "Average stock ÷ cost of sales × days", Practice),
        new(Dpo, Efficiency, "Days payables outstanding", Days, Neither, "Average owed to suppliers", "Cost of sales", "Average owed to suppliers ÷ cost of sales × days", Practice),
        new(CashCycle, Efficiency, "Cash conversion cycle", Days, Lower, null, null, "Days sales + days inventory − days payables", Practice),
        new(AssetTurnover, Efficiency, "Asset turnover, per year", Times, Higher, "Revenue, per year", "Average assets", "Revenue × 365 ÷ days ÷ average assets", Practice),
        new(OverdueIn, Efficiency, "Overdue from customers", Percent, Lower, "Past its due date", "Open invoices", "Overdue invoices ÷ open invoices, on the last day", Practice),
        new(OverdueOut, Efficiency, "Overdue to suppliers", Percent, Lower, "Past its due date", "Open bills", "Overdue bills ÷ open bills, on the last day", Practice),
        new(DebtToEquity, Solvency, "Debt to equity", Times, Lower, "Loans, import finance and leases", "Equity", "Debt ÷ equity", Practice),
        new(NetDebt, Solvency, "Net debt to EBITDA, per year", Times, Lower, "Debt less cash and bank", "EBITDA, per year", "(Debt − cash and bank) ÷ (EBITDA × 365 ÷ days)", Practice),
        new(InterestCover, Solvency, "Interest cover", Times, Higher, "Operating profit", "Finance costs", "Operating profit ÷ finance costs", Practice),
    ];

    private static readonly FinanceAccountRole?[] Debt = [FinanceAccountRole.LoansAfterYear, FinanceAccountRole.LoansWithinYear, FinanceAccountRole.ImportFinance, FinanceAccountRole.AcceptedBills];

    /// <summary>The companies whose books this person may enter.</summary>
    internal Task<List<KpiChoiceDto>> Companies(Guid actor) => db.FinanceCompanies.AsNoTracking().Where(item => item.Members.Any(member => member.UserId == actor))
        .OrderBy(item => item.LegalName).Select(item => new KpiChoiceDto { Id = item.Id, Name = item.LegalName }).ToListAsync();

    public async Task<Result<KpiReportDto>> Get(Guid companyId, KpiQuery query, Guid actor)
    {
        var read = KpiPeriod.Read(query);
        if (read.IsFailure) return read.Error;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var (period, before) = read.Value;
        var company = await db.FinanceCompanies.AsNoTracking().Where(item => item.Id == companyId).Select(item => new { item.LegalName, item.Kind, item.LedgerCurrency.Symbol }).SingleAsync();
        var (now, then) = (await Books(companyId, period), await Books(companyId, before));
        var (figures, earlier) = (await Figures(companyId, period, now, actor), await Figures(companyId, before, then, actor));
        figures[Growth] = KpiFigure.Share(now.Revenue - then.Revenue, then.Revenue, missing: "There is no revenue in the earlier period.");

        var report = KpiSheet.Report(period, before, company.LegalName);
        report.Currency = company.Symbol;
        report.Groups = KpiSheet.Groups(Definitions, figures, earlier);
        report.Warnings.Add(FinanceStatements.Notice + ".");
        if (company.Kind == FinanceCompanyKind.Practice) report.Warnings.Add("This is a practice company. Its figures are not real.");
        if (now.Unplaced > 0) report.Warnings.Add($"{now.Unplaced} accounts with a balance have no place in the statements yet, so some ratios are incomplete. Give each account its place in the chart of accounts.");
        var open = await db.FinancePeriods.CountAsync(item => item.CompanyId == companyId && item.Status != FinancePeriodStatus.Closed && item.StartDate <= period.To && item.EndDate >= period.From);
        if (open > 0) report.Warnings.Add($"{open} {(open == 1 ? "month of this period is" : "months of this period are")} not closed yet, so the figures can still change.");
        report.Gaps.Add(new() { Name = "Operating cash flow and free cash flow", Standard = "IAS 7", Needs = "A cash flow statement. The ledger has none yet." });
        return report;
    }

    /// <summary>What the ledger says for one period, each amount above zero in its usual direction.</summary>
    private sealed class Totals
    {
        internal bool Any;
        internal int Unplaced;
        internal bool HasDepreciation, HasLosses;
        internal decimal Revenue, CostOfSales, Expenses, Operating, Result, Depreciation, Losses, FinanceCosts;
        internal decimal Assets, AssetsBefore, Equity, EquityBefore, Current, Owed, Quick, Cash, Debt;
        internal decimal Customers, CustomersBefore, Stock, StockBefore, Suppliers, SuppliersBefore;
    }

    private async Task<Totals> Books(Guid companyId, KpiPeriod period)
    {
        var (from, to) = (period.From, period.To);
        var lines = await db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= to)
            .GroupBy(line => line.AccountId).Select(group => new
            {
                Id = group.Key,
                Closing = group.Sum(line => line.Debit - line.Credit),
                Opening = group.Sum(line => line.Entry.Date < from ? line.Debit - line.Credit : 0),
                // Moving a finished year to retained earnings is no income or cost.
                Flow = group.Sum(line => line.Entry.Date >= from && line.Entry.Kind != FinanceEntryKind.YearTransfer ? line.Debit - line.Credit : 0),
            }).ToListAsync();
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId)
            .Select(item => new { item.Id, item.Type, item.Group, item.Role, item.Control, item.Stock, item.Register, item.Funding }).ToDictionaryAsync(item => item.Id);
        var banks = (await db.FinanceBankAccounts.AsNoTracking().Where(item => item.CompanyId == companyId).Select(item => item.LedgerAccountId).ToListAsync()).ToHashSet();
        var totals = new Totals
        {
            Any = lines.Count > 0, HasDepreciation = accounts.Values.Any(item => item.Role == FinanceAccountRole.DepreciationExpense), HasLosses = accounts.Values.Any(item => item.Role == FinanceAccountRole.QualityLoss),
        };
        foreach (var line in lines)
        {
            var account = accounts[line.Id];
            if (account.Type is FinanceAccountType.Income or FinanceAccountType.Expense)
            {
                FinanceStatementGroup? place = account.Group is { } group && FinanceStatementGroups.Fits(account.Type, group) ? group : null;
                if (place is null && line.Flow != 0) totals.Unplaced++;
                totals.Result -= line.Flow;
                // The profit and loss puts an account without a place into operating profit, so this does too.
                if (place is null or FinanceStatementGroup.Revenue or FinanceStatementGroup.CostOfSales or OtherOperatingIncome or OperatingExpenses) totals.Operating -= line.Flow;
                if (place == FinanceStatementGroup.Revenue) totals.Revenue -= line.Flow;
                if (place == FinanceStatementGroup.CostOfSales) totals.CostOfSales += line.Flow;
                if (place == OperatingExpenses) totals.Expenses += line.Flow;
                if (place == Financing && account.Type == FinanceAccountType.Expense) totals.FinanceCosts += line.Flow;
                if (account.Role == FinanceAccountRole.DepreciationExpense) totals.Depreciation += line.Flow;
                if (account.Role == FinanceAccountRole.QualityLoss) totals.Losses += line.Flow;
            }
            if (account.Type is FinanceAccountType.Asset)
            {
                totals.Assets += line.Closing;
                totals.AssetsBefore += line.Opening;
                if (account.Group == CurrentAssets)
                {
                    totals.Current += line.Closing;
                    if (account.Stock is null && account.Register != FinanceAccountRole.PrepaidCosts) totals.Quick += line.Closing;
                }
                else if (account.Group is null && line.Closing != 0) totals.Unplaced++;
            }
            if (account.Type is FinanceAccountType.Liability)
            {
                // What is left of the assets after the debts, so it includes the profit not moved to equity yet.
                totals.Equity += line.Closing;
                totals.EquityBefore += line.Opening;
                if (account.Group == CurrentLiabilities) totals.Owed -= line.Closing;
                else if (account.Group is null && line.Closing != 0) totals.Unplaced++;
                if (Debt.Contains(account.Funding) || account.Role == FinanceAccountRole.LeaseLiabilities) totals.Debt -= line.Closing;
            }
            if (banks.Contains(line.Id) || account.Role is FinanceAccountRole.Bank or FinanceAccountRole.PettyCash or FinanceAccountRole.MoneyBetweenAccounts) totals.Cash += line.Closing;
            if (account.Control == FinanceAccountRole.Customers) { totals.Customers += line.Closing; totals.CustomersBefore += line.Opening; }
            if (account.Control == FinanceAccountRole.Suppliers) { totals.Suppliers -= line.Closing; totals.SuppliersBefore -= line.Opening; }
            if (account.Stock is not null) { totals.Stock += line.Closing; totals.StockBefore += line.Opening; }
        }
        totals.Equity += totals.Assets;
        totals.EquityBefore += totals.AssetsBefore;
        return totals;
    }

    private async Task<Dictionary<string, KpiFigure>> Figures(Guid companyId, KpiPeriod period, Totals books, Guid actor)
    {
        const string noSales = "There is no revenue in this period.", noCost = "There is no cost of sales in this period.", noOwed = "There are no current liabilities.", noEquity = "Equity is zero or below.";
        if (!books.Any) return Definitions.ToDictionary(item => item.Code, _ => KpiFigure.None("Nothing is posted up to the end of this period."));
        var yearly = 365m / period.Days;
        decimal Average(decimal before, decimal after) => (before + after) / 2;
        KpiFigure InDays(decimal before, decimal after, decimal flow, string missing) => KpiFigure.Ratio(Average(before, after), flow, period.Days, 1, missing: missing);
        var (dso, dio, dpo) = (InDays(books.CustomersBefore, books.Customers, books.Revenue, noSales), InDays(books.StockBefore, books.Stock, books.CostOfSales, noCost), InDays(books.SuppliersBefore, books.Suppliers, books.CostOfSales, noCost));
        var ebitda = books.Operating + books.Depreciation;
        const string noDepreciation = "No account has the use Depreciation, so EBITDA cannot be worked out.";
        return new()
        {
            [Revenues] = KpiFigure.Of(books.Revenue),
            [GrossMargin] = KpiFigure.Share(books.Revenue - books.CostOfSales, books.Revenue, missing: noSales),
            [OperatingMargin] = KpiFigure.Share(books.Operating, books.Revenue, missing: noSales),
            [Ebitda] = books.HasDepreciation ? KpiFigure.Share(ebitda, books.Revenue, missing: noSales) : KpiFigure.None(noDepreciation),
            [NetMargin] = KpiFigure.Share(books.Result, books.Revenue, missing: noSales),
            [CostRatio] = KpiFigure.Share(books.Expenses, books.Revenue, missing: noSales),
            [QualityLosses] = books.HasLosses ? KpiFigure.Share(books.Losses, books.CostOfSales, "Only what is posted as a quality loss. Rework, testing and complaints are not in it.", noCost) : KpiFigure.None("No account has the use Quality loss."),
            [Roa] = KpiFigure.Share(books.Result * yearly, Average(books.AssetsBefore, books.Assets), missing: "There are no assets."),
            [Roe] = KpiFigure.Share(books.Result * yearly, Average(books.EquityBefore, books.Equity), missing: noEquity),
            [CurrentRatio] = KpiFigure.Ratio(books.Current, books.Owed, missing: noOwed),
            [QuickRatio] = KpiFigure.Ratio(books.Quick, books.Owed, missing: noOwed),
            [CashRatio] = KpiFigure.Ratio(books.Cash, books.Owed, missing: noOwed),
            [WorkingCapital] = KpiFigure.Of(books.Current - books.Owed),
            [Dso] = dso, [Dio] = dio, [Dpo] = dpo,
            [CashCycle] = dso.Value is { } sales && dio.Value is { } stock && dpo.Value is { } payables ? KpiFigure.Of(sales + stock - payables) : KpiFigure.None(dso.Missing ?? dio.Missing ?? dpo.Missing),
            [AssetTurnover] = KpiFigure.Ratio(books.Revenue * yearly, Average(books.AssetsBefore, books.Assets), missing: "There are no assets."),
            [OverdueIn] = await Overdue(companyId, FinanceItemArea.Customers, period, actor),
            [OverdueOut] = await Overdue(companyId, FinanceItemArea.Suppliers, period, actor),
            [DebtToEquity] = KpiFigure.Ratio(books.Debt, books.Equity, missing: noEquity),
            [NetDebt] = books.HasDepreciation ? KpiFigure.Ratio(books.Debt - books.Cash, ebitda * yearly, missing: "EBITDA is zero or below.") : KpiFigure.None(noDepreciation),
            [InterestCover] = KpiFigure.Ratio(books.Operating, books.FinanceCosts, missing: "There are no finance costs in this period."),
        };
    }

    private async Task<KpiFigure> Overdue(Guid companyId, FinanceItemArea area, KpiPeriod period, Guid actor)
    {
        var ageing = await items.Ageing(companyId, area, period.AsOf, actor);
        if (ageing.IsFailure) return KpiFigure.None(ageing.Error.Description);
        var total = ageing.Value.Total;
        var (late, note) = (Math.Abs(total.Days1To30 + total.Days31To60 + total.Days61To90 + total.Over90), total.Unmatched == 0 ? null : "Money and credits not matched to a document yet are left out.");
        return KpiFigure.Share(late, late + Math.Abs(total.NotDue), note, "Nothing is open.");
    }
}
