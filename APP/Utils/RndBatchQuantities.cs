namespace APP.Utils;

/// <summary>
/// A formula gives the amount of each material in one unit of the product. What a batch needs is always worked out
/// from that, and never typed, so one slip cannot change what is weighed or what Production makes.
/// </summary>
public static class RndBatchQuantities
{
    private static readonly Dictionary<string, (string Kind, decimal Factor)> Measures = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mcg"] = ("mass", 0.001m), ["µg"] = ("mass", 0.001m), ["mg"] = ("mass", 1m), ["g"] = ("mass", 1_000m), ["kg"] = ("mass", 1_000_000m),
        ["ml"] = ("volume", 1m), ["l"] = ("volume", 1_000m),
    };

    /// <summary>How many of the product's units a batch makes, or null when the two units cannot be compared.</summary>
    public static decimal? Units(decimal batchSize, string batchUnit, decimal unitSize, string unitSizeUnit)
    {
        if (batchSize <= 0 || unitSize <= 0 || string.IsNullOrWhiteSpace(batchUnit) || string.IsNullOrWhiteSpace(unitSizeUnit)) return null;
        (batchUnit, unitSizeUnit) = (batchUnit.Trim(), unitSizeUnit.Trim());
        if (batchUnit.Equals(unitSizeUnit, StringComparison.OrdinalIgnoreCase)) return batchSize / unitSize;
        return Measures.TryGetValue(batchUnit, out var batch) && Measures.TryGetValue(unitSizeUnit, out var one) && batch.Kind == one.Kind
            ? batchSize * batch.Factor / (unitSize * one.Factor) : null;
    }

    public static decimal WithOverage(decimal quantity, decimal? overagePercent) => quantity * (1 + (overagePercent ?? 0) / 100);

    /// <summary>
    /// What a batch needs of one line, with its overage. It follows the number of units when the batch is measured like the
    /// product, and the percentage when it is weighed. Null means the person must work it out, such as for a pack in a weighed batch.
    /// </summary>
    public static (decimal? Quantity, string Unit) Needed(decimal perUnit, string lineUnit, decimal? percentage, decimal? overagePercent, decimal batchSize, string batchUnit, decimal? units)
    {
        if (units is { } count && perUnit > 0) return (Math.Round(WithOverage(perUnit * count, overagePercent), 6), lineUnit);
        var weighed = batchUnit is not null && Measures.TryGetValue(batchUnit.Trim(), out var measure) && measure.Kind == "mass";
        return weighed && percentage is > 0 ? (Math.Round(WithOverage(batchSize * percentage.Value / 100, overagePercent), 6), batchUnit.Trim()) : (null, null);
    }
}
