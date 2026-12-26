using System.Globalization;
using System.Text.RegularExpressions;

#nullable enable
namespace APP.Services.SpecificationLimits;

/// <summary>
/// What a recorded result says about the measured value: "98.6%" is that value, "&lt;10" is anything below 10.
/// An end that is not known is null. An open end leaves its own number out.
/// </summary>
internal readonly record struct Reading(decimal? Min, bool MinOpen, decimal? Max, bool MaxOpen, string? Unit)
{
    public bool IsExact => Min is not null && Min == Max;

    private const string Number = @"[-+]?\d+(?:\.\d+)?|[-+]?\.\d+|[-+]?\d{1,3}(?:,\d{3})+(?:\.\d+)?";
    // A unit starts with a letter or symbol and holds no other number, apart from a power such as cm2.
    private const string UnitText = @"(?<unit>[%°a-zµ][%°a-zµ/ .]*(?:[23²³])?)?";
    private static readonly Regex Single = new($@"^(?<sign><=|>=|<|>|≤|≥)?\s*(?<value>{Number})\s*{UnitText}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Between = new($@"^(?<low>{Number})\s*(?<first>[%°a-zµ/]*?)\s*(?:-|–|—|\bto\b)\s*(?<high>{Number})\s*{UnitText}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Power = new(@"^(?<sign><=|>=|<|>|≤|≥)?\s*(?:(?<times>\d+(?:\.\d+)?)\s*[x×*]\s*)?10(?:\^(?<power>\d{1,2})|(?<raised>[⁰¹²³⁴⁵⁶⁷⁸⁹]{1,2}))(?<rest>\D.*)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private const string Raised = "⁰¹²³⁴⁵⁶⁷⁸⁹";
    private const decimal Largest = 1_000_000_000_000m;

    /// <summary>Reads a result that is a number and its unit and nothing else; null when it is anything more, so no part of it is ignored.</summary>
    public static Reading? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var value = text.Trim().Replace('−', '-').Replace('º', '°').Replace('˚', '°').Replace('μ', 'µ').Replace('＜', '<').Replace('＞', '>');
        value = WriteOutPower(value);

        var between = Between.Match(value);
        if (between.Success)
        {
            var (low, high) = (ToNumber(between.Groups["low"].Value), ToNumber(between.Groups["high"].Value));
            var unit = Blank(between.Groups["unit"].Value);
            var first = Blank(between.Groups["first"].Value);
            if (low is null || high is null || low > high) return null;
            if (first is not null && MeasurementUnits.Canonical(first) != MeasurementUnits.Canonical(unit)) return null;
            return new Reading(low, false, high, false, unit);
        }

        var match = Single.Match(value);
        if (!match.Success || ToNumber(match.Groups["value"].Value) is not { } number) return null;
        var name = Blank(match.Groups["unit"].Value);
        return match.Groups["sign"].Value switch
        {
            "<" => new Reading(null, false, number, true, name),
            "<=" or "≤" => new Reading(null, false, number, false, name),
            ">" => new Reading(number, true, null, false, name),
            ">=" or "≥" => new Reading(number, false, null, false, name),
            _ => new Reading(number, false, number, false, name),
        };
    }

    /// <summary>The reading in the unit of the limit, or null when the units cannot be compared.</summary>
    public Reading? In(string? unit)
    {
        if (MeasurementUnits.Factor(Unit, unit) is not { } factor) return null;
        // An amount is never below zero, so "<0.5%" is between 0 and 0.5%.
        var min = Min is null && Max >= 0 && MeasurementUnits.IsAmount(unit ?? Unit) ? 0m : Min * factor;
        return new Reading(min, MinOpen, Max * factor, MaxOpen, unit);
    }

    /// <summary>An exact value rounded as the rule says. "Less than" and "more than" results are left as written.</summary>
    public Reading Rounded(int? places)
    {
        if (places is not { } digits || !IsExact) return this;
        var rounded = decimal.Round(Min!.Value, digits, MidpointRounding.AwayFromZero);
        return this with { Min = rounded, Max = rounded };
    }

    private static string WriteOutPower(string value)
    {
        var match = Power.Match(value);
        if (!match.Success) return value;
        var power = match.Groups["power"].Success ? int.Parse(match.Groups["power"].Value, CultureInfo.InvariantCulture)
            : match.Groups["raised"].Value.Aggregate(0, (total, digit) => total * 10 + Raised.IndexOf(digit));
        if (power > 12) return value;
        var number = match.Groups["times"].Success ? ToNumber(match.Groups["times"].Value) : 1m;
        if (number is null) return value;
        for (var index = 0; index < power; index++) number *= 10m;
        return $"{match.Groups["sign"].Value}{number.Value.ToString(CultureInfo.InvariantCulture)}{match.Groups["rest"].Value}";
    }

    private static decimal? ToNumber(string text) =>
        decimal.TryParse(text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && Math.Abs(number) <= Largest ? number : null;

    private static string? Blank(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
