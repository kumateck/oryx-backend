using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What a request about an asset would do: the amounts of its entry, the register rows, the new terms and the new state.</summary>
internal sealed class FinanceAssetOutcome
{
    /// <summary>Empty when no amount changes.</summary>
    public FinanceEventType? Type { get; set; }
    public List<FinanceEventAmount> Amounts { get; } = [];
    public List<FinanceAssetMove> Moves { get; } = [];
    public List<FinanceAssetTerms> Terms { get; } = [];
    public List<FinanceAsset> Touched { get; } = [];
    public Action Apply { get; set; } = () => { };
    public (FinanceAssetTaxItemKind Kind, decimal Amount, Guid Currency, decimal InLedger)? Tax { get; set; }
}

/// <summary>Works out a request from the register as it is now. It is used when the request is made and again when it is approved. It saves nothing.</summary>
internal sealed class FinanceAssetWork(ApplicationDbContext db, FinanceLedgerService ledger, FinanceCompany company)
{
    private const decimal Largest = 1_000_000_000_000_000m;
    private static Error Wrong(string code, string text) => Error.Validation($"FinanceLedger.{code}", text);

    private bool Fits(decimal amount) => amount is >= 0 and <= Largest && decimal.Round(amount, company.LedgerDecimals) == amount;
    private decimal Rounded(decimal amount) => Math.Round(amount, company.LedgerDecimals, MidpointRounding.AwayFromZero);

    public async Task<Result<FinanceAssetOutcome>> Of(FinanceAssetChange change, List<FinanceAsset> family)
    {
        var asset = family[0];
        if (change.Kind is not (FinanceAssetChangeKind.Buy or FinanceAssetChangeKind.TakeOn))
        {
            if (asset.Status is not (FinanceAssetStatus.InUse or FinanceAssetStatus.UnderConstruction)) return Error.Conflict("FinanceLedger.AssetStatus", "Only an asset that is in the register can change.");
            if (asset.Kind == FinanceAssetKind.RightOfUse && change.Kind is not (FinanceAssetChangeKind.Impair or FinanceAssetChangeKind.Restore or FinanceAssetChangeKind.Move))
                return Error.Conflict("FinanceLedger.AssetLeased", "This is the right to use a leased thing. Change its lease instead.");
        }
        return change.Kind switch
        {
            FinanceAssetChangeKind.Buy or FinanceAssetChangeKind.TakeOn => await Bring(change, family),
            FinanceAssetChangeKind.AddCost => await AddCost(change, asset),
            FinanceAssetChangeKind.PutInUse => await PutInUse(change, asset),
            FinanceAssetChangeKind.ChangeTerms => await ChangeTerms(change, asset),
            FinanceAssetChangeKind.Revalue => await Revalue(change, asset),
            FinanceAssetChangeKind.Impair => await Impair(change, asset),
            FinanceAssetChangeKind.Restore => await Restore(change, asset),
            FinanceAssetChangeKind.Dispose => await Dispose(change, family),
            FinanceAssetChangeKind.Move => Move(change, family),
            _ => Wrong("AssetChange", "Choose what happened to the asset."),
        };
    }

    private void Add(FinanceAssetOutcome outcome, string name, decimal amount, Guid? currency = null)
    {
        if (amount != 0) outcome.Amounts.Add(new() { Name = name, Amount = amount, CurrencyId = currency ?? company.LedgerCurrencyId });
    }

    /// <summary>The change of a value on the side it belongs to: "assetUp" or "assetDown".</summary>
    private void UpOrDown(FinanceAssetOutcome outcome, string name, decimal amount) => Add(outcome, name + (amount > 0 ? "Up" : "Down"), Math.Abs(amount));

    private void Result(FinanceAssetOutcome outcome, decimal result) => Add(outcome, result > 0 ? "gain" : "loss", Math.Abs(result));

    private FinanceAssetMove Moved(FinanceAsset asset, FinanceAssetMoveKind kind, decimal cost = 0, decimal depreciation = 0, decimal reserve = 0, decimal result = 0, decimal proceeds = 0) =>
        new() { CompanyId = company.Id, AssetId = asset.Id, Kind = kind, Cost = cost, Depreciation = depreciation, Reserve = reserve, Result = result, Proceeds = proceeds };

    private async Task<Result<(decimal Ledger, FinanceRate Rate)>> InLedger(decimal amount, Guid currency, DateOnly date)
    {
        var rate = await ledger.RateOn(company, currency, date);
        return rate.IsFailure ? rate.Error : (FinanceLedgerService.InLedger(amount, currency, rate.Value.Rate, company.LedgerDecimals), rate.Value.Rate);
    }

    /// <summary>The costs of a bill in the ledger currency: what the standard allows in an asset, and what is an expense.</summary>
    private async Task<Result<(decimal Asset, decimal Expensed, decimal Total, decimal Allowed, FinanceRate Rate)>> Costs(FinanceAssetChange change)
    {
        var details = change.Details;
        if (details.Costs is not { Count: >= 1 and <= 50 } || details.Costs.Any(item => !Enum.IsDefined(item.Kind) || item.Amount is <= 0 or > Largest || decimal.Round(item.Amount, 4) != item.Amount)) return Wrong("Amount", "Enter each cost with what it is for and an amount above zero.");
        if (details.CurrencyId is not { } currency) return Wrong("Currency", "Choose the currency of the bill.");
        var total = details.Costs.Sum(item => item.Amount);
        var allowed = details.Costs.Where(item => item.Kind < FinanceAssetCostKind.Training).Sum(item => item.Amount);
        if (allowed == 0) return Wrong("AssetCost", "None of these costs may be part of an asset. Training, opening a site and general overhead are expenses.");
        var whole = await InLedger(total, currency, change.Date);
        if (whole.IsFailure) return whole.Error;
        var expensed = FinanceLedgerService.InLedger(total - allowed, currency, whole.Value.Rate, company.LedgerDecimals);
        var inAsset = whole.Value.Ledger - expensed;
        return inAsset <= 0 ? Wrong("Amount", "It is worth nothing in the ledger currency.") : (inAsset, expensed, total, allowed, whole.Value.Rate);
    }

    /// <summary>Who is paid for it: the bank on the day, or a supplier or buyer later.</summary>
    private async Task<Error> Settled(FinanceAssetOutcome outcome, FinanceAssetChangeDetails details, string paid, decimal amount, string who)
    {
        if (details.Document?.Trim().Length > 100) return Wrong("Document", "Keep the document number within 100 characters.");
        if (details.Paid) { Add(outcome, paid, amount, details.CurrencyId); details.PartyId = null; details.DueDate = null; return null; }
        if (details.PartyId is null || !await db.FinanceParties.AnyAsync(item => item.Id == details.PartyId && item.CompanyId == company.Id)) return Wrong("Party", $"Choose the {who}, or say that it was paid from the bank.");
        if (details.DueDate is { Year: < 2000 or > 2100 }) return Wrong("DueDate", "Choose a due date from 2000 to 2100.");
        Add(outcome, "owed", amount, details.CurrencyId);
        return null;
    }

    /// <summary>The first month that is charged, by the rules of the asset's class on the day of the request.</summary>
    private async Task<Func<DateOnly, DateOnly>> FirstMonth(FinanceAsset asset, DateOnly date) =>
        await FinanceAssetRules.OfClass(db, company.Id, asset.ClassId, date) is { FromNextMonth: true } ? day => FinanceDepreciation.MonthOf(day).AddMonths(1) : FinanceDepreciation.MonthOf;

    private async Task<Result<FinanceAssetOutcome>> Bring(FinanceAssetChange change, List<FinanceAsset> family)
    {
        var (details, outcome, takeOn) = (change.Details, new FinanceAssetOutcome(), change.Kind == FinanceAssetChangeKind.TakeOn);
        var asset = family[0];
        var first = await FirstMonth(asset, change.Date);
        if (takeOn || details.EntryId is not null) details.CurrencyId = company.LedgerCurrencyId;
        var costs = await Costs(change);
        if (costs.IsFailure) return costs.Error;
        if (details.ReadyOn is { Year: < 1950 or > 2100 }) return Wrong("Date", "Choose the day it is ready for use.");
        if (!takeOn && details.EntryId is null && details.Depreciated != 0) return Wrong("AssetDepreciated", "A new asset has no depreciation yet. Bring in an asset from before ORYX as one that is taken on.");
        if ((takeOn || details.EntryId is not null) && costs.Value.Expensed != 0) return Wrong("AssetCost", "Enter only the costs that are part of the asset.");
        if (takeOn && details.ReadyOn is { } ready && ready > change.Date) return Wrong("Date", "It was in use before the day it is taken on. Leave the day empty when it is still being built.");
        if (takeOn && details.ReadyOn is null && details.Depreciated != 0) return Wrong("AssetDepreciated", "An asset that is still being built has no depreciation.");

        // The parts take their share; the asset itself keeps the rest, so nothing is lost by rounding.
        var shares = new List<(FinanceAsset Asset, decimal Cost, decimal Depreciated)>();
        foreach (var part in details.Parts)
        {
            if (part.Amount is <= 0 or > Largest || decimal.Round(part.Amount, 4) != part.Amount) return Wrong("AssetParts", "Enter what each part cost, above zero.");
            shares.Add((family.Single(item => item.Id == part.AssetId), FinanceLedgerService.InLedger(part.Amount, details.CurrencyId!.Value, costs.Value.Rate, company.LedgerDecimals), part.Depreciated));
        }
        var rest = costs.Value.Asset - shares.Sum(item => item.Cost);
        if (rest <= 0) return Wrong("AssetParts", "The parts cost as much as the whole asset or more. Leave something for the asset itself.");
        shares.Insert(0, (asset, rest, details.Depreciated - shares.Sum(item => item.Depreciated)));
        foreach (var (item, cost, depreciated) in shares)
        {
            if (!Fits(depreciated) || depreciated > cost) return Wrong("AssetDepreciated", $"What was depreciated of {item.Name} is from zero to its cost.");
            if (cost == depreciated && item.Kind == FinanceAssetKind.Intangible) return Wrong("AssetDepreciated", $"{item.Name} is fully depreciated, so there is no value to bring in.");
            if (FinanceDepreciation.Refused(item.Plan, cost - depreciated) is { } refused) return refused;
            outcome.Moves.Add(Moved(item, takeOn ? FinanceAssetMoveKind.TakenOn : FinanceAssetMoveKind.Bought, cost, depreciated));
            outcome.Touched.Add(item);
            if (details.ReadyOn is { } day) outcome.Terms.Add(FinanceAssetChanges.Terms(company.Id, item.Id, takeOn || depreciated != 0 ? NextMonth(change.Date) : first(day), item.Plan, cost - depreciated));
        }
        outcome.Apply = () => { foreach (var item in family) (item.Status, item.ReadyOn) = (details.ReadyOn is null ? FinanceAssetStatus.UnderConstruction : FinanceAssetStatus.InUse, details.ReadyOn); };
        var whole = costs.Value.Asset;
        if (details.EntryId is { } entry)
        {
            if (await Adoptable(entry, change) is { } unfit) return unfit;
        }
        else if (takeOn)
        {
            outcome.Type = FinanceEventType.AssetTakenOn;
            if (asset.Kind == FinanceAssetKind.Tangible) { Add(outcome, "asset", whole); Add(outcome, "depreciation", details.Depreciated); }
            else Add(outcome, "intangible", whole - details.Depreciated);
            Add(outcome, "opening", whole - details.Depreciated);
        }
        else
        {
            outcome.Type = FinanceEventType.AssetAcquired;
            Add(outcome, asset.Kind == FinanceAssetKind.Tangible ? "asset" : "intangible", whole);
            Add(outcome, "expensed", costs.Value.Expensed);
            if (await Settled(outcome, details, "paid", costs.Value.Total, "supplier") is { } unsettled) return unsettled;
        }
        // What the tax book held of an older asset is entered there as an opening balance.
        if (!takeOn && details.Depreciated == 0) outcome.Tax = (FinanceAssetTaxItemKind.Cost, costs.Value.Allowed, details.CurrencyId!.Value, whole);
        return outcome;
    }

    /// <summary>An asset that comes in on the first day of a month is charged for that month; later in the month the old books already did.</summary>
    private static DateOnly NextMonth(DateOnly date) => date.Day == 1 ? date : FinanceDepreciation.MonthOf(date).AddMonths(1);

    /// <summary>Why a posted entry cannot be the source of an asset, or null when it can.</summary>
    private async Task<Error> Adoptable(Guid id, FinanceAssetChange change)
    {
        var entry = await db.FinanceEntries.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == company.Id);
        if (entry is not { Status: FinanceEntryStatus.Posted, ReversesEntryId: null }) return Wrong("AssetEntry", "Choose a posted entry that is not a reversal.");
        if (entry.Date != change.Date) return Wrong("Date", $"The entry is dated {entry.Date:d MMMM yyyy}. The asset takes the same day.");
        if (await db.FinanceEntries.AnyAsync(item => item.ReversesEntryId == id && item.Status != FinanceEntryStatus.Rejected)) return Error.Conflict("FinanceLedger.AssetEntry", "This entry is reversed.");
        if (await db.FinanceAssetMoves.AnyAsync(item => item.EntryId == id) || await db.FinanceLeaseMoves.AnyAsync(item => item.EntryId == id)) return Error.Conflict("FinanceLedger.AssetEntry", "This entry already belongs to an asset or a lease.");
        return null;
    }

    internal sealed record Now(FinanceAssetFigures Figures, decimal Charged, decimal Units, DateOnly Month);

    /// <summary>
    /// How an asset stands before a change of its value. Every month before the change must be charged first, and the change comes on or
    /// after the last thing that happened, so no month is worked out twice in two ways. New terms start with the first month not charged.
    /// </summary>
    internal async Task<Result<Now>> Stand(FinanceAsset asset, DateOnly date)
    {
        var figures = (await FinanceAssetLedger.Figures(db, [asset.Id])).GetValueOrDefault(asset.Id, FinanceAssetFigures.None);
        if (figures.Last > date) return Wrong("AssetDate", $"{asset.Name} last changed on {figures.Last:d MMMM yyyy}. Choose that day or a later one.");
        var month = FinanceDepreciation.MonthOf(date);
        if (asset.Terms is not { } terms) return new Now(figures, 0, 0, month);
        var moves = await db.FinanceAssetMoves.AsNoTracking().Where(move => move.TermsId == terms.Id && move.Kind == FinanceAssetMoveKind.Depreciation).Select(move => new { move.Depreciation, move.Units }).ToListAsync();
        decimal charged = moves.Sum(move => move.Depreciation), units = moves.Sum(move => move.Units);
        var last = await db.FinanceAssetRuns.Where(run => run.CompanyId == company.Id && run.Kind == FinanceAssetRunKind.Depreciation && run.Status == FinanceAssetChangeStatus.Approved).MaxAsync(run => (DateOnly?)run.Month);
        var first = last >= month ? last.Value.AddMonths(1) : month;
        var due = terms.Method == FinanceDepreciationMethod.Units ? terms.FromMonth < month && (last is null || last < month.AddMonths(-1)) && charged < terms.Base - terms.Residual
            : FinanceDepreciation.Total(terms, FinanceDepreciation.Months(terms, first.AddMonths(-1)), units, company.LedgerDecimals) > charged;
        if (due) return Error.Conflict("FinanceLedger.AssetMonths", $"Post the depreciation up to {first.AddMonths(-1):MMMM yyyy} first, so that the value of {asset.Name} is right on that day.");
        return new Now(figures, charged, units, first);
    }

    /// <summary>The same way to depreciate, over what is left of the life, from a new value on.</summary>
    private Result<FinanceAssetTerms> Onwards(FinanceAsset asset, Now now, decimal value, FinanceAssetPlan plan, decimal residualShare = 1)
    {
        if (plan is not null) return FinanceDepreciation.Refused(plan, value) is { } refused ? refused : FinanceAssetChanges.Terms(company.Id, asset.Id, now.Month, plan, value);
        var old = asset.Terms;
        var from = now.Month > old.FromMonth ? now.Month : old.FromMonth;
        var kept = new FinanceAssetPlan
        {
            Method = old.Method, YearRate = old.YearRate, Months = old.Months - FinanceDepreciation.Between(old.FromMonth, from), Units = old.Units - now.Units, Residual = Math.Min(value, Rounded(old.Residual * residualShare)),
        };
        if (kept.Months < 1 || kept.Units <= 0)
        {
            if (value - kept.Residual > 0) return Wrong("AssetPlan", $"The life of {asset.Name} is over. Say how what it is worth now is depreciated.");
            (kept.Months, kept.Units) = (kept.Months is null ? null : 1, kept.Units is null ? null : 1);
        }
        return FinanceAssetChanges.Terms(company.Id, asset.Id, from, kept, value);
    }

    private async Task<Result<FinanceAssetOutcome>> AddCost(FinanceAssetChange change, FinanceAsset asset)
    {
        var outcome = new FinanceAssetOutcome { Type = FinanceEventType.AssetAcquired };
        var stand = await Stand(asset, change.Date);
        if (stand.IsFailure) return stand.Error;
        if (change.Details.EntryId is not null) change.Details.CurrencyId = company.LedgerCurrencyId;
        var costs = await Costs(change);
        if (costs.IsFailure) return costs.Error;
        if (change.Details.EntryId is { } entry)
        {
            if (costs.Value.Expensed != 0) return Wrong("AssetCost", "Enter only the costs that are part of the asset.");
            if (await Adoptable(entry, change) is { } unfit) return unfit;
            outcome.Type = null;
        }
        else
        {
            Add(outcome, asset.Kind == FinanceAssetKind.Tangible ? "asset" : "intangible", costs.Value.Asset);
            Add(outcome, "expensed", costs.Value.Expensed);
            if (await Settled(outcome, change.Details, "paid", costs.Value.Total, "supplier") is { } unsettled) return unsettled;
        }
        outcome.Moves.Add(Moved(asset, FinanceAssetMoveKind.Bought, costs.Value.Asset));
        if (Renew(outcome, asset, stand.Value, stand.Value.Figures.Value + costs.Value.Asset, change.Details.Plan) is { } refused) return refused;
        outcome.Tax = (FinanceAssetTaxItemKind.Cost, costs.Value.Allowed, change.Details.CurrencyId!.Value, costs.Value.Asset);
        return outcome;
    }

    /// <summary>New terms for an asset in use. One that is still being built gets its terms when it is ready.</summary>
    private Error Renew(FinanceAssetOutcome outcome, FinanceAsset asset, Now now, decimal value, FinanceAssetPlan plan, decimal residualShare = 1)
    {
        outcome.Touched.Add(asset);
        if (asset.Status != FinanceAssetStatus.InUse) return null;
        var terms = Onwards(asset, now, value, plan, residualShare);
        if (terms.IsFailure) return terms.Error;
        outcome.Terms.Add(terms.Value);
        return null;
    }

    private async Task<Result<FinanceAssetOutcome>> PutInUse(FinanceAssetChange change, FinanceAsset asset)
    {
        if (asset.Status != FinanceAssetStatus.UnderConstruction) return Error.Conflict("FinanceLedger.AssetStatus", "It is already in use.");
        var figures = (await FinanceAssetLedger.Figures(db, [asset.Id])).GetValueOrDefault(asset.Id, FinanceAssetFigures.None);
        var (ready, plan, outcome) = (change.Details.ReadyOn ?? change.Date, change.Details.Plan ?? asset.Plan, new FinanceAssetOutcome());
        if (ready < asset.AcquiredOn || ready > change.Date) return Wrong("Date", $"The day it was ready is from {asset.AcquiredOn:d MMMM yyyy} to the day of this request.");
        if (FinanceDepreciation.Refused(plan, figures.Value) is { } refused) return refused;
        change.Details.ReadyOn = ready;
        outcome.Terms.Add(FinanceAssetChanges.Terms(company.Id, asset.Id, (await FirstMonth(asset, change.Date))(ready), plan, figures.Value));
        outcome.Touched.Add(asset);
        outcome.Apply = () => (asset.Status, asset.ReadyOn, asset.Plan) = (FinanceAssetStatus.InUse, ready, plan);
        return outcome;
    }

    private async Task<Result<FinanceAssetOutcome>> ChangeTerms(FinanceAssetChange change, FinanceAsset asset)
    {
        if (asset.Status != FinanceAssetStatus.InUse) return Error.Conflict("FinanceLedger.AssetStatus", "It is still being built. Its life is chosen when it is ready.");
        if (change.Details.Plan is null) return Wrong("AssetPlan", "Choose how it is depreciated from now on.");
        var stand = await Stand(asset, change.Date);
        if (stand.IsFailure) return stand.Error;
        var outcome = new FinanceAssetOutcome();
        if (Renew(outcome, asset, stand.Value, stand.Value.Figures.Value, change.Details.Plan) is { } refused) return refused;
        outcome.Apply = () => asset.Plan = change.Details.Plan;
        return outcome;
    }

    private async Task<decimal> Before(FinanceAsset asset, System.Linq.Expressions.Expression<Func<FinanceAssetMove, decimal>> what, params FinanceAssetMoveKind[] kinds) =>
        await db.FinanceAssetMoves.Where(move => move.AssetId == asset.Id && kinds.Contains(move.Kind)).SumAsync(what);

    private async Task<Result<FinanceAssetOutcome>> Revalue(FinanceAssetChange change, FinanceAsset asset)
    {
        if (asset.Status != FinanceAssetStatus.InUse) return Error.Conflict("FinanceLedger.AssetStatus", "An asset that is still being built is kept at cost.");
        if (change.Details.Value is not { } value || !Fits(value)) return Wrong("AssetValue", "Enter the new value.");
        var stand = await Stand(asset, change.Date);
        if (stand.IsFailure) return stand.Error;
        var (figures, outcome) = (stand.Value.Figures, new FinanceAssetOutcome { Type = FinanceEventType.AssetRevalued });
        var change1 = value - figures.Value;
        if (change1 == 0) return Wrong("AssetValue", "It is already worth that.");
        // A rise first takes back an earlier loss of the same kind; the rest is the reserve. A fall first uses the reserve.
        var lost = Math.Max(0, -await Before(asset, move => move.Result, FinanceAssetMoveKind.Revaluation));
        var reserve = change1 > 0 ? change1 - Math.Min(change1, lost) : -Math.Min(-change1, figures.Reserve);
        var result = change1 - reserve;
        var cost = value - figures.Cost;
        outcome.Moves.Add(Moved(asset, FinanceAssetMoveKind.Revaluation, cost, -figures.Depreciation, reserve, result));
        if (asset.Kind == FinanceAssetKind.Tangible) { UpOrDown(outcome, "asset", cost); Add(outcome, "depreciationDown", figures.Depreciation); }
        else UpOrDown(outcome, "intangible", change1);
        UpOrDown(outcome, "reserve", reserve); Result(outcome, result);
        return Renew(outcome, asset, stand.Value, value, change.Details.Plan) is { } refused ? refused : outcome;
    }

    private static string Written(FinanceAssetKind kind) => kind switch { FinanceAssetKind.Tangible => "depreciation", FinanceAssetKind.Intangible => "intangible", _ => "rightOfUse" };

    private async Task<Result<FinanceAssetOutcome>> Impair(FinanceAssetChange change, FinanceAsset asset)
    {
        if (change.Details.Value is not { } value || !Fits(value)) return Wrong("AssetValue", "Enter how much can be recovered.");
        var stand = await Stand(asset, change.Date);
        if (stand.IsFailure) return stand.Error;
        var (figures, outcome) = (stand.Value.Figures, new FinanceAssetOutcome { Type = FinanceEventType.AssetRevalued });
        var loss = figures.Value - value;
        if (loss <= 0) return Wrong("AssetValue", $"It is worth {figures.Value:#,##0.00} in the books, which is not more than can be recovered.");
        var reserve = Math.Min(loss, figures.Reserve);
        outcome.Moves.Add(Moved(asset, FinanceAssetMoveKind.Impairment, 0, loss, -reserve, reserve - loss));
        // Depreciation grows when value is lost; on the other two accounts the value itself goes down.
        UpOrDown(outcome, Written(asset.Kind), asset.Kind == FinanceAssetKind.Tangible ? loss : -loss);
        UpOrDown(outcome, "reserve", -reserve); Result(outcome, reserve - loss);
        return Renew(outcome, asset, stand.Value, value, change.Details.Plan) is { } refused ? refused : outcome;
    }

    private async Task<Result<FinanceAssetOutcome>> Restore(FinanceAssetChange change, FinanceAsset asset)
    {
        if (change.Details.Value is not { } value || !Fits(value)) return Wrong("AssetValue", "Enter how much can be recovered now.");
        var stand = await Stand(asset, change.Date);
        if (stand.IsFailure) return stand.Error;
        var (figures, outcome) = (stand.Value.Figures, new FinanceAssetOutcome { Type = FinanceEventType.AssetRevalued });
        FinanceAssetMoveKind[] kinds = [FinanceAssetMoveKind.Impairment, FinanceAssetMoveKind.Restored];
        var lost = await Before(asset, move => move.Depreciation, kinds);
        if (lost <= 0) return Error.Conflict("FinanceLedger.AssetValue", "It was never written down, so there is nothing to take back.");
        var most = figures.Value + Math.Min(lost, await Room(asset, figures.Value, stand.Value.Month) ?? lost);
        var rise = value - figures.Value;
        if (rise <= 0 || value > most) return Wrong("AssetValue", $"Enter a value above {figures.Value:#,##0.00} and up to {most:#,##0.00}, which is what it would be worth if it had never been written down.");
        // What the write-down took from the profit comes back there first; the rest goes back to the reserve.
        var gain = Math.Min(rise, Math.Max(0, -await Before(asset, move => move.Result, kinds)));
        outcome.Moves.Add(Moved(asset, FinanceAssetMoveKind.Restored, 0, -rise, rise - gain, gain));
        UpOrDown(outcome, Written(asset.Kind), asset.Kind == FinanceAssetKind.Tangible ? -rise : rise);
        UpOrDown(outcome, "reserve", rise - gain); Result(outcome, gain);
        return Renew(outcome, asset, stand.Value, value, change.Details.Plan) is { } refused ? refused : outcome;
    }

    /// <summary>How much more it would be worth under the terms before it was first written down. Null when it changed in another way since.</summary>
    private async Task<decimal?> Room(FinanceAsset asset, decimal value, DateOnly month)
    {
        var changes = await db.FinanceAssetChanges.AsNoTracking().Where(item => item.AssetId == asset.Id && item.Status == FinanceAssetChangeStatus.Approved).OrderBy(item => item.DecidedAt).ToListAsync();
        var first = changes.FindLastIndex(item => item.Kind == FinanceAssetChangeKind.Revalue) + 1;
        if (changes.Skip(first).SkipWhile(item => item.Kind != FinanceAssetChangeKind.Impair).ToList() is not { Count: > 0 } since) return null;
        if (since.Any(item => item.Kind is not (FinanceAssetChangeKind.Impair or FinanceAssetChangeKind.Restore or FinanceAssetChangeKind.Move))) return null;
        if (since[0].Before.Single(item => item.AssetId == asset.Id).TermsId is not { } old) return null;
        var terms = await db.FinanceAssetTerms.AsNoTracking().SingleAsync(item => item.Id == old);
        if (terms.Method == FinanceDepreciationMethod.Units) return null;
        return Math.Max(0, terms.Base - FinanceDepreciation.Total(terms, FinanceDepreciation.Months(terms, month.AddMonths(-1)), 0, company.LedgerDecimals) - value);
    }

    private async Task<Result<FinanceAssetOutcome>> Dispose(FinanceAssetChange change, List<FinanceAsset> family)
    {
        var (details, asset, outcome) = (change.Details, family[0], new FinanceAssetOutcome { Type = FinanceEventType.AssetDisposed });
        if (details.Proceeds is < 0 or > Largest || decimal.Round(details.Proceeds, 4) != details.Proceeds) return Wrong("Amount", "Enter what it was sold for, or zero when it was scrapped.");
        var received = 0m;
        if (details.Proceeds > 0)
        {
            if (details.CurrencyId is not { } currency) return Wrong("Currency", "Choose the currency it was sold in.");
            var rate = await InLedger(details.Proceeds, currency, change.Date);
            if (rate.IsFailure) return rate.Error;
            received = rate.Value.Ledger;
            if (await Settled(outcome, details, "received", details.Proceeds, "buyer") is { } unsettled) return unsettled;
        }
        var partly = details.CostPart is not null;
        decimal costs = 0, depreciations = 0, reserves = 0;
        foreach (var item in partly ? [asset] : family)
        {
            var stand = await Stand(item, change.Date);
            if (stand.IsFailure) return stand.Error;
            var figures = stand.Value.Figures;
            if (partly && (!Fits(details.CostPart!.Value) || details.CostPart <= 0 || details.CostPart >= figures.Cost)) return Wrong("AssetPart", $"The cost of the part that leaves is above zero and below {figures.Cost:#,##0.00}. Leave it empty to take all of it out.");
            var share = partly ? details.CostPart!.Value / figures.Cost : 1;
            var (cost, depreciation, reserve) = partly ? (details.CostPart!.Value, Rounded(figures.Depreciation * share), Rounded(figures.Reserve * share)) : (figures.Cost, figures.Depreciation, figures.Reserve);
            var proceeds = item == asset ? received : 0;
            if (cost != 0 || reserve != 0) outcome.Moves.Add(Moved(item, FinanceAssetMoveKind.Disposal, -cost, -depreciation, -reserve, proceeds - (cost - depreciation), proceeds));
            (costs, depreciations, reserves) = (costs + cost, depreciations + depreciation, reserves + reserve);
            if (partly) { if (Renew(outcome, item, stand.Value, figures.Value - (cost - depreciation), null, 1 - share) is { } refused) return refused; }
            else outcome.Touched.Add(item);
        }
        if (asset.Kind == FinanceAssetKind.Tangible) { Add(outcome, "asset", costs); Add(outcome, "depreciation", depreciations); }
        else Add(outcome, "intangible", costs - depreciations);
        Add(outcome, "reserve", reserves); Result(outcome, received - (costs - depreciations));
        // An intangible asset that is used up leaves without an entry: its account already holds nothing of it.
        if (outcome.Amounts.Count == 0) { outcome.Type = null; outcome.Moves.Clear(); }
        if (!partly) outcome.Apply = () => { foreach (var item in family) (item.Status, item.DisposedOn) = (FinanceAssetStatus.Disposed, change.Date); };
        if (details.Proceeds > 0) outcome.Tax = (FinanceAssetTaxItemKind.Sale, details.Proceeds, details.CurrencyId!.Value, received);
        return outcome;
    }

    private static Result<FinanceAssetOutcome> Move(FinanceAssetChange change, List<FinanceAsset> family)
    {
        var details = change.Details;
        string location = FinanceAssets.Text(details.Location), custodian = FinanceAssets.Text(details.Custodian);
        if (location is null && custodian is null && details.DepartmentId is null) return Wrong("AssetPlace", "Say where it goes, to which department or to whom.");
        var outcome = new FinanceAssetOutcome();
        outcome.Touched.AddRange(family);
        outcome.Apply = () =>
        {
            foreach (var item in family) (item.Location, item.Custodian, item.DepartmentId) = (location ?? item.Location, custodian ?? item.Custodian, details.DepartmentId ?? item.DepartmentId);
        };
        return outcome;
    }
}
