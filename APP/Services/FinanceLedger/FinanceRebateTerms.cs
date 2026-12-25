using DOMAIN.Entities.FinanceLedger;

namespace APP.Services.FinanceLedger;

/// <summary>The arithmetic of a rebate agreement: steps reached, what they bring and how it is shared. It reads no data.</summary>
internal static class FinanceRebateTerms
{
    /// <summary>The purchases a step needs. With a growth target each step is a percentage above the earlier purchases.</summary>
    public static decimal Needed(FinanceRebateAgreement agreement, FinanceRebateStep step) =>
        agreement.GrowthBase is { } earlier ? earlier + FinanceStockCosting.Share(earlier, step.From, 100) : step.From;

    /// <summary>
    /// The rebate on some purchases when the whole period reaches a total. The purchases so far take the same share of it as
    /// all others, so a rebate that is counted on early does not fall on the first batches alone.
    /// </summary>
    /// <param name="total">In the measure of the agreement: what the period reaches.</param>
    /// <param name="bought">What the reward is worked out on: a value for a percentage, a quantity for an amount per unit.</param>
    public static decimal Rebate(FinanceRebateAgreement agreement, decimal total, decimal bought, int decimals)
    {
        if (total <= 0 || bought <= 0) return 0;
        var steps = agreement.Steps.Select(step => (From: Needed(agreement, step), step.Reward)).OrderBy(step => step.From).ToList();
        decimal amount;
        if (agreement.Scope == FinanceRebateScope.AllPurchases) amount = bought * steps.LastOrDefault(step => step.From <= total).Reward;
        else
        {
            decimal sum = 0;
            for (var i = 0; i < steps.Count && steps[i].From < total; i++)
                sum += (Math.Min(total, i + 1 < steps.Count ? steps[i + 1].From : total) - steps[i].From) * steps[i].Reward;
            amount = FinanceStockCosting.Share(sum, bought, total);
        }
        return Math.Round(agreement.Reward == FinanceRebateReward.Percentage ? amount / 100 : amount, decimals, MidpointRounding.AwayFromZero);
    }

    /// <summary>Why the terms could never work, or null when they can.</summary>
    public static string Wrong(FinanceRebateAgreement agreement)
    {
        var steps = agreement.Steps;
        if (steps is null || steps.Count is < 1 or > 10) return "Enter from 1 to 10 steps.";
        if (steps.Any(step => step.From < 0 || step.From > 1_000_000_000_000m || decimal.Round(step.From, 4) != step.From)) return "A step starts at zero or more, with at most 4 decimals.";
        if (steps.Any(step => step.Reward <= 0 || step.Reward > 1_000_000_000m || decimal.Round(step.Reward, 6) != step.Reward)) return "Each step needs a rebate above zero, with at most 6 decimals.";
        if (steps.Zip(steps.Skip(1)).Any(pair => pair.Second.From <= pair.First.From)) return "Each step must start above the one before it.";
        if (agreement.Reward == FinanceRebateReward.Percentage && steps.Any(step => step.Reward >= 100)) return "A rebate must be less than 100% of the purchases.";
        if (agreement.GrowthBase is { } earlier && (earlier <= 0 || earlier > 1_000_000_000_000m || decimal.Round(earlier, 4) != earlier)) return "Enter the earlier purchases that growth is counted from, above zero with at most 4 decimals.";
        return null;
    }

    /// <summary>Whether goods could count for both agreements. Then the same purchase would bring two rebates.</summary>
    public static bool Overlap(FinanceRebateAgreement one, FinanceRebateAgreement other) =>
        one.PartyId == other.PartyId && one.StartDate <= other.LastDay && other.StartDate <= one.LastDay && one.StartDate <= one.LastDay && other.StartDate <= other.LastDay
        && (one.Items.Count == 0 || other.Items.Count == 0 || one.Items.Any(item => other.Items.Any(same => same.Key == item.Key)));
}
