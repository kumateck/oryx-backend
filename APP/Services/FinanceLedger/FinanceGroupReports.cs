using System.Data;
using System.Text.Json;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static DOMAIN.Entities.FinanceLedger.FinanceStatementGroup;
using Place = APP.Services.FinanceLedger.FinanceGroupCombining.Place;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The combined statements of a group, the versions that were published, and a copy to take out. Whatever a person asks for
/// goes through <see cref="ForReader"/>, which leaves out everything of a company that person may not open.
/// </summary>
public sealed class FinanceGroupReports(ApplicationDbContext db, FinanceLedgerService ledger)
{
    private static readonly Error NoReport = Error.NotFound("FinanceLedger.GroupReport", "This version of the combined statements was not found.");
    private const string Several = "Companies you cannot open";

    /// <summary>The combined statements worked out now.</summary>
    public async Task<Result<FinanceGroupReportDto>> Statements(Guid groupId, DateOnly from, DateOnly to, Guid actor)
    {
        await using var snapshot = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        var whole = await Whole(groupId, from, to);
        return whole.IsFailure ? whole.Error : ForReader(whole.Value, await FinanceGroupAccess.Companies(db, actor));
    }

    /// <summary>Everything, for ORYX itself. Never hand this to a person.</summary>
    private async Task<Result<FinanceGroupReportDto>> Whole(Guid groupId, DateOnly from, DateOnly to)
    {
        if (from > to || from.Year < 2000 || to.Year > 2100 || to > from.AddYears(2)) return Error.Validation("FinanceLedger.StatementDates", "Choose a first day that is not after the last day, at most two years apart.");
        var group = await db.FinanceGroups.AsNoTracking().Include(item => item.Currency).SingleAsync(item => item.Id == groupId);
        var start = await db.FinanceOwnershipChanges.Where(item => item.GroupId == groupId && item.CompanyId == group.ParentCompanyId).MinAsync(item => item.Date);
        if (to < start) return Error.Validation("FinanceLedger.StatementDates", $"The group starts on {start:d MMMM yyyy}.");
        var figures = new FinanceGroupCombining(db, ledger, group, from, to);
        await figures.Work();
        var report = new FinanceGroupReportDto
        {
            GroupId = groupId, Group = group.Name, Currency = FinanceGroupAccess.Option(group.Currency), From = from, To = to, CalculatedAt = DateTime.UtcNow, Problems = figures.Problems,
            Columns = figures.Columns.Select(item => new FinanceGroupColumnDto { CompanyId = item.Company.Id, Name = item.Company.LegalName, Share = item.Share, Currency = FinanceGroupAccess.Option(item.Company.LedgerCurrency), ClosingRate = item.ClosingRate }).ToList(),
            CanPublish = figures.Problems.All(item => item.Effect == FinanceGroupProblemEffect.Attention),
        };
        if (figures.Problems.Any(item => item.Effect == FinanceGroupProblemEffect.StopsFigures)) return report;
        report.Adjustments = figures.Adjustments.Select(item => new FinanceGroupAdjustmentDto
        {
            Kind = item.Kind, Label = item.Label, CompanyId = item.Company, OtherCompanyId = item.Other,
            Lines = item.Lines.Where(line => line.Value != 0).Select(line => Line(line.Key, line.Value)).OrderBy(line => line.Number is null).ThenBy(line => line.Number, StringComparer.Ordinal).ThenBy(line => line.Line).ToList(),
        }).ToList();
        var sheet = new Sheet(figures);
        (report.ProfitAndLoss, report.BalanceSheet) = (sheet.ProfitAndLoss(), sheet.BalanceSheet());
        return report;

        FinanceGroupAdjustmentLineDto Line(Place place, decimal amount) => new()
        {
            GroupAccountId = place.Account, Line = place.Line, Amount = amount, Number = place.Account is { } id ? figures.Accounts[id].Number : null,
            Label = place.Account is { } account ? figures.Accounts[account].Name : FinanceGroupAccounts.Label(place.Line!.Value),
        };
    }

    // ---- What a reader may see ----

    /// <summary>
    /// Takes out what belongs to companies the reader may not open: their columns become one sum, their accounts go, and what an
    /// adjustment or a problem says about them goes. The group figures stay as they are.
    /// </summary>
    internal static FinanceGroupReportDto ForReader(FinanceGroupReportDto whole, HashSet<Guid> open)
    {
        bool Hidden(Guid? company) => company is { } id && !open.Contains(id);
        Guid? Shown(Guid? company) => Hidden(company) ? null : company;
        var hidden = whole.Columns.Select((column, index) => (column, index)).Where(item => Hidden(item.column.CompanyId)).Select(item => item.index).ToHashSet();
        List<FinanceGroupRowDto> Rows(List<FinanceGroupRowDto> rows) => rows.Select(row => new FinanceGroupRowDto
        {
            Kind = row.Kind, Label = row.Label, GroupAccountId = row.GroupAccountId, Line = row.Line, Number = row.Number, Adjustments = row.Adjustments, Amount = row.Amount,
            Companies = row.Companies.Count == 0 || hidden.Count == 0 ? row.Companies : [.. row.Companies.Where((_, index) => !hidden.Contains(index)), row.Companies.Where((_, index) => hidden.Contains(index)).Sum()],
            Details = row.Details.Where(detail => open.Contains(detail.CompanyId)).ToList(),
        }).ToList();
        var columns = whole.Columns.Where((_, index) => !hidden.Contains(index)).ToList();
        if (hidden.Count > 0) columns.Add(new() { Name = hidden.Count == 1 ? FinanceGroupAccess.Hidden : Several });
        var adjustments = whole.Adjustments.Where(item => !Hidden(item.CompanyId) && !Hidden(item.OtherCompanyId)).ToList();
        // Those that concern a hidden company are added up by kind, so no single dealing or price can be read from them.
        adjustments.AddRange(whole.Adjustments.Where(item => Hidden(item.CompanyId) || Hidden(item.OtherCompanyId)).GroupBy(item => item.Kind).Select(kind => new FinanceGroupAdjustmentDto
        {
            Kind = kind.Key, Label = "With companies you cannot open",
            Lines = kind.SelectMany(item => item.Lines).GroupBy(line => (line.GroupAccountId, line.Line, line.Number, line.Label)).Select(line => new FinanceGroupAdjustmentLineDto
            {
                GroupAccountId = line.Key.GroupAccountId, Line = line.Key.Line, Number = line.Key.Number, Label = line.Key.Label, Amount = line.Sum(item => item.Amount),
            }).Where(line => line.Amount != 0).ToList(),
        }));
        return new FinanceGroupReportDto
        {
            GroupId = whole.GroupId, Group = whole.Group, Currency = whole.Currency, From = whole.From, To = whole.To, CalculatedAt = whole.CalculatedAt, CanPublish = whole.CanPublish,
            Columns = columns, ProfitAndLoss = Rows(whole.ProfitAndLoss), BalanceSheet = Rows(whole.BalanceSheet), Adjustments = adjustments.OrderBy(item => item.Kind).ToList(),
            Problems = whole.Problems.Select(item => !Hidden(item.CompanyId) && !Hidden(item.OtherCompanyId) ? item : new FinanceGroupProblemDto
            {
                Code = item.Code, Effect = item.Effect, CompanyId = Shown(item.CompanyId), OtherCompanyId = Shown(item.OtherCompanyId), Detail = Unnamed(item.Code),
            }).DistinctBy(item => (item.Code, item.CompanyId, item.OtherCompanyId, item.Detail)).ToList(),
        };
    }

    private static string Unnamed(FinanceGroupProblemCode code) => (code switch
    {
        FinanceGroupProblemCode.AccountWithoutMatch => "An account has no group account yet", FinanceGroupProblemCode.InvestmentDiffers => "The shares in group companies differ from the recorded purchases",
        FinanceGroupProblemCode.DealingWaiting => "A dealing is not accepted by both companies yet", FinanceGroupProblemCode.BooksEndEarlier => "The books end before the last day",
        FinanceGroupProblemCode.EntriesWaiting => "Entries wait for approval", FinanceGroupProblemCode.FactsWaiting => "Facts are not posted yet", FinanceGroupProblemCode.AgreementDiffers => "What two companies owe each other differs",
        _ => "Something is missing",
    }) + ". It concerns a company you cannot open, so ask a person of that company.";

    // ---- The rows ----

    /// <summary>Writes the statements. Inside, debits are above zero; a row shows income, equity and debts as credits less debits.</summary>
    private sealed class Sheet(FinanceGroupCombining figures)
    {
        private readonly Dictionary<Place, decimal> adjusted = figures.Adjustments.SelectMany(item => item.Lines).GroupBy(line => line.Key).ToDictionary(group => group.Key, group => group.Sum(line => line.Value));
        private List<FinanceGroupRowDto> rows = [];

        private sealed record Figures(List<decimal> Companies, decimal Adjustments)
        {
            public decimal Amount => Companies.Sum() + Adjustments;
            public bool Empty => Adjustments == 0 && Companies.All(item => item == 0);
            public static Figures operator +(Figures left, Figures right) => new(left.Companies.Zip(right.Companies, (one, two) => one + two).ToList(), left.Adjustments + right.Adjustments);
        }

        private Figures None => new(figures.Columns.Select(_ => 0m).ToList(), 0);
        private Figures Of(Place place, int sign) => new(figures.Columns.Select(item => sign * item.Amounts.GetValueOrDefault(place)).ToList(), sign * adjusted.GetValueOrDefault(place));
        private IEnumerable<Place> Places => figures.Columns.SelectMany(item => item.Amounts.Keys).Concat(adjusted.Keys).Distinct();
        private Figures Profit() => Places.Where(figures.InProfit).Select(place => Of(place, -1)).Aggregate(None, (sum, item) => sum + item);

        private void Add(FinanceStatementRowKind kind, string label, Figures given, Place place = default, int sign = 1) => rows.Add(new()
        {
            Kind = kind, Label = label, GroupAccountId = place.Account, Line = place.Line, Number = place.Account is { } id ? figures.Accounts[id].Number : null,
            Companies = given.Companies, Adjustments = given.Adjustments, Amount = given.Amount,
            Details = figures.Columns.SelectMany(item => item.Details.GetValueOrDefault(place, []).Select(detail => new FinanceGroupDetailDto
            {
                CompanyId = item.Company.Id, AccountId = detail.AccountId, Number = detail.Number, Name = detail.Name, Ledger = sign * detail.Ledger, Amount = sign * detail.Amount, From = detail.From, To = detail.To,
            })).ToList(),
        });

        private Figures Section(string name, FinanceStatementGroup part, int sign, params FinanceGroupLine[] own)
        {
            var places = Places.Where(place => place.Account is { } id && figures.Accounts[id].Place == part).OrderBy(place => figures.Accounts[place.Account!.Value].Number, StringComparer.Ordinal)
                .Concat(own.Select(line => (Place)line)).Select(place => (Place: place, Figures: Of(place, sign))).Where(item => !item.Figures.Empty).ToList();
            return Block(name, places.Select(item => (item.Place.Account is { } id ? figures.Accounts[id].Name : FinanceGroupAccounts.Label(item.Place.Line!.Value), item.Figures, item.Place)).ToList(), sign);
        }

        private Figures Block(string name, List<(string Label, Figures Figures, Place Place)> items, int sign)
        {
            if (items.Count == 0) return None;
            rows.Add(new() { Kind = FinanceStatementRowKind.Heading, Label = name });
            foreach (var (label, given, place) in items) Add(FinanceStatementRowKind.Account, label, given, place, sign);
            var total = items.Aggregate(None, (sum, item) => sum + item.Figures);
            Add(FinanceStatementRowKind.Total, $"Total {char.ToLowerInvariant(name[0])}{name[1..]}", total);
            return total;
        }

        private void Result(string label, Figures given) => Add(FinanceStatementRowKind.Calculated, label, given);

        public List<FinanceGroupRowDto> ProfitAndLoss()
        {
            rows = [];
            var result = Section("Revenue", Revenue, -1) + Section("Cost of sales", CostOfSales, -1);
            Result("Gross profit", result);
            result += Section("Other operating income", OtherOperatingIncome, -1, FinanceGroupLine.ExchangeBetweenCompanies, FinanceGroupLine.BargainPurchase);
            result += Section("Operating expenses", OperatingExpenses, -1);
            Result("Operating profit", result);
            result += Section("Investing", Investing, -1);
            Result("Profit before financing and income tax", result);
            result += Section("Financing", Financing, -1);
            Result("Profit before income tax", result);
            result += Section("Income tax", IncomeTax, -1);
            Result("Profit for the period", result);
            var outside = Of(FinanceGroupLine.OutsideShareOfProfit, 1);
            if (!outside.Empty)
                Block("Who the profit belongs to", [("Owners of the parent", result + Of(FinanceGroupLine.OutsideShareOfProfit, -1), default), ("Outside owners", outside, FinanceGroupLine.OutsideShareOfProfit)], 1);
            return rows;
        }

        public List<FinanceGroupRowDto> BalanceSheet()
        {
            rows = [];
            Result("Total assets", Section("Non-current assets", NonCurrentAssets, 1, FinanceGroupLine.Goodwill) + Section("Current assets", CurrentAssets, 1));
            var owners = Places.Where(place => place.Account is { } id && figures.Accounts[id].Place == Equity).OrderBy(place => figures.Accounts[place.Account!.Value].Number, StringComparer.Ordinal)
                .Select(place => (figures.Accounts[place.Account!.Value].Name, Of(place, -1), place)).ToList();
            owners.Add(("Profit for the period", Profit() + Of(FinanceGroupLine.OutsideShareOfProfit, -1), default));
            foreach (var line in new[] { FinanceGroupLine.EarlierResults, FinanceGroupLine.OwnershipChanges, FinanceGroupLine.TranslationReserve }) owners.Add((FinanceGroupAccounts.Label(line), Of(line, -1), line));
            var equity = Block("Equity of the owners of the parent", owners.Where(item => !item.Item2.Empty).ToList(), -1);
            var outside = Of(FinanceGroupLine.OutsideOwners, -1);
            if (!outside.Empty) Add(FinanceStatementRowKind.Account, FinanceGroupAccounts.Label(FinanceGroupLine.OutsideOwners), outside, FinanceGroupLine.OutsideOwners, -1);
            equity += outside;
            Result("Total equity", equity);
            var debts = Section("Non-current liabilities", NonCurrentLiabilities, -1) + Section("Current liabilities", CurrentLiabilities, -1);
            Result("Total liabilities", debts);
            Result("Total equity and liabilities", equity + debts);
            return rows;
        }
    }

    // ---- Versions ----

    public async Task<Result<List<FinanceGroupReportSummaryDto>>> List(Guid groupId, Guid actor)
    {
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        return await db.FinanceGroupReports.AsNoTracking().Where(item => item.GroupId == groupId).OrderByDescending(item => item.To).ThenByDescending(item => item.From).ThenByDescending(item => item.Version).Take(200)
            .Select(item => new FinanceGroupReportSummaryDto
            {
                Id = item.Id, From = item.From, To = item.To, Version = item.Version, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason,
            }).ToListAsync();
    }

    /// <summary>A saved version as it was, less what this reader may not open today.</summary>
    public async Task<Result<FinanceGroupReportDto>> Get(Guid groupId, Guid id, Guid actor)
    {
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        var content = await db.FinanceGroupReports.AsNoTracking().Where(item => item.Id == id && item.GroupId == groupId).Select(item => item.Content).FirstOrDefaultAsync();
        return content is null ? NoReport : ForReader(Read(content), await FinanceGroupAccess.Companies(db, actor));
    }

    private static FinanceGroupReportDto Read(string content) => JsonSerializer.Deserialize<FinanceGroupReportDto>(content, JsonSerializerOptions.Web);

    /// <summary>Saves the figures of now as the next version for these days. It is published when another person agrees.</summary>
    public Task<Result<Guid>> Prepare(Guid groupId, PrepareFinanceGroupReportRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, PermissionKeys.CanPrepareFinanceGroupReport, actor, groupId, async () =>
        {
            await Still(groupId);
            var whole = await Whole(groupId, request.From, request.To);
            if (whole.IsFailure) return whole.Error;
            if (!whole.Value.CanPublish) return Stopped;
            if (await db.FinanceGroupReports.AnyAsync(item => item.GroupId == groupId && item.From == request.From && item.To == request.To && item.Status == FinanceDecision.AwaitingApproval))
                return Error.Conflict("FinanceLedger.GroupReport", "A version for these days already waits. Publish or reject it first.");
            var last = await db.FinanceGroupReports.Where(item => item.GroupId == groupId && item.From == request.From && item.To == request.To).MaxAsync(item => (int?)item.Version) ?? 0;
            var report = new FinanceGroupReport
            {
                Id = Guid.NewGuid(), GroupId = groupId, From = request.From, To = request.To, Version = last + 1, Content = JsonSerializer.Serialize(whole.Value, JsonSerializerOptions.Web), CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceGroupReports.Add(report);
            await db.SaveChangesAsync();
            return report.Id;
        });

    private static readonly Error Stopped = Error.Conflict("FinanceLedger.GroupReport", "Something still stands in the way of publishing. The page lists it.");

    /// <summary>Holds the books of all companies still while the figures are worked out, so they belong together.</summary>
    private async Task Still(Guid groupId) => await FinanceGroupAccess.Lock(db, await db.FinanceGroupCompanies.Where(item => item.GroupId == groupId).Select(item => item.CompanyId).ToArrayAsync());

    public Task<Result<Guid>> Decide(Guid groupId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceGroupAccess.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanPublishFinanceGroupReport : PermissionKeys.CanRejectFinanceGroupReport, actor, groupId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var report = await db.FinanceGroupReports.FirstOrDefaultAsync(item => item.Id == id && item.GroupId == groupId);
            if (report is null) return NoReport;
            if (report.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This version is already decided.");
            if (decision == FinanceDecision.Approved)
            {
                if (report.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must publish a version you prepared.");
                await Still(groupId);
                var now = await Whole(groupId, report.From, report.To);
                if (now.IsFailure) return now.Error;
                if (!now.Value.CanPublish) return Stopped;
                if (Mark(now.Value) != Mark(Read(report.Content))) return Error.Conflict("FinanceLedger.GroupReport", "The figures changed since this version was prepared. Reject it and prepare a new one.");
            }
            (report.Status, report.DecidedAt, report.DecidedById, report.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return report.Id;
        });

    /// <summary>The figures of a report without the moment they were worked out. The database may write 1.50 as 1.5.</summary>
    private static string Mark(FinanceGroupReportDto report) => string.Join('|', report.ProfitAndLoss.Concat(report.BalanceSheet)
        .Select(row => $"{row.Label}:{string.Join(',', row.Companies.Select(item => item.ToString("0.##########")))}:{row.Adjustments:0.##########}:{row.Amount:0.##########}"));

    /// <summary>One saved version, or the figures of now, with the person and the notice that belong on every copy.</summary>
    public async Task<Result<FinanceGroupExportDto>> Export(Guid groupId, Guid? id, DateOnly from, DateOnly to, Guid actor)
    {
        if (!await FinanceGroupAccess.IsMember(db, groupId, actor)) return FinanceGroupAccess.NoGroup;
        var saved = id is null ? null : await db.FinanceGroupReports.AsNoTracking().Where(item => item.Id == id && item.GroupId == groupId).Select(item => new { item.Version, item.Status }).FirstOrDefaultAsync();
        if (id is not null && saved is null) return NoReport;
        var report = id is { } version ? await Get(groupId, version, actor) : await Statements(groupId, from, to, actor);
        if (report.IsFailure) return report.Error;
        return new FinanceGroupExportDto
        {
            Notice = saved is { Status: not FinanceDecision.Approved } ? $"{FinanceStatements.Notice}. This version was not published." : FinanceStatements.Notice, ExportedAt = DateTime.UtcNow, Version = saved?.Version, Report = report.Value,
            ExportedBy = await db.Users.Where(user => user.Id == actor).Select(user => user.FirstName + " " + user.LastName).SingleAsync(),
        };
    }
}
