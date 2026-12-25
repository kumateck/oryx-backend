using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>One key for each task of each register.</summary>
internal sealed record FinanceFundingKeys(string View, string Create, string Approve, string Reject, string EditTerms, string ApproveTerms, string RejectTerms, string Close, string BankStep)
{
    public static FinanceFundingKeys Of(FinanceFundingGroup group) => group switch
    {
        FinanceFundingGroup.Loans => new(PermissionKeys.CanViewFinanceLoans, PermissionKeys.CanCreateFinanceLoan, PermissionKeys.CanApproveFinanceLoan, PermissionKeys.CanRejectFinanceLoan,
            PermissionKeys.CanEditFinanceLoanTerms, PermissionKeys.CanApproveFinanceLoanTerms, PermissionKeys.CanRejectFinanceLoanTerms, PermissionKeys.CanCloseFinanceLoan, null),
        FinanceFundingGroup.Credits => new(PermissionKeys.CanViewFinanceTradeCredits, PermissionKeys.CanCreateFinanceTradeCredit, PermissionKeys.CanApproveFinanceTradeCredit, PermissionKeys.CanRejectFinanceTradeCredit,
            PermissionKeys.CanEditFinanceTradeCreditTerms, PermissionKeys.CanApproveFinanceTradeCreditTerms, PermissionKeys.CanRejectFinanceTradeCreditTerms, PermissionKeys.CanCloseFinanceTradeCredit, PermissionKeys.CanRecordFinanceTradeCreditBankStep),
        _ => new(PermissionKeys.CanViewFinanceGuarantees, PermissionKeys.CanCreateFinanceGuarantee, PermissionKeys.CanApproveFinanceGuarantee, PermissionKeys.CanRejectFinanceGuarantee,
            PermissionKeys.CanEditFinanceGuaranteeTerms, PermissionKeys.CanApproveFinanceGuaranteeTerms, PermissionKeys.CanRejectFinanceGuaranteeTerms, PermissionKeys.CanCloseFinanceGuarantee, PermissionKeys.CanRecordFinanceGuaranteeBankStep),
    };
}

/// <summary>What the services for loans, credits and guarantees share.</summary>
internal static class FinanceFundingRules
{
    public const decimal Largest = 1_000_000_000_000m;
    public static readonly Error NoRequest = Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
    public static readonly Error OwnWork = Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve what you prepared.");

    /// <summary>
    /// The one place that asks for a second person, for: facility-limit, loan, trade-credit, guarantee, loan-terms, trade-credit-terms,
    /// guarantee-terms and trade-documents. A company may switch each off in its settings. Payments and the settings for loans never pass here.
    /// </summary>
    public static Task<Error> Another(ApplicationDbContext db, Guid companyId, string document, Guid preparedBy, Guid actor, DateTime preparedAt) =>
        FinanceSecondPerson.Refused(db, companyId, $"approval.{document}", preparedBy, actor, preparedAt, OwnWork.Description);
    /// <summary>For the pages: the person who prepared it may also decide it.</summary>
    public static async Task<bool> OwnMayApprove(ApplicationDbContext db, Guid companyId, string document, DateTime preparedAt) =>
        !await FinanceSecondPerson.Needed(db, companyId, $"approval.{document}", preparedAt);
    public static string Document(FinanceFundingGroup group, bool terms = false) => (group switch { FinanceFundingGroup.Loans => "loan", FinanceFundingGroup.Credits => "trade-credit", _ => "guarantee" }) + (terms ? "-terms" : "");

    public static readonly Error Decided = Error.Conflict("FinanceLedger.Decided", "This is already decided.");
    public static readonly FinanceAccountRole[] Principal = FinanceFundingLedger.Principal;

    public static FinanceFundingKind[] Kinds(FinanceFundingGroup group) => group switch
    {
        FinanceFundingGroup.Loans => [FinanceFundingKind.Loan, FinanceFundingKind.TradeLoan],
        FinanceFundingGroup.Credits => [FinanceFundingKind.LetterOfCredit, FinanceFundingKind.ImportCollection],
        _ => [FinanceFundingKind.Guarantee],
    };

    public static Error NotFound(FinanceFundingGroup group) => Error.NotFound("FinanceLedger.Funding", group switch
    {
        FinanceFundingGroup.Loans => "The loan was not found.", FinanceFundingGroup.Credits => "The letter of credit or collection was not found.", _ => "The guarantee was not found.",
    });

    /// <summary>A sum on a bank document: above zero, at most two decimals.</summary>
    public static bool Money(decimal amount, bool orZero = false) => (orZero ? amount >= 0 : amount > 0) && amount <= Largest && decimal.Round(amount, FinanceLoanMath.Decimals) == amount;

    public static bool Day(DateOnly date) => date.Year is >= 2000 and <= 2100;

    public static string Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static bool Counts(FinanceFundingKind kind, FinanceFundingTerms terms) =>
        terms.Status == FinanceDecision.Approved && (terms.Version == 1 || FinanceFundingLedger.IsLoan(kind) || terms.ConfirmedOn is not null);

    /// <summary>The terms that count on a day. Before the first day they are the first ones.</summary>
    public static FinanceFundingTerms On(this FinanceFunding funding, DateOnly date)
    {
        var known = funding.Terms.Where(item => Counts(funding.Kind, item)).OrderBy(item => item.Version).ToList();
        return known.LastOrDefault(item => Starts(funding, item) <= date) ?? known.FirstOrDefault() ?? funding.Terms.MinBy(item => item.Version);
    }

    /// <summary>What changed on a credit counts from the day the bank confirmed it.</summary>
    public static DateOnly Starts(FinanceFunding funding, FinanceFundingTerms terms) => terms.Version > 1 && !FinanceFundingLedger.IsLoan(funding.Kind) ? terms.ConfirmedOn ?? DateOnly.MaxValue : terms.FromDate;

    public static FinanceFundingTerms Latest(this FinanceFunding funding) => funding.On(DateOnly.MaxValue);

    /// <summary>The most a credit may pay: its amount and the tolerance it allows.</summary>
    public static decimal Ceiling(this FinanceFundingTerms terms) => Math.Round(terms.Amount * (1 + terms.TolerancePercent / 100m), FinanceLoanMath.Decimals, MidpointRounding.ToZero);

    /// <summary>Steps that still stand: not undone, and not the undoing of another.</summary>
    public static List<FinanceFundingStep> Live(this IEnumerable<FinanceFundingStep> steps)
    {
        var all = steps.ToList(); var undone = all.Select(item => item.UndoesStepId).OfType<Guid>().ToHashSet();
        return all.Where(item => item.UndoesStepId is null && !undone.Contains(item.Id)).OrderBy(item => item.Order).ToList();
    }

    public static decimal Sum(this IEnumerable<FinanceFundingStep> live, FinanceFundingStepKind kind) => live.Where(item => item.Kind == kind).Sum(item => item.Amount);

    /// <summary>What was drawn and repaid, day by day.</summary>
    public static List<(DateOnly Day, decimal Amount)> Changes(IEnumerable<FinanceFundingStep> live) => live
        .Where(item => item.Kind is FinanceFundingStepKind.Drawn or FinanceFundingStepKind.Repaid)
        .Select(item => (item.Date, item.Kind == FinanceFundingStepKind.Drawn ? item.Amount : -item.Principal)).ToList();

    public static List<(DateOnly From, decimal Percent)> Rates(FinanceFunding funding) => funding.Terms.Where(item => Counts(funding.Kind, item)).OrderBy(item => item.Version).Select(item => (item.FromDate, item.Rate)).ToList();

    /// <summary>The instalments not paid yet.</summary>
    public static List<FinanceInstalment> Open(FinanceFunding funding, List<FinanceFundingStep> live)
    {
        var terms = funding.Latest(); var changes = Changes(live); var owed = changes.Sum(item => item.Amount);
        if (owed <= 0) return [];
        if (funding.Revolving) return [new() { DueOn = terms.EndDate, Principal = owed }];
        return FinanceLoanMath.Open(terms.Instalments, changes.Where(item => item.Amount > 0).Sum(item => item.Amount),
            live.Where(item => item.Kind == FinanceFundingStepKind.Repaid && !item.Early).Sum(item => item.Principal), live.Where(item => item.Kind == FinanceFundingStepKind.Repaid && item.Early).Sum(item => item.Principal));
    }

    /// <summary>The first day whose interest and share of fees are not in the books, or nothing when no money was drawn and no fee is spread.</summary>
    public static DateOnly? NextInterestDay(List<FinanceFundingStep> live) =>
        live.Max(item => item.InterestTo) is { } last ? last.AddDays(1)
            : live.Where(item => item.Kind == FinanceFundingStepKind.Drawn || item.Kind == FinanceFundingStepKind.FeeCharged && item.Principal != 0).Min(item => (DateOnly?)item.Date);

    public static Task<FinanceFunding> Load(ApplicationDbContext db, Guid companyId, Guid id, FinanceFundingGroup? group = null)
    {
        var query = db.FinanceFundings.Include(item => item.Terms).Include(item => item.Steps).Include(item => item.Documents).AsSplitQuery().Where(item => item.Id == id && item.CompanyId == companyId);
        if (group is { } wanted) { var kinds = Kinds(wanted); query = query.Where(item => kinds.Contains(item.Kind)); }
        return query.FirstOrDefaultAsync();
    }
}
