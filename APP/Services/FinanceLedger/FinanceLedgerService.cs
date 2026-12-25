using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>A line that settles a document: it takes the ledger amount and the rate the document was recorded at.</summary>
internal sealed class FinanceSettledLine : CreateFinanceEntryLineRequest
{
    public decimal Ledger { get; init; }
    public Guid? RateId { get; init; }
    /// <summary>The item it settles.</summary>
    public FinanceItemState Item { get; init; }
}

/// <summary>
/// The only code that writes ledger entries. An entry is prepared by one person and posted by another; after that it
/// never changes. The database repeats the rules that must hold whatever code runs. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceLedgerService(ApplicationDbContext db)
{
    private const decimal Largest = 1_000_000_000_000_000m;
    private static readonly Error NoEntry = Error.NotFound("FinanceLedger.Entry", "The entry was not found.");

    internal static Error ReasonRefused(bool required, string reason) =>
        required && string.IsNullOrEmpty(reason) ? Error.Validation("FinanceLedger.Reason", "Give the reason.")
        : reason?.Length > 500 ? Error.Validation("FinanceLedger.Reason", "Keep the reason within 500 characters.") : null;

    public async Task<Result<Paginateable<List<FinanceEntrySummaryDto>>>> Entries(Guid companyId, FinanceEntryStatus? status, int page, int pageSize,
        string searchQuery, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var entries = db.FinanceEntries.AsNoTracking().Where(item => item.CompanyId == companyId && (status == null || item.Status == status));
        if (!string.IsNullOrEmpty(search))
        {
            var number = int.TryParse(search, out var parsed) ? parsed : (int?)null;
            entries = entries.Where(item => item.Reason.ToLower().Contains(search) || number != null && item.Number == number);
        }
        return await FinanceLedgerPages.Of(entries.OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new FinanceEntrySummaryDto
            {
                Id = item.Id, Number = item.Number, Date = item.Date, Reason = item.Reason, Status = item.Status, Total = item.Lines.Sum(line => line.Debit),
                CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
            }), page, pageSize);
    }

    public async Task<Result<FinanceEntryDto>> Entry(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var entry = await db.FinanceEntries.AsNoTracking().Where(item => item.Id == id && item.CompanyId == companyId).Select(item => new FinanceEntryDto
        {
            Id = item.Id, Number = item.Number, Date = item.Date, Reason = item.Reason, Status = item.Status, Total = item.Lines.Sum(line => line.Debit),
            CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
            OwnMayApprove = db.FinanceSettingChanges.Where(change => change.CompanyId == companyId && change.Key == FinanceSecondPerson.Entry && change.Status == FinanceDecision.Approved && change.DecidedAt <= item.CreatedAt)
                    .OrderByDescending(change => change.DecidedAt).Select(change => change.Value).FirstOrDefault() == FinanceSetting.Off,
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecidedAt = item.DecidedAt,
            DecisionReason = item.DecisionReason,
            Reverses = item.ReversesEntry == null ? null
                : new FinanceEntryLinkDto { Id = item.ReversesEntry.Id, Number = item.ReversesEntry.Number, Status = item.ReversesEntry.Status },
            ReversedBy = db.FinanceEntries.Where(other => other.ReversesEntryId == item.Id && other.Status != FinanceEntryStatus.Rejected)
                .Select(other => new FinanceEntryLinkDto { Id = other.Id, Number = other.Number, Status = other.Status }).FirstOrDefault(),
            Source = item.Event == null ? null : new FinanceEntrySourceDto { Type = item.Event.Type, Reference = item.Event.Reference, RuleVersion = item.Rule.Version },
            Lines = item.Lines.OrderBy(line => line.Order).Select(line => new FinanceEntryLineDto
            {
                Id = line.Id, AccountId = line.AccountId, AccountNumber = line.Account.Number, AccountName = line.Account.Name, Debit = line.Debit,
                Credit = line.Credit, CurrencyAmount = line.CurrencyAmount, Note = line.Note,
                Party = line.Party == null ? null : line.Party.Name, Document = line.Document, DueDate = line.DueDate,
                CostCentre = line.CostCentre == null ? null : line.CostCentre.Code + " " + line.CostCentre.Name,
                Currency = new FinanceOptionDto { Id = line.Currency.Id, Name = line.Currency.Name, Symbol = line.Currency.Symbol },
                Rate = line.Rate == null ? null : line.Rate.Rate, RateDate = line.Rate == null ? null : line.Rate.Date,
            }).ToList(),
        }).FirstOrDefaultAsync();
        if (entry is not null) entry.Stock = await FinanceStockValues.Rows(db.FinanceStockMoves.Where(move => move.EntryId == id)).ToListAsync();
        return entry is null ? NoEntry : entry;
    }

    public Task<Result<Guid>> Create(Guid companyId, CreateFinanceEntryRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceEntry, actor, companyId, async () =>
        {
            if (await Sent(companyId, request.RequestId) is { } sent) return sent;
            var reason = request.Reason?.Trim();
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (ReasonRefused(true, reason) is { } refused) return refused;
            var composed = await Compose(companyId, request.RequestId, request.Date, reason, request.Lines ?? [], actor, byHand: true);
            if (composed.IsFailure) return composed.Error;
            db.FinanceEntries.Add(composed.Value);
            await db.SaveChangesAsync();
            return composed.Value.Id;
        });

    /// <summary>Checks the lines, converts them at the approved rates and returns a balanced entry that is not saved yet.</summary>
    /// <param name="differenceAccount">Takes what is left between the two sides. Without one the sides must agree.</param>
    /// <param name="byHand">A person can always name the customer or supplier, so must. A fact without a name still posts and shows as not named.</param>
    internal async Task<Result<FinanceEntry>> Compose(Guid companyId, Guid requestId, DateOnly date, string reason, List<CreateFinanceEntryLineRequest> lines, Guid actor, Guid? differenceAccount = null, bool byHand = false)
    {
        // One line is enough when a difference account takes the other side, as for an exchange difference on a payroll debt.
        if (lines.Count > 500 || lines.Count < (differenceAccount is null ? 2 : 1)) return Error.Validation("FinanceLedger.Lines", "An entry has from 2 to 500 lines.");
        if (lines.Any(line => !Enum.IsDefined(line.Side) || line.Amount <= 0 || line.Amount > Largest || decimal.Round(line.Amount, 10) != line.Amount))
            return Error.Validation("FinanceLedger.Amount", "Every line needs debit or credit and an amount above zero with at most 10 decimals.");
        if (lines.Any(line => line.Note?.Trim().Length > 300)) return Error.Validation("FinanceLedger.Note", "Keep each line note within 300 characters.");
        var period = await OpenPeriod(companyId, date);
        if (period.IsFailure) return period.Error;

        var accountIds = lines.Select(line => line.AccountId).Distinct().ToList();
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && accountIds.Contains(item.Id)).ToListAsync();
        if (accounts.Count != accountIds.Count) return Error.Validation("FinanceLedger.Account", "Choose an account of this company on every line.");
        if (accounts.FirstOrDefault(item => item.ClosedAt != null) is { } closed)
            return Error.Validation("FinanceLedger.AccountClosed", $"Account {closed.Number} {closed.Name} is closed.");
        if (byHand && accounts.FirstOrDefault(item => item.Internal is FinanceAccountRole.OwedByGroup or FinanceAccountRole.OwedToGroup) is { } between)
            return Error.Validation("FinanceLedger.BetweenCompanies", $"{between.Number} {between.Name} takes entries only from dealings between companies, so both sides always agree. Prepare a dealing instead.");
        var names = await NamedOn(companyId, lines, accounts, byHand);
        if (names.IsFailure) return names.Error;
        if (await FinanceCostCentres.Refused(db, companyId, lines, accounts, byHand) is { } centre) return centre;

        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        var rates = new Dictionary<Guid, FinanceRate>();
        foreach (var currency in lines.Where(line => line is not FinanceSettledLine).Select(line => line.CurrencyId).Distinct().Where(id => id != company.LedgerCurrencyId))
        {
            var rate = await RateOn(company, currency, date);
            if (rate.IsFailure) return rate.Error;
            rates[currency] = rate.Value.Rate;
        }

        var entry = Prepare(companyId, requestId, date, period.Value.Id, reason, actor);
        foreach (var line in lines)
        {
            var settled = line as FinanceSettledLine;
            var rate = settled is null ? rates.GetValueOrDefault(line.CurrencyId) : null;
            var amount = settled?.Ledger ?? InLedger(line.Amount, line.CurrencyId, rate, company.LedgerDecimals);
            if (amount <= 0) return Error.Validation("FinanceLedger.Amount", $"Line {entry.Lines.Count + 1} is worth nothing in the ledger currency.");
            var control = accounts.Single(item => item.Id == line.AccountId).Control;
            var document = control is { } held && line.Side == FinanceMatching.DocumentSide(held);
            entry.Lines.Add(new FinanceEntryLine
            {
                Id = Guid.NewGuid(), Order = entry.Lines.Count + 1, AccountId = line.AccountId, CurrencyId = line.CurrencyId, CurrencyAmount = line.Amount,
                PartyId = line.PartyId, Document = control is null || string.IsNullOrWhiteSpace(line.Document) ? null : line.Document.Trim(),
                DueDate = document ? line.DueDate ?? date.AddDays(line.PartyId is { } party ? names.Value[party] : 0) : null,
                RateId = settled?.RateId ?? rate?.Id, Debit = line.Side == FinanceSide.Debit ? amount : 0, Credit = line.Side == FinanceSide.Credit ? amount : 0,
                Note = string.IsNullOrWhiteSpace(line.Note) ? null : line.Note.Trim(), CostCentreId = line.CostCentreId,
            });
        }
        var (debit, credit) = (entry.Lines.Sum(line => line.Debit), entry.Lines.Sum(line => line.Credit));
        if (debit != credit && differenceAccount is { } takes)
        {
            entry.Lines.Add(new FinanceEntryLine
            {
                Id = Guid.NewGuid(), Order = entry.Lines.Count + 1, AccountId = takes, CurrencyId = company.LedgerCurrencyId, CurrencyAmount = Math.Abs(debit - credit),
                Debit = Math.Max(0, credit - debit), Credit = Math.Max(0, debit - credit),
            });
            debit = credit = Math.Max(debit, credit);
        }
        if (debit != credit)
            return Error.Validation("FinanceLedger.Balance",
                $"The entry does not balance in the ledger currency: debit {debit:#,##0.00########}, credit {credit:#,##0.00########}, difference {Math.Abs(debit - credit):#,##0.00########}.");
        return entry;
    }

    /// <summary>The newest approved rate that may be used on a day. It holds none for the ledger currency itself.</summary>
    internal async Task<Result<(FinanceRate Rate, bool Needed)>> RateOn(FinanceCompany company, Guid currency, DateOnly date)
    {
        if (currency == company.LedgerCurrencyId) return (null, false);
        var name = await db.Currencies.Where(item => item.Id == currency).Select(item => item.Name).FirstOrDefaultAsync();
        if (name is null) return Error.Validation("FinanceLedger.Currency", "Choose a currency from the list on every line.");
        var oldest = date.AddDays(-company.RateMaxAgeDays);
        var rate = await db.FinanceRates.AsNoTracking().Where(item => item.CompanyId == company.Id && item.Status == FinanceDecision.Approved
                && item.Date <= date && item.Date >= oldest && (item.BaseCurrencyId == currency || item.QuoteCurrencyId == currency))
            .OrderByDescending(item => item.Date).FirstOrDefaultAsync();
        return rate is not null ? (rate, true) : Error.Validation("FinanceLedger.RateMissing",
            $"There is no approved rate for {name} from {oldest:d MMMM yyyy} to {date:d MMMM yyyy}. Add one and have it approved first.");
    }

    /// <summary>Checks who each line is with, and gives the payment days of everyone named.</summary>
    private async Task<Result<Dictionary<Guid, int>>> NamedOn(Guid companyId, List<CreateFinanceEntryLineRequest> lines, List<FinanceAccount> accounts, bool byHand)
    {
        var holding = accounts.Where(item => item.Control != null).Select(item => item.Id).ToHashSet();
        if (lines.Any(line => line.PartyId != null && !holding.Contains(line.AccountId)))
            return Error.Validation("FinanceLedger.Party", "Only a line on an account for customers or suppliers takes a name.");
        if (byHand && lines.FirstOrDefault(line => line.PartyId == null && holding.Contains(line.AccountId)) is { } unnamed)
            return Error.Validation("FinanceLedger.Party", $"Choose the customer or supplier on the line for {accounts.Single(item => item.Id == unnamed.AccountId).Name}.");
        if (lines.Any(line => line.Document?.Trim().Length > 100)) return Error.Validation("FinanceLedger.Document", "Keep each document number within 100 characters.");
        if (lines.Any(line => line.DueDate is { Year: < 2000 or > 2100 })) return Error.Validation("FinanceLedger.DueDate", "Choose a due date from 2000 to 2100.");
        var wanted = lines.Select(line => line.PartyId).OfType<Guid>().Distinct().ToList();
        var known = await db.FinanceParties.Where(item => item.CompanyId == companyId && wanted.Contains(item.Id)).ToDictionaryAsync(item => item.Id, item => item.PaymentDays);
        return known.Count == wanted.Count ? known : Error.Validation("FinanceLedger.Party", "Choose a customer or supplier of this company.");
    }

    /// <summary>One unit of the base currency is worth Rate units of the quote currency, so the direction decides multiply or divide.</summary>
    internal static decimal InLedger(decimal amount, Guid currency, FinanceRate rate, int decimals) => Math.Round(
        rate is null ? amount : rate.BaseCurrencyId == currency ? amount * rate.Rate : amount / rate.Rate, decimals, MidpointRounding.AwayFromZero);

    /// <summary>Prepares the opposite of a posted entry, with the same amounts and rates. It is posted only when another person approves it.</summary>
    public Task<Result<Guid>> Reverse(Guid companyId, Guid id, ReverseFinanceEntryRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanReverseFinanceEntry, actor, companyId, async () =>
        {
            if (await Sent(companyId, request.RequestId) is { } sent) return sent;
            var reason = request.Reason?.Trim();
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (ReasonRefused(true, reason) is { } refused) return refused;
            var original = await db.FinanceEntries.AsNoTracking().Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (original is null) return NoEntry;
            if (original.Status != FinanceEntryStatus.Posted) return Error.Conflict("FinanceLedger.NotPosted", "Only a posted entry can be reversed.");
            if (original.ReversesEntryId is not null) return Error.Conflict("FinanceLedger.Reversal", "This entry is itself a reversal. Prepare a new entry instead.");
            if (original.Kind == FinanceEntryKind.YearTransfer)
                return Error.Conflict("FinanceLedger.YearTransfer", "The profit of a year is not moved back. When the year changes, prepare its transfer again: it takes only what changed.");
            if (request.Date < original.Date) return Error.Validation("FinanceLedger.ReversalDate", "The reversal cannot be dated before the entry it reverses.");
            if (await db.FinanceDealingPostings.AnyAsync(item => item.EntryId == id) || await db.FinanceOwnershipChanges.AnyAsync(item => item.EntryId == id))
                return Error.Conflict("FinanceLedger.BetweenCompanies", "This entry belongs to a dealing or a share in a group company. Cancel the dealing, so both companies stay in agreement.");
            var prepared = await PrepareReversal(original, request.Date, reason, request.RequestId, actor);
            return prepared.IsFailure ? prepared.Error : prepared.Value.Id;
        });

    /// <summary>Saves the opposite of a posted entry, still waiting for approval.</summary>
    private async Task<Result<FinanceEntry>> PrepareReversal(FinanceEntry original, DateOnly date, string reason, Guid requestId, Guid actor)
    {
        var (companyId, id) = (original.CompanyId, original.Id);
        if (await db.FinanceEntries.AnyAsync(item => item.ReversesEntryId == id && item.Status != FinanceEntryStatus.Rejected))
            return Error.Conflict("FinanceLedger.Reversed", "This entry already has a reversal.");
        if (await FinanceTaxes.Owned(db, id, reversing: true) is { } owned) return owned;
        if (await FinanceBankBooks.ReversalRefused(db, id) is { } paid) return paid;
        if (await FinanceMatching.ReversalRefused(db, companyId, id, date) is { } matched) return matched;
        if (await FinanceStockLedger.ReversalRefused(db, id, date) is { } moved) return moved;
        if (await FinanceExpensePosting.ReversalRefused(db, id) is { } used) return used;
        if (await FinanceAssetLedger.ReversalRefused(db, id, date) is { } kept) return kept;
        if (await FinanceFundingLedger.ReversalRefused(db, id, date) is { } lent) return lent;
        var period = await OpenPeriod(companyId, date);
        if (period.IsFailure) return period.Error;
        var entry = Prepare(companyId, requestId, date, period.Value.Id, reason, actor);
        entry.ReversesEntryId = id;
        entry.Lines = original.Lines.OrderBy(line => line.Order).Select(line => new FinanceEntryLine
        {
            Id = Guid.NewGuid(), Order = line.Order, AccountId = line.AccountId, CurrencyId = line.CurrencyId, CurrencyAmount = line.CurrencyAmount,
            RateId = line.RateId, Debit = line.Credit, Credit = line.Debit, Note = line.Note, PartyId = line.PartyId, Document = line.Document,
            CostCentreId = line.CostCentreId,
        }).ToList();
        var taxes = await FinanceTaxes.Opposite(db, original, entry);
        if (await FinanceTaxes.Filed(db, entry, taxes) is { } filed) return filed;
        db.FinanceEntries.Add(entry);
        db.FinanceTaxLines.AddRange(taxes);
        await db.SaveChangesAsync();
        return entry;
    }

    /// <summary>Reverses the entry of a cancelled dealing at once: one company asked for it and the other agreed. The caller holds the company's lock.</summary>
    internal async Task<Result<Guid>> ReverseAgreed(Guid entryId, DateOnly date, string reason, Guid askedBy, Guid agreedBy)
    {
        var original = await db.FinanceEntries.AsNoTracking().Include(item => item.Lines).SingleAsync(item => item.Id == entryId);
        if (date < original.Date) return Error.Validation("FinanceLedger.ReversalDate", "The reversal cannot be dated before the entry it reverses.");
        var prepared = await PrepareReversal(original, date, reason, Guid.NewGuid(), askedBy);
        return prepared.IsFailure ? prepared.Error : await PostApproved(prepared.Value, agreedBy);
    }

    public Task<Result<Guid>> Approve(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanApproveFinanceEntry, actor, companyId, async () =>
        {
            var waiting = await Waiting(companyId, id);
            if (waiting.IsFailure) return waiting.Error;
            var entry = waiting.Value;
            if (await FinanceTaxes.Owned(db, id, reversing: false) is { } owned) return owned;
            return await PostWaiting(companyId, entry, actor);
        });

    /// <summary>Posts an entry that waits. The caller holds the company's lock and checked that the person may decide it.</summary>
    internal async Task<Result<Guid>> PostWaiting(Guid companyId, FinanceEntry entry, Guid actor)
    {
        if (await FinanceSecondPerson.Refused(db, companyId, FinanceSecondPerson.Entry, entry.CreatedById, actor, entry.CreatedAt, "Another person must approve an entry you prepared.") is { } own) return own;
        var period = await OpenPeriod(companyId, entry.Date);
        if (period.IsFailure) return period.Error;
        await db.Entry(entry).Collection(item => item.Lines).LoadAsync();
        if (await FinanceTaxes.Filed(db, entry, await db.FinanceTaxLines.AsNoTracking().Where(item => item.EntryId == entry.Id).ToListAsync()) is { } filed) return filed;
        if (entry.ReversesEntryId is { } moneyOf && await FinanceBankBooks.ReversalRefused(db, moneyOf) is { } paid) return paid;
        if (entry.ReversesEntryId is { } reversed && await FinanceMatching.ReversalRefused(db, companyId, reversed, entry.Date) is { } matched) return matched;
        if (entry.ReversesEntryId is { } undone && await FinanceStockLedger.ReversalRefused(db, undone, entry.Date) is { } moved) return moved;
        if (entry.ReversesEntryId is { } expense && await FinanceExpensePosting.ReversalRefused(db, expense) is { } used) return used;
        if (entry.ReversesEntryId is { } taken && await FinanceAssetLedger.ReversalRefused(db, taken, entry.Date) is { } kept) return kept;
        if (entry.ReversesEntryId is { } funded && await FinanceFundingLedger.ReversalRefused(db, funded, entry.Date) is { } lent) return lent;
        return await PostApproved(entry, actor);
    }

    private async Task<Result<Guid>> PostApproved(FinanceEntry entry, Guid actor)
    {
        var company = await db.FinanceCompanies.SingleAsync(item => item.Id == entry.CompanyId);
        // Numbers are given at posting, under the company's lock, so they follow each other without gaps.
        (entry.Number, entry.Status, entry.DecidedAt, entry.DecidedById) = (++company.LastEntryNumber, FinanceEntryStatus.Posted, DateTime.UtcNow, actor);
        await db.SaveChangesAsync();
        if (entry.ReversesEntryId is not null && await FinanceMatching.CloseReversed(db, entry, actor) is { } refused) return refused;
        if (entry.ReversesEntryId is not null && await FinanceStockLedger.Reverse(db, company, entry) is { } misfit) return misfit;
        if (entry.ReversesEntryId is not null && await FinanceExpensePosting.Reverse(db, entry) is { } wrong) return wrong;
        if (entry.ReversesEntryId is not null && await FinanceAssetLedger.Reverse(db, entry) is { } uneven) return uneven;
        if (entry.ReversesEntryId is not null) await FinanceFundingLedger.Reverse(db, entry, actor);
        return entry.Id;
    }

    /// <summary>Refuses an entry that waits for approval. The person who prepared it may withdraw it this way too.</summary>
    public Task<Result<Guid>> Reject(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRejectFinanceEntry, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (ReasonRefused(true, reason) is { } refused) return refused;
            var waiting = await Waiting(companyId, id);
            if (waiting.IsFailure) return waiting.Error;
            var entry = waiting.Value;
            if (await FinanceTaxes.Owned(db, id, reversing: false) is { } owned) return owned;
            (entry.Status, entry.DecidedAt, entry.DecidedById, entry.DecisionReason) = (FinanceEntryStatus.Rejected, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return entry.Id;
        });

    /// <summary>Closing balance of every account that has one or had movement, from posted entries dated up to the day.</summary>
    public async Task<Result<FinanceTrialBalanceDto>> TrialBalance(Guid companyId, DateOnly asOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var currency = await db.FinanceCompanies.Where(item => item.Id == companyId)
            .Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync();
        var totals = await db.FinanceEntryLines.AsNoTracking()
            .Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf)
            .GroupBy(line => line.AccountId).Select(group => new { group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToListAsync();
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId).ToDictionaryAsync(item => item.Id);
        var lines = totals.Select(total => new FinanceTrialBalanceLineDto
        {
            AccountId = total.Key, Number = accounts[total.Key].Number, Name = accounts[total.Key].Name, Type = accounts[total.Key].Type,
            Debit = Math.Max(0, total.Balance), Credit = Math.Max(0, -total.Balance),
        }).OrderBy(line => line.Number, StringComparer.Ordinal).ToList();
        return new FinanceTrialBalanceDto
        {
            AsOf = asOf, Currency = currency, Lines = lines, TotalDebit = lines.Sum(line => line.Debit), TotalCredit = lines.Sum(line => line.Credit),
        };
    }

    internal static FinanceEntry Prepare(Guid companyId, Guid requestId, DateOnly date, Guid periodId, string reason, Guid actor) => new()
    {
        Id = Guid.NewGuid(), CompanyId = companyId, RequestId = requestId, Date = date, PeriodId = periodId, Reason = reason, CreatedAt = DateTime.UtcNow, CreatedById = actor,
    };

    private async Task<Guid?> Sent(Guid companyId, Guid requestId) =>
        await db.FinanceEntries.Where(item => item.CompanyId == companyId && item.RequestId == requestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();

    private async Task<Result<FinanceEntry>> Waiting(Guid companyId, Guid id)
    {
        var entry = await db.FinanceEntries.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (entry is null) return NoEntry;
        return entry.Status == FinanceEntryStatus.AwaitingApproval ? entry : Error.Conflict("FinanceLedger.Decided", "This entry is already decided.");
    }

    private async Task<Result<FinancePeriod>> OpenPeriod(Guid companyId, DateOnly date)
    {
        var period = await db.FinancePeriods.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == companyId && item.StartDate <= date && item.EndDate >= date);
        if (period is null) return Error.Validation("FinanceLedger.Period", $"{date:d MMMM yyyy} is outside this company's financial periods.");
        return period.Status == FinancePeriodStatus.Open ? period : Error.Conflict("FinanceLedger.PeriodClosed", $"The period of {date:MMMM yyyy} is not open.");
    }
}
