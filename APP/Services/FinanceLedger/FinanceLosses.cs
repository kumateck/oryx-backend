using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// What is expected to be lost on customers, invoices that are written off, and money that comes back later. Each is proposed by one
/// person and approved by another, and ORYX posts it by the approved rules.
/// </summary>
public sealed class FinanceLosses(ApplicationDbContext db, FinanceEvents events, FinanceLedgerService ledger)
{
    // ---- Expected losses ----

    public async Task<Result<Paginateable<List<FinanceLossRunDto>>>> Runs(Guid companyId, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await FinanceLedgerPages.Of(db.FinanceLossRuns.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Include(item => item.Event).Where(item => item.CompanyId == companyId)
            .OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        var (entries, currency) = (await Entries(rows.Data.Select(item => item.EventId)), await Currency(companyId));
        return FinanceCreditWork.Page(rows, item => new FinanceLossRunDto
        {
            Date = item.Date, Currency = currency, Needed = item.Needed, Held = item.Held, Rows = item.Rows, Entry = entries.GetValueOrDefault(item.EventId ?? Guid.Empty), WaitReason = Waits(item.Event),
        }.Signed(item));
    }

    private Task<FinanceOptionDto> Currency(Guid companyId) =>
        db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync();

    private async Task<Dictionary<Guid, FinanceEntryLinkDto>> Entries(IEnumerable<Guid?> facts)
    {
        var ids = facts.OfType<Guid>().ToList();
        return await db.FinanceEntries.AsNoTracking().Where(item => item.EventId != null && ids.Contains(item.EventId.Value)).ToDictionaryAsync(item => item.EventId!.Value, item => new FinanceEntryLinkDto { Id = item.Id, Number = item.Number, Status = item.Status });
    }

    private static string Waits(FinanceEvent fact) => fact is null || fact.Status == FinanceEventStatus.Posted ? null : fact.Status == FinanceEventStatus.Dismissed ? "Set aside: " + fact.DismissReason : fact.WaitReason;

    /// <summary>What the allowance should be on a day, before anyone proposes it.</summary>
    public async Task<Result<FinanceLossDraftDto>> Draft(Guid companyId, PrepareFinanceLossRequest request, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await Draft(companyId, request.Date, request.Assessed ?? []);
    }

    private async Task<Result<FinanceLossDraftDto>> Draft(Guid companyId, DateOnly date, List<FinanceLossAssessmentRequest> assessed)
    {
        if (!await db.FinancePeriods.AnyAsync(item => item.CompanyId == companyId && item.EndDate == date)) return Error.Validation("FinanceLedger.LossDate", "Choose the last day of a month of this company.");
        var rates = await FinanceCreditSetup.Rates(db, companyId, date);
        if (rates is null) return Error.Conflict("FinanceLedger.LossRates", $"There are no approved loss rates for {date:d MMMM yyyy}. Have them approved first.");
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        var rows = await Rows(db, ledger, company, date, rates);
        if (rows.IsFailure) return rows.Error;
        if (assessed.DistinctBy(item => item.PartyId).Count() != assessed.Count) return Error.Validation("FinanceLedger.LossAssessment", "Assess each customer once.");
        foreach (var own in assessed)
        {
            var row = rows.Value.FirstOrDefault(item => item.PartyId == own.PartyId);
            if (row is null) return Error.Validation("FinanceLedger.LossAssessment", "A customer who is assessed owes nothing on this day.");
            var reason = own.Reason?.Trim();
            if ((FinanceCreditWork.Amount(own.Amount, true) ?? FinanceCreditWork.Text(reason, 500, "FinanceLedger.LossAssessment", $"Say why {row.Name} is assessed apart.")) is { } refused) return refused;
            if (own.Amount > Owed(row)) return Error.Validation("FinanceLedger.LossAssessment", $"{row.Name} owes {FinanceCreditWork.Money(Owed(row))}, so no more than that can be lost.");
            (row.Assessed, row.Reason) = (own.Amount, reason);
        }
        return new FinanceLossDraftDto { Date = date, Currency = await Currency(companyId), Rates = FinanceCreditSetup.Shown(rates, rates.Id), Rows = rows.Value, Needed = rows.Value.Sum(item => item.Assessed ?? item.ByRates), Held = await Held(db, companyId, date) };
    }

    internal static decimal Owed(FinanceLossRow row) => row.NotDue + row.Days1To30 + row.Days31To60 + row.Days61To90 + row.Over90;

    /// <summary>What each customer owes by age, at the rate of the day. Money not matched yet pays the oldest amounts first.</summary>
    internal static async Task<Result<List<FinanceLossRow>>> Rows(ApplicationDbContext db, FinanceLedgerService ledger, FinanceCompany company, DateOnly date, FinanceLossRates rates)
    {
        var worth = new FinanceDayRates(ledger, company, date);
        var rows = new List<FinanceLossRow>();
        foreach (var group in (await FinanceCustomerItem.On(db, company.Id, date)).GroupBy(item => (item.PartyId, item.Name)))
        {
            var values = new Dictionary<Guid, decimal>();
            foreach (var item in group)
            {
                var value = await worth.Worth(item.CurrencyOpen, item.CurrencyId, company.LedgerCurrencyId);
                if (value.IsFailure) return value.Error;
                values[item.Id] = value.Value;
            }
            var ages = FinanceCustomerItem.Fill(new FinanceAgeingAmountsDto(), group, date, item => values[item.Id]);
            decimal[] owed = [ages.Over90, ages.Days61To90, ages.Days31To60, ages.Days1To30, ages.NotDue];
            var paid = -ages.Unmatched;
            for (var index = 0; index < owed.Length; index++) { var take = Math.Min(paid, owed[index]); owed[index] -= take; paid -= take; }
            if (owed.Sum() == 0) continue;
            var row = new FinanceLossRow { PartyId = group.Key.PartyId, Name = group.Key.Name ?? "Not named", Over90 = owed[0], Days61To90 = owed[1], Days31To60 = owed[2], Days1To30 = owed[3], NotDue = owed[4] };
            if (rates is not null)
                row.ByRates = Math.Round((row.NotDue * rates.NotDue + row.Days1To30 * rates.Days1To30 + row.Days31To60 * rates.Days31To60 + row.Days61To90 * rates.Days61To90 + row.Over90 * rates.Over90) / 100, company.LedgerDecimals, MidpointRounding.AwayFromZero);
            rows.Add(row);
        }
        return rows.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ThenBy(item => item.PartyId).ToList();
    }

    /// <summary>What the allowance holds on a day. A write-off larger than it leaves it below zero until the next approval.</summary>
    internal static Task<decimal> Held(ApplicationDbContext db, Guid companyId, DateOnly date) =>
        db.FinanceEntryLines.Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= date && line.Account.Role == FinanceAccountRole.ExpectedLossAllowance).SumAsync(line => line.Credit - line.Debit);

    public Task<Result<Guid>> Prepare(Guid companyId, PrepareFinanceLossRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceExpectedLoss, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return FinanceCreditWork.NoRequest;
            if (await db.FinanceLossRuns.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            if (request.Date > FinanceCreditWork.Today) return Error.Validation("FinanceLedger.LossDate", "This month is not over yet.");
            var others = db.FinanceLossRuns.Where(item => item.CompanyId == companyId);
            if (await others.AnyAsync(item => item.Status == FinanceDecision.AwaitingApproval)) return Error.Conflict("FinanceLedger.ChangeWaits", "Another proposal waits for approval. Decide it first.");
            if (await others.AnyAsync(item => item.Status == FinanceDecision.Approved && item.Event != null && item.Event.Status == FinanceEventStatus.Waiting)) return Error.Conflict("FinanceLedger.LossWaits", "The last approved amount is not posted yet. This one follows it.");
            // An earlier day would change what the later amounts were worked out from.
            if (await others.Where(item => item.Status == FinanceDecision.Approved).MaxAsync(item => (DateOnly?)item.Date) is { } last && request.Date < last) return Error.Conflict("FinanceLedger.LossDate", $"There is already an approved amount for {last:d MMMM yyyy}. Choose that month or a later one.");
            var draft = await Draft(companyId, request.Date, request.Assessed ?? []);
            if (draft.IsFailure) return draft.Error;
            var made = FinanceCreditWork.Asked(new FinanceLossRun { RequestId = request.RequestId, Date = request.Date, RatesId = draft.Value.Rates.Id, Rows = draft.Value.Rows, Needed = draft.Value.Needed, Held = draft.Value.Held }, companyId, actor);
            db.FinanceLossRuns.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceExpectedLoss : PermissionKeys.CanRejectFinanceExpectedLoss, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            var item = await db.FinanceLossRuns.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return Error.NotFound("FinanceLedger.ExpectedLoss", "The proposal was not found.");
            if (FinancePaymentSetup.Undecidable(item.Status, item.CreatedById, decision, reason, actor) is { } refused) return refused;
            if (decision == FinanceDecision.Approved)
            {
                var now = await Draft(companyId, item.Date, item.Rows.Where(row => row.Assessed is not null && row.PartyId is not null).Select(row => new FinanceLossAssessmentRequest { PartyId = row.PartyId!.Value, Amount = row.Assessed!.Value, Reason = row.Reason }).ToList());
                if (now.IsFailure || now.Value.Rates.Id != item.RatesId || now.Value.Needed != item.Needed || now.Value.Held != item.Held)
                    return Error.Conflict("FinanceLedger.LossChanged", "What customers owe, the rates or the allowance changed since this was prepared. Reject it and prepare it again.");
                if (item.Needed != item.Held)
                    item.EventId = await Say(companyId, FinanceEventType.ExpectedLossSet, $"expected-loss:{item.Id}", item.Date, $"Expected losses on customers on {item.Date:d MMMM yyyy}", new() { Name = "loss", Amount = item.Needed, CurrencyId = (await Currency(companyId)).Id }, actor);
            }
            FinanceCreditWork.Decided(item, decision, reason, actor);
            await db.SaveChangesAsync();
            return item.Id;
        });

    private async Task<Guid> Say(Guid companyId, FinanceEventType type, string key, DateOnly date, string words, FinanceEventAmount amount, Guid actor, FinanceParty party = null, string document = null, Guid? settles = null)
    {
        var fact = new FinanceEvent
        {
            Id = Guid.NewGuid(), CompanyId = companyId, Type = type, SourceKey = key, EffectKey = key, Date = date, CreatedById = actor, Description = words, Reference = document, PartyKey = party?.Key, PartyName = party?.Name, Amounts = [amount],
            Settles = settles is { } line ? [new() { EntryLineId = line, Amount = amount.Amount }] : [],
        };
        if (!await events.Record(fact)) throw new InvalidOperationException("The fact of this amount was not saved.");
        return fact.Id;
    }

    // ---- Write-offs ----

    public async Task<Result<Paginateable<List<FinanceWriteOffDto>>>> WriteOffs(Guid companyId, Guid? partyId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await FinanceLedgerPages.Of(db.FinanceWriteOffs.AsNoTracking().Include(item => item.Party).Include(item => item.Currency).Include(item => item.CreatedBy).Include(item => item.DecidedBy).Include(item => item.Event)
            .Where(item => item.CompanyId == companyId && (partyId == null || item.PartyId == partyId) && (status == null || item.Status == status)).OrderBy(item => item.Status).ThenByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        var ids = rows.Data.Select(item => item.Id).ToList();
        var back = await db.FinanceWriteOffRecoveries.Where(item => ids.Contains(item.WriteOffId) && item.Status == FinanceDecision.Approved).GroupBy(item => item.WriteOffId).Select(group => new { group.Key, Amount = group.Sum(item => item.Amount) }).ToDictionaryAsync(item => item.Key, item => item.Amount);
        var entries = await Entries(rows.Data.Select(item => item.EventId));
        return FinanceCreditWork.Page(rows, item => new FinanceWriteOffDto
        {
            PartyId = item.PartyId, Customer = item.Party.Name, Document = item.Document, Amount = item.Amount, Currency = FinanceCreditWork.Option(item.Currency), Date = item.Date, Reason = item.Reason, Recovered = back.GetValueOrDefault(item.Id),
            Entry = entries.GetValueOrDefault(item.EventId ?? Guid.Empty), WaitReason = Waits(item.Event),
        }.Signed(item));
    }

    public Task<Result<Guid>> AskWriteOff(Guid companyId, AskFinanceWriteOffRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceWriteOff, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return FinanceCreditWork.NoRequest;
            if (await db.FinanceWriteOffs.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var reason = request.Reason?.Trim();
            if ((FinanceLedgerService.ReasonRefused(true, reason) ?? FinanceCreditWork.Amount(request.Amount)) is { } refused) return refused;
            var item = await FinanceDisputes.Invoice(db, companyId, request.EntryLineId);
            if (item is null) return NoInvoice;
            if (TooMuch(item, request.Amount, request.Date) is { } wrong) return wrong;
            if (await db.FinanceWriteOffs.AnyAsync(other => other.EntryLineId == item.Id && (other.Status == FinanceDecision.AwaitingApproval || other.Status == FinanceDecision.Approved && other.Event.Status == FinanceEventStatus.Waiting)))
                return Error.Conflict("FinanceLedger.ChangeWaits", "Another write-off of this invoice is not finished. Decide it first.");
            var line = await db.FinanceEntryLines.AsNoTracking().Where(other => other.Id == item.Id).Select(other => new { other.Document, other.Entry.Number }).SingleAsync();
            var made = FinanceCreditWork.Asked(new FinanceWriteOff
            {
                RequestId = request.RequestId, PartyId = item.PartyId!.Value, EntryLineId = item.Id, Document = line.Document ?? $"Entry {line.Number}", Amount = request.Amount, CurrencyId = item.CurrencyId, Date = request.Date, Reason = reason,
            }, companyId, actor);
            db.FinanceWriteOffs.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    private static readonly Error NoInvoice = Error.NotFound("FinanceLedger.Item", "The invoice was not found, or nothing is open on it.");

    private static Error TooMuch(FinanceItemState item, decimal amount, DateOnly date) =>
        amount > item.CurrencyOpen ? Error.Conflict("FinanceLedger.WriteOffAmount", $"Only {FinanceCreditWork.Money(item.CurrencyOpen)} is open on this invoice.")
        : date < item.Earliest || date > FinanceCreditWork.Today ? Error.Validation("FinanceLedger.WriteOffDate", $"Choose a day from {item.Earliest:d MMMM yyyy} to today.") : null;

    public Task<Result<Guid>> DecideWriteOff(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceWriteOff : PermissionKeys.CanRejectFinanceWriteOff, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            var item = await db.FinanceWriteOffs.Include(other => other.Party).FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return Error.NotFound("FinanceLedger.WriteOff", "The write-off was not found.");
            if (FinancePaymentSetup.Undecidable(item.Status, item.CreatedById, decision, reason, actor) is { } refused) return refused;
            if (decision == FinanceDecision.Approved)
            {
                if (await FinanceDisputes.Invoice(db, companyId, item.EntryLineId) is not { } invoice) return NoInvoice;
                if (TooMuch(invoice, item.Amount, item.Date) is { } wrong) return wrong;
                item.EventId = await Say(companyId, FinanceEventType.CustomerWrittenOff, $"write-off:{item.Id}", item.Date, $"{item.Document} of {item.Party.Name} written off: {item.Reason}", new() { Name = "writtenOff", Amount = item.Amount, CurrencyId = item.CurrencyId }, actor, item.Party, item.Document, item.EntryLineId);
            }
            FinanceCreditWork.Decided(item, decision, reason, actor);
            await db.SaveChangesAsync();
            return item.Id;
        });

    // ---- Recoveries ----

    public async Task<Result<Paginateable<List<FinanceWriteOffRecoveryDto>>>> Recoveries(Guid companyId, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await FinanceLedgerPages.Of(db.FinanceWriteOffRecoveries.AsNoTracking().Include(item => item.WriteOff.Party).Include(item => item.WriteOff.Currency).Include(item => item.CreatedBy).Include(item => item.DecidedBy).Include(item => item.Event)
            .Where(item => item.CompanyId == companyId && (status == null || item.Status == status)).OrderBy(item => item.Status).ThenByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        var entries = await Entries(rows.Data.Select(item => item.EventId));
        return FinanceCreditWork.Page(rows, item => new FinanceWriteOffRecoveryDto
        {
            WriteOffId = item.WriteOffId, Customer = item.WriteOff.Party.Name, Document = item.WriteOff.Document, Amount = item.Amount, Currency = FinanceCreditWork.Option(item.WriteOff.Currency), Date = item.Date, Reason = item.Reason,
            Entry = entries.GetValueOrDefault(item.EventId ?? Guid.Empty), WaitReason = Waits(item.Event),
        }.Signed(item));
    }

    public Task<Result<Guid>> AskRecovery(Guid companyId, AskFinanceWriteOffRecoveryRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceWriteOffRecovery, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return FinanceCreditWork.NoRequest;
            if (await db.FinanceWriteOffRecoveries.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var reason = request.Reason?.Trim();
            if ((FinanceLedgerService.ReasonRefused(true, reason) ?? FinanceCreditWork.Amount(request.Amount)) is { } refused) return refused;
            var from = await db.FinanceWriteOffs.AsNoTracking().Where(item => item.Id == request.WriteOffId && item.CompanyId == companyId).Select(item => new { item.Amount, item.Date, item.Status, Posted = item.Event != null && item.Event.Status == FinanceEventStatus.Posted }).FirstOrDefaultAsync();
            if (from is null) return Error.NotFound("FinanceLedger.WriteOff", "The write-off was not found.");
            if (from.Status != FinanceDecision.Approved || !from.Posted) return Error.Conflict("FinanceLedger.WriteOff", "Only a write-off that is posted can come back.");
            if (request.Date < from.Date || request.Date > FinanceCreditWork.Today) return Error.Validation("FinanceLedger.RecoveryDate", $"Choose a day from {from.Date:d MMMM yyyy} to today.");
            var left = from.Amount - await db.FinanceWriteOffRecoveries.Where(item => item.WriteOffId == request.WriteOffId && item.Status != FinanceDecision.Rejected).SumAsync(item => item.Amount);
            if (request.Amount > left) return Error.Validation("FinanceLedger.RecoveryAmount", $"Only {FinanceCreditWork.Money(left)} of this write-off can still come back.");
            var made = FinanceCreditWork.Asked(new FinanceWriteOffRecovery { RequestId = request.RequestId, WriteOffId = request.WriteOffId, Amount = request.Amount, Date = request.Date, Reason = reason }, companyId, actor);
            db.FinanceWriteOffRecoveries.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    public Task<Result<Guid>> DecideRecovery(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceWriteOffRecovery : PermissionKeys.CanRejectFinanceWriteOffRecovery, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            var item = await db.FinanceWriteOffRecoveries.Include(other => other.WriteOff.Party).FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return Error.NotFound("FinanceLedger.Recovery", "The recovery was not found.");
            if (FinancePaymentSetup.Undecidable(item.Status, item.CreatedById, decision, reason, actor) is { } refused) return refused;
            if (decision == FinanceDecision.Approved)
                item.EventId = await Say(companyId, FinanceEventType.WriteOffRecovered, $"write-off-back:{item.Id}", item.Date, $"{item.WriteOff.Document} of {item.WriteOff.Party.Name} is paid after all: {item.Reason}", new() { Name = "recovered", Amount = item.Amount, CurrencyId = item.WriteOff.CurrencyId }, actor, item.WriteOff.Party, item.WriteOff.Document);
            FinanceCreditWork.Decided(item, decision, reason, actor);
            await db.SaveChangesAsync();
            return item.Id;
        });

    /// <summary>The fact says what the allowance should be. What is posted is the change from what it holds.</summary>
    internal static async Task<Result<List<FinanceEventAmount>>> Change(ApplicationDbContext db, FinanceCompany company, FinanceEvent fact)
    {
        if (fact.Amounts.Count != 1 || fact.Amounts[0].CurrencyId != company.LedgerCurrencyId) return Error.Conflict("FinanceLedger.ExpectedLoss", "Expected losses are one amount in the ledger currency.");
        var change = fact.Amounts[0].Amount - await Held(db, company.Id, fact.Date);
        if (change == 0) return Error.Conflict("FinanceLedger.ExpectedLoss", "The allowance already holds this amount, so there is nothing to post. Set this fact aside.");
        return new List<FinanceEventAmount> { new FinanceCostedAmount { Name = fact.Amounts[0].Name, CurrencyId = company.LedgerCurrencyId, Amount = change, Ledger = change } };
    }
}

/// <summary>Asks for the expected losses of each month in which customers owe money.</summary>
internal sealed class ExpectedLossesSet(ApplicationDbContext db, FinanceLedgerService ledger) : IFinanceCloseCheck
{
    public string Key => "expected-losses"; public string Name => "Expected losses on customers are set"; public int Order => 135; public string Page => "credit-losses";

    public async Task<FinanceCloseFinding> Look(FinanceCloseMonth month)
    {
        var (company, date) = (month.Company, month.Period.EndDate);
        var rates = await FinanceCreditSetup.Rates(db, company.Id, date);
        var rows = await FinanceLosses.Rows(db, ledger, company, date, rates);
        if (rows.IsFailure) return FinanceCloseFinding.ToSign($"Expected losses cannot be worked out: {rows.Error.Description}");
        var held = await FinanceLosses.Held(db, company.Id, date);
        if (rows.Value.Count == 0 && held == 0) return FinanceCloseFinding.Ready("No customer owes anything on the last day of the month.");
        var seen = $"{rows.Value.Sum(FinanceLosses.Owed)}:{held}";
        if (await db.FinanceLossRuns.AsNoTracking().Include(item => item.Event).Where(item => item.CompanyId == company.Id && item.Date == date && item.Status != FinanceDecision.Rejected).OrderByDescending(item => item.CreatedAt).FirstOrDefaultAsync() is not { } run)
            return FinanceCloseFinding.ToSign(rates is null ? "Customers owe money, and there are no approved loss rates." : "Customers owe money, and the expected losses of this month are not prepared.", seen);
        if (run.Status == FinanceDecision.AwaitingApproval) return FinanceCloseFinding.ToSign("The expected losses of this month wait for approval.", seen);
        if (held != run.Needed) return FinanceCloseFinding.ToSign($"The allowance holds {FinanceCloseChecks.Money(held)}, and {FinanceCloseChecks.Money(run.Needed)} was approved. Post what waits, or prepare the losses again.", seen);
        // An invoice or a payment entered after the approval changes what customers owe.
        return rows.Value.Sum(FinanceLosses.Owed) != run.Rows.Sum(FinanceLosses.Owed) ? FinanceCloseFinding.ToSign("What customers owe changed after the expected losses were approved. Prepare them again, or say why they are still right.", seen)
            : FinanceCloseFinding.Ready($"The allowance holds the approved {FinanceCloseChecks.Money(held)}.");
    }
}
