using System.Globalization;
using System.Text.RegularExpressions;

namespace APP.Services.QcWorksheets;

/// <summary>Limits that state both sides: "NLT 95.0% and NMT 110.0% of label claim".</summary>
public static partial class LimitEvaluator
{
    private const string Upper = @"nmt|not\s+more\s+than|maximum|<=|≤|<";
    private const string Lower = @"nlt|not\s+less\s+than|minimum|>=|≥|>";
    private const string Figure = @"[-+]?\d+(?:\.\d+)?";
    private const string UnitWord = @"%|[a-zµ°][a-zµ°/²³]*";

    /// <summary>
    /// Two opposite comparisons joined by "and", "but", a comma or a semicolon, with nothing but the first
    /// one's unit between them. "NLT 80% and RSD NMT 2%" is not a pair: the second limits something else.
    /// </summary>
    private static readonly Regex Pair = new(
        $@"^\s*(?:(?<lower>{Lower})|(?<upper>{Upper}|max)|min)\s*(?<first>{Figure})\s*(?<unit>{UnitWord})?(?:\s+of\s+[a-z ]+?)?\s*(?:[,;]\s*(?:and\s+|but\s+)?|\s(?:and|but)\s+)(?:(?<secondLower>{Lower}|min)|(?<secondUpper>{Upper}|max))\s*(?<second>{Figure})\s*(?<secondUnit>{UnitWord})?(?<rest>.*)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex Comparison = new(
        $@"(?:(?<![a-z])(?:nmt|nlt|not\s+more\s+than|not\s+less\s+than|maximum|minimum)|<=|>=|≤|≥|<|>)\s*{Figure}",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Judges a limit that holds more than one comparison, or returns null when it holds one or none.
    /// The first comparison alone used to decide, so 120% met "NLT 95.0% and NMT 110.0%".
    /// </summary>
    private static Judgement? JudgeTwoSided(string value, string limit)
    {
        // Only a limit that opens with a comparison is judged on it.
        if (!NotMoreThan.IsMatch(limit) && !NotLessThan.IsMatch(limit)) return null;
        var pair = Pair.Match(limit);
        if (!pair.Success && Comparison.Matches(limit).Count < 2) return null;

        var firstIsUpper = pair.Groups["upper"].Success;
        var opposite = pair.Success && firstIsUpper == pair.Groups["secondLower"].Success;
        var unit = pair.Groups["unit"].Value;
        var secondUnit = pair.Groups["secondUnit"].Value;
        var sameUnit = unit.Length == 0 || secondUnit.Length == 0 || string.Equals(unit, secondUnit, StringComparison.OrdinalIgnoreCase);
        if (!opposite || !sameUnit || Comparison.IsMatch(pair.Groups["rest"].Value)
            || !TryNumber(pair.Groups["first"].Value, out var first) || !TryNumber(pair.Groups["second"].Value, out var second))
            return Judgement.Indeterminate($"The limit '{limit}' states more than one comparison and they cannot be judged as one range.");

        var (low, high) = firstIsUpper ? (second, first) : (first, second);
        if (low > high)
            return Judgement.Indeterminate($"The limit '{limit}' states a range whose lower bound is above its upper bound.");

        return JudgeNumeric(
            value, limit,
            number => number >= low && number <= high,
            number => $"{number.ToString(CultureInfo.InvariantCulture)} falls outside the range "
                + $"{low.ToString(CultureInfo.InvariantCulture)}-{high.ToString(CultureInfo.InvariantCulture)} ('{limit}').");
    }
}
