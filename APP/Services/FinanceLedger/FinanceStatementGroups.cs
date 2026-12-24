using DOMAIN.Entities.FinanceLedger;
using SHARED;
using static DOMAIN.Entities.FinanceLedger.FinanceStatementGroup;

namespace APP.Services.FinanceLedger;

/// <summary>Which parts of the statements an account of each type can have its place in.</summary>
public static class FinanceStatementGroups
{
    public static readonly IReadOnlyDictionary<FinanceAccountType, FinanceStatementGroup[]> Of = new Dictionary<FinanceAccountType, FinanceStatementGroup[]>
    {
        [FinanceAccountType.Asset] = [NonCurrentAssets, CurrentAssets],
        [FinanceAccountType.Liability] = [NonCurrentLiabilities, CurrentLiabilities],
        [FinanceAccountType.Equity] = [Equity],
        [FinanceAccountType.Income] = [Revenue, OtherOperatingIncome, Investing, Financing, IncomeTax],
        [FinanceAccountType.Expense] = [CostOfSales, OperatingExpenses, Investing, Financing, IncomeTax],
    };

    public static bool Fits(FinanceAccountType type, FinanceStatementGroup group) => Of.TryGetValue(type, out var groups) && groups.Contains(group);

    internal static Error Refused(FinanceAccountType type, FinanceStatementGroup? group) => group is not { } chosen || Fits(type, chosen) ? null
        : Error.Validation("FinanceLedger.StatementGroup", "Choose a place in the statements that fits the type of the account.");
}
