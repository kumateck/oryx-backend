using DOMAIN.Entities.FinanceLedger;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The only place that says who may not approve expense work: whoever prepared it, gets its money or keeps its cash. Every document has a name,
/// so a rule of the company for one kind of document can be asked here.
/// </summary>
internal static class FinanceExpenseApproval
{
    internal const string Settings = "expense-settings", Allowance = "travel-allowance";

    internal static string NameOf(FinanceExpenseKind kind) => kind switch
    {
        FinanceExpenseKind.Claim => "expense-claim", FinanceExpenseKind.Advance => "staff-advance", FinanceExpenseKind.AdvanceReturn => "staff-advance-return", FinanceExpenseKind.PettyCashVoucher => "petty-cash-voucher",
        FinanceExpenseKind.PettyCashTopUp or FinanceExpenseKind.PettyCashBanking => "petty-cash-transfer", FinanceExpenseKind.PettyCashCount => "petty-cash-count", FinanceExpenseKind.ServiceBill => "service-bill",
        FinanceExpenseKind.PrepaidEnd => "prepaid-end", FinanceExpenseKind.ProjectCapitalise or FinanceExpenseKind.ProjectFinish => "project-treatment", _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    internal static bool IsOwn(FinanceExpenseDocument document, Guid actor) => IsOwn(NameOf(document.Kind), actor, document.CreatedById, document.Employee?.UserId, document.Box?.KeeperId);

    /// <summary>Null when this person may approve.</summary>
    internal static Error Refused(FinanceExpenseDocument document, Guid actor) =>
        IsOwn(document, actor) ? Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve this. You made it, it is your own money, or you keep the box.") : null;

    internal static Error Refused(string document, Guid actor, Guid maker) => IsOwn(document, actor, maker) ? Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve what you entered.") : null;

    // The name is not used yet: a second person is needed for every document.
    private static bool IsOwn(string document, Guid actor, params Guid?[] people) => people.Contains(actor);
}
