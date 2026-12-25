using System.Data;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static DOMAIN.Entities.FinanceLedger.FinanceStatementGroup;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The profit and loss, the balance sheet, a copy to take out, and the lines behind one account. It reads posted entries
/// only, so the figures always agree with the trial balance. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceStatements(ApplicationDbContext db)
{
    public const string Notice = "Preview, not official books";
    private const string NoPlace = "Not placed yet";
    private static readonly Error WrongDates =
        Error.Validation("FinanceLedger.StatementDates", "Choose a first day that is not after the last day. A comparison needs its days in the same way.");

    public async Task<Result<FinanceStatementDto>> ProfitAndLoss(Guid companyId, DateOnly from, DateOnly to, DateOnly? compareFrom, DateOnly? compareTo, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (from > to || compareFrom is null != compareTo is null || compareFrom > compareTo) return WrongDates;
        var compared = compareFrom is not null;
        var (thenFrom, thenTo) = (compareFrom ?? from, compareTo ?? to);
        var totals = await Lines(companyId).Where(line => !line.Moved && (line.Type == FinanceAccountType.Income || line.Type == FinanceAccountType.Expense))
            .Where(line => line.Date >= from && line.Date <= to || line.Date >= thenFrom && line.Date <= thenTo)
            .GroupBy(line => new { line.AccountId, line.Number, line.Name, line.Type, line.Group }).Select(group => new
            {
                group.Key,
                Now = group.Sum(line => line.Date >= from && line.Date <= to ? line.Credit - line.Debit : 0),
                Then = group.Sum(line => line.Date >= thenFrom && line.Date <= thenTo ? line.Credit - line.Debit : 0),
            }).ToListAsync();
        var figures = totals.Select(item => new Figure(item.Key.AccountId, item.Key.Number, item.Key.Name, item.Key.Type, item.Key.Group, new(item.Now, item.Then))).ToList();

        var sheet = new Sheet(compared);
        var result = sheet.Section("Revenue", figures.Where(item => item.Place == Revenue)) + sheet.Section("Cost of sales", figures.Where(item => item.Place == CostOfSales));
        sheet.Result("Gross profit", result);
        result += sheet.Section("Other operating income", figures.Where(item => item.Place == OtherOperatingIncome));
        result += sheet.Section("Operating expenses", figures.Where(item => item.Place == OperatingExpenses));
        result += sheet.Section(NoPlace, figures.Where(item => item.Place is null));
        sheet.Result("Operating profit", result);
        result += sheet.Section("Investing", figures.Where(item => item.Place == Investing));
        sheet.Result("Profit before financing and income tax", result);
        result += sheet.Section("Financing", figures.Where(item => item.Place == Financing));
        sheet.Result("Profit before income tax", result);
        result += sheet.Section("Income tax", figures.Where(item => item.Place == IncomeTax));
        sheet.Result("Profit for the period", result);
        return new FinanceStatementDto
        {
            Kind = FinanceStatementKind.ProfitAndLoss, From = from, To = to, CompareFrom = compareFrom, CompareTo = compareTo,
            Currency = await Currency(companyId), Rows = sheet.Rows, UngroupedAccounts = sheet.Ungrouped,
        };
    }

    public async Task<Result<FinanceStatementDto>> BalanceSheet(Guid companyId, DateOnly asOf, DateOnly? compareAsOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var then = compareAsOf ?? asOf;
        var years = (await db.FinancePeriods.AsNoTracking().Where(item => item.CompanyId == companyId).GroupBy(item => item.Year)
            .Select(year => year.Min(item => item.StartDate)).ToListAsync()).Order().ToList();
        DateOnly YearStart(DateOnly day) => years.LastOrDefault(start => start <= day, years[0]);
        var (yearStart, thenYearStart) = (YearStart(asOf), YearStart(then));
        var totals = await Lines(companyId).Where(line => line.Date <= asOf || line.Date <= then)
            .GroupBy(line => new { line.AccountId, line.Number, line.Name, line.Type, line.Group }).Select(group => new
            {
                group.Key,
                Now = group.Sum(line => line.Date <= asOf ? line.Credit - line.Debit : 0),
                Then = group.Sum(line => line.Date <= then ? line.Credit - line.Debit : 0),
                YearNow = group.Sum(line => !line.Moved && line.Date >= yearStart && line.Date <= asOf ? line.Credit - line.Debit : 0),
                YearThen = group.Sum(line => !line.Moved && line.Date >= thenYearStart && line.Date <= then ? line.Credit - line.Debit : 0),
            }).ToListAsync();
        // Assets are shown as debit less credit, everything else as credit less debit.
        var figures = totals.Where(item => item.Key.Type is not (FinanceAccountType.Income or FinanceAccountType.Expense)).Select(item => new Figure(item.Key.AccountId, item.Key.Number, item.Key.Name,
            item.Key.Type, item.Key.Group, item.Key.Type == FinanceAccountType.Asset ? new(-item.Now, -item.Then) : new(item.Now, item.Then))).ToList();
        var results = totals.Where(item => item.Key.Type is FinanceAccountType.Income or FinanceAccountType.Expense).ToList();
        var year = new Pair(results.Sum(item => item.YearNow), results.Sum(item => item.YearThen));
        var earlier = new Pair(results.Sum(item => item.Now) - year.Now, results.Sum(item => item.Then) - year.Then);

        var sheet = new Sheet(compareAsOf is not null);
        Pair Of(FinanceAccountType type, FinanceStatementGroup? place, string name) => sheet.Section(name, figures.Where(item => item.Type == type && item.Place == place));
        sheet.Result("Total assets", Of(FinanceAccountType.Asset, NonCurrentAssets, "Non-current assets") + Of(FinanceAccountType.Asset, CurrentAssets, "Current assets")
            + Of(FinanceAccountType.Asset, null, "Assets not placed yet"));
        var equity = sheet.Section("Equity", figures.Where(item => item.Type == FinanceAccountType.Equity),
            ("Profit for the year to date", year), ("Profit of earlier years, not yet moved to retained earnings", earlier));
        var liabilities = Of(FinanceAccountType.Liability, NonCurrentLiabilities, "Non-current liabilities") + Of(FinanceAccountType.Liability, CurrentLiabilities, "Current liabilities")
            + Of(FinanceAccountType.Liability, null, "Liabilities not placed yet");
        sheet.Result("Total liabilities", liabilities);
        sheet.Result("Total equity and liabilities", equity + liabilities);
        return new FinanceStatementDto
        {
            Kind = FinanceStatementKind.BalanceSheet, To = asOf, CompareTo = compareAsOf, Currency = await Currency(companyId), Rows = sheet.Rows, UngroupedAccounts = sheet.Ungrouped,
        };
    }

    /// <summary>One statement with the company, the person and the notice that belong on every copy.</summary>
    public async Task<Result<FinanceStatementExportDto>> Export(Guid companyId, FinanceStatementKind kind, DateOnly? from, DateOnly to, DateOnly? compareFrom, DateOnly? compareTo, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var copy = new FinanceStatementExportDto
        {
            Notice = Notice, ExportedAt = DateTime.UtcNow, Company = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LegalName).SingleAsync(),
            ExportedBy = await db.Users.Where(user => user.Id == actor).Select(user => user.FirstName + " " + user.LastName).SingleAsync(),
        };
        if (kind == FinanceStatementKind.TrialBalance)
        {
            var balance = await new FinanceLedgerService(db).TrialBalance(companyId, to, actor);
            if (balance.IsFailure) return balance.Error;
            copy.TrialBalance = balance.Value;
            return copy;
        }
        if (!Enum.IsDefined(kind)) return Error.Validation("FinanceLedger.StatementKind", "Choose a statement from the list.");
        if (kind == FinanceStatementKind.ProfitAndLoss && from is null) return WrongDates;
        var statement = kind == FinanceStatementKind.ProfitAndLoss
            ? await ProfitAndLoss(companyId, from!.Value, to, compareFrom, compareTo, actor) : await BalanceSheet(companyId, to, compareTo, actor);
        if (statement.IsFailure) return statement.Error;
        copy.Statement = statement.Value;
        return copy;
    }

    /// <summary>The posted lines of one account, oldest first, each with the balance it left behind.</summary>
    public async Task<Result<FinanceAccountMovementsDto>> Movements(Guid companyId, Guid accountId, DateOnly? from, DateOnly to, int page, int pageSize, Guid actor, Guid? costCentreId = null, bool withoutCostCentre = false, bool withoutYearTransfer = false)
    {
        // One snapshot for the totals and the page, so an entry posted in between cannot make them disagree.
        await using var snapshot = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (from > to) return WrongDates;
        var account = await db.FinanceAccounts.AsNoTracking().Where(item => item.Id == accountId && item.CompanyId == companyId).Select(FinanceLedgerSetupService.AccountRow).FirstOrDefaultAsync();
        if (account is null) return FinanceLedgerSetupService.NoAccount;
        var posted = db.FinanceEntryLines.AsNoTracking().Where(line => line.AccountId == accountId && line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted);
        if (costCentreId is not null || withoutCostCentre) posted = posted.Where(line => line.CostCentreId == costCentreId);
        if (withoutYearTransfer) posted = posted.Where(line => line.Entry.Kind != FinanceEntryKind.YearTransfer);
        var opening = from is { } first ? await posted.Where(line => line.Entry.Date < first).SumAsync(line => line.Debit - line.Credit) : 0;
        var shown = posted.Where(line => line.Entry.Date <= to && (from == null || line.Entry.Date >= from));
        var (debit, credit, count) = (await shown.SumAsync(line => line.Debit), await shown.SumAsync(line => line.Credit), await shown.CountAsync());

        (page, pageSize) = (Math.Max(1, page), Math.Clamp(pageSize, 1, 100));
        var skipped = (int)Math.Min((page - 1L) * pageSize, count);
        var ordered = shown.OrderBy(line => line.Entry.Date).ThenBy(line => line.Entry.Number).ThenBy(line => line.Order);
        var balance = opening + (skipped == 0 ? 0 : await ordered.Take(skipped).SumAsync(line => line.Debit - line.Credit));
        var data = await ordered.Skip(skipped).Take(pageSize).Select(line => new FinanceAccountMovementDto
        {
            Id = line.Id, EntryId = line.EntryId, EntryNumber = line.Entry.Number!.Value, Date = line.Entry.Date, Reason = line.Entry.Reason, Note = line.Note,
            SourceType = line.Entry.Event == null ? null : line.Entry.Event.Type, SourceReference = line.Entry.Event == null ? null : line.Entry.Event.Reference,
            Debit = line.Debit, Credit = line.Credit,
        }).ToListAsync();
        foreach (var line in data) line.Balance = balance += line.Debit - line.Credit;
        return new FinanceAccountMovementsDto
        {
            Account = account, Currency = await Currency(companyId), Opening = opening, Debit = debit, Credit = credit, Closing = opening + debit - credit,
            Data = data, PageIndex = page, PageCount = (int)Math.Ceiling(count / (double)pageSize), TotalRecordCount = count,
        };
    }

    private Task<FinanceOptionDto> Currency(Guid companyId) => db.FinanceCompanies.Where(item => item.Id == companyId)
        .Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync();

    private IQueryable<PostedLine> Lines(Guid companyId) => db.FinanceEntryLines.AsNoTracking()
        .Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted).Select(line => new PostedLine
        {
            AccountId = line.AccountId, Number = line.Account.Number, Name = line.Account.Name, Type = line.Account.Type, Group = line.Account.Group,
            Date = line.Entry.Date, Moved = line.Entry.Kind == FinanceEntryKind.YearTransfer, Debit = line.Debit, Credit = line.Credit,
        });

    private sealed class PostedLine
    {
        public Guid AccountId { get; init; }
        public string Number { get; init; }
        public string Name { get; init; }
        public FinanceAccountType Type { get; init; }
        public FinanceStatementGroup? Group { get; init; }
        public DateOnly Date { get; init; }
        /// <summary>Part of the entry that moved a finished year to retained earnings, so no income or cost of the new one.</summary>
        public bool Moved { get; init; }
        public decimal Debit { get; init; }
        public decimal Credit { get; init; }
    }

    /// <summary>A figure and its comparison.</summary>
    private readonly record struct Pair(decimal Now, decimal Then)
    {
        public bool Empty => Now == 0 && Then == 0;
        public static Pair operator +(Pair left, Pair right) => new(left.Now + right.Now, left.Then + right.Then);
    }

    private sealed record Figure(Guid AccountId, string Number, string Name, FinanceAccountType Type, FinanceStatementGroup? Group, Pair Amount)
    {
        /// <summary>A place that does not fit the type counts as none, so no account can drop out of a statement.</summary>
        public FinanceStatementGroup? Place => Type == FinanceAccountType.Equity ? Equity : Group is { } group && FinanceStatementGroups.Fits(Type, group) ? group : null;
    }

    /// <summary>Writes the rows from top to bottom. A part without rows leaves nothing behind; a result always shows.</summary>
    private sealed class Sheet(bool compared)
    {
        public List<FinanceStatementRowDto> Rows { get; } = [];
        public int Ungrouped { get; private set; }

        public Pair Section(string name, IEnumerable<Figure> figures, params (string Label, Pair Amount)[] extra)
        {
            var accounts = figures.Where(item => !item.Amount.Empty).OrderBy(item => item.Number, StringComparer.Ordinal).ToList();
            var others = extra.Where(item => !item.Amount.Empty).ToList();
            if (accounts.Count + others.Count == 0) return default;
            Rows.Add(new() { Kind = FinanceStatementRowKind.Heading, Label = name });
            foreach (var item in accounts) Add(FinanceStatementRowKind.Account, item.Name, item.Amount, item);
            foreach (var (label, amount) in others) Add(FinanceStatementRowKind.Account, label, amount);
            Ungrouped += accounts.Count(item => item.Place is null);
            var total = accounts.Select(item => item.Amount).Concat(others.Select(item => item.Amount)).Aggregate(default(Pair), (sum, amount) => sum + amount);
            Add(FinanceStatementRowKind.Total, $"Total {char.ToLowerInvariant(name[0])}{name[1..]}", total);
            return total;
        }

        public void Result(string label, Pair amount) => Add(FinanceStatementRowKind.Calculated, label, amount);

        private void Add(FinanceStatementRowKind kind, string label, Pair amount, Figure account = null) => Rows.Add(new()
        {
            Kind = kind, Label = label, AccountId = account?.AccountId, Number = account?.Number, Amount = amount.Now, Comparison = compared ? amount.Then : null,
        });
    }
}
