using System.Data;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>What was charged, claimed and kept back, beside the ledger accounts; the proofs and certificates; and what the tax office knows about each name.</summary>
public sealed class FinanceTaxReports(ApplicationDbContext db)
{
    private static readonly FinanceAccountRole?[] Uses =
    [
        FinanceAccountRole.ClaimableTax, FinanceAccountRole.TaxOnSales, FinanceAccountRole.TaxWithheldByCustomers, FinanceAccountRole.TaxWithheldFromSuppliers, FinanceAccountRole.TaxDue, FinanceAccountRole.IncomeTaxPayable,
        FinanceAccountRole.IncomeTaxPaidInAdvance, FinanceAccountRole.DeferredTax, FinanceAccountRole.IncomeTaxExpense, FinanceAccountRole.TaxNotClaimable,
    ];
    private static readonly FinanceTaxKind[] OnCreditSide = [FinanceTaxKind.Sale, FinanceTaxKind.WithheldFromSupplier];

    public async Task<Result<FinanceTaxReportDto>> Report(Guid companyId, DateOnly? from, DateOnly asOf, Guid actor)
    {
        // One snapshot for the tax lines and the ledger, so an entry posted in between cannot make them disagree.
        await using var snapshot = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (from > asOf) return Error.Validation("FinanceLedger.TaxDates", "The first day cannot be after the last day.");
        var company = await db.FinanceCompanies.AsNoTracking().Include(item => item.LedgerCurrency).Include(item => item.TaxCurrency).SingleAsync(item => item.Id == companyId);
        var lines = await db.FinanceTaxLines.AsNoTracking().Include(item => item.Code).Include(item => item.Entry).Include(item => item.EntryLine).Where(item => item.CompanyId == companyId && item.Entry.Status == FinanceEntryStatus.Posted && item.Entry.Date <= asOf).ToListAsync();
        var held = lines.Where(item => item.EntryLine is not null).Select(item => item.EntryLine.AccountId).Distinct().ToList();
        // An account that lost its use keeps its tax lines, so it stays in the report.
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && (Uses.Contains(item.Role) || held.Contains(item.Id))).ToListAsync();
        var ids = accounts.Select(item => item.Id).ToList();
        var posted = db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf);
        var ledger = await posted.Where(line => ids.Contains(line.AccountId)).GroupBy(line => line.AccountId).Select(group => new { group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToDictionaryAsync(item => item.Key, item => item.Balance);
        var settling = db.FinanceEntries.Where(entry => entry.CompanyId == companyId && (db.FinanceTaxReturns.Any(item => item.EntryId == entry.Id || item.EntryId == entry.ReversesEntryId)
            || db.FinanceIncomeTaxPapers.Any(item => item.EntryId == entry.Id || item.EntryId == entry.ReversesEntryId) || db.FinanceTaxPayments.Any(item => item.EntryId == entry.Id || item.EntryId == entry.ReversesEntryId))).Select(entry => entry.Id);
        var others = await posted.Where(line => ids.Contains(line.AccountId) && !db.FinanceTaxLines.Any(item => item.EntryLineId == line.Id)).Select(line => new
        {
            line.AccountId, Signed = line.Debit - line.Credit, Settles = settling.Contains(line.EntryId), Import = line.Account.Role == FinanceAccountRole.TaxDue && db.FinanceTaxLines.Any(item => item.EntryId == line.EntryId),
        }).ToListAsync();
        var taxed = lines.Where(item => item.EntryLine is not null).GroupBy(item => item.EntryLine.AccountId).ToDictionary(group => group.Key, group => group.Sum(item => OnCreditSide.Contains(item.Code.Kind) ? -item.LedgerAmount : item.LedgerAmount));
        var first = from ?? DateOnly.MinValue;
        var period = lines.Where(item => item.Entry.Date >= first).ToList();
        var sales = await posted.Where(line => line.Entry.Date >= first && line.Account.Group == FinanceStatementGroup.Revenue).SumAsync(line => line.Credit - line.Debit);
        return new FinanceTaxReportDto
        {
            Notice = FinanceTaxCodes.Notice, From = from, AsOf = asOf, LedgerCurrency = Option(company.LedgerCurrency), TaxCurrency = company.TaxCurrency is null ? null : Option(company.TaxCurrency),
            Totals = Totals(period), SalesInLedger = sales, SalesWithoutCode = sales - period.Where(item => item.Code.Kind == FinanceTaxKind.Sale).DistinctBy(item => item.DocumentId).Sum(item => item.LedgerBase),
            Accounts = accounts.OrderBy(item => item.Number, StringComparer.Ordinal).Select(item =>
            {
                var own = others.Where(line => line.AccountId == item.Id).ToList();
                var row = new FinanceTaxAccountDto
                {
                    AccountId = item.Id, Number = item.Number, Name = item.Name, Use = item.Role ?? FinanceAccountRole.TaxDue, Ledger = ledger.GetValueOrDefault(item.Id),
                    TaxLines = taxed.GetValueOrDefault(item.Id) + own.Where(line => line.Import && !line.Settles).Sum(line => line.Signed), Settled = own.Where(line => line.Settles).Sum(line => line.Signed),
                    ByHand = own.Where(line => !line.Settles && !line.Import).Sum(line => line.Signed),
                };
                row.Agrees = row.Ledger == row.TaxLines + row.Settled + row.ByHand;
                return row;
            }).ToList(),
        };
    }

    private static FinanceOptionDto Option(DOMAIN.Entities.Currencies.Currency currency) => new() { Id = currency.Id, Name = currency.Name, Symbol = currency.Symbol };

    internal static List<FinanceTaxTotalDto> Totals(List<FinanceTaxLine> lines) => lines
        .GroupBy(item => (item.Code.Return, item.Code.Code, item.Code.Kind, item.Code.Treatment, item.Part, item.Rate, item.Claimable)).Select(group => new FinanceTaxTotalDto
        {
            Return = group.Key.Return, Code = group.Key.Code, Name = group.MaxBy(item => item.Code.Version).Code.Name, Kind = group.Key.Kind, Treatment = group.Key.Treatment, Part = group.Key.Part, Rate = group.Key.Rate, Claimable = group.Key.Claimable,
            Documents = group.Select(item => item.DocumentId).Distinct().Count(), TaxBase = group.Sum(item => item.TaxBase), TaxAmount = group.Sum(item => item.TaxAmount), LedgerBase = group.Sum(item => item.LedgerBase), LedgerAmount = group.Sum(item => item.LedgerAmount),
        }).OrderBy(item => item.Kind).ThenBy(item => item.Code, StringComparer.Ordinal).ThenBy(item => item.Part, StringComparer.Ordinal).ThenByDescending(item => item.Rate).ToList();

    /// <summary>The tax lines behind the report, and the ones that still need a proof or a certificate.</summary>
    public async Task<Result<Paginateable<List<FinanceTaxLineDto>>>> Lines(Guid companyId, FinanceTaxLineView view, DateOnly? from, DateOnly asOf, string code, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var months = (await FinanceTaxCodes.Pack(db, companyId))?.Returns.Where(item => item.ClaimMonths is not null).ToDictionary(item => item.Key, item => item.ClaimMonths!.Value) ?? [];
        var lines = db.FinanceTaxLines.AsNoTracking().Where(item => item.CompanyId == companyId && item.Entry.Status == FinanceEntryStatus.Posted && item.Entry.Date <= asOf && (from == null || item.Entry.Date >= from));
        var reversed = db.FinanceTaxLines.Where(item => item.ReversesLineId != null && item.Entry.Status == FinanceEntryStatus.Posted).Select(item => item.ReversesLineId);
        lines = view switch
        {
            FinanceTaxLineView.MissingProof => lines.Where(item => item.Evidence == null && item.ReversesLineId == null && !reversed.Contains(item.Id) && !db.FinanceTaxReturnLines.Any(taken => taken.TaxLineId == item.Id && item.Code.Kind != FinanceTaxKind.Sale)
                && (item.Code.Kind == FinanceTaxKind.Sale && item.Code.Treatment == FinanceTaxTreatment.ZeroRated || (item.Code.Kind == FinanceTaxKind.Purchase || item.Code.Kind == FinanceTaxKind.Import) && item.Claimable && item.TaxAmount != 0)),
            FinanceTaxLineView.CertificatesToIssue => lines.Where(item => item.Code.Kind == FinanceTaxKind.WithheldFromSupplier && item.Evidence == null && item.TaxAmount > 0 && !reversed.Contains(item.Id)),
            FinanceTaxLineView.CertificatesIssued => lines.Where(item => item.Code.Kind == FinanceTaxKind.WithheldFromSupplier && item.Evidence != null && item.ReversesLineId == null),
            FinanceTaxLineView.CertificatesAwaited => lines.Where(item => item.Code.Kind == FinanceTaxKind.WithheldByCustomer && item.Evidence == null && item.TaxAmount > 0 && !reversed.Contains(item.Id)),
            FinanceTaxLineView.CertificatesReceived => lines.Where(item => item.Code.Kind == FinanceTaxKind.WithheldByCustomer && item.Evidence != null && item.ReversesLineId == null),
            _ => lines,
        };
        if (!string.IsNullOrEmpty(code)) lines = lines.Where(item => item.Code.Code == code);
        var search = searchQuery?.Trim().ToLower();
        if (!string.IsNullOrEmpty(search)) lines = lines.Where(item => item.Document.ToLower().Contains(search) || item.Party.Name.ToLower().Contains(search) || item.Evidence.ToLower().Contains(search));
        var found = await FinanceLedgerPages.Of(lines.OrderByDescending(item => item.Entry.Date).ThenByDescending(item => item.Entry.Number).ThenBy(item => item.DocumentId).ThenBy(item => item.Part).ThenBy(item => item.Id).Select(item => new FinanceTaxLineDto
        {
            Id = item.Id, EntryId = item.EntryId, EntryNumber = item.Entry.Number, Date = item.Entry.Date, Code = item.Code.Code, CodeName = item.Code.Name, Kind = item.Code.Kind, Part = item.Part, Rate = item.Rate,
            PartyId = item.PartyId, Party = item.Party == null ? null : item.Party.Name, TaxNumber = db.FinanceTaxParties.Where(known => known.PartyId == item.PartyId).Select(known => known.TaxNumber).FirstOrDefault(),
            Document = item.Document, Reason = item.Reason, Base = item.Base, Amount = item.Amount, Currency = db.Currencies.Where(currency => currency.Id == item.CurrencyId).Select(currency => currency.Symbol).FirstOrDefault(),
            TaxBase = item.TaxBase, TaxAmount = item.TaxAmount, LedgerAmount = item.LedgerAmount, Evidence = item.Evidence, EvidenceDate = item.EvidenceDate,
            InReturn = db.FinanceTaxReturnLines.Any(taken => taken.TaxLineId == item.Id), Reversed = reversed.Contains(item.Id),
        }), page, pageSize);
        var returns = await db.FinanceTaxCodes.Where(item => item.CompanyId == companyId).Select(item => new { item.Code, item.Return }).Distinct().ToListAsync();
        foreach (var line in found.Data.Where(item => FinanceTaxes.OnPurchase(item.Kind)))
            if (returns.FirstOrDefault(item => item.Code == line.Code)?.Return is { } key && months.TryGetValue(key, out var limit)) line.ClaimBy = line.Date.AddMonths(limit);
        return found;
    }

    /// <summary>Adds the number of the tax invoice, of the proof of export or of a customer's certificate to every tax of that document. It can be given once.</summary>
    public Task<Result<Guid>> SetEvidence(Guid companyId, Guid id, SetFinanceTaxEvidenceRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceTaxEvidence, actor, companyId, async () =>
        {
            var evidence = request.Evidence?.Trim();
            if (string.IsNullOrEmpty(evidence) || evidence.Length > 100) return Error.Validation("FinanceLedger.TaxEvidence", "Enter the number, within 100 characters.");
            var found = await Provable(companyId, id, request.Date);
            if (found.IsFailure) return found.Error;
            if (found.Value[0].Code.Kind == FinanceTaxKind.WithheldFromSupplier) return Error.Conflict("FinanceLedger.TaxEvidence", "Tax kept back from a supplier gets a certificate from ORYX.");
            foreach (var line in found.Value) (line.Evidence, line.EvidenceDate, line.EvidenceById) = (evidence, request.Date, actor);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Gives tax kept back from a supplier its certificate number. It is a paper for the supplier, not a message to the tax office.</summary>
    public Task<Result<string>> IssueCertificate(Guid companyId, Guid id, IssueFinanceTaxCertificateRequest request, Guid actor) =>
        FinanceLedgerWork.Write<string>(db, PermissionKeys.CanIssueFinanceTaxCertificate, actor, companyId, async () =>
        {
            var found = await Provable(companyId, id, request.Date);
            if (found.IsFailure) return found.Error;
            var lines = found.Value;
            if (lines[0].Code.Kind != FinanceTaxKind.WithheldFromSupplier || lines.Sum(item => item.TaxAmount) <= 0) return Error.Conflict("FinanceLedger.TaxEvidence", "Only tax kept back from a supplier gets a certificate.");
            if (lines[0].PartyId is null) return Error.Conflict("FinanceLedger.TaxEvidence", "The payment names no supplier, so there is nobody to give a certificate to.");
            // Under the company's lock, so numbers follow each other without gaps.
            var start = $"{lines[0].Code.Return ?? "WHT"}-{request.Date.Year}-";
            var last = (await db.FinanceTaxLines.Where(item => item.CompanyId == companyId && item.Code.Kind == FinanceTaxKind.WithheldFromSupplier && item.Evidence.StartsWith(start)).Select(item => item.Evidence).Distinct().ToListAsync())
                .Select(item => int.TryParse(item[start.Length..], out var number) ? number : 0).DefaultIfEmpty(0).Max();
            var made = $"{start}{last + 1:0000}";
            foreach (var line in lines) (line.Evidence, line.EvidenceDate, line.EvidenceById) = (made, request.Date, actor);
            await db.SaveChangesAsync();
            return made;
        });

    private async Task<Result<List<FinanceTaxLine>>> Provable(Guid companyId, Guid id, DateOnly date)
    {
        var line = await db.FinanceTaxLines.AsNoTracking().Include(item => item.Entry).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (line is null) return Error.NotFound("FinanceLedger.TaxLine", "The tax line was not found.");
        if (line.Entry.Status != FinanceEntryStatus.Posted || line.ReversesLineId is not null || await db.FinanceEntries.AnyAsync(item => item.ReversesEntryId == line.EntryId && item.Status != FinanceEntryStatus.Rejected))
            return Error.Conflict("FinanceLedger.TaxEvidence", "This tax is not posted, or its entry was taken back.");
        if (line.Evidence is not null) return Error.Conflict("FinanceLedger.TaxEvidence", $"It already has the number {line.Evidence}.");
        if (date < line.Entry.Date) return Error.Validation("FinanceLedger.TaxEvidence", "The day cannot be before the day of the document.");
        return await db.FinanceTaxLines.Include(item => item.Code).Where(item => item.DocumentId == line.DocumentId).ToListAsync();
    }

    public async Task<Result<Paginateable<List<FinanceTaxPartyDto>>>> Parties(Guid companyId, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var names = from party in db.FinanceParties.AsNoTracking().Where(item => item.CompanyId == companyId && (string.IsNullOrEmpty(search) || item.Name.ToLower().Contains(search)))
                    join known in db.FinanceTaxParties on party.Id equals known.PartyId into details
                    from tax in details.DefaultIfEmpty()
                    orderby party.Name, party.Id
                    select new FinanceTaxPartyDto { PartyId = party.Id, Name = party.Name, TaxNumber = tax == null ? null : tax.TaxNumber, ExemptionReference = tax == null ? null : tax.ExemptionReference, ExemptUntil = tax == null ? null : tax.ExemptUntil, Version = tax == null ? 0 : tax.Version };
        return await FinanceLedgerPages.Of(names, page, pageSize);
    }

    public Task<Result<Guid>> EditParty(Guid companyId, Guid partyId, EditFinanceTaxPartyRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceTaxParty, actor, companyId, async () =>
        {
            string number = Text(request.TaxNumber), reference = Text(request.ExemptionReference);
            if (number?.Length > 50 || reference?.Length > 100) return Error.Validation("FinanceLedger.TaxParty", "Keep the tax number within 50 and the certificate number within 100 characters.");
            if (reference is null != request.ExemptUntil is null) return Error.Validation("FinanceLedger.TaxParty", "A certificate that frees from withholding needs its number and its last day.");
            if (!await db.FinanceParties.AnyAsync(item => item.Id == partyId && item.CompanyId == companyId)) return Error.NotFound("FinanceLedger.Party", "The customer or supplier was not found.");
            var known = await db.FinanceTaxParties.FirstOrDefaultAsync(item => item.PartyId == partyId);
            if ((known?.Version ?? 0) != request.Version) return Error.Conflict("FinanceLedger.Changed", "Someone changed these tax details. Refresh and try again.");
            if (known is null) db.FinanceTaxParties.Add(known = new() { Id = Guid.NewGuid(), CompanyId = companyId, PartyId = partyId });
            (known.TaxNumber, known.ExemptionReference, known.ExemptUntil, known.UpdatedAt, known.UpdatedById) = (number, reference, request.ExemptUntil, DateTime.UtcNow, actor);
            known.Version++;
            await db.SaveChangesAsync();
            return partyId;
        });

    private static string Text(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// The place for a connection to an electronic invoicing system of a tax office. There is none yet: ORYX sends nothing. A later part
/// registers its own sender, for one country, once the tax office has approved the connection of that taxpayer.
/// </summary>
public interface IFinanceTaxInvoiceSender
{
    /// <summary>Whether this company has an approved connection.</summary>
    Task<bool> IsConnected(Guid companyId);
    /// <summary>Sends one posted sale and returns the number the tax office gave it.</summary>
    Task<Result<string>> Send(Guid companyId, Guid entryId);
}

/// <summary>Used until a real connection exists.</summary>
public sealed class NoFinanceTaxInvoiceSender : IFinanceTaxInvoiceSender
{
    public Task<bool> IsConnected(Guid companyId) => Task.FromResult(false);
    public Task<Result<string>> Send(Guid companyId, Guid entryId) =>
        Task.FromResult<Result<string>>(Error.Conflict("FinanceLedger.TaxInvoice", "ORYX is not connected to an electronic invoicing system. Issue the tax invoice in the system of the tax office and note its number."));
}
