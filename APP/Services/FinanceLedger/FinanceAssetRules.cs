using System.Linq.Expressions;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>The amount from which a purchase is an asset. It is one setting of the company; another area may keep it.</summary>
public interface IFinanceAssetAmount
{
    /// <summary>The amount on a day, in the ledger currency. Empty sets no limit.</summary>
    Task<decimal?> On(Guid companyId, DateOnly day);
}

/// <summary>The amount is kept with the expense rules, so a claim, a bill and an asset follow the same one.</summary>
public sealed class FinanceExpenseAssetAmount(ApplicationDbContext db) : IFinanceAssetAmount
{
    public async Task<decimal?> On(Guid companyId, DateOnly day) => (await FinanceExpenseSetup.SettingsOf(db, companyId, day)).AssetFrom;
}

/// <summary>
/// How a company treats each class of assets, and its leases that stay off the balance sheet. A set of rules counts from a day on,
/// once another person approved it, and is never edited. What exists already keeps the terms it was approved with.
/// </summary>
public sealed class FinanceAssetRules(ApplicationDbContext db)
{
    private const decimal Largest = 1_000_000_000_000m;
    private static readonly Error Changed = Error.Conflict("FinanceLedger.Changed", "These rules changed while you were working. Refresh and try again.");

    /// <summary>The usual rules for leases, until the company sets its own: up to twelve months is short, and there is no limit for low value.</summary>
    private static FinanceAssetRuleValues UsualLeases => new() { ShortMonths = FinanceLeaseMath.LongestShort };

    private static IQueryable<FinanceAssetRule> Approved(ApplicationDbContext db, Guid companyId, Guid? classId) => db.FinanceAssetRules.AsNoTracking()
        .Where(item => item.CompanyId == companyId && item.ClassId == classId && item.Status == FinanceDecision.Approved).OrderByDescending(item => item.FromDate).ThenByDescending(item => item.DecidedAt);

    /// <summary>The rules of a class on a day, or nothing when none were approved for it.</summary>
    internal static async Task<FinanceAssetRuleValues> OfClass(ApplicationDbContext db, Guid companyId, Guid classId, DateOnly day) =>
        (await Approved(db, companyId, classId).FirstOrDefaultAsync(item => item.FromDate <= day))?.Values;

    internal static async Task<FinanceAssetRuleValues> OfLeases(ApplicationDbContext db, Guid companyId, DateOnly day) =>
        (await Approved(db, companyId, null).FirstOrDefaultAsync(item => item.FromDate <= day))?.Values ?? UsualLeases;

    internal static Error NoRules(string name) => Error.Validation("FinanceLedger.AssetRules", $"The class {name} has no approved rules for that day.");

    /// <summary>The rules in use, those that start later and those that wait, for every class. The leases have an empty key.</summary>
    internal static async Task<Dictionary<Guid, FinanceAssetRuleSetDto>> Sets(ApplicationDbContext db, Guid companyId, DateOnly today)
    {
        var rows = await db.FinanceAssetRules.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status != FinanceDecision.Rejected).Select(Row).ToListAsync();
        return rows.GroupBy(item => item.ClassId ?? Guid.Empty).ToDictionary(group => group.Key, group =>
        {
            var approved = group.Where(item => item.Status == FinanceDecision.Approved).OrderByDescending(item => item.FromDate).ThenByDescending(item => item.DecidedAt).ToList();
            var (inUse, newest) = (approved.FirstOrDefault(item => item.FromDate <= today), approved.FirstOrDefault());
            return new FinanceAssetRuleSetDto { InUse = inUse, Next = newest?.Id == inUse?.Id ? null : newest, Waiting = group.FirstOrDefault(item => item.Status == FinanceDecision.AwaitingApproval) };
        });
    }

    private static readonly Expression<Func<FinanceAssetRule, FinanceAssetRuleDto>> Row = item => new FinanceAssetRuleDto
    {
        Id = item.Id, ClassId = item.ClassId, Class = item.Class == null ? null : item.Class.Name, FromDate = item.FromDate, Values = item.Values, Before = item.BasedOn == null ? null : item.BasedOn.Values, Reason = item.Reason, Status = item.Status,
        CreatedAt = item.CreatedAt, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, DecidedAt = item.DecidedAt,
        DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecisionReason = item.DecisionReason,
    };

    public async Task<Result<FinanceLeaseRulesDto>> Leases(Guid companyId, DateOnly today, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return new FinanceLeaseRulesDto { Currency = await FinanceAssets.LedgerCurrency(db, companyId), Usual = UsualLeases, Rules = (await Sets(db, companyId, today)).GetValueOrDefault(Guid.Empty) ?? new() };
    }

    /// <summary>Every change of the rules, newest first: who asked, who decided, when, and the old and the new rules.</summary>
    public async Task<Result<Paginateable<List<FinanceAssetRuleDto>>>> History(Guid companyId, Guid? classId, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(db.FinanceAssetRules.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClassId == classId).OrderByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(Row), page, pageSize);
    }

    /// <summary>Asks for other rules of a class, or of the leases when no class is named.</summary>
    public Task<Result<Guid>> Ask(Guid companyId, Guid? classId, AskFinanceAssetRulesRequest request, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, classId is null ? PermissionKeys.CanChangeFinanceLeaseRules : PermissionKeys.CanChangeFinanceAssetClassRules, actor, companyId, async () =>
        {
            FinanceAssetClass type = null;
            if (classId is not null && (type = await db.FinanceAssetClasses.FirstOrDefaultAsync(item => item.Id == classId && item.CompanyId == companyId)) is null) return Error.NotFound("FinanceLedger.AssetClass", "The class was not found.");
            if (type?.ClosedAt is not null) return Error.Conflict("FinanceLedger.AssetClass", "This class is closed. Open it first.");
            var rule = await Made(db, companyId, type, request, today, actor);
            if (rule.IsFailure) return rule.Error;
            db.FinanceAssetRules.Add(rule.Value);
            await db.SaveChangesAsync();
            return rule.Value.Id;
        });

    internal static async Task<Result<FinanceAssetRule>> Made(ApplicationDbContext db, Guid companyId, FinanceAssetClass type, AskFinanceAssetRulesRequest request, DateOnly today, Guid actor)
    {
        if (request?.Values is not { } values) return Error.Validation("FinanceLedger.AssetRules", "Enter the rules.");
        if ((type is null ? LeasesRefused(values) : await ClassRefused(db, companyId, type.Kind, values)) is { } wrong) return wrong;
        var reason = FinanceAssets.Text(request.Reason);
        if (reason?.Length > 500) return Error.Validation("FinanceLedger.Reason", "Give the reason within 500 characters.");
        var id = type?.Id;
        if (await db.FinanceAssetRules.AnyAsync(item => item.CompanyId == companyId && item.ClassId == id && item.Status == FinanceDecision.AwaitingApproval)) return Error.Conflict("FinanceLedger.Rules", "A change of these rules already waits for approval. It must be decided first.");
        var newest = await Approved(db, companyId, id).FirstOrDefaultAsync();
        if (newest?.Id != request.BasedOn) return Changed;
        // Only the first rules may count from an earlier day: later ones would change what was already approved by.
        var first = newest is null ? new DateOnly(2000, 1, 1) : newest.FromDate > today ? newest.FromDate : today;
        if (request.FromDate < first || request.FromDate.Year > 2100) return Error.Validation("FinanceLedger.Date", $"Choose the day the rules start, from {first:d MMMM yyyy}.");
        return new FinanceAssetRule { Id = Guid.NewGuid(), CompanyId = companyId, ClassId = id, BasedOnId = newest?.Id, FromDate = request.FromDate, Values = values, Reason = reason, CreatedAt = DateTime.UtcNow, CreatedById = actor };
    }

    private static Error LeasesRefused(FinanceAssetRuleValues values)
    {
        if (values.ShortMonths is not (>= 0 and <= FinanceLeaseMath.LongestShort)) return Error.Validation("FinanceLedger.ShortLease", $"Enter from 0 to {FinanceLeaseMath.LongestShort} months for a short lease. The accounting rules allow no longer one.");
        if (values.LowValue is <= 0 or > Largest || decimal.Round(values.LowValue ?? 0, 4) != (values.LowValue ?? 0)) return Error.Validation("FinanceLedger.LowValue", "Enter the highest value above zero, or leave it empty.");
        (values.Method, values.LifeMonths, values.YearRate, values.ResidualShare, values.Factory, values.FromNextMonth, values.TaxClass) = (default, null, null, 0, false, false, null);
        return null;
    }

    private static async Task<Error> ClassRefused(ApplicationDbContext db, Guid companyId, FinanceAssetKind kind, FinanceAssetRuleValues values)
    {
        var leased = kind == FinanceAssetKind.RightOfUse;
        if (!Enum.IsDefined(values.Method)) return Error.Validation("FinanceLedger.AssetPlan", "Choose how it is depreciated.");
        if (values.ResidualShare is < 0 or >= 1) return Error.Validation("FinanceLedger.AssetResidual", "What is left at the end is from 0% to below 100% of the cost.");
        if (values.LifeMonths is < 1 or > 1200 || values.Method == FinanceDepreciationMethod.StraightLine && values.LifeMonths is null && !leased) return Error.Validation("FinanceLedger.AssetLife", "Enter the life, from 1 to 1,200 months.");
        if (values.YearRate is <= 0 or >= 1 || values.Method == FinanceDepreciationMethod.ReducingBalance && values.YearRate is null) return Error.Validation("FinanceLedger.AssetRate", "Enter the yearly rate, above 0% and below 100%.");
        if (leased && values.Method != FinanceDepreciationMethod.StraightLine) return Error.Validation("FinanceLedger.AssetPlan", "The right to use something is depreciated in equal parts over the lease.");
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        // The right to use something counts from the first day of its lease, and has no place in the tax book.
        (values.TaxClass, values.FromNextMonth, values.ShortMonths, values.LowValue) = (leased ? null : FinanceAssets.Text(values.TaxClass), !leased && values.FromNextMonth, null, null);
        return values.TaxClass is not null && FinanceTaxRules.Of(company)?.Class(values.TaxClass) is null ? Error.Validation("FinanceLedger.TaxClass", "Choose a class of the tax book.") : null;
    }

    public Task<Result<Guid>> Decide(Guid companyId, bool leases, Guid id, FinanceDecision decision, FinanceDecisionRequest request, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, (leases, decision == FinanceDecision.Approved) switch
        {
            (true, true) => PermissionKeys.CanApproveFinanceLeaseRules, (true, false) => PermissionKeys.CanRejectFinanceLeaseRules,
            (false, true) => PermissionKeys.CanApproveFinanceAssetClassRules, _ => PermissionKeys.CanRejectFinanceAssetClassRules,
        }, actor, companyId, async () =>
        {
            var reason = FinanceAssets.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var rule = await db.FinanceAssetRules.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.ClassId == null == leases);
            if (rule is null) return Error.NotFound("FinanceLedger.Rules", "The change of the rules was not found.");
            if (rule.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This change is already decided.");
            if (decision == FinanceDecision.Approved && rule.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve rules you asked for.");
            // Rules that waited past their day count from today, except the first ones, which change nothing that was decided before.
            if (decision == FinanceDecision.Approved && rule.FromDate < today && rule.BasedOnId is not null) rule.FromDate = today;
            (rule.Status, rule.DecidedAt, rule.DecidedById, rule.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });
}
