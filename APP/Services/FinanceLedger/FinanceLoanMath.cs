using DOMAIN.Entities.FinanceLedger;

namespace APP.Services.FinanceLedger;

/// <summary>Interest by the day and repayment plans. It reads and writes nothing.</summary>
public static class FinanceLoanMath
{
    public const int Decimals = 2;

    public static decimal Cents(decimal amount) => Math.Round(amount, Decimals, MidpointRounding.AwayFromZero);

    /// <summary>
    /// All interest from the first day through a day, not rounded. A day carries interest on what is owed at its end, so the day
    /// money is drawn counts and the day it is repaid does not. The division comes last, so a whole number of cents stays whole.
    /// </summary>
    /// <param name="changes">What was drawn, above zero, and repaid, below zero.</param>
    /// <param name="rates">Percent a year from a day.</param>
    public static decimal Interest(IEnumerable<(DateOnly Day, decimal Amount)> changes, IReadOnlyCollection<(DateOnly From, decimal Percent)> rates, FinanceDayBasis basis, DateOnly through)
    {
        var moves = changes.Where(item => item.Day <= through && item.Amount != 0).GroupBy(item => item.Day).Select(group => (Day: group.Key, Amount: group.Sum(item => item.Amount))).OrderBy(item => item.Day).ToList();
        if (moves.Count == 0 || rates.Count == 0) return 0;
        var first = moves[0].Day; var stop = through.AddDays(1);
        var breaks = moves.Select(item => item.Day).Concat(rates.Select(item => item.From))
            .Concat(basis == FinanceDayBasis.ActualYear ? Enumerable.Range(first.Year + 1, stop.Year - first.Year).Select(year => new DateOnly(year, 1, 1)) : [])
            .Where(day => day > first && day < stop).Append(first).Append(stop).Distinct().Order().ToList();
        var ordered = rates.OrderBy(item => item.From).ToList();
        var parts = new Dictionary<int, decimal>();
        for (var i = 0; i < breaks.Count - 1; i++)
        {
            var (from, to) = (breaks[i], breaks[i + 1]);
            var owed = moves.Where(item => item.Day <= from).Sum(item => item.Amount);
            var rate = ordered.LastOrDefault(item => item.From <= from, ordered[0]).Percent;
            var year = basis switch { FinanceDayBasis.Days360 => 360, FinanceDayBasis.Days365 => 365, _ => DateTime.IsLeapYear(from.Year) ? 366 : 365 };
            parts[year] = parts.GetValueOrDefault(year) + owed * rate * (to.DayNumber - from.DayNumber);
        }
        return parts.Sum(part => part.Value / (100m * part.Key));
    }

    /// <summary>The days repayments are due: every so many months from the first one, and the last day of the loan.</summary>
    public static List<DateOnly> DueDays(DateOnly start, DateOnly? firstOn, int everyMonths, DateOnly end)
    {
        if (everyMonths <= 0) return [end];
        var first = firstOn ?? start.AddMonths(everyMonths);
        var days = new List<DateOnly>();
        for (var i = 0; first.AddMonths(i * everyMonths) < end; i++) days.Add(first.AddMonths(i * everyMonths));
        days.Add(end);
        return days;
    }

    /// <summary>Splits an amount over the due days. The last one takes what rounding left.</summary>
    public static List<FinanceInstalment> Instalments(FinanceRepaymentPlan plan, decimal amount, List<DateOnly> days, decimal percent, int everyMonths)
    {
        if (plan == FinanceRepaymentPlan.AtEnd) days = [days[^1]];
        var rate = plan == FinanceRepaymentPlan.EqualPayments ? percent / 100m * everyMonths / 12m : 0;
        var factor = 1m;
        for (var i = 0; i < days.Count && rate > 0; i++) factor /= 1 + rate;
        var payment = rate > 0 ? Cents(amount * rate / (1 - factor)) : 0;
        var left = amount; var made = new List<FinanceInstalment>();
        for (var i = 0; i < days.Count; i++)
        {
            var principal = i == days.Count - 1 ? left : Math.Min(left, rate > 0 ? payment - Cents(left * rate) : Cents(amount / days.Count));
            if (principal > 0) made.Add(new() { DueOn = days[i], Principal = principal });
            left -= principal;
        }
        return made;
    }

    /// <summary>
    /// What is still to be repaid, by due day. A repayment pays the oldest instalment first. An early one, and money not drawn
    /// yet, take the last instalments away, so the next ones stay as agreed.
    /// </summary>
    public static List<FinanceInstalment> Open(IEnumerable<FinanceInstalment> agreed, decimal drawn, decimal repaidOnTime, decimal repaidEarly)
    {
        var open = agreed.OrderBy(item => item.DueOn).Select(item => new FinanceInstalment { DueOn = item.DueOn, Principal = item.Principal }).ToList();
        var last = open.Sum(item => item.Principal) - drawn + repaidEarly;
        for (var i = open.Count - 1; i >= 0 && last > 0; i--) { var part = Math.Min(last, open[i].Principal); open[i].Principal -= part; last -= part; }
        var oldest = repaidOnTime;
        for (var i = 0; i < open.Count && oldest > 0; i++) { var part = Math.Min(oldest, open[i].Principal); open[i].Principal -= part; oldest -= part; }
        return open.Where(item => item.Principal > 0).ToList();
    }

    /// <summary>The part of a fee that belongs to the days through a day, spread evenly until the loan ends.</summary>
    public static decimal FeeShare(decimal left, DateOnly lastShared, DateOnly through, DateOnly end)
    {
        if (left <= 0 || through <= lastShared) return 0;
        var days = end.DayNumber - 1 - lastShared.DayNumber;
        return through.DayNumber - lastShared.DayNumber >= days ? left : Cents(left * (through.DayNumber - lastShared.DayNumber) / days);
    }

    /// <summary>
    /// What is still to be paid, day by day, at the rates known now. Principal that is late is taken as repaid today, so later interest is not
    /// too high. The first row also holds the interest that is owed already.
    /// </summary>
    /// <param name="owedInterest">Interest in the books and not paid.</param>
    /// <param name="booked">All interest put in the books so far.</param>
    public static List<FinanceLoanScheduleRowDto> Schedule(List<FinanceInstalment> open, List<(DateOnly Day, decimal Amount)> changes, IReadOnlyCollection<(DateOnly From, decimal Percent)> rates, FinanceDayBasis basis,
        IEnumerable<DateOnly> interestDays, decimal owedInterest, decimal booked, DateOnly today)
    {
        if (open.Count == 0) return [];
        var left = open.Sum(item => item.Principal); var last = open.Max(item => item.DueOn);
        var paid = open.Select(item => (Day: item.DueOn < today ? today : item.DueOn, Amount: -item.Principal)).ToList();
        var days = open.Select(item => item.DueOn).Concat(interestDays.Where(day => day > today && day < last)).Distinct().Order().ToList();
        var rows = new List<FinanceLoanScheduleRowDto>(); var before = booked - owedInterest;
        foreach (var day in days)
        {
            var principal = open.Where(item => item.DueOn == day).Sum(item => item.Principal);
            var all = Math.Max(before, Cents(Interest(changes.Concat(paid), rates, basis, (day < today ? today : day).AddDays(-1))));
            rows.Add(new() { DueOn = day, Principal = principal, Interest = all - before, Left = left -= principal });
            before = all;
        }
        return rows;
    }
}
