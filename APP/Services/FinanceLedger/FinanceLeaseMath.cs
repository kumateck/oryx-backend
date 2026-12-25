using DOMAIN.Entities.FinanceLedger;

namespace APP.Services.FinanceLedger;

/// <summary>
/// The debt of a lease on any day, worked out from its terms and what was really paid. The debt itself is never rounded on the
/// way: a balance is rounded once, when it is posted. Time counts in months from the first day, with part of a month by days.
/// </summary>
public static class FinanceLeaseMath
{
    /// <summary>The accounting rule for leases calls no lease of more than twelve months a short one.</summary>
    public const int LongestShort = 12;

    /// <summary>Months from the first day to the start of a day.</summary>
    public static decimal Time(DateOnly from, DateOnly day)
    {
        var whole = Math.Max(0, (day.Year - from.Year) * 12 + day.Month - from.Month);
        while (whole > 0 && from.AddMonths(whole) > day) whole--;
        var start = from.AddMonths(whole);
        return day <= start ? whole : whole + (day.DayNumber - start.DayNumber) / (decimal)(from.AddMonths(whole + 1).DayNumber - start.DayNumber);
    }

    /// <summary>A payment on the last day of a month of the lease counts as made at its end, and any other at the start of its day.</summary>
    public static decimal PaidAt(DateOnly from, DateOnly day)
    {
        var end = Time(from, day.AddDays(1));
        return end == decimal.Truncate(end) ? end : Time(from, day);
    }

    /// <summary>What an amount grows to over so many months at an effective yearly rate. Below zero months it is discounted.</summary>
    public static decimal Growth(decimal yearRate, decimal months)
    {
        if (months < 0) return 1 / Growth(yearRate, -months);
        var years = (int)(months / 12);
        var result = 1m;
        for (var year = 0; year < years; year++) result *= 1 + yearRate;
        var rest = (months - years * 12) / 12;
        return rest == 0 || yearRate == 0 ? result : result * Exp(rest * Ln(1 + yearRate));
    }

    /// <summary>What the payments are worth on the first day.</summary>
    public static decimal Present(DateOnly from, decimal yearRate, IEnumerable<FinanceLeasePayment> payments) =>
        payments.Sum(item => item.Amount / Growth(yearRate, PaidAt(from, item.Date)));

    /// <summary>The debt at a time, not rounded, after what was paid until then.</summary>
    public static decimal Debt(FinanceLeaseTerms terms, IEnumerable<FinanceLeasePayment> paid, decimal at)
    {
        var debt = terms.Opening * Growth(terms.YearRate, at);
        return paid.Select(item => (item.Amount, At: PaidAt(terms.FromDate, item.Date))).Where(item => item.At <= at).Aggregate(debt, (left, item) => left - item.Amount * Growth(terms.YearRate, at - item.At));
    }

    /// <summary>The plan: every payment with the interest since the one before.</summary>
    public static List<FinanceLeaseScheduleRowDto> Schedule(FinanceLeaseTerms terms, int decimals = 2)
    {
        var rows = new List<FinanceLeaseScheduleRowDto>();
        var balance = Rounded(terms.Opening, decimals);
        var made = new List<FinanceLeasePayment>();
        foreach (var payment in terms.Payments.OrderBy(item => item.Date))
        {
            made.Add(payment);
            var after = Rounded(Debt(terms, made, PaidAt(terms.FromDate, payment.Date)), decimals);
            // Interest is what makes the row add up, so the rounded columns always do.
            rows.Add(new() { Date = payment.Date, Opening = balance, Payment = payment.Amount, Closing = after, Interest = after + payment.Amount - balance });
            balance = after;
        }
        return rows;
    }

    public static decimal Rounded(decimal amount, int decimals = 2) => Math.Round(amount, decimals, MidpointRounding.AwayFromZero);

    /// <summary>For 1 to 11, which covers every rate a lease can have.</summary>
    private static decimal Ln(decimal value)
    {
        var halvings = 0;
        while (value > 1.5m) { value /= 2; halvings++; }
        return Series(value) + halvings * Series(1.5m) + (halvings == 0 ? 0 : halvings * (Series(4m / 3)));

        static decimal Series(decimal number)
        {
            decimal ratio = (number - 1) / (number + 1), square = ratio * ratio, term = ratio, sum = 0;
            for (var i = 1; i < 60; i += 2) { sum += term / i; term *= square; }
            return 2 * sum;
        }
    }

    private static decimal Exp(decimal power)
    {
        decimal term = 1, sum = 1;
        for (var i = 1; i < 40; i++) { term *= power / i; sum += term; }
        return sum;
    }
}
