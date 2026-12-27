using DOMAIN.Entities.Forms;
using System.Text.RegularExpressions;

#nullable enable
namespace APP.Services.SpecificationLimits;

/// <summary>
/// Judges recorded results against the typed acceptance rules of a specification. Pure: no database access.
/// A result it cannot read, convert or place on one side of a limit is left to a person; it is never a pass.
/// Staged and statistical methods (dissolution Q, uniformity of dosage units, the pharmacopoeial uniformity of weight
/// allowance) are not rules here and must not be approximated with one.
/// </summary>
public static class AcceptanceChecker
{
    public static AcceptanceDecision Evaluate(AcceptanceRule rule, RecordedResult result)
    {
        var limit = AcceptanceRuleText.Describe(rule);
        AcceptanceDecision Decide(AcceptanceVerdict verdict, string reason, string? note = null) => new(verdict, limit, reason, note);

        var valid = AcceptanceRuleValidation.Validate(rule);
        if (valid.IsFailure) return Decide(AcceptanceVerdict.NeedsReview, "The limit is not set up correctly: " + valid.Errors[0].Description);
        if (rule.InformationOnly) return Decide(AcceptanceVerdict.Informational, "Reported for information; not judged.");
        if (rule.Kind == AcceptanceRuleKind.Descriptive) return Descriptive(result, Decide);

        var readings = result.Readings;
        if (readings.Count == 0 || readings.Any(string.IsNullOrWhiteSpace)) return Decide(AcceptanceVerdict.Pending, "A result is missing.");
        if (readings.Count < rule.RequiredReadings)
            return Decide(AcceptanceVerdict.Pending, $"{readings.Count} of {rule.RequiredReadings} readings are recorded.");

        return rule.Kind switch
        {
            AcceptanceRuleKind.Presence => Every(readings, text => Presence(rule, text!), Decide),
            AcceptanceRuleKind.ExpectedAnswer => Every(readings, text => Answer(rule, text!), Decide),
            AcceptanceRuleKind.MicrobialCount => Every(readings, text => Count(rule, text!), Decide),
            AcceptanceRuleKind.DeviationFromAverage => Deviation(rule, readings, Decide),
            AcceptanceRuleKind.Total => Total(rule, readings, Decide),
            _ => Every(readings, text => Limited(rule, text!), Decide),
        };
    }

    /// <summary>
    /// The decision for a test with several rules: every judged rule must be met. One failure fails the test, and a rule that
    /// is undecided or still missing a result keeps it undecided. A test without rules is left to a person.
    /// </summary>
    public static AcceptanceVerdict Combine(IReadOnlyCollection<AcceptanceDecision> decisions)
    {
        if (decisions.Count == 0) return AcceptanceVerdict.NeedsReview;
        foreach (var verdict in (AcceptanceVerdict[])[AcceptanceVerdict.DoesNotComply, AcceptanceVerdict.NeedsReview, AcceptanceVerdict.Pending, AcceptanceVerdict.Complies])
            if (decisions.Any(decision => decision.Verdict == verdict)) return verdict;
        return AcceptanceVerdict.Informational;
    }

    private delegate AcceptanceDecision Decision(AcceptanceVerdict verdict, string reason, string? note = null);
    private readonly record struct Outcome(AcceptanceVerdict Verdict, string Reason, string? Note = null);
    private enum Placement { Within, Outside, Unclear }

    private static Outcome Complies(string reason, string? note = null) => new(AcceptanceVerdict.Complies, reason, note);
    private static Outcome Fails(string reason) => new(AcceptanceVerdict.DoesNotComply, reason);
    private static Outcome Review(string reason) => new(AcceptanceVerdict.NeedsReview, reason);

    /// <summary>Judges each reading on its own: any failure fails, then anything undecided is left to a person.</summary>
    private static AcceptanceDecision Every(IReadOnlyList<string?> readings, Func<string, Outcome> judge, Decision decide)
    {
        var outcomes = readings.Select((text, index) => (Number: index + 1, Outcome: judge(text!.Trim()))).ToList();
        foreach (var verdict in (AcceptanceVerdict[])[AcceptanceVerdict.DoesNotComply, AcceptanceVerdict.NeedsReview])
        {
            var found = outcomes.Where(item => item.Outcome.Verdict == verdict).ToList();
            if (found.Count == 0) continue;
            var reason = readings.Count == 1 ? found[0].Outcome.Reason : string.Join(" ", found.Select(item => $"Reading {item.Number}: {item.Outcome.Reason}"));
            return decide(verdict, reason);
        }
        var notes = outcomes.Where(item => item.Outcome.Note is not null)
            .Select(item => readings.Count == 1 ? item.Outcome.Note : $"Reading {item.Number}: {item.Outcome.Note}").ToList();
        return decide(AcceptanceVerdict.Complies, readings.Count == 1 ? outcomes[0].Outcome.Reason : $"All {readings.Count} readings are within the limit.",
            notes.Count == 0 ? null : string.Join(" ", notes));
    }

    private static Placement Place(Reading reading, decimal? min, bool minExclusive, decimal? max, bool maxExclusive)
    {
        var aboveMin = min is null || reading.Min > min || (reading.Min == min && (!minExclusive || reading.MinOpen));
        var belowMax = max is null || reading.Max < max || (reading.Max == max && (!maxExclusive || reading.MaxOpen));
        if (aboveMin && belowMax) return Placement.Within;
        var over = max is not null && (reading.Min > max || (reading.Min == max && (maxExclusive || reading.MinOpen)));
        var under = min is not null && (reading.Max < min || (reading.Max == min && (minExclusive || reading.MaxOpen)));
        return over || under ? Placement.Outside : Placement.Unclear;
    }

    private static Outcome Judged(Placement placement, string text) => placement switch
    {
        Placement.Within => Complies($"{text} is within the limit."),
        Placement.Outside => Fails($"{text} is outside the limit."),
        _ => Review($"{text} could be on either side of the limit."),
    };

    /// <summary>The reading in the rule's unit, or why it cannot be compared.</summary>
    private static (Reading? Reading, Outcome Problem) Read(string text, string? unit)
    {
        if (Reading.Parse(text) is not { } parsed) return (null, Review($"\"{text}\" is not a number that can be compared."));
        return parsed.In(unit) is { } converted ? (converted, default)
            : (null, Review($"\"{text}\" cannot be compared with a limit in {(string.IsNullOrWhiteSpace(unit) ? "no unit" : unit)}."));
    }

    private static Outcome Limited(AcceptanceRule rule, string text)
    {
        var (reading, problem) = Read(text, rule.Unit);
        if (reading is null) return problem;
        var (min, max) = rule.Kind switch
        {
            AcceptanceRuleKind.Maximum => (null, rule.Maximum),
            AcceptanceRuleKind.Minimum => (rule.Minimum, null),
            AcceptanceRuleKind.Target => AcceptanceRuleText.TargetLimits(rule),
            _ => (rule.Minimum, rule.Maximum),
        };
        var exclusive = rule.Kind != AcceptanceRuleKind.Target;
        return Judged(Place(reading.Value.Rounded(rule.DecimalPlaces), min, exclusive && rule.MinimumExclusive, max, exclusive && rule.MaximumExclusive), text);
    }

    private static AcceptanceDecision Deviation(AcceptanceRule rule, IReadOnlyList<string?> texts, Decision decide)
    {
        var unit = rule.Unit ?? texts.Select(text => Reading.Parse(text)?.Unit).FirstOrDefault(name => name is not null);
        var values = new List<decimal>();
        foreach (var text in texts)
        {
            var (reading, problem) = Read(text!.Trim(), unit);
            if (reading is null) return decide(problem.Verdict, problem.Reason);
            if (!reading.Value.IsExact) return decide(AcceptanceVerdict.NeedsReview, $"\"{text}\" is not an exact value, so the average is not known.");
            values.Add(reading.Value.Min!.Value);
        }
        var sum = values.Sum();
        if (rule.ToleranceIsPercent && sum == 0) return decide(AcceptanceVerdict.NeedsReview, "The average is zero, so a percentage deviation cannot be calculated.");
        var failed = new List<int>();
        for (var index = 0; index < values.Count; index++)
        {
            // Compared as totals, without dividing, so a value exactly on the limit is not lost to a repeating decimal.
            var difference = Math.Abs(values[index] * values.Count - sum) * (rule.ToleranceIsPercent ? 100 : 1);
            var basis = rule.ToleranceIsPercent ? Math.Abs(sum) : values.Count;
            var within = rule.DecimalPlaces is { } places
                ? decimal.Round(difference / basis, places, MidpointRounding.AwayFromZero) <= rule.Tolerance
                : difference <= rule.Tolerance * basis;
            if (!within) failed.Add(index + 1);
        }
        return failed.Count == 0
            ? decide(AcceptanceVerdict.Complies, $"All {values.Count} readings are close enough to the average.")
            : decide(AcceptanceVerdict.DoesNotComply, $"Too far from the average: reading {string.Join(", ", failed)}.");
    }

    private static AcceptanceDecision Total(AcceptanceRule rule, IReadOnlyList<string?> texts, Decision decide)
    {
        var total = new Reading(0, false, 0, false, rule.Unit);
        foreach (var text in texts)
        {
            var (reading, problem) = Read(text!.Trim(), rule.Unit);
            if (reading is not { } part) return decide(problem.Verdict, problem.Reason);
            total = total with { Min = total.Min + part.Min, MinOpen = total.MinOpen || part.MinOpen, Max = total.Max + part.Max, MaxOpen = total.MaxOpen || part.MaxOpen };
        }
        var outcome = Judged(Place(total.Rounded(rule.DecimalPlaces), rule.Minimum, rule.MinimumExclusive, rule.Maximum, rule.MaximumExclusive),
            total.IsExact ? $"The total of {AcceptanceRuleText.WithUnit(total.Min!.Value, rule.Unit)}" : "The total");
        return decide(outcome.Verdict, outcome.Reason);
    }

    private static readonly Regex Finding = new(
        @"^(?<finding>absent|absence|not detected|none detected|not present|no growth|present|presence|detected)(?:\s+of\s+(?<organism>.+?))?(?:\s+in\s+(?<quantity>\d+(?:\.\d+)?)\s*(?<unit>[a-zµ]+))?\.?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Outcome Presence(AcceptanceRule rule, string text)
    {
        var match = Finding.Match(Regex.Replace(text, @"\s+", " "));
        if (!match.Success) return Review($"\"{text}\" does not say whether it is absent or present.");
        if (match.Groups["organism"].Success && !string.IsNullOrWhiteSpace(rule.Organism) && Plain(match.Groups["organism"].Value) != Plain(rule.Organism))
            return Review($"\"{text}\" names something other than {rule.Organism}.");
        var present = match.Groups["finding"].Value.ToLowerInvariant() is "present" or "presence" or "detected";
        if (present != rule.MustBePresent) return Fails($"\"{text}\" does not meet the requirement.");
        if (match.Groups["quantity"].Success && rule.Quantity is { } needed)
        {
            var tested = Reading.Parse($"{match.Groups["quantity"].Value} {match.Groups["unit"].Value}")?.In(rule.QuantityUnit)?.Min;
            // Absence has to be shown in at least the stated quantity, and presence in no more than it.
            if (tested is null || (rule.MustBePresent ? tested > needed : tested < needed))
                return Review($"\"{text}\" was not tested in the quantity the specification states.");
        }
        return Complies($"\"{text}\" meets the requirement.");
    }

    private static Outcome Answer(AcceptanceRule rule, string text)
    {
        var answer = Plain(text);
        if (rule.ExpectedAnswers.Any(item => Plain(item) == answer)) return Complies($"\"{text}\" is an approved answer.");
        return rule.FailingAnswers.Any(item => Plain(item) == answer) ? Fails($"\"{text}\" is an answer that fails.") : Review($"\"{text}\" is not one of the approved answers.");
    }

    private static readonly Regex Uncountable = new(@"^(?:tntc|too numerous to count)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static Outcome Count(AcceptanceRule rule, string text)
    {
        if (Uncountable.IsMatch(text)) return Fails("The count is too numerous to count.");
        var (found, problem) = Read(text, rule.Unit);
        if (found is null) return problem;
        if (found.Value.Max < 0 || found.Value.Min < 0) return Review($"\"{text}\" is not a count.");
        var reading = found.Value.Rounded(rule.DecimalPlaces);
        var stated = Place(reading, null, false, rule.StatedLimit, false);
        if (stated == Placement.Within) return Complies($"{text} is within the stated limit.");
        if (rule.MaximumAcceptable is not { } maximum)
            return Review($"{text} is not within the stated limit, and the specification gives no maximum acceptable count.");
        return Place(reading, null, false, maximum, false) switch
        {
            Placement.Within => Complies($"{text} is within the maximum acceptable count.",
                stated == Placement.Outside ? "Above the stated limit, within the maximum acceptable count." : "May be above the stated limit; within the maximum acceptable count."),
            Placement.Outside => Fails($"{text} is above the maximum acceptable count."),
            _ => Review($"{text} could be above or below the maximum acceptable count."),
        };
    }

    private static AcceptanceDecision Descriptive(RecordedResult result, Decision decide)
    {
        if (result.AnalystComplies is not { } complies) return decide(AcceptanceVerdict.NeedsReview, "The analyst has not decided whether this complies.");
        if (string.IsNullOrWhiteSpace(result.DecidedBy)) return decide(AcceptanceVerdict.NeedsReview, "The decision does not say who made it.");
        return decide(complies ? AcceptanceVerdict.Complies : AcceptanceVerdict.DoesNotComply, $"Decided by {result.DecidedBy.Trim()}.");
    }

    /// <summary>Case, spacing, a joining hyphen and a final full stop do not change an answer. Signs and numbers do.</summary>
    internal static string Plain(string? text) =>
        Regex.Replace(Regex.Replace(text ?? "", @"(?<=\p{L})-(?=\p{L})", " "), @"\s+", " ").Trim().TrimEnd('.').ToLowerInvariant();
}
