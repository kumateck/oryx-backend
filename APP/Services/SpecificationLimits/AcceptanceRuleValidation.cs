using DOMAIN.Entities.Forms;
using SHARED;

#nullable enable
namespace APP.Services.SpecificationLimits;

/// <summary>Whether a rule states everything its kind needs.</summary>
public static class AcceptanceRuleValidation
{
    private const decimal Largest = 1_000_000_000_000m;

    public static Result Validate(AcceptanceRule rule)
    {
        if (!Enum.IsDefined(rule.Kind)) return Invalid("Choose the kind of limit.");
        if (rule.DecimalPlaces is < 0 or > 10) return Invalid("Round results to between 0 and 10 decimal places.");
        if (rule.RequiredReadings is < 1) return Invalid("The number of readings must be at least 1.");
        if (new[] { rule.Minimum, rule.Maximum, rule.Target, rule.Tolerance, rule.StatedLimit, rule.MaximumAcceptable, rule.Quantity }.Any(value => value is { } number && Math.Abs(number) > Largest))
            return Invalid("A limit is too large.");

        return rule.Kind switch
        {
            AcceptanceRuleKind.Range => rule.Minimum is null || rule.Maximum is null ? Invalid("Enter the lowest and the highest value.") : Ordered(rule),
            AcceptanceRuleKind.Maximum => rule.Maximum is null ? Invalid("Enter the highest value.") : Result.Success(),
            AcceptanceRuleKind.Minimum => rule.Minimum is null ? Invalid("Enter the lowest value.") : Result.Success(),
            AcceptanceRuleKind.Target => rule.Target is null ? Invalid("Enter the target value.") : Tolerance(rule),
            AcceptanceRuleKind.DeviationFromAverage => rule.RequiredReadings is null or < 2 ? Invalid("Enter how many units are tested, at least 2.") : Tolerance(rule),
            AcceptanceRuleKind.EachUnit => rule.RequiredReadings is null ? Invalid("Enter how many units are tested.") : OneSided(rule),
            AcceptanceRuleKind.Total => OneSided(rule),
            AcceptanceRuleKind.Presence => Quantity(rule),
            AcceptanceRuleKind.ExpectedAnswer => Answers(rule),
            AcceptanceRuleKind.MicrobialCount => Count(rule),
            _ => Result.Success(),
        };
    }

    private static Result OneSided(AcceptanceRule rule) =>
        rule.Minimum is null && rule.Maximum is null ? Invalid("Enter the lowest value, the highest value or both.") : Ordered(rule);

    private static Result Ordered(AcceptanceRule rule) =>
        rule.Minimum > rule.Maximum ? Invalid("The lowest value is above the highest value.")
        : rule.Minimum == rule.Maximum && rule.Minimum is not null && (rule.MinimumExclusive || rule.MaximumExclusive) ? Invalid("No result can meet these limits.")
        : Result.Success();

    // "About 34 °C" has no tolerance of its own: QC states one, or 0 for an exact value.
    private static Result Tolerance(AcceptanceRule rule) => rule.Tolerance is not >= 0 ? Invalid("Enter the tolerance as zero or more.") : Result.Success();

    private static Result Quantity(AcceptanceRule rule) =>
        rule.Quantity is null && string.IsNullOrWhiteSpace(rule.QuantityUnit) ? Result.Success()
        : rule.Quantity is not > 0 || string.IsNullOrWhiteSpace(rule.QuantityUnit) ? Invalid("Enter the quantity tested and its unit.")
        : Result.Success();

    private static Result Answers(AcceptanceRule rule)
    {
        var expected = rule.ExpectedAnswers.Select(AcceptanceChecker.Plain).ToList();
        var failing = rule.FailingAnswers.Select(AcceptanceChecker.Plain).ToList();
        if (expected.Count == 0 || expected.Concat(failing).Any(string.IsNullOrEmpty)) return Invalid("Enter at least one approved answer, and leave none blank.");
        return expected.Intersect(failing).Any() ? Invalid("An answer cannot be both approved and failing.") : Result.Success();
    }

    private static Result Count(AcceptanceRule rule) =>
        rule.StatedLimit is not >= 0 ? Invalid("Enter the stated count as zero or more.")
        : rule.MaximumAcceptable < rule.StatedLimit ? Invalid("The maximum acceptable count is below the stated count.")
        : MeasurementUnits.Canonical(rule.Unit)?.StartsWith("cfu", StringComparison.Ordinal) != true ? Invalid("Choose the unit of the count, such as cfu/ml.")
        : Result.Success();

    private static Result Invalid(string message) => Error.Validation("AcceptanceRule.Invalid", message);
}
