using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Saves facts for finance, posts them by the approved rules, and lists the ones that wait. See docs/finance-ledger.md.</summary>
public sealed class FinanceEvents(ApplicationDbContext db, FinanceLedgerService ledger, IOptions<FinanceLedgerOptions> options, ILogger<FinanceEvents> logger)
{
    private const string TryAgain = "ORYX could not post this yet and will try again.";
    private static readonly Error NoFact = Error.NotFound("FinanceLedger.Fact", "The fact was not found.");
    private static readonly int[] RetryMinutes = [5, 10, 20, 40, 60];

    /// <summary>
    /// Saves a fact in the caller's transaction, so the fact and the work it describes are kept or lost together. A fact
    /// already saved for the same source action is left alone. It checks no account, rate or rule: that comes at posting.
    /// </summary>
    /// <returns>False when the source action already has its fact, or the ledger is switched off and nothing is kept.</returns>
    public async Task<bool> Record(FinanceEvent fact)
    {
        if (!options.Value.Enabled) return false;
        if (fact.Id == Guid.Empty) fact.Id = Guid.NewGuid();
        if (fact.CreatedAt == default) fact.CreatedAt = DateTime.UtcNow;
        if (fact.NextAttemptAt == default) fact.NextAttemptAt = fact.CreatedAt;
        if (!db.Database.IsRelational())
        {
            if (await db.FinanceEvents.AnyAsync(item => item.CompanyId == fact.CompanyId && item.SourceKey == fact.SourceKey)) return false;
            db.FinanceEvents.Add(fact); await db.SaveChangesAsync(); return true;
        }
        var amounts = System.Text.Json.JsonSerializer.Serialize(fact.Amounts, System.Text.Json.JsonSerializerOptions.Web);
        var stock = fact.Stock is null ? null : System.Text.Json.JsonSerializer.Serialize(fact.Stock, System.Text.Json.JsonSerializerOptions.Web);
        var taxes = System.Text.Json.JsonSerializer.Serialize(fact.Taxes, System.Text.Json.JsonSerializerOptions.Web);
        var settles = System.Text.Json.JsonSerializer.Serialize(fact.Settles, System.Text.Json.JsonSerializerOptions.Web);
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "FinanceEvents" ("Id", "CompanyId", "Type", "SourceKey", "EffectKey", "Date", "Reference", "Description", "Amounts", "PartyKey", "PartyName", "DueDate", "Settles", "Stock", "Taxes", "BankAccountId", "Status", "Attempts", "NextAttemptAt", "CreatedAt", "CreatedById")
            VALUES ({fact.Id}, {fact.CompanyId}, {(int)fact.Type}, {fact.SourceKey}, {fact.EffectKey}, {fact.Date}, {fact.Reference}, {fact.Description}, {amounts}::jsonb, {fact.PartyKey}, {fact.PartyName}, {fact.DueDate}, {settles}::jsonb, {stock}::jsonb, {taxes}::jsonb, {fact.BankAccountId}, 0, 0, {fact.NextAttemptAt}, {fact.CreatedAt}, {fact.CreatedById})
            ON CONFLICT ("CompanyId", "SourceKey") DO NOTHING
            """) == 1;
    }

    /// <summary>Posts the next fact that is due, or notes why it must wait. False when nothing is due.</summary>
    public async Task<bool> PostNext(DateTime now)
    {
        var due = await db.FinanceEvents.AsNoTracking().Where(item => item.Status == FinanceEventStatus.Waiting && item.NextAttemptAt <= now)
            .OrderBy(item => item.NextAttemptAt).ThenBy(item => item.Date).ThenBy(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.CompanyId }).FirstOrDefaultAsync();
        if (due is null) return false;
        string reason;
        try
        {
            var posted = await FinanceLedgerWork.Locked<bool>(db, due.CompanyId, () => Post(due.CompanyId, due.Id));
            if (posted.IsSuccess) return true;
            reason = posted.Errors[0].Description;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // One fact that cannot be posted must not hold up the others.
            logger.LogError(error, "Finance fact {Fact} could not be posted", due.Id);
            db.ChangeTracker.Clear();
            reason = TryAgain;
        }
        await FinanceLedgerWork.Locked<bool>(db, due.CompanyId, async () =>
        {
            var fact = await db.FinanceEvents.SingleOrDefaultAsync(item => item.Id == due.Id);
            if (fact is not { Status: FinanceEventStatus.Waiting }) return true;
            fact.NextAttemptAt = now.AddMinutes(RetryMinutes[Math.Min(fact.Attempts, RetryMinutes.Length - 1)]);
            fact.Attempts++; fact.WaitReason = reason.Length > 1000 ? reason[..1000] : reason;
            await db.SaveChangesAsync();
            return true;
        });
        db.ChangeTracker.Clear();
        return true;
    }

    /// <summary>Posts one fact. The caller holds the company's lock.</summary>
    /// <param name="withMoves">The caller saves what the fact did to assets or leases with the entry.</param>
    /// <param name="valued">The amounts of the fact, some with the ledger value a loan or credit is recorded at.</param>
    internal async Task<Result<bool>> Post(Guid companyId, Guid id, bool withMoves = false, IEnumerable<FinanceEventAmount> valued = null)
    {
        var fact = await db.FinanceEvents.SingleOrDefaultAsync(item => item.Id == id);
        // Another worker may have posted it, or a reset removed it, while this one waited for the lock.
        if (fact is not { Status: FinanceEventStatus.Waiting }) return true;
        var what = FinanceEventTypes.Words(fact.Type);
        if (FinanceAssetLedger.Owns(fact.Type) && !withMoves) return Error.Conflict("FinanceLedger.Assets", "Assets and leases are posted from their own pages, so that the register always explains the ledger. Set this fact aside.");
        var twin = await db.FinanceEvents.Where(item => item.CompanyId == companyId && item.EffectKey == fact.EffectKey && item.Status == FinanceEventStatus.Posted)
            .Select(item => new { item.Reference, item.Description }).FirstOrDefaultAsync();
        if (twin is not null) return Error.Conflict("FinanceLedger.Effect", $"This was already posted from {twin.Reference ?? twin.Description}. Set this one aside if it is the same thing.");
        var rule = await db.FinancePostingRules.AsNoTracking()
            .Where(item => item.CompanyId == companyId && item.Type == fact.Type && item.Status == FinanceDecision.Approved && item.FromDate <= fact.Date)
            .OrderByDescending(item => item.FromDate).ThenByDescending(item => item.Version).FirstOrDefaultAsync();
        if (rule is null) return Error.Conflict("FinanceLedger.Rule", $"There is no approved posting rule for {what} on {fact.Date:d MMMM yyyy}.");
        var amounts = (valued ?? fact.Amounts).Where(item => item.Amount != 0).Select(item => item.Recorded is not { } recorded ? item
            : new FinanceCostedAmount { Name = item.Name, CurrencyId = item.CurrencyId, Amount = item.Amount, Ledger = recorded, RateId = item.RecordedRateId }).ToList();
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        List<FinanceStockMove> moves = [];
        // A supplier's bill names the batches it is for, so that they can be traced. Their cost came with the receipt.
        if (fact.Stock is not null && fact.Type != FinanceEventType.SupplierInvoiced)
        {
            var costed = await Costed(company, fact, rule, amounts);
            if (costed.IsFailure) return costed.Error;
            (amounts, moves) = costed.Value;
        }
        FinanceExpensePlan expense = null;
        if (FinanceExpensePosting.Handles(fact.Type))
        {
            var planned = await new FinanceExpensePosting(db, ledger, company).Plan(fact);
            if (planned.IsFailure) return planned.Error;
            if (planned.Value.Amounts.Count > 0) (expense, amounts) = (planned.Value, planned.Value.Amounts);
        }
        else if (FinancePayrollPosting.Handles(fact.Type))
        {
            var worth = await new FinancePayrollPosting(db, ledger).Amounts(company, fact, amounts);
            if (worth.IsFailure) return worth.Error;
            amounts = worth.Value;
        }
        else if (fact.Type == FinanceEventType.ExpectedLossSet)
        {
            var change = await FinanceLosses.Change(db, company, fact);
            if (change.IsFailure) return change.Error;
            amounts = change.Value;
        }
        if (amounts.FirstOrDefault(item => rule.Lines.All(line => line.Amount != item.Name)) is { } unused)
            return Error.Conflict("FinanceLedger.Rule", $"The posting rule for {what} does not say what to do with the amount \"{FinanceEventTypes.Words(unused.Name)}\".");

        var settledGiven = amounts.Any(item => item.Name == FinanceEventTypes.Settled);
        if (FinanceEventTypes.Money(fact.Type) is { } money && amounts.All(item => item.Name != FinanceEventTypes.Settled))
            amounts.AddRange(amounts.Where(item => item.Name == money).Select(item => new FinanceEventAmount { Name = FinanceEventTypes.Settled, Amount = item.Amount, CurrencyId = item.CurrencyId, CostCentreId = item.CostCentreId }).ToList());
        else if (fact.Settles.Count > 0 && FinanceEventTypes.Money(fact.Type) is not null)
            return Error.Conflict("FinanceLedger.Settles", "This payment names the documents it is for, so ORYX works out what it settles. It cannot also carry a settled amount.");

        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.Role != null).ToDictionaryAsync(item => item.Role!.Value);
        // The money of a named bank account is on its own ledger account.
        if (fact.BankAccountId is { } bank) accounts[FinanceAccountRole.Bank] = await db.FinanceBankAccounts.AsNoTracking().Where(item => item.Id == bank).Select(item => item.LedgerAccount).SingleAsync();
        var chosen = await Chosen(companyId, amounts);
        var found = await Named(companyId, fact);
        if (found.IsFailure) return found.Error;
        var named = found.Value;
        if (fact.Type == FinanceEventType.PayrollDebtPaid)
        {
            // One payroll makes debts to several; this payment is for one of them.
            var paid = FinancePayrollPosting.OfOneBody(named, await db.FinanceParties.Where(item => item.CompanyId == companyId && item.Key == fact.PartyKey).Select(item => (Guid?)item.Id).FirstOrDefaultAsync(), amounts);
            if (paid.IsFailure) return paid.Error;
            named = paid.Value;
        }
        var who = await Party(companyId, fact, named.SelectMany(item => item.Items).FirstOrDefault()?.PartyId);
        var asked = await Taxed(company, fact, rule, who, accounts);
        if (asked.IsFailure) return asked.Error;
        var (taxes, open) = (asked.Value.Select(item => item.Tax).ToList(), asked.Value.Where(item => item.Tax.Posted > 0).ToList());
        // A payment that says what it settles counts the tax kept back in that amount already.
        if (settledGiven) open.RemoveAll(item => item.Line.Amount == FinanceEventTypes.Settled);
        var lines = new List<CreateFinanceEntryLineRequest>();
        foreach (var line in rule.Lines)
            foreach (var amount in amounts.Where(item => item.Name == line.Amount))
            {
                // A line for the account a document names takes that one. For other facts a chosen account stands in for the one of the use.
                var account = line.Role == FinanceAccountRole.NamedAccount ? chosen.GetValueOrDefault(amount.AccountId ?? Guid.Empty)
                    : amount.AccountId is { } other && rule.Lines.All(item => item.Role != FinanceAccountRole.NamedAccount || item.Amount != amount.Name)
                        ? await db.FinanceAccounts.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == companyId && item.Id == other) : accounts.GetValueOrDefault(line.Role);
                if (account is null) return NoAccount(line.Role);
                var (from, partyId) = (lines.Count, amount.PartyKey is null ? who : await Party(companyId, new() { PartyKey = amount.PartyKey, PartyName = amount.PartyName, CreatedById = fact.CreatedById }, null));
                var holds = account.Control is not null;
                var left = amount.Amount;
                if (holds && named.Count > 0)
                {
                    // Tax on the document is part of what it takes from the documents it names.
                    var joined = amount is FinanceCostedAmount ? [] : open.Where(item => item.Line == line).ToList();
                    if (joined.Any(item => item.Tax.Ask.CurrencyId != amount.CurrencyId)) return Error.Conflict("FinanceLedger.TaxCurrency", "The tax must be in the same currency as the amount it goes with.");
                    open.RemoveAll(joined.Contains);
                    var settled = Settle(named, account.Id, line.Side, new() { Name = amount.Name, CurrencyId = amount.CurrencyId, Amount = amount.Amount + joined.Sum(item => item.Tax.Posted) }, company.LedgerDecimals);
                    if (settled.IsFailure) return settled.Error;
                    lines.AddRange(settled.Value.Lines);
                    left = settled.Value.Left;
                }
                if (amount is FinanceCostedAmount known)
                    // What takes cost away from a place goes on the other side of the rule.
                    lines.Add(new FinanceSettledLine
                    {
                        AccountId = account.Id, Side = known.Amount > 0 ? line.Side : line.Side == FinanceSide.Debit ? FinanceSide.Credit : FinanceSide.Debit,
                        CurrencyId = known.CurrencyId, Amount = Math.Abs(known.Amount), Ledger = Math.Abs(known.Ledger), RateId = known.RateId, Note = known.Note, CostCentreId = holds ? null : known.CostCentreId,
                    });
                else if (left > 0) lines.Add(new() { AccountId = account.Id, Side = line.Side, CurrencyId = amount.CurrencyId, Amount = left, Note = amount.Note, CostCentreId = holds ? null : amount.CostCentreId });
                foreach (var item in lines.Skip(from).Where(_ => holds)) (item.PartyId, item.Document, item.DueDate) = (partyId, fact.Reference, amount.DueDate ?? fact.DueDate);
            }
        foreach (var (tax, line) in open)
            foreach (var part in tax.Parts.Where(tax.Posts))
            {
                var account = accounts[line.Role];
                var holds = account.Control is not null;
                // The other side repeats each part, so both are rounded alike. They become one open item with the rest of the document.
                lines.Add(new() { AccountId = account.Id, Side = tax.OtherSide, CurrencyId = tax.Ask.CurrencyId, Amount = part.Amount, PartyId = holds ? who : null, Document = holds ? fact.Reference : null, DueDate = holds ? fact.DueDate : null });
            }
        var taxLines = FinanceTaxes.Lines(taxes, accounts);
        lines.AddRange(taxLines.Select(item => item.Line));
        if (named.SelectMany(item => item.Items).Any(item => item.PartyId != who))
            return Error.Conflict("FinanceLedger.Settles", "A document it names belongs to another customer or supplier.");
        Guid? difference = null;
        if (rule.DifferenceRole is { } role)
        {
            if (!accounts.TryGetValue(role, out var account)) return NoAccount(role);
            difference = account.Id;
        }
        var composed = await ledger.Compose(companyId, fact.Id, fact.Date, fact.Description, lines, fact.CreatedById, difference);
        if (composed.IsFailure) return composed.Error;
        var entry = composed.Value;
        (entry.EventId, entry.RuleId) = (fact.Id, rule.Id);
        var settles = lines.Select((line, index) => (Line: line as FinanceSettledLine, Written: entry.Lines[index])).Where(item => item.Line?.Item is not null).ToList();
        var details = await new FinanceTaxes(db, ledger).Details(company, entry, taxes, taxLines.Select(item => (entry.Lines[lines.IndexOf(item.Line)], item.Part)).ToList(), who, fact.Reference, fact.CreatedById);
        if (details.IsFailure) return details.Error;
        OneItemEach(entry, settles.Select(item => item.Written).Concat(entry.Lines.Skip(lines.Count)).ToHashSet(), accounts.Values.Where(item => item.Control is not null).Select(item => item.Id).ToHashSet());
        if (moves.Count > 0 && await FinanceStockLedger.Refused(db, company, entry, moves) is { } misfit) return misfit;
        if (await FinanceTaxes.Filed(db, entry, details.Value) is { } filed) return filed;
        if (expense is not null && await FinanceExpensePosting.Refused(db, entry, expense.Moves) is { } wrong) return wrong;
        db.FinanceEntries.Add(entry);
        db.FinanceTaxLines.AddRange(details.Value);
        // The database accepts a new entry only as waiting, then checks everything when it becomes posted.
        await db.SaveChangesAsync();
        var counter = await db.FinanceCompanies.SingleAsync(item => item.Id == companyId);
        (entry.Number, entry.Status, entry.DecidedAt) = (++counter.LastEntryNumber, FinanceEntryStatus.Posted, DateTime.UtcNow);
        await db.SaveChangesAsync();
        (fact.Status, fact.WaitReason) = (FinanceEventStatus.Posted, null);
        await db.SaveChangesAsync();
        await FinanceStockLedger.Save(db, entry, moves);
        await FinanceExpensePosting.Save(db, entry, fact, expense);
        foreach (var (line, written) in settles)
        {
            var took = written.Debit - written.Credit;
            var currency = took > 0 ? line.Amount : -line.Amount;
            var match = new FinanceMatch
            {
                CompanyId = companyId, EventId = fact.Id, CreatedById = fact.CreatedById, Date = line.Item.Earliest > entry.Date ? line.Item.Earliest : entry.Date,
            };
            if (await FinanceMatching.Save(db, match, [new(written.Id, took, currency), new(line.Item.Id, -took, -currency)]) is { } refused) return refused;
        }
        return true;
    }

    /// <summary>Works out what the goods of a fact are worth. The fact gives at most one amount: the bill, the receipt or the sale.</summary>
    private async Task<Result<(List<FinanceEventAmount>, List<FinanceStockMove>)>> Costed(FinanceCompany company, FinanceEvent fact, FinancePostingRule rule, List<FinanceEventAmount> given)
    {
        if (given.Count > 1 || given.Any(item => item.Name != (fact.Type is FinanceEventType.GoodsDelivered or FinanceEventType.GroupGoodsSold ? "sales" : "value")))
            return Error.Conflict("FinanceLedger.Stock", "This fact names its goods, so ORYX works out their cost. It cannot also carry amounts of cost.");
        FinanceCostedAmount total = null;
        if (given.SingleOrDefault() is { } amount)
        {
            var rate = await ledger.RateOn(company, amount.CurrencyId, fact.Date);
            if (rate.IsFailure) return rate.Error;
            total = new()
            {
                Name = amount.Name, CurrencyId = amount.CurrencyId, Amount = amount.Amount, RateId = rate.Value.Rate?.Id,
                Ledger = FinanceLedgerService.InLedger(amount.Amount, amount.CurrencyId, rate.Value.Rate, company.LedgerDecimals),
            };
        }
        var costed = await new FinanceStockCosting(db, company).Cost(fact, rule, total);
        return costed.IsFailure ? costed.Error : (costed.Value.Amounts, costed.Value.Moves);
    }

    /// <summary>Who takes the other side of a tax, in the order they are looked for in the rule.</summary>
    private static readonly FinanceAccountRole[] OtherSides =
        [FinanceAccountRole.Suppliers, FinanceAccountRole.Customers, FinanceAccountRole.OtherCreditors, FinanceAccountRole.SupplierClaims, FinanceAccountRole.TaxDue, FinanceAccountRole.Bank];

    /// <summary>Works out the taxes a fact asks for, and finds the line of the rule that takes their other side.</summary>
    private async Task<Result<List<(FinanceTaxWorked Tax, FinancePostingRuleLine Line)>>> Taxed(FinanceCompany company, FinanceEvent fact, FinancePostingRule rule, Guid? who, Dictionary<FinanceAccountRole, FinanceAccount> accounts)
    {
        var taxed = new List<(FinanceTaxWorked, FinancePostingRuleLine)>();
        foreach (var ask in fact.Taxes ?? [])
        {
            var work = await new FinanceTaxes(db, ledger).Work(company, ask, fact.Date, who);
            if (work.IsFailure) return work.Error;
            var tax = work.Value;
            var line = rule.Lines.Where(item => item.Side == tax.OtherSide && OtherSides.Contains(item.Role)).MinBy(item => Array.IndexOf(OtherSides, item.Role));
            if (tax.Posted > 0 && line is null) return Error.Conflict("FinanceLedger.Rule", $"The posting rule for {FinanceEventTypes.Words(fact.Type)} has no line that can take the other side of {tax.Code.Code}.");
            if (tax.Posted > 0 && !accounts.ContainsKey(line.Role)) return NoAccount(line.Role);
            if (FinanceTaxes.Missing([tax], accounts) is { } missing) return NoAccount(missing);
            taxed.Add((tax, line));
        }
        return taxed;
    }

    /// <summary>The open items a fact names, or why it must wait for one.</summary>
    private async Task<Result<List<(FinanceEventSettles Wanted, List<FinanceItemState> Items)>>> Named(Guid companyId, FinanceEvent fact)
    {
        var named = new List<(FinanceEventSettles, List<FinanceItemState>)>();
        foreach (var wanted in fact.Settles)
        {
            if (wanted.Amount <= 0) return Error.Conflict("FinanceLedger.Settles", "An amount it settles must be above zero.");
            if (wanted.EntryLineId is { } line)
            {
                var item = await FinanceMatching.Items(db, companyId, [line]);
                if (item.Count == 0) return Error.Conflict("FinanceLedger.Settles", "It is for an open item that does not exist.");
                named.Add((wanted, item));
                continue;
            }
            var source = await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == companyId && item.SourceKey == wanted.SourceKey)
                .Select(item => new { item.EffectKey, item.Reference }).FirstOrDefaultAsync();
            var items = source is null ? [] : await FinanceMatching.States(db, companyId, lines => lines.Where(line => line.Entry.Event.CompanyId == companyId && line.Entry.Event.EffectKey == source.EffectKey));
            if (items.Count == 0) return Error.Conflict("FinanceLedger.Settles", $"It is for {source?.Reference ?? wanted.SourceKey}, which is not posted yet.");
            // A claim can hold costs in several currencies, each an open item of its own. A payment is for the part in its currency, if there is one.
            var paid = fact.Amounts.Where(item => item.Amount != 0).Select(item => item.CurrencyId).ToHashSet();
            if (items.Select(item => item.EntryId).Distinct().Count() == 1 && items.GroupBy(item => item.AccountId).Any(group => group.Select(item => item.CurrencyId).Distinct().Count() > 1) && items.Any(item => paid.Contains(item.CurrencyId)))
                items = items.Where(item => paid.Contains(item.CurrencyId)).ToList();
            named.Add((wanted, items));
        }
        return named;
    }

    /// <summary>
    /// Shares an amount over the documents it is for, each at the ledger amount it was recorded at. What they do not take is
    /// left, and goes on the account as money not matched yet: a real payment is never held back because less was open.
    /// </summary>
    private static Result<(List<FinanceSettledLine> Lines, decimal Left)> Settle(List<(FinanceEventSettles Wanted, List<FinanceItemState> Items)> named, Guid account, FinanceSide side,
        FinanceEventAmount amount, int decimals)
    {
        var lines = new List<FinanceSettledLine>();
        var left = amount.Amount;
        var items = named.SelectMany(item => item.Items.Select(state => (item.Wanted, State: state))).DistinctBy(item => item.State.Id)
            .Where(item => item.State.AccountId == account && item.State.Signed > 0 == (side == FinanceSide.Credit)).ToList();
        var other = items.Any(item => item.State.CurrencyId != amount.CurrencyId);
        if (other && items.Any(item => item.State.CurrencyId == amount.CurrencyId))
            return Error.Conflict("FinanceLedger.Settles", "It is for documents in different currencies. Each currency needs its own payment.");
        foreach (var (wanted, state) in items)
        {
            if (!other && wanted.Amount > left) return Error.Conflict("FinanceLedger.Settles", "The documents it names add up to more than the payment.");
            // In another currency only the source knows how much of the document was paid, so a wrong amount cannot be put down to the rate.
            if (other && wanted.Amount > state.CurrencyOpen) return Error.Conflict("FinanceLedger.Settles", "It settles more of a document in another currency than is open.");
            var take = Math.Min(wanted.Amount ?? state.CurrencyOpen, state.CurrencyOpen);
            if (!other) take = Math.Min(take, left);
            if (take <= 0) continue;
            lines.Add(new() { AccountId = account, Side = side, CurrencyId = state.CurrencyId, Amount = take, RateId = state.RateId, Item = state, Ledger = Math.Abs(state.Part(take, decimals)) });
            if (!other) left -= take;
        }
        return (lines, other && lines.Count > 0 ? 0 : left);
    }

    /// <summary>The customer or supplier a fact is about. A name finance has not met before is added, so no one must set it up first.</summary>
    private async Task<Guid?> Party(Guid companyId, FinanceEvent fact, Guid? ofDocument)
    {
        if (string.IsNullOrWhiteSpace(fact.PartyKey)) return ofDocument;
        var known = await db.FinanceParties.FirstOrDefaultAsync(item => item.CompanyId == companyId && item.Key == fact.PartyKey);
        if (known is not null) return known.Id;
        var party = new FinanceParty
        {
            Id = Guid.NewGuid(), CompanyId = companyId, Key = fact.PartyKey, Name = string.IsNullOrWhiteSpace(fact.PartyName) ? fact.PartyKey : fact.PartyName.Trim(),
            CreatedAt = DateTime.UtcNow, CreatedById = fact.CreatedById,
        };
        db.FinanceParties.Add(party);
        await db.SaveChangesAsync();
        return party.Id;
    }

    /// <summary>One document is one open item, however many cost lines a rule splits it into. The ledger amounts are added, not converted again.</summary>
    internal static void OneItemEach(FinanceEntry entry, HashSet<FinanceEntryLine> keep, HashSet<Guid> holding)
    {
        foreach (var same in entry.Lines.Where(line => holding.Contains(line.AccountId) && !keep.Contains(line)).GroupBy(line => (line.AccountId, line.PartyId, line.CurrencyId, line.Debit > 0)).Where(group => group.Count() > 1).ToList())
        {
            var first = same.First();
            (first.Debit, first.Credit, first.CurrencyAmount) = (same.Sum(line => line.Debit), same.Sum(line => line.Credit), same.Sum(line => line.CurrencyAmount));
            entry.Lines.RemoveAll(line => line != first && same.Contains(line));
        }
        for (var i = 0; i < entry.Lines.Count; i++) entry.Lines[i].Order = i + 1;
    }

    /// <summary>The accounts the document names itself. One that is closed, or that holds balances with a register of their own, cannot be used.</summary>
    private async Task<Dictionary<Guid, FinanceAccount>> Chosen(Guid companyId, List<FinanceEventAmount> amounts)
    {
        var wanted = amounts.Select(item => item.AccountId).OfType<Guid>().Distinct().ToList();
        return wanted.Count == 0 ? [] : await db.FinanceAccounts.AsNoTracking().Where(FinanceExpenseSetup.CanBeNamed(companyId)).Where(item => wanted.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
    }

    private static Error NoAccount(FinanceAccountRole role) => role == FinanceAccountRole.NamedAccount
        ? Error.Conflict("FinanceLedger.Role", "The account this document names is closed or has a use of its own. Reverse the change to the account, or set this fact aside and enter the document again.")
        : Error.Conflict("FinanceLedger.Role", $"No open account is set for {FinanceEventTypes.Words(role)}.");

    /// <summary>Something a waiting fact may need has changed, so try them all again now. The caller holds the company's lock.</summary>
    internal static async Task TryWaitingNow(ApplicationDbContext db, Guid companyId)
    {
        var now = DateTime.UtcNow;
        var waiting = db.FinanceEvents.Where(item => item.CompanyId == companyId && item.Status == FinanceEventStatus.Waiting && item.NextAttemptAt > now);
        if (db.Database.IsRelational()) { await waiting.ExecuteUpdateAsync(set => set.SetProperty(item => item.NextAttemptAt, now)); return; }
        foreach (var fact in await waiting.ToListAsync()) fact.NextAttemptAt = now;
        await db.SaveChangesAsync();
    }

    public async Task<Result<Paginateable<List<FinanceEventDto>>>> List(Guid companyId, FinanceEventStatus? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var facts = db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == companyId && (status == null || item.Status == status));
        return await FinanceLedgerPages.Of(facts.OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceEventDto
        {
            Id = item.Id, Type = item.Type, Date = item.Date, Reference = item.Reference, Description = item.Description, Status = item.Status, Attempts = item.Attempts,
            NextAttemptAt = item.NextAttemptAt, WaitReason = item.WaitReason, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
            DismissedBy = item.DismissedBy == null ? null : item.DismissedBy.FirstName + " " + item.DismissedBy.LastName, DismissReason = item.DismissReason,
            Entry = db.FinanceEntries.Where(entry => entry.EventId == item.Id).Select(entry => new FinanceEntryLinkDto { Id = entry.Id, Number = entry.Number, Status = entry.Status }).FirstOrDefault(),
        }), page, pageSize);
    }

    /// <summary>Tries a waiting fact again now, or brings back one that was set aside by mistake.</summary>
    public Task<Result<Guid>> Retry(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRetryFinanceWaitingEvent, actor, companyId, async () =>
        {
            var fact = await db.FinanceEvents.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (fact is null) return NoFact;
            if (fact.Status == FinanceEventStatus.Posted) return Error.Conflict("FinanceLedger.FactPosted", "This fact is already posted.");
            (fact.Status, fact.NextAttemptAt) = (FinanceEventStatus.Waiting, DateTime.UtcNow);
            await db.SaveChangesAsync();
            return fact.Id;
        });

    /// <summary>Sets a fact aside with a reason. It stays on record and can be brought back.</summary>
    public Task<Result<Guid>> Dismiss(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanDismissFinanceWaitingEvent, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var fact = await db.FinanceEvents.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (fact is null) return NoFact;
            if (fact.Status != FinanceEventStatus.Waiting) return Error.Conflict("FinanceLedger.FactDecided", "Only a waiting fact can be set aside.");
            (fact.Status, fact.DismissedAt, fact.DismissedById, fact.DismissReason) = (FinanceEventStatus.Dismissed, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return fact.Id;
        });
}
