using DOMAIN.Entities.Currencies;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Costing;

/// <summary>US dollars for one unit of any currency on one day, from the exchange rates Finance records.</summary>
public sealed class DatedRates
{
    private static readonly string[] DollarNames = ["us dollar", "united states dollar", "usd"];
    private readonly Dictionary<Guid, (string Name, decimal? ToBase)> rates;

    private DatedRates(Dictionary<Guid, (string, decimal?)> rates, Guid dollar, DateTime date)
    {
        this.rates = rates;
        Dollar = dollar;
        Date = date;
    }

    public Guid Dollar { get; }
    public DateTime Date { get; }
    /// <summary>Base currency for one US dollar.</summary>
    public decimal DollarToBase => rates[Dollar].ToBase!.Value;

    /// <summary>The dollar is found by its name: its "$" sign is shared with other currencies.</summary>
    public static bool IsDollar(Currency currency) =>
        DollarNames.Contains(currency.Name?.Trim().ToLowerInvariant()) || currency.Symbol?.Trim().ToUpperInvariant() is "USD" or "US$";

    public static async Task<Result<DatedRates>> Load(ApplicationDbContext db, DateTime date)
    {
        var currencies = await db.Currencies.AsNoTracking().ToListAsync();
        var dollar = currencies.FirstOrDefault(IsDollar);
        if (dollar is null)
            return Error.Validation("LandedCost.Dollar", "Costs are kept in US dollars. Add the US Dollar to the currencies first.");
        var until = date.Date.AddDays(1);
        var dated = await db.ExchangeRates.AsNoTracking().Where(rate => rate.EffectiveDate < until)
            .Select(rate => new { rate.CurrencyId, rate.EffectiveDate, rate.RateToBase }).ToListAsync();
        var latest = dated.GroupBy(rate => rate.CurrencyId).ToDictionary(group => group.Key, group => group.MaxBy(rate => rate.EffectiveDate)!.RateToBase);
        var rates = currencies.ToDictionary(currency => currency.Id, currency => (currency.Name,
            currency.IsBaseCurrency ? 1m : latest.TryGetValue(currency.Id, out var rate) && rate > 0 ? rate : (decimal?)null));
        if (rates[dollar.Id].Item2 is null) return Missing(dollar.Name, date);
        return new DatedRates(rates, dollar.Id, date);
    }

    public Result<decimal> ToDollar(Guid currencyId)
    {
        if (currencyId == Dollar) return 1m;
        if (!rates.TryGetValue(currencyId, out var currency)) return Error.Validation("LandedCost.Currency", "The currency no longer exists.");
        if (currency.ToBase is null) return Missing(currency.Name, Date);
        return currency.ToBase.Value / DollarToBase;
    }

    private static Error Missing(string name, DateTime date) => Error.Validation("LandedCost.ExchangeRate",
        $"There is no exchange rate for {name} on the clearing date, {date:dd MMM yyyy}. Add it in Finance, then try again.");
}
