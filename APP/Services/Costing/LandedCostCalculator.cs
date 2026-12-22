namespace APP.Services.Costing;

/// <summary>
/// Shares a consignment's other charges over every material on the invoice by value:
/// allocation = line amount ÷ invoice FOB total × other charges; unit cost = rate + allocation ÷ quantity.
/// </summary>
public static class LandedCostCalculator
{
    /// <summary>Money is kept to this many decimals and rounded only for display.</summary>
    public const int Decimals = 10;

    public sealed record Line(decimal Quantity, decimal Rate);
    public sealed record Costed(decimal Amount, decimal Allocation, decimal AllocationPerUnit, decimal UnitCost);
    public sealed record Batch(decimal Total, decimal Used);
    public sealed record TopUpShare(decimal PerUnit, decimal OnHand, decimal Used);

    public static decimal Round(decimal value) => Math.Round(value, Decimals, MidpointRounding.AwayFromZero);

    public static List<Costed> Allocate(IReadOnlyList<Line> lines, decimal otherCharges)
    {
        var shares = Share(lines.Select(line => Round(line.Quantity * line.Rate)).ToList(), otherCharges);
        return lines.Select((line, index) =>
        {
            var perUnit = Round(shares[index] / line.Quantity);
            return new Costed(Round(line.Quantity * line.Rate), shares[index], perUnit, line.Rate + perUnit);
        }).ToList();
    }

    /// <summary>Splits an amount by weight. The heaviest takes what rounding leaves, so the shares always add up to the amount.</summary>
    public static List<decimal> Share(IReadOnlyList<decimal> weights, decimal amount)
    {
        var total = weights.Sum();
        if (total <= 0) throw new ArgumentException("There is no value to share by.", nameof(weights));
        var shares = weights.Select(weight => Round(weight / total * amount)).ToList();
        var heaviest = weights.Select((weight, index) => (weight, index)).MaxBy(item => item.weight).index;
        shares[heaviest] += amount - shares.Sum();
        return shares;
    }

    /// <summary>
    /// Splits one material's top-up between what is on hand and what is used, batch by batch. The last item returned is the
    /// quantity not yet in stock records, which counts as on hand.
    /// </summary>
    public static List<TopUpShare> TopUp(decimal amount, decimal quantity, IReadOnlyList<Batch> batches)
    {
        var received = batches.Sum(batch => batch.Total);
        var perUnit = Round(amount / Math.Max(quantity, received));
        var rows = batches.Select(batch =>
        {
            var used = Math.Clamp(batch.Used, 0, batch.Total);
            return new TopUpShare(perUnit, Round((batch.Total - used) * perUnit), Round(used * perUnit));
        }).ToList();
        rows.Add(new TopUpShare(perUnit, Round(Math.Max(0, quantity - received) * perUnit), 0));
        return rows;
    }
}
