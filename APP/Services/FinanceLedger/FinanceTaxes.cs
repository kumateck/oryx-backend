using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>One tax or levy worked out for one document, in the currency of the document. Amounts are never below zero.</summary>
internal sealed record FinanceTaxPartAmount(FinanceTaxPart Part, decimal Base, decimal Amount, bool Claimable);

/// <summary>The taxes of one document.</summary>
internal sealed record FinanceTaxWorked(FinanceEventTax Ask, FinanceTaxCode Code, List<FinanceTaxPartAmount> Parts, string Explanation)
{
    public decimal Total => Parts.Sum(item => item.Amount);
    /// <summary>What the other side is billed or paid less. Cost that is inside the value already is not added again.</summary>
    public decimal Posted => Parts.Where(Posts).Sum(item => item.Amount);
    public bool Posts(FinanceTaxPartAmount part) => part.Amount > 0 && !(Ask.CostInValue && !part.Claimable && FinanceTaxes.OnPurchase(Code.Kind));

    /// <summary>The side of the tax account. The customer, supplier or tax office takes the other.</summary>
    public FinanceSide Side => (Code.Kind is FinanceTaxKind.Sale or FinanceTaxKind.WithheldFromSupplier) != Ask.Credit ? FinanceSide.Credit : FinanceSide.Debit;
    public FinanceSide OtherSide => Side == FinanceSide.Credit ? FinanceSide.Debit : FinanceSide.Credit;

    public FinanceAccountRole Role(FinanceTaxPartAmount part) => Code.Kind switch
    {
        FinanceTaxKind.Sale => FinanceAccountRole.TaxOnSales,
        FinanceTaxKind.WithheldFromSupplier => FinanceAccountRole.TaxWithheldFromSuppliers,
        FinanceTaxKind.WithheldByCustomer => FinanceAccountRole.TaxWithheldByCustomers,
        _ => part.Claimable ? FinanceAccountRole.ClaimableTax : FinanceAccountRole.TaxNotClaimable,
    };
}

/// <summary>
/// The one way to ask for the tax on a line. Other parts of ORYX ask <see cref="Quote"/> to show it, and put a
/// <see cref="FinanceEventTax"/> on their fact to post it: they never work out or post tax themselves. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceTaxes(ApplicationDbContext db, FinanceLedgerService ledger)
{
    private const decimal Largest = 1_000_000_000_000_000m;

    public static bool OnPurchase(FinanceTaxKind kind) => kind is FinanceTaxKind.Purchase or FinanceTaxKind.Import;

    /// <summary>What tax a line has on a day. It saves nothing.</summary>
    public async Task<Result<FinanceTaxQuoteDto>> Quote(Guid companyId, FinanceTaxQuoteRequest request, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        if (request.PartyId is { } party && !await db.FinanceParties.AnyAsync(item => item.CompanyId == companyId && item.Id == party))
            return Error.Validation("FinanceLedger.Party", "Choose a customer or supplier of this company.");
        var work = await Work(company, new() { Code = request.Code, Base = request.Base, CurrencyId = request.CurrencyId, Assessed = request.Assessed ?? [] }, request.Date, request.PartyId);
        if (work.IsFailure) return work.Error;
        var rates = await Rates(company, request.CurrencyId, request.Date);
        if (rates.IsFailure) return rates.Error;
        var (tax, code) = (work.Value, work.Value.Code);
        return new FinanceTaxQuoteDto
        {
            Notice = FinanceTaxCodes.Notice, Code = code.Code, CodeVersion = code.Version, Kind = code.Kind, Treatment = code.Treatment, Base = request.Base, Tax = tax.Total,
            Claimable = tax.Parts.Where(item => item.Claimable).Sum(item => item.Amount), Cost = OnPurchase(code.Kind) ? tax.Parts.Where(item => !item.Claimable).Sum(item => item.Amount) : 0,
            Total = code.Kind is FinanceTaxKind.WithheldFromSupplier or FinanceTaxKind.WithheldByCustomer ? request.Base - tax.Total : request.Base + tax.Total, Explanation = tax.Explanation,
            Parts = tax.Parts.Select(item => new FinanceTaxQuotePartDto
            {
                Name = item.Part.Name, Rate = item.Part.Rate, Base = item.Base, Amount = item.Amount, Claimable = item.Claimable, TaxCurrencyAmount = rates.Value.InTax(item.Amount),
            }).ToList(),
        };
    }

    /// <summary>Works out one tax by the code approved for the day.</summary>
    internal async Task<Result<FinanceTaxWorked>> Work(FinanceCompany company, FinanceEventTax ask, DateOnly date, Guid? party)
    {
        if (ask.Base <= 0 || ask.Base > Largest || decimal.Round(ask.Base, 10) != ask.Base) return Error.Validation("FinanceLedger.TaxBase", "Give the value before tax, above zero.");
        if (ask.Evidence?.Trim().Length > 100) return Error.Validation("FinanceLedger.TaxEvidence", "Keep the tax invoice number within 100 characters.");
        if (ask.Reason?.Trim().Length > 500) return Error.Validation("FinanceLedger.Reason", "Keep the reason within 500 characters.");
        var found = await FinanceTaxCodes.On(db, company.Id, ask.Code, date);
        if (found.IsFailure) return found.Error;
        var code = found.Value;
        if (code.Kind == FinanceTaxKind.Profit) return Error.Validation("FinanceLedger.TaxCode", $"{code.Code} is a tax on profit. It is worked out for a year, not on a document.");
        var assessed = ask.Assessed ?? [];
        if (assessed.FirstOrDefault(item => code.Parts.All(part => part.Name != item.Part)) is { } unknown) return Error.Validation("FinanceLedger.TaxPart", $"{unknown.Part} is not part of {code.Code}.");
        if (assessed.DistinctBy(item => item.Part).Count() != assessed.Count || assessed.Any(item => item.Amount < 0 || item.Amount > Largest || decimal.Round(item.Amount, 2) != item.Amount))
            return Error.Validation("FinanceLedger.TaxPart", "Give each assessed amount once, not below zero and with at most 2 decimals.");
        if (code.Treatment != FinanceTaxTreatment.Taxable && assessed.Any(item => item.Amount != 0)) return Error.Validation("FinanceLedger.TaxPart", $"{code.Code} has no tax, so nothing can be assessed.");
        var free = code.Kind == FinanceTaxKind.WithheldFromSupplier && party is { } name ? await Free(company, code, ask, date, name) : "";
        if (free.IsFailure) return free.Error;
        var parts = new List<FinanceTaxPartAmount>();
        foreach (var part in code.Parts)
        {
            var value = ask.Base + parts.Where(item => (part.On ?? []).Contains(item.Part.Name)).Sum(item => item.Amount);
            var given = assessed.FirstOrDefault(item => item.Part == part.Name);
            if (given is null && part.Rate is null) return Error.Validation("FinanceLedger.TaxPart", $"{part.Name} depends on the assessment. Enter the amount on it.");
            var amount = free.Value != "" ? 0 : given?.Amount ?? Math.Round(value * part.Rate!.Value / 100, 2, MidpointRounding.AwayFromZero);
            parts.Add(new(part, value, amount, OnPurchase(code.Kind) && code.Recovery != FinanceTaxRecovery.None && !part.NeverClaimed));
        }
        return new FinanceTaxWorked(ask, code, parts, free.Value == "" ? null : free.Value);
    }

    /// <summary>Why nothing is kept back from a supplier, or an empty text. A result cannot hold null.</summary>
    private async Task<Result<string>> Free(FinanceCompany company, FinanceTaxCode code, FinanceEventTax ask, DateOnly date, Guid party)
    {
        var profile = await db.FinanceTaxParties.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == company.Id && item.PartyId == party);
        if (profile?.ExemptionReference is { } reference && profile.ExemptUntil >= date) return $"Freed from withholding until {profile.ExemptUntil:d MMMM yyyy} by certificate {reference}.";
        if (code.YearlyThreshold is not { } threshold) return "";
        var rates = await Rates(company, ask.CurrencyId, date);
        if (rates.IsFailure) return rates.Error;
        DateOnly from = new(date.Year, 1, 1), to = new(date.Year, 12, 31);
        var before = (await db.FinanceTaxLines.AsNoTracking().Where(item => item.CompanyId == company.Id && item.PartyId == party && item.Code.Code == code.Code
            && item.Entry.Status == FinanceEntryStatus.Posted && item.Entry.Date >= from && item.Entry.Date <= to).Select(item => new { item.DocumentId, item.TaxBase }).ToListAsync())
            .DistinctBy(item => item.DocumentId).Sum(item => item.TaxBase);
        var year = before + rates.Value.InTax(ask.Base);
        return year > threshold ? "" : $"{year:#,##0.00} was paid to this supplier in {date.Year}. Tax is kept back above {threshold:#,##0.00}.";
    }

    /// <summary>The rates that turn an amount of a document into the ledger and the tax currency.</summary>
    internal async Task<Result<FinanceTaxRates>> Rates(FinanceCompany company, Guid currency, DateOnly date)
    {
        if (company.TaxCurrencyId is not { } taxCurrency) return Error.Conflict("FinanceLedger.TaxCurrency", "Choose the tax currency in the company settings first.");
        var document = await ledger.RateOn(company, currency, date);
        if (document.IsFailure) return document.Error;
        // An amount already in the tax currency goes on the return as it is, never converted back.
        if (currency == taxCurrency) return new FinanceTaxRates(company, currency, taxCurrency, document.Value.Rate, null);
        var tax = await ledger.RateOn(company, taxCurrency, date);
        return tax.IsFailure ? tax.Error : new FinanceTaxRates(company, currency, taxCurrency, document.Value.Rate, tax.Value.Rate);
    }

    /// <summary>The entry lines of the taxes, without their other side.</summary>
    internal static List<(CreateFinanceEntryLineRequest Line, FinanceTaxWorked Tax, FinanceTaxPartAmount Part)> Lines(IEnumerable<FinanceTaxWorked> taxes, IReadOnlyDictionary<FinanceAccountRole, FinanceAccount> accounts) =>
        taxes.SelectMany(tax => tax.Parts.Where(tax.Posts).Select(part => (new CreateFinanceEntryLineRequest
        {
            AccountId = accounts[tax.Role(part)].Id, Side = tax.Side, CurrencyId = tax.Ask.CurrencyId, Amount = part.Amount, Note = $"{part.Part.Name} ({tax.Code.Code})",
        }, tax, part))).ToList();

    /// <summary>The use that has no account, among those the taxes post to.</summary>
    internal static FinanceAccountRole? Missing(IEnumerable<FinanceTaxWorked> taxes, IReadOnlyDictionary<FinanceAccountRole, FinanceAccount> accounts) =>
        taxes.SelectMany(tax => tax.Parts.Where(tax.Posts).Select(part => (FinanceAccountRole?)tax.Role(part))).FirstOrDefault(role => !accounts.ContainsKey(role!.Value));

    /// <summary>What a return is made of: one row for each tax or levy, also when its amount is zero.</summary>
    internal async Task<Result<List<FinanceTaxLine>>> Details(FinanceCompany company, FinanceEntry entry, List<FinanceTaxWorked> taxes, List<(FinanceEntryLine Written, FinanceTaxPartAmount Part)> posted,
        Guid? party, string document, Guid actor)
    {
        var details = new List<FinanceTaxLine>();
        foreach (var tax in taxes)
        {
            var rates = await Rates(company, tax.Ask.CurrencyId, entry.Date);
            if (rates.IsFailure) return rates.Error;
            var sign = tax.Ask.Credit ? -1 : 1;
            var id = Guid.NewGuid();
            var evidence = string.IsNullOrWhiteSpace(tax.Ask.Evidence) ? null : tax.Ask.Evidence.Trim();
            foreach (var part in tax.Parts)
            {
                var line = posted.FirstOrDefault(item => ReferenceEquals(item.Part, part)).Written;
                details.Add(new FinanceTaxLine
                {
                    Id = Guid.NewGuid(), CompanyId = company.Id, EntryId = entry.Id, EntryLineId = line?.Id, CodeId = tax.Code.Id, Part = part.Part.Name, Rate = part.Part.Rate, Claimable = part.Claimable,
                    CurrencyId = tax.Ask.CurrencyId, DocumentId = id, PartyId = party, Document = document?.Length > 100 ? document[..100] : document, Reason = string.IsNullOrWhiteSpace(tax.Ask.Reason) ? tax.Explanation : tax.Ask.Reason.Trim(),
                    Base = sign * part.Base, Amount = sign * part.Amount, LedgerBase = sign * rates.Value.InLedger(part.Base), TaxBase = sign * rates.Value.InTax(part.Base), TaxAmount = sign * rates.Value.InTax(part.Amount),
                    LedgerAmount = line is null ? sign * rates.Value.InLedger(part.Amount) : sign * (line.Debit + line.Credit),
                    // A supplier's certificate gets its number from ORYX, so none is taken from the fact.
                    Evidence = tax.Code.Kind == FinanceTaxKind.WithheldFromSupplier ? null : evidence,
                    EvidenceDate = evidence is null || tax.Code.Kind == FinanceTaxKind.WithheldFromSupplier ? null : entry.Date, EvidenceById = evidence is null || tax.Code.Kind == FinanceTaxKind.WithheldFromSupplier ? null : actor,
                });
            }
        }
        return details;
    }

    /// <summary>A reversal takes back what the entry said about tax. It counts in the period of the reversal.</summary>
    internal static async Task<List<FinanceTaxLine>> Opposite(ApplicationDbContext db, FinanceEntry original, FinanceEntry reversal)
    {
        var lines = await db.FinanceTaxLines.AsNoTracking().Where(item => item.EntryId == original.Id).ToListAsync();
        var documents = lines.Select(item => item.DocumentId).Distinct().ToDictionary(id => id, _ => Guid.NewGuid());
        return lines.Select(item => new FinanceTaxLine
        {
            Id = Guid.NewGuid(), CompanyId = item.CompanyId, EntryId = reversal.Id, ReversesLineId = item.Id, CodeId = item.CodeId, Part = item.Part, Rate = item.Rate, Claimable = item.Claimable, CurrencyId = item.CurrencyId,
            EntryLineId = item.EntryLineId is null ? null : reversal.Lines.Single(line => line.Order == original.Lines.Single(own => own.Id == item.EntryLineId).Order).Id,
            Base = -item.Base, Amount = -item.Amount, LedgerBase = -item.LedgerBase, LedgerAmount = -item.LedgerAmount, TaxBase = -item.TaxBase, TaxAmount = -item.TaxAmount,
            DocumentId = documents[item.DocumentId], PartyId = item.PartyId, Document = item.Document, Reason = item.Reason, Evidence = item.Evidence, EvidenceDate = item.EvidenceDate, EvidenceById = item.EvidenceById,
        }).ToList();
    }

    /// <summary>An entry that a return or an income tax calculation made is decided there, and corrected by the next one.</summary>
    internal static async Task<Error> Owned(ApplicationDbContext db, Guid entry, bool reversing) =>
        await db.FinanceTaxReturns.AnyAsync(item => item.EntryId == entry) ? Error.Conflict("FinanceLedger.TaxEntry", reversing ? "This entry settles a tax return. Correct it in the next return." : "This entry belongs to a tax return. Decide the return instead.")
        : await db.FinanceIncomeTaxPapers.AnyAsync(item => item.EntryId == entry) ? Error.Conflict("FinanceLedger.TaxEntry", reversing ? "This entry belongs to an income tax calculation. Prepare a new calculation, which posts the difference." : "This entry belongs to an income tax calculation. Decide the calculation instead.")
        : null;

    /// <summary>
    /// Refuses tax in a period whose return is approved, so the return and the books of that period stay the same. The database holds the same rule.
    /// </summary>
    internal static async Task<Error> Filed(ApplicationDbContext db, FinanceEntry entry, IReadOnlyCollection<FinanceTaxLine> details)
    {
        var returns = await db.FinanceTaxReturns.AsNoTracking().Where(item => item.CompanyId == entry.CompanyId && item.Status == FinanceDecision.Approved && item.FromDate <= entry.Date && item.ToDate >= entry.Date).ToListAsync();
        if (returns.Count == 0) return null;
        var codes = details.Select(item => item.CodeId).Distinct().ToList();
        var named = await db.FinanceTaxCodes.Where(item => codes.Contains(item.Id) && item.Return != null).Select(item => item.Return).ToListAsync();
        var filed = returns.FirstOrDefault(item => named.Contains(item.Return));
        if (filed is null)
        {
            var own = details.Select(item => item.EntryLineId).ToHashSet();
            var accounts = entry.Lines.Where(line => !own.Contains(line.Id)).Select(line => line.AccountId).Distinct().ToList();
            var settling = returns.Select(item => item.EntryId).OfType<Guid>().ToList();
            var settled = await db.FinanceEntryLines.Where(line => settling.Contains(line.EntryId) && accounts.Contains(line.AccountId)
                && (line.Account.Role == FinanceAccountRole.ClaimableTax || line.Account.Role == FinanceAccountRole.TaxOnSales || line.Account.Role == FinanceAccountRole.TaxWithheldFromSuppliers))
                .Select(line => (Guid?)line.EntryId).FirstOrDefaultAsync();
            filed = returns.FirstOrDefault(item => settled != null && item.EntryId == settled);
        }
        return filed is null ? null : Error.Conflict("FinanceLedger.TaxFiled", $"The {filed.Name} for {filed.FromDate:MMMM yyyy} is approved, so no more tax can be posted in that month. Date it in an open month.");
    }

    /// <summary>A purchase, a sale or an import with tax, entered by hand. Another person approves its entry like any other.</summary>
    public Task<Result<Guid>> Enter(Guid companyId, CreateFinanceTaxDocumentRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceTaxDocument, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinanceEntries.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var document = request.Document?.Trim();
            if (string.IsNullOrEmpty(document) || document.Length > 100) return Error.Validation("FinanceLedger.Document", "Enter the document number, within 100 characters.");
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var worked = await Work(company, new()
            {
                Code = request.Code, Base = request.Base, CurrencyId = request.CurrencyId, Assessed = request.Assessed ?? [], Credit = request.Credit, Evidence = request.Evidence, Reason = request.Reason,
            }, request.Date, request.PartyId);
            if (worked.IsFailure) return worked.Error;
            var tax = worked.Value;
            FinanceAccountRole? other = tax.Code.Kind switch { FinanceTaxKind.Sale => FinanceAccountRole.Customers, FinanceTaxKind.Purchase => FinanceAccountRole.Suppliers, FinanceTaxKind.Import => FinanceAccountRole.TaxDue, _ => null };
            if (other is null) return Error.Validation("FinanceLedger.TaxCode", "Withholding is recorded with the payment it is kept back from.");
            var import = tax.Code.Kind == FinanceTaxKind.Import;
            if (!import && request.PartyId is null) return Error.Validation("FinanceLedger.Party", "Choose the customer or supplier.");
            if (import && tax.Posted == 0) return Error.Validation("FinanceLedger.TaxBase", "There is no tax to record.");
            var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.Role != null).ToDictionaryAsync(item => item.Role!.Value);
            if ((Missing([tax], accounts) ?? (accounts.ContainsKey(other.Value) ? null : other)) is { } missing) return Error.Conflict("FinanceLedger.Role", $"No open account is set for {FinanceEventTypes.Words(missing)}.");
            var lines = new List<CreateFinanceEntryLineRequest>();
            if (!import)
            {
                var wanted = tax.Code.Kind == FinanceTaxKind.Sale ? FinanceAccountType.Income : FinanceAccountType.Expense;
                var account = await db.FinanceAccounts.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == companyId && item.Id == request.AccountId);
                if (account is null || account.Control is not null || account.Type != wanted && !(wanted == FinanceAccountType.Expense && account.Type == FinanceAccountType.Asset))
                    return Error.Validation("FinanceLedger.Account", tax.Code.Kind == FinanceTaxKind.Sale ? "Choose the income account of the sale." : "Choose the expense or asset account of the purchase.");
                lines.Add(new() { AccountId = account.Id, Side = tax.Side, CurrencyId = request.CurrencyId, Amount = request.Base });
            }
            var posted = Lines([tax], accounts);
            lines.AddRange(posted.Select(item => item.Line));
            // The other side repeats each line, so both are rounded alike. The parts become one open item below.
            lines.AddRange(lines.Select(item => new CreateFinanceEntryLineRequest
            {
                AccountId = accounts[other.Value].Id, Side = tax.OtherSide, CurrencyId = item.CurrencyId, Amount = item.Amount, PartyId = import ? null : request.PartyId, Document = import ? null : document,
            }).ToList());
            var composed = await ledger.Compose(companyId, request.RequestId, request.Date, $"{tax.Code.Name}, {document}", lines, actor, byHand: true);
            if (composed.IsFailure) return composed.Error;
            var entry = composed.Value;
            var written = posted.Select(item => (entry.Lines[lines.IndexOf(item.Line)], item.Part)).ToList();
            var details = await Details(company, entry, [tax], written, request.PartyId, document, actor);
            if (details.IsFailure) return details.Error;
            FinanceEvents.OneItemEach(entry, [], [accounts[other.Value].Id]);
            if (await Filed(db, entry, details.Value) is { } filed) return filed;
            db.FinanceEntries.Add(entry);
            db.FinanceTaxLines.AddRange(details.Value);
            await db.SaveChangesAsync();
            return entry.Id;
        });
}

/// <summary>Turns amounts of one document into the ledger currency and the tax currency by approved rates of its day.</summary>
internal sealed record FinanceTaxRates(FinanceCompany Company, Guid Currency, Guid TaxCurrency, FinanceRate Document, FinanceRate Tax)
{
    public decimal InLedger(decimal amount) => FinanceLedgerService.InLedger(amount, Currency, Document, Company.LedgerDecimals);

    public decimal InTax(decimal amount)
    {
        if (Currency == TaxCurrency) return amount;
        // Not rounded in between: only the result is.
        var value = Document is null ? amount : Document.BaseCurrencyId == Currency ? amount * Document.Rate : amount / Document.Rate;
        return Math.Round(Tax is null ? value : Tax.BaseCurrencyId == TaxCurrency ? value / Tax.Rate : value * Tax.Rate, 2, MidpointRounding.AwayFromZero);
    }
}
