using System.Text.RegularExpressions;

#nullable enable
namespace APP.Services.SpecificationLimits;

/// <summary>Compares and converts the units written beside results and limits. Units it cannot relate are never assumed to match.</summary>
public static class MeasurementUnits
{
    private static readonly Dictionary<string, string> Spellings = new()
    {
        ["o"] = "°", ["oc"] = "°c", ["of"] = "°f", ["gm"] = "g", ["gram"] = "g", ["grams"] = "g",
        ["mcg"] = "µg", ["ug"] = "µg", ["litre"] = "l", ["litres"] = "l", ["liter"] = "l", ["liters"] = "l",
        ["minute"] = "min", ["minutes"] = "min", ["mins"] = "min", ["hour"] = "h", ["hours"] = "h", ["hr"] = "h", ["hrs"] = "h",
        ["second"] = "s", ["seconds"] = "s", ["sec"] = "s", ["secs"] = "s",
        ["cfu/gm"] = "cfu/g", ["cfu/gram"] = "cfu/g",
    };

    private static readonly Dictionary<string, (string Dimension, decimal Factor)> Convertible = new()
    {
        ["kg"] = ("mass", 1_000_000m), ["g"] = ("mass", 1_000m), ["mg"] = ("mass", 1m), ["µg"] = ("mass", 0.001m),
        ["l"] = ("volume", 1_000m), ["ml"] = ("volume", 1m),
        ["h"] = ("time", 3_600m), ["min"] = ("time", 60m), ["s"] = ("time", 1m),
    };

    /// <summary>One spelling for each unit, or null when none is written.</summary>
    public static string? Canonical(string? unit)
    {
        if (string.IsNullOrWhiteSpace(unit)) return null;
        var text = Regex.Replace(unit.ToLowerInvariant(), @"\s+", "")
            .Replace('º', '°').Replace('˚', '°').Replace('μ', 'µ').Replace("²", "2").Replace("³", "3").Replace("per", "/").TrimEnd('.');
        return text.Length == 0 ? null : Spellings.GetValueOrDefault(text, text);
    }

    /// <summary>
    /// What a value in one unit is multiplied by to be in the other, or null when the two cannot be compared.
    /// A plain "%" or "cfu" leaves its basis out and is taken on the basis of the other.
    /// </summary>
    public static decimal? Factor(string? from, string? to)
    {
        var (source, target) = (Canonical(from), Canonical(to));
        if (source is null || source == target) return 1m;
        if (target is null) return null;
        if (source.StartsWith('%') && target.StartsWith('%')) return source == "%" || target == "%" ? 1m : null;
        if (source == "cfu" && target.StartsWith("cfu/", StringComparison.Ordinal)) return 1m;
        return Convertible.TryGetValue(source, out var a) && Convertible.TryGetValue(target, out var b) && a.Dimension == b.Dimension
            ? a.Factor / b.Factor : null;
    }

    /// <summary>Whether a value in this unit can never be below zero. Temperatures, angles and values without a unit can be.</summary>
    public static bool IsAmount(string? unit) => Canonical(unit) is { } name && !name.StartsWith('°');
}
