using System.Text.Json;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>The capital allowances of one country, read from a data file in AssetTax. A released file never changes: a correction is the next version.</summary>
public sealed record FinanceTaxRules(string Key, int Version, string Name, decimal SmallPool, List<string> Notes, List<string> Sources, List<FinanceTaxRuleClass> Classes, string ReviewedBy = null)
{
    public static readonly IReadOnlyList<FinanceTaxRules> All = Read();

    public string Code => $"{Key}-v{Version}";
    public static FinanceTaxRules Of(FinanceCompany company) => All.Where(item => item.Key == company.CountryPack).MaxBy(item => item.Version);
    public FinanceTaxRuleClass Class(string key) => Classes.FirstOrDefault(item => item.Key == key);

    private static List<FinanceTaxRules> Read()
    {
        var assembly = typeof(FinanceTaxRules).Assembly;
        return assembly.GetManifestResourceNames().Where(name => name.StartsWith("FinanceAssetTax/")).Order().Select(name =>
        {
            using var file = assembly.GetManifestResourceStream(name)!;
            return JsonSerializer.Deserialize<FinanceTaxRules>(file, FinancePacks.FileOptions);
        }).ToList();
    }
}

/// <param name="Rate">Empty takes the life of each asset.</param>
/// <param name="Shared">One pool for the whole class. Otherwise each asset has its own.</param>
/// <param name="CarLimit">The most that counts of a car that is not a commercial vehicle.</param>
public sealed record FinanceTaxRuleClass(string Key, string Name, bool Shared, decimal? Rate = null, decimal? CarLimit = null)
{
    public FinanceTaxClassDto Dto => new() { Key = Key, Name = Name, Rate = Rate, Shared = Shared };
}

/// <summary>What a purchase or a sale means for the tax book, saved with its approval.</summary>
internal static class FinanceAssetTaxItems
{
    /// <summary>Adds the item of an approved change, or says why it cannot. An asset without a tax class is not in the tax book.</summary>
    public static async Task<Error> Add(ApplicationDbContext db, FinanceLedgerService ledger, FinanceCompany company, FinanceAsset asset, FinanceAssetChange change, FinanceAssetTaxItemKind kind, decimal amount, Guid currency, decimal inLedger, int? lifeMonths)
    {
        if (asset.TaxClass is null || company.TaxCurrencyId is not { } taxCurrency || FinanceTaxRules.Of(company)?.Class(asset.TaxClass) is not { } taxClass) return null;
        decimal value;
        if (change.Details.TaxAmount is { } given) value = given;
        else if (amount == 0) value = 0;
        else if (currency == taxCurrency) value = amount;
        else if (taxCurrency == company.LedgerCurrencyId) value = inLedger;
        else
        {
            var rate = await ledger.RateOn(company, taxCurrency, change.Date);
            if (rate.IsFailure) return Error.Validation("FinanceLedger.TaxAmount", $"The tax book needs this amount in {await db.Currencies.Where(item => item.Id == taxCurrency).Select(item => item.Name).SingleAsync()}, and there is no approved rate for the day. Enter the tax amount, or have a rate approved first.");
            // The rate says what one unit of the tax currency is worth in the ledger or the other way round; here it is used backwards.
            value = Math.Round(rate.Value.Rate.BaseCurrencyId == taxCurrency ? inLedger / rate.Value.Rate.Rate : inLedger * rate.Value.Rate.Rate, 2, MidpointRounding.AwayFromZero);
        }
        if (kind == FinanceAssetTaxItemKind.Cost && change.Details.PrivateCar && taxClass.CarLimit is { } limit) value = Math.Min(value, limit);
        db.FinanceAssetTaxItems.Add(new()
        {
            Id = Guid.NewGuid(), CompanyId = company.Id, AssetId = asset.ParentId ?? asset.Id, ChangeId = change.Id, Kind = kind, TaxClass = asset.TaxClass, Date = change.Date, Amount = value,
            LifeYears = taxClass.Rate is null && kind == FinanceAssetTaxItemKind.Cost ? Math.Max(1, (int)Math.Ceiling((lifeMonths ?? 12) / 12m)) : null, Description = $"{asset.Number} {asset.Name}", CreatedAt = DateTime.UtcNow, CreatedById = change.CreatedById,
        });
        return null;
    }

    /// <summary>Takes the item of a reversed change out again. An approved year stays, so what it used is taken back in the next one.</summary>
    public static async Task Undo(ApplicationDbContext db, FinanceAssetChange change)
    {
        foreach (var item in await db.FinanceAssetTaxItems.Where(item => item.ChangeId == change.Id).ToListAsync())
            if (item.Year is null) db.FinanceAssetTaxItems.Remove(item);
            else db.FinanceAssetTaxItems.Add(new()
            {
                Id = Guid.NewGuid(), CompanyId = item.CompanyId, AssetId = item.AssetId, Kind = item.Kind, TaxClass = item.TaxClass, Date = item.Date, Amount = -item.Amount, LifeYears = item.LifeYears,
                Description = item.Description, CreatedAt = DateTime.UtcNow, CreatedById = change.CreatedById,
            });
    }
}

/// <summary>The tax book: a second book of the same assets, in the tax currency and by the classes of the tax law. It posts nothing.</summary>
public sealed class FinanceAssetTax(ApplicationDbContext db)
{
    public async Task<Result<FinanceAssetTaxBookDto>> Book(Guid companyId, int? year, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await Book(companyId, year);
    }

    private async Task<FinanceAssetTaxBookDto> Book(Guid companyId, int? wanted)
    {
        var company = await db.FinanceCompanies.AsNoTracking().Include(item => item.TaxCurrency).Include(item => item.Periods).SingleAsync(item => item.Id == companyId);
        var start = company.Periods.Min(item => item.StartDate); var firstYear = company.Periods.Min(item => item.Year);
        DateOnly Start(int year) => start.AddYears(year - firstYear);
        int YearOf(DateOnly date) { var year = firstYear + date.Year - start.Year; return date < Start(year) ? year - 1 : year; }
        var chosen = wanted ?? firstYear;
        var book = new FinanceAssetTaxBookDto { Year = chosen, From = Start(chosen), To = Start(chosen + 1).AddDays(-1) };
        if (FinanceTaxRules.Of(company) is not { } rules) { book.Missing = "ORYX has no tax classes for the country of this company. Its setup needs a country pack that has them."; return book; }
        (book.Rules, book.Notes, book.ReviewedBy, book.Classes) = (rules.Name, rules.Notes, rules.ReviewedBy, rules.Classes.Select(item => item.Dto).ToList());
        if (company.TaxCurrency is null) { book.Missing = "Choose the tax currency in the company settings first."; return book; }
        book.Currency = new() { Id = company.TaxCurrency.Id, Name = company.TaxCurrency.Name, Symbol = company.TaxCurrency.Symbol };

        var years = await db.FinanceAssetTaxYears.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Where(item => item.CompanyId == companyId).OrderByDescending(item => item.Year).ThenByDescending(item => item.CreatedAt).ToListAsync();
        var approved = years.Where(item => item.Status == FinanceDecision.Approved).ToDictionary(item => item.Year);
        var last = approved.Count == 0 ? (int?)null : approved.Keys.Max();
        var items = await db.FinanceAssetTaxItems.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Date).ThenBy(item => item.CreatedAt).ToListAsync();
        var gone = await db.FinanceAssets.Where(item => item.CompanyId == companyId && item.Status == FinanceAssetStatus.Disposed).ToDictionaryAsync(item => item.Id, item => item.DisposedOn);
        // An item that comes after its year was approved belongs to the next year that is still open.
        int Used(FinanceAssetTaxItem item) => item.Year ?? Math.Max(YearOf(item.Date), last + 1 ?? int.MinValue);
        var first = items.Count == 0 ? chosen : items.Min(Used);

        List<FinanceAssetTaxLine> lines = [];
        for (var year = first; year <= chosen; year++)
            lines = approved.TryGetValue(year, out var decided) ? decided.Lines
                : Work(rules, lines, items.Where(item => Used(item) == year).ToList(), id => gone.TryGetValue(id, out var day) && day < Start(year + 1));
        book.Lines = chosen < first ? [] : lines;
        if (approved.TryGetValue(chosen, out var final)) book.Rules = final.Rules;
        else
        {
            if (chosen > first && !approved.ContainsKey(chosen - 1)) book.Problems.Add($"Approve {Label(chosen - 1)} first. Until then these figures can still change.");
            if (chosen < first || book.Lines.Count == 0) book.Problems.Add("There is nothing in the tax book for this year.");
        }
        (book.Allowance, book.Income, book.Closing) = (book.Lines.Sum(item => item.Allowance), book.Lines.Sum(item => item.Income), book.Lines.Sum(item => item.Closing));
        book.Items = items.Where(item => Used(item) == chosen).Select(item => new FinanceAssetTaxItemDto { Id = item.Id, Kind = item.Kind, TaxClass = item.TaxClass, Description = item.Description, Date = item.Date, Amount = item.Amount, AllowedBefore = item.AllowedBefore }).ToList();
        book.Years = years.Select(item => new FinanceAssetTaxYearDto
        {
            Id = item.Id, Year = item.Year, Status = item.Status, Allowance = item.Lines.Sum(line => line.Allowance), CreatedById = item.CreatedById, CreatedBy = $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}",
            DecidedBy = item.DecidedBy is null ? null : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}", DecisionReason = item.DecisionReason,
        }).ToList();
        return book;

        string Label(int year) => Start(year + 1).AddDays(-1).Year == Start(year).Year ? $"{Start(year).Year}" : $"{Start(year).Year}/{Start(year + 1).Year}";
    }

    /// <summary>One year from the lines of the year before.</summary>
    internal static List<FinanceAssetTaxLine> Work(FinanceTaxRules rules, List<FinanceAssetTaxLine> before, List<FinanceAssetTaxItem> items, Func<Guid, bool> gone)
    {
        static decimal Cents(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        var lines = new List<FinanceAssetTaxLine>();
        foreach (var rule in rules.Classes)
        {
            var here = items.Where(item => item.TaxClass == rule.Key).ToList();
            var earlier = before.Where(item => item.TaxClass == rule.Key).ToList();
            decimal Of(IEnumerable<FinanceAssetTaxItem> from, FinanceAssetTaxItemKind kind) => from.Where(item => item.Kind == kind).Sum(item => item.Amount);
            if (rule.Shared)
            {
                var line = new FinanceAssetTaxLine
                {
                    TaxClass = rule.Key, Name = rule.Name, Rate = rule.Rate!.Value, Opening = earlier.Sum(item => item.Closing) + Of(here, FinanceAssetTaxItemKind.Opening), Added = Of(here, FinanceAssetTaxItemKind.Cost), Sold = Of(here, FinanceAssetTaxItemKind.Sale),
                };
                var basis = line.Opening + line.Added - line.Sold;
                (line.Income, line.Allowance) = basis < 0 ? (-basis, 0m) : (0m, Cents(basis * line.Rate));
                line.Closing = Math.Max(0, basis) - line.Allowance;
                if (line.Closing < rules.SmallPool) (line.Allowance, line.Closing) = (line.Allowance + line.Closing, 0);
                if (line.Opening != 0 || line.Added != 0 || line.Sold != 0) lines.Add(line);
                continue;
            }
            var own = here.GroupBy(item => item.AssetId ?? item.Id).ToDictionary(group => group.Key, group => group.ToList());
            foreach (var key in earlier.Where(item => item.Closing > 0).Select(item => item.ItemId!.Value).Union(own.Keys))
            {
                var old = earlier.FirstOrDefault(item => item.ItemId == key); var now = own.GetValueOrDefault(key) ?? [];
                var life = now.Select(item => item.LifeYears).FirstOrDefault(item => item is not null);
                var line = new FinanceAssetTaxLine
                {
                    TaxClass = rule.Key, Name = rule.Name, ItemId = key, Item = old?.Item ?? now.Select(item => item.Description).FirstOrDefault(), Rate = old?.Rate ?? rule.Rate ?? 1m / Math.Max(1, life ?? 1),
                    Opening = (old?.Closing ?? 0) + now.Where(item => item.Kind == FinanceAssetTaxItemKind.Opening).Sum(item => item.Amount - item.AllowedBefore), Added = Of(now, FinanceAssetTaxItemKind.Cost), Sold = Of(now, FinanceAssetTaxItemKind.Sale),
                    Cost = (old?.Cost ?? 0) + Of(now, FinanceAssetTaxItemKind.Opening) + Of(now, FinanceAssetTaxItemKind.Cost),
                };
                var basis = line.Opening + line.Added - line.Sold;
                (line.Income, line.Allowance) = basis < 0 ? (-basis, 0m) : (0m, gone(key) ? basis : Math.Min(basis, Cents(line.Cost * line.Rate)));
                line.Closing = Math.Max(0, basis) - line.Allowance;
                lines.Add(line);
            }
        }
        return lines;
    }

    public Task<Result<Guid>> AddOpening(Guid companyId, CreateFinanceAssetTaxOpeningRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanAddFinanceAssetTaxOpening, actor, companyId, async () =>
        {
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            if (FinanceTaxRules.Of(company)?.Class(request.TaxClass) is not { } rule) return Error.Validation("FinanceLedger.TaxClass", "Choose a class of the tax book.");
            var description = request.Description?.Trim();
            if (string.IsNullOrEmpty(description) || description.Length > 200) return Error.Validation("FinanceLedger.Description", "Say what it is, within 200 characters.");
            if (request.Amount <= 0 || decimal.Round(request.Amount, 2) != request.Amount || request.AllowedBefore < 0 || request.AllowedBefore > request.Amount || decimal.Round(request.AllowedBefore, 2) != request.AllowedBefore)
                return Error.Validation("FinanceLedger.Amount", "Enter an amount above zero with at most 2 decimals, and no more allowed before than that.");
            if (rule.Shared && request.AllowedBefore != 0) return Error.Validation("FinanceLedger.Amount", "For a shared pool enter only what was left in it.");
            if (!rule.Shared && rule.Rate is null && request.LifeYears is not (>= 1 and <= 100)) return Error.Validation("FinanceLedger.AssetLife", "Enter the useful life in years.");
            if (request.Date.Year is < 2000 or > 2100) return Error.Validation("FinanceLedger.Date", "Choose the first day of the tax year it is for.");
            if (rule.Shared && await db.FinanceAssetTaxItems.AnyAsync(item => item.CompanyId == companyId && item.Kind == FinanceAssetTaxItemKind.Opening && item.TaxClass == rule.Key))
                return Error.Conflict("FinanceLedger.TaxOpening", "This pool already has its opening balance.");
            if (request.AssetId is not null && (rule.Shared || !await db.FinanceAssets.AnyAsync(item => item.Id == request.AssetId && item.CompanyId == companyId && item.ParentId == null && item.TaxClass == rule.Key)))
                return Error.Validation("FinanceLedger.Asset", "Choose an asset of this tax class. A shared pool takes no asset.");
            if (request.AssetId is not null && await db.FinanceAssetTaxItems.AnyAsync(item => item.CompanyId == companyId && item.AssetId == request.AssetId && item.Kind == FinanceAssetTaxItemKind.Opening))
                return Error.Conflict("FinanceLedger.TaxOpening", "This asset already has its opening balance.");
            var opening = new FinanceAssetTaxItem
            {
                Id = Guid.NewGuid(), CompanyId = companyId, AssetId = request.AssetId, Kind = FinanceAssetTaxItemKind.Opening, TaxClass = rule.Key, Date = request.Date, Amount = request.Amount, AllowedBefore = request.AllowedBefore,
                LifeYears = rule.Rate is null ? request.LifeYears : null, Description = description, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceAssetTaxItems.Add(opening);
            await db.SaveChangesAsync();
            return opening.Id;
        });

    /// <summary>Takes an opening balance out again, as long as no approved year used it.</summary>
    public Task<Result<Guid>> RemoveOpening(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRemoveFinanceAssetTaxOpening, actor, companyId, async () =>
        {
            var item = await db.FinanceAssetTaxItems.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.Kind == FinanceAssetTaxItemKind.Opening);
            if (item is null) return Error.NotFound("FinanceLedger.TaxOpening", "The opening balance was not found.");
            if (item.Year is not null) return Error.Conflict("FinanceLedger.TaxOpening", "An approved year used this balance, so it stays.");
            db.FinanceAssetTaxItems.Remove(item);
            await db.SaveChangesAsync();
            return id;
        });

    public Task<Result<Guid>> Prepare(Guid companyId, int year, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanPrepareFinanceAssetTaxYear, actor, companyId, async () =>
        {
            var book = await Book(companyId, year);
            if ((book.Missing ?? book.Problems.FirstOrDefault()) is { } problem) return Error.Conflict("FinanceLedger.TaxYear", problem);
            if (book.Years.Any(item => item.Year == year && item.Status != FinanceDecision.Rejected)) return Error.Conflict("FinanceLedger.TaxYear", "This year is already prepared or approved.");
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var made = new FinanceAssetTaxYear { Id = Guid.NewGuid(), CompanyId = companyId, Year = year, Rules = FinanceTaxRules.Of(company).Code, Lines = book.Lines, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinanceAssetTaxYears.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceAssetTaxYear : PermissionKeys.CanRejectFinanceAssetTaxYear, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var year = await db.FinanceAssetTaxYears.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (year is null) return Error.NotFound("FinanceLedger.TaxYear", "The tax year was not found.");
            if (year.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This year is already decided.");
            if (decision == FinanceDecision.Approved)
            {
                if (year.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a tax year you prepared.");
                var book = await Book(companyId, year.Year);
                static IEnumerable<object> Figures(List<FinanceAssetTaxLine> lines) => lines.Select(line => (object)(line.TaxClass, line.ItemId, line.Opening, line.Added, line.Sold, line.Allowance, line.Income, line.Closing));
                if (!Figures(book.Lines).SequenceEqual(Figures(year.Lines)))
                    return Error.Conflict("FinanceLedger.TaxYear", "The assets changed since this year was prepared. Reject it and prepare it again.");
                var used = book.Items.Select(item => item.Id).ToList();
                foreach (var item in await db.FinanceAssetTaxItems.Where(item => used.Contains(item.Id)).ToListAsync()) item.Year = year.Year;
            }
            (year.Status, year.DecidedAt, year.DecidedById, year.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return year.Id;
        });
}
