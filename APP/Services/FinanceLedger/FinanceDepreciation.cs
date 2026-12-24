using DOMAIN.Entities.FinanceLedger;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// How much of an asset is used up. Each figure is what must be charged in total up to a month, so a month is that total less
/// what is already charged: rounding never adds up, and a month that was missed is caught up by the next one.
/// </summary>
public static class FinanceDepreciation
{
    public static DateOnly MonthOf(DateOnly date) => new(date.Year, date.Month, 1);

    /// <summary>Whole months from one month to another.</summary>
    public static int Between(DateOnly from, DateOnly to) => (to.Year - from.Year) * 12 + to.Month - from.Month;

    /// <summary>How many months of these terms are charged once the given month is.</summary>
    public static int Months(FinanceAssetTerms terms, DateOnly month) => Math.Max(0, Between(terms.FromMonth, month) + 1);

    /// <param name="units">What it made since the terms started. Only the units method uses it.</param>
    public static decimal Total(FinanceAssetTerms terms, int months, decimal units, int decimals)
    {
        var all = Math.Max(0, terms.Base - terms.Residual);
        return terms.Method switch
        {
            _ when all == 0 => 0,
            FinanceDepreciationMethod.StraightLine => Share(all, months, terms.Months!.Value, decimals),
            FinanceDepreciationMethod.Units => Share(all, units, terms.Units!.Value, decimals),
            FinanceDepreciationMethod.ReducingBalance => Reducing(terms, all, months, decimals),
            _ => 0,
        };
    }

    /// <summary>The rate of a year is taken from the value at the start of that year, a twelfth each month. A life, when given, ends it.</summary>
    private static decimal Reducing(FinanceAssetTerms terms, decimal all, int months, int decimals)
    {
        if (terms.Months is { } life && months >= life) return all;
        var left = terms.Base;
        for (var year = 0; year < months / 12 && left > terms.Residual; year++) left -= left * terms.YearRate!.Value;
        left -= left * terms.YearRate!.Value * (months % 12) / 12;
        return Math.Min(all, Math.Round(terms.Base - left, decimals, MidpointRounding.AwayFromZero));
    }

    private static decimal Share(decimal all, decimal part, decimal whole, int decimals) =>
        part >= whole ? all : Math.Round(all * part / whole, decimals, MidpointRounding.AwayFromZero);

    /// <summary>Why a plan cannot be used for an asset worth so much, or null when it can.</summary>
    public static Error Refused(FinanceAssetPlan plan, decimal value)
    {
        if (plan is null || !Enum.IsDefined(plan.Method)) return Error.Validation("FinanceLedger.AssetPlan", "Choose how it is depreciated.");
        if (plan.Residual < 0 || plan.Residual > value) return Error.Validation("FinanceLedger.AssetResidual", "What is left at the end is from zero to the value of the asset.");
        if (plan.Months is < 1 or > 1200) return Error.Validation("FinanceLedger.AssetLife", "A life is from 1 to 1,200 months.");
        return plan.Method switch
        {
            FinanceDepreciationMethod.StraightLine when plan.Months is null => Error.Validation("FinanceLedger.AssetLife", "Enter the life in months."),
            FinanceDepreciationMethod.ReducingBalance when plan.YearRate is not (> 0 and < 1) => Error.Validation("FinanceLedger.AssetRate", "Enter the yearly rate, above 0% and below 100%."),
            FinanceDepreciationMethod.Units when plan.Units is not (> 0 and <= 1_000_000_000_000m) => Error.Validation("FinanceLedger.AssetUnits", "Enter how much it can make in its whole life."),
            _ => null,
        };
    }
}
