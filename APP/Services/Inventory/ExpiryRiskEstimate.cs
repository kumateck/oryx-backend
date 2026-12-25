namespace APP.Services.Inventory;

/// <summary>What will probably be left of an item's batches when they expire, if use goes on as it did.</summary>
internal static class ExpiryRiskEstimate
{
    /// <summary>
    /// The batch that expires first is used first, and nothing is used from a batch once it has expired. Batches without a date are
    /// used last. The answer has the same order as <paramref name="batches"/>.
    /// </summary>
    internal static List<decimal> Left(IReadOnlyList<(decimal Quantity, int? DaysLeft)> batches, decimal usePerDay)
    {
        var left = batches.Select(batch => batch.Quantity).ToList();
        if (usePerDay <= 0) return left;
        var day = 0m;
        foreach (var index in Enumerable.Range(0, batches.Count).OrderBy(index => batches[index].DaysLeft ?? int.MaxValue))
        {
            var (quantity, daysLeft) = batches[index];
            var used = daysLeft is { } last ? Math.Min(quantity, Math.Max(0, last - day) * usePerDay) : quantity;
            left[index] = Math.Round(quantity - used, 6, MidpointRounding.AwayFromZero);
            day += used / usePerDay;
        }
        return left;
    }
}
