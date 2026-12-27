using DOMAIN.Entities.Forms;
using System.Globalization;

#nullable enable
namespace APP.Services.SpecificationLimits;

/// <summary>Prints an acceptance rule as a specification states it.</summary>
public static class AcceptanceRuleText
{
    public static string Describe(AcceptanceRule rule) => rule.Kind switch
    {
        AcceptanceRuleKind.Range or AcceptanceRuleKind.Maximum or AcceptanceRuleKind.Minimum => Limits(rule),
        AcceptanceRuleKind.Target => $"{WithUnit(rule.Target, rule.Unit)} ± {Tolerance(rule)}",
        AcceptanceRuleKind.DeviationFromAverage => $"Each within ± {Tolerance(rule)} of the average",
        AcceptanceRuleKind.EachUnit => $"Each unit {Limits(rule)}",
        AcceptanceRuleKind.Total => $"Total {Limits(rule)}",
        AcceptanceRuleKind.Presence => Presence(rule),
        AcceptanceRuleKind.ExpectedAnswer => string.Join(" or ", rule.ExpectedAnswers),
        AcceptanceRuleKind.MicrobialCount => WithUnit(rule.StatedLimit, rule.Unit)
            + (rule.MaximumAcceptable is null ? "" : $" (Maximum acceptable count = {WithUnit(rule.MaximumAcceptable, rule.Unit)})"),
        _ => "As described",
    };

    /// <summary>The lowest and highest value a target with its tolerance accepts.</summary>
    internal static (decimal? Min, decimal? Max) TargetLimits(AcceptanceRule rule)
    {
        var allowed = rule.ToleranceIsPercent ? Math.Abs(rule.Target!.Value) * rule.Tolerance!.Value / 100m : rule.Tolerance!.Value;
        return (rule.Target - allowed, rule.Target + allowed);
    }

    internal static string WithUnit(decimal? value, string? unit)
    {
        var number = value?.ToString("0.############", CultureInfo.InvariantCulture) ?? "";
        var name = unit?.Trim() ?? "";
        return name.Length == 0 ? number : name[0] is '%' || name == "°" ? number + name : $"{number} {name}";
    }

    private static string Limits(AcceptanceRule rule)
    {
        var min = rule.Kind == AcceptanceRuleKind.Maximum ? null : rule.Minimum;
        var max = rule.Kind == AcceptanceRuleKind.Minimum ? null : rule.Maximum;
        var lower = min is null ? null : (rule.MinimumExclusive ? "More than " : "NLT ") + WithUnit(min, rule.Unit);
        var upper = max is null ? null : (rule.MaximumExclusive ? "Less than " : "NMT ") + WithUnit(max, rule.Unit);
        if (lower is null || upper is null) return lower ?? upper ?? "";
        return rule.MinimumExclusive || rule.MaximumExclusive ? $"{lower} and {upper}" : $"{WithUnit(min, rule.Unit)} to {WithUnit(max, rule.Unit)}";
    }

    private static string Tolerance(AcceptanceRule rule) => WithUnit(rule.Tolerance, rule.ToleranceIsPercent ? "%" : rule.Unit);

    private static string Presence(AcceptanceRule rule)
    {
        var named = string.IsNullOrWhiteSpace(rule.Organism) ? null : rule.Organism.Trim();
        var text = named is null ? rule.MustBePresent ? "Present" : "Absent" : $"{(rule.MustBePresent ? "Presence" : "Absence")} of {named}";
        return rule.Quantity is null ? text : $"{text} in {WithUnit(rule.Quantity, rule.QuantityUnit)}";
    }
}
