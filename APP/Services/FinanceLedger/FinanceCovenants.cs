using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static APP.Services.FinanceLedger.FinanceFundingRules;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Promises to banks about the figures of the company. ORYX works the figure out from posted entries, warns when it comes near the limit,
/// and keeps what a person confirmed on each test day. It is an internal check; the bank's own definition decides.
/// </summary>
public sealed class FinanceCovenants(ApplicationDbContext db, FinanceLedgerService ledger)
{
    private static readonly Error NoCovenant = Error.NotFound("FinanceLedger.Covenant", "The promise to the bank was not found.");

    public async Task<Result<List<FinanceCovenantDto>>> List(Guid companyId, DateOnly asOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (!Day(asOf)) return Error.Validation("FinanceLedger.FundingDates", "Choose the day.");
        var covenants = await db.FinanceCovenants.AsNoTracking().AsSplitQuery().Include(item => item.Facility).Include(item => item.Funding).Include(item => item.Owner).Include(item => item.Tests).ThenInclude(item => item.CreatedBy)
            .Where(item => item.CompanyId == companyId).OrderBy(item => item.EndedOn != null).ThenBy(item => item.Name).ThenBy(item => item.Id).ToListAsync();
        var figures = new Dictionary<FinanceCovenantMeasure, Figure>();
        foreach (var measure in covenants.Where(item => item.EndedOn is null).Select(item => item.Measure).Distinct()) figures[measure] = await Measure(companyId, measure, asOf);
        return covenants.Select(item =>
        {
            var figure = figures.GetValueOrDefault(item.Measure);
            return new FinanceCovenantDto
            {
                Id = item.Id, Name = item.Name, For = item.Funding?.Number ?? item.Facility?.Name, Measure = item.Measure, AtLeast = item.AtLeast, Limit = item.Limit, WarnWithinPercent = item.WarnWithinPercent, Owner = $"{item.Owner.FirstName} {item.Owner.LastName}", EndedOn = item.EndedOn,
                Value = item.EndedOn is null ? Shown(figure.Value) : null, State = item.EndedOn is null ? State(item, figure) : FinanceCovenantState.Unknown, NextTestOn = NextTest(item),
                Tests = item.Tests.OrderByDescending(test => test.TestedOn).Select(test => new FinanceCovenantTestDto { TestedOn = test.TestedOn, Value = test.Value, Limit = test.Limit, Met = test.Met, Note = test.Note, ConfirmedBy = $"{test.CreatedBy.FirstName} {test.CreatedBy.LastName}" }).ToList(),
            };
        }).ToList();
    }

    public async Task<Result<FinanceCovenantOptionsDto>> Options(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return new FinanceCovenantOptionsDto
        {
            People = await db.FinanceCompanyMembers.AsNoTracking().Where(item => item.CompanyId == companyId && !item.User.IsDisabled).OrderBy(item => item.User.FirstName).ThenBy(item => item.User.LastName).Select(item => new FinanceNameDto { Id = item.UserId, Name = item.User.FirstName + " " + item.User.LastName }).ToListAsync(),
            Facilities = await db.FinanceFacilities.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClosedOn == null).OrderBy(item => item.Name).Select(item => new FinanceNameDto { Id = item.Id, Name = item.Name }).ToListAsync(),
            Loans = await db.FinanceFundings.AsNoTracking().Where(item => item.CompanyId == companyId && (item.Kind == FinanceFundingKind.Loan || item.Kind == FinanceFundingKind.TradeLoan) && item.Status == FinanceFundingStatus.Approved).OrderBy(item => item.Number).Select(item => new FinanceNameDto { Id = item.Id, Name = item.Number }).ToListAsync(),
        };
    }

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceCovenantRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceCovenant, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceCovenants.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var name = Text(request.Name);
            if (name is null || name.Length > 200) return Error.Validation("FinanceLedger.CovenantName", "Name the promise, within 200 characters.");
            if (request.FacilityId is null == request.FundingId is null) return Error.Validation("FinanceLedger.CovenantFor", "Choose the facility or the loan the promise belongs to.");
            if (request.FacilityId is { } facility && !await db.FinanceFacilities.AnyAsync(item => item.Id == facility && item.CompanyId == companyId && item.ClosedOn == null)
                || request.FundingId is { } funding && !await db.FinanceFundings.AnyAsync(item => item.Id == funding && item.CompanyId == companyId && item.Status == FinanceFundingStatus.Approved && (item.Kind == FinanceFundingKind.Loan || item.Kind == FinanceFundingKind.TradeLoan)))
                return Error.Validation("FinanceLedger.CovenantFor", "Choose an open facility or a running loan of this company.");
            if (!Enum.IsDefined(request.Measure)) return Error.Validation("FinanceLedger.CovenantMeasure", "Choose the figure.");
            if (Math.Abs(request.Limit) > Largest || decimal.Round(request.Limit, 4) != request.Limit) return Error.Validation("FinanceLedger.CovenantLimit", "Enter the limit with at most 4 decimals.");
            if (request.WarnWithinPercent is < 0 or > 100) return Error.Validation("FinanceLedger.CovenantWarn", "Warn from 0 to 100 percent before the limit.");
            if (!Day(request.FirstTestOn) || request.EveryMonths is < 0 or > 60) return Error.Validation("FinanceLedger.CovenantDates", "Choose the first test day and how many months lie between tests, up to 60. Zero tests once.");
            if (!await db.FinanceCompanyMembers.AnyAsync(item => item.CompanyId == companyId && item.UserId == request.OwnerId)) return Error.Validation("FinanceLedger.CovenantOwner", "Choose who looks after it, from the people of this company.");
            var covenant = new FinanceCovenant
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, FacilityId = request.FacilityId, FundingId = request.FundingId, Name = name, Measure = request.Measure, AtLeast = request.AtLeast, Limit = request.Limit,
                WarnWithinPercent = request.WarnWithinPercent, FirstTestOn = request.FirstTestOn, EveryMonths = request.EveryMonths, OwnerId = request.OwnerId, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceCovenants.Add(covenant);
            await db.SaveChangesAsync();
            return covenant.Id;
        });

    /// <summary>Keeps the figure of a test day. ORYX works it out again; the person confirms it and, when the promise was not kept, says what was agreed.</summary>
    public Task<Result<Guid>> Confirm(Guid companyId, Guid id, ConfirmFinanceCovenantRequest request, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanConfirmFinanceCovenantTest, actor, companyId, async () =>
        {
            var covenant = await db.FinanceCovenants.Include(item => item.Tests).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (covenant is null) return NoCovenant;
            if (NextTest(covenant) is not { } next || request.TestedOn != next) return Error.Conflict("FinanceLedger.CovenantDates", "Only the next test of a running promise can be confirmed.");
            if (next > today) return Error.Validation("FinanceLedger.CovenantDates", $"The test day is {next:d MMMM yyyy}. Confirm it from that day on.");
            var note = Text(request.Note);
            if (note?.Length > 500) return Error.Validation("FinanceLedger.Note", "Keep the note within 500 characters.");
            var figure = await Measure(companyId, covenant.Measure, next);
            var met = Met(covenant, figure);
            if (!met && note is null) return Error.Validation("FinanceLedger.CovenantNote", "The promise was not kept, or the figure is not known. Say what was agreed with the bank.");
            db.FinanceCovenantTests.Add(new() { Id = Guid.NewGuid(), CovenantId = id, TestedOn = next, Value = Shown(figure.Value), Limit = covenant.Limit, Met = met, Note = note, CreatedAt = DateTime.UtcNow, CreatedById = actor });
            await db.SaveChangesAsync();
            return id;
        });

    public Task<Result<Guid>> End(Guid companyId, Guid id, CloseFinanceFacilityRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEndFinanceCovenant, actor, companyId, async () =>
        {
            var covenant = await db.FinanceCovenants.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (covenant is null) return NoCovenant;
            if (covenant.EndedOn is not null) return Error.Conflict("FinanceLedger.CovenantEnded", "This promise has ended.");
            if (!Day(request.Date)) return Error.Validation("FinanceLedger.CovenantDates", "Choose the day it ended.");
            (covenant.EndedOn, covenant.EndedById) = (request.Date, actor);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>The first test day without a confirmed figure, or nothing when it ended or was tested for the last time.</summary>
    internal static DateOnly? NextTest(FinanceCovenant covenant)
    {
        if (covenant.EndedOn is not null) return null;
        if (covenant.EveryMonths == 0) return covenant.Tests.Count == 0 ? covenant.FirstTestOn : null;
        // Months are counted from the first day, so the 31st comes back after a short month.
        return covenant.FirstTestOn.AddMonths(covenant.Tests.Count * covenant.EveryMonths);
    }

    /// <summary>A figure. Without one, Kept says whether the promise holds anyway: a company without interest covers it.</summary>
    private readonly record struct Figure(decimal? Value, bool Kept = false, bool Known = true);

    private static decimal? Shown(decimal? value) => value is { } known ? Math.Round(known, 4, MidpointRounding.AwayFromZero) : null;
    private static bool Met(FinanceCovenant covenant, Figure figure) => figure.Value is { } value ? covenant.AtLeast ? value >= covenant.Limit : value <= covenant.Limit : figure.Kept;

    private static FinanceCovenantState State(FinanceCovenant covenant, Figure figure)
    {
        if (!figure.Known) return FinanceCovenantState.Unknown;
        if (!Met(covenant, figure)) return FinanceCovenantState.NotMet;
        return figure.Value is { } value && Math.Abs(value - covenant.Limit) <= Math.Abs(covenant.Limit) * covenant.WarnWithinPercent / 100m ? FinanceCovenantState.Close : FinanceCovenantState.Met;
    }

    private async Task<Figure> Measure(Guid companyId, FinanceCovenantMeasure measure, DateOnly day)
    {
        var posted = FinanceCloseChecks.Posted(db, companyId, day);
        async Task<decimal> Sum(IQueryable<FinanceEntryLine> lines) => await lines.SumAsync(line => line.Debit - line.Credit);
        switch (measure)
        {
            case FinanceCovenantMeasure.CurrentRatio:
                var assets = await Sum(posted.Where(line => line.Account.Type == FinanceAccountType.Asset && line.Account.Group == FinanceStatementGroup.CurrentAssets));
                var debts = -await Sum(posted.Where(line => line.Account.Type == FinanceAccountType.Liability && line.Account.Group == FinanceStatementGroup.CurrentLiabilities));
                return debts > 0 ? new(assets / debts) : new(null, Kept: true);
            case FinanceCovenantMeasure.Equity: return new(await Equity());
            case FinanceCovenantMeasure.BankDebt: return await BankDebt();
            case FinanceCovenantMeasure.DebtToEquity:
                var (owed, own) = (await BankDebt(), await Equity());
                // With nothing of its own, no debt is covered.
                return owed.Value is not { } debt ? owed : own > 0 ? new(debt / own) : new(null, Kept: debt == 0);
            default:
                var from = day.AddYears(-1).AddDays(1);
                var year = posted.Where(line => line.Entry.Date >= from && line.Entry.Kind != FinanceEntryKind.YearTransfer && (line.Account.Type == FinanceAccountType.Income || line.Account.Type == FinanceAccountType.Expense));
                var interest = await Sum(year.Where(line => line.Account.Role == FinanceAccountRole.LoanCosts));
                var profit = -await Sum(year.Where(line => line.Account.Group != FinanceStatementGroup.Financing && line.Account.Group != FinanceStatementGroup.IncomeTax && line.Account.Group != FinanceStatementGroup.Investing));
                return interest > 0 ? new(profit / interest) : new(null, Kept: true);
        }

        async Task<decimal> Equity() => await Sum(posted.Where(line => line.Account.Type == FinanceAccountType.Asset || line.Account.Type == FinanceAccountType.Liability));

        // Loans, import finance and accepted bills, at the approved rate of the day.
        async Task<Figure> BankDebt()
        {
            FinanceAccountRole[] owedOn = [.. Principal, FinanceAccountRole.AcceptedBills];
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var sums = await posted.Where(line => line.Account.Funding != null && owedOn.Contains(line.Account.Funding.Value)).GroupBy(line => line.CurrencyId).Select(group => new { group.Key, Amount = group.Sum(line => line.Debit > 0 ? -line.CurrencyAmount : line.CurrencyAmount) }).ToListAsync();
            decimal total = 0;
            foreach (var sum in sums.Where(item => item.Amount != 0))
            {
                var rate = await ledger.RateOn(company, sum.Key, day);
                if (rate.IsFailure) return new(null, Known: false);
                total += FinanceLedgerService.InLedger(sum.Amount, sum.Key, rate.Value.Rate, company.LedgerDecimals);
            }
            return new(total);
        }
    }
}
