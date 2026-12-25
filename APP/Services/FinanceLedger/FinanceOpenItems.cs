using System.Data;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// What customers owe and suppliers are owed, on any day, and the matching of payments with documents. An open item is a
/// posted entry line, not a copy of one, so the items and the ledger account cannot drift apart. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceOpenItems(ApplicationDbContext db, FinanceEvents events)
{
    private const string NoName = "Not named";
    private static readonly Error NoItem = Error.NotFound("FinanceLedger.Item", "The item was not found.");
    private static readonly Error NoRequest = Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");

    private static FinanceAccountRole?[] Uses(FinanceItemArea area) => area switch
    {
        FinanceItemArea.Customers => [FinanceAccountRole.Customers],
        FinanceItemArea.Claims => [FinanceAccountRole.SupplierClaims, FinanceAccountRole.SupplierRebateClaims],
        FinanceItemArea.StaffAdvances => [FinanceAccountRole.StaffAdvances],
        FinanceItemArea.StaffLoans => [FinanceAccountRole.StaffLoans],
        FinanceItemArea.Payroll => [FinanceAccountRole.NetPayOwed, FinanceAccountRole.StaffIncomeTax, FinanceAccountRole.SocialSecurity, FinanceAccountRole.SecondPension, FinanceAccountRole.ThirdPension, FinanceAccountRole.OtherPayDeductions],
        _ => [FinanceAccountRole.Suppliers, FinanceAccountRole.OtherCreditors, FinanceAccountRole.StaffClaims],
    };

    /// <summary>Areas where a document is something the company owes.</summary>
    private static bool Owes(FinanceItemArea area) => area is FinanceItemArea.Suppliers or FinanceItemArea.Payroll;

    public async Task<Result<FinanceAgeingDto>> Ageing(Guid companyId, FinanceItemArea area, DateOnly asOf, Guid actor)
    {
        // One snapshot for the items and the ledger, so an entry posted in between cannot make them disagree.
        await using var snapshot = db.Database.IsRelational() ? await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var uses = Uses(area);
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && uses.Contains(item.Control)).OrderBy(item => item.Number).ToListAsync();
        var items = await Lines(companyId, uses, asOf).Select(line => new
        {
            line.AccountId, line.PartyId, Name = line.Party == null ? null : line.Party.Name, line.DueDate, line.Entry.Date, line.Debit, line.Credit,
            Taken = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id && part.Match.Date <= asOf).Sum(part => part.Amount),
        }).Where(item => item.Debit - item.Credit != item.Taken).ToListAsync();
        var ledger = await db.FinanceEntryLines.AsNoTracking()
            .Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf && uses.Contains(line.Account.Control))
            .GroupBy(line => line.AccountId).Select(group => new { group.Key, Balance = group.Sum(line => line.Debit - line.Credit) }).ToDictionaryAsync(item => item.Key, item => item.Balance);

        var owed = Owes(area) ? -1 : 1;
        var open = items.Select(item => new
        {
            item.AccountId, item.PartyId, item.Name, Amount = owed * (item.Debit - item.Credit - item.Taken),
            Late = owed * (item.Debit - item.Credit) > 0 ? asOf.DayNumber - (item.DueDate ?? item.Date).DayNumber : (int?)null,
        }).ToList();
        FinanceAgeingAmountsDto Fill(FinanceAgeingAmountsDto row, IEnumerable<(int? Late, decimal Amount)> amounts)
        {
            foreach (var (late, amount) in amounts)
            {
                row.Total += amount;
                if (late is null) row.Unmatched += amount;
                else if (late <= 0) row.NotDue += amount;
                else if (late <= 30) row.Days1To30 += amount;
                else if (late <= 60) row.Days31To60 += amount;
                else if (late <= 90) row.Days61To90 += amount;
                else row.Over90 += amount;
            }
            return row;
        }
        var controls = accounts.Select(account => new FinanceAgeingControlDto
        {
            AccountId = account.Id, Number = account.Number, Name = account.Name,
            Items = open.Where(item => item.AccountId == account.Id).Sum(item => item.Amount), Ledger = owed * ledger.GetValueOrDefault(account.Id),
        }).ToList();
        return new FinanceAgeingDto
        {
            Area = area, AsOf = asOf, Controls = controls, Agrees = controls.All(item => item.Items == item.Ledger),
            Currency = await db.FinanceCompanies.Where(item => item.Id == companyId)
                .Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync(),
            Rows = open.GroupBy(item => (item.PartyId, item.Name)).OrderBy(group => group.Key.Name is null).ThenBy(group => group.Key.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group => (FinanceAgeingRowDto)Fill(new FinanceAgeingRowDto { PartyId = group.Key.PartyId, Name = group.Key.Name ?? NoName }, group.Select(item => (item.Late, item.Amount)))).ToList(),
            Total = Fill(new FinanceAgeingAmountsDto(), open.Select(item => (item.Late, item.Amount))),
        };
    }

    /// <param name="partyId">One customer or supplier, or empty for every one.</param>
    /// <param name="unnamed">Only the items that carry no name.</param>
    /// <param name="settledToo">Also the items that were fully matched on that day.</param>
    /// <param name="matchWith">Only what this item can be matched with: the other side, of the same name, on the same account.</param>
    public async Task<Result<Paginateable<List<FinanceOpenItemDto>>>> Items(Guid companyId, FinanceItemArea area, DateOnly asOf, Guid? partyId, bool unnamed, bool settledToo, int page, int pageSize, Guid actor, Guid? matchWith = null)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var documentIsDebit = !Owes(area);
        var lines = Lines(companyId, Uses(area), asOf).Where(line => (partyId == null || line.PartyId == partyId) && (!unnamed || line.PartyId == null));
        if (matchWith is not null)
        {
            var wanted = await Lines(companyId, Uses(area), DateOnly.MaxValue).Where(line => line.Id == matchWith).Select(line => new { line.AccountId, line.PartyId, IsDebit = line.Debit > 0 }).FirstOrDefaultAsync();
            if (wanted is null) return NoItem;
            lines = lines.Where(line => line.AccountId == wanted.AccountId && line.PartyId == wanted.PartyId && line.Debit > 0 != wanted.IsDebit);
        }
        var rows = lines.Select(line => new
        {
            Line = line, line.Entry.Number, line.Entry.Date, line.Entry.Reason,
            Taken = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id && part.Match.Date <= asOf).Sum(part => part.Amount),
            CurrencyTaken = db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id && part.Match.Date <= asOf).Sum(part => part.CurrencyAmount),
        });
        if (!settledToo) rows = rows.Where(item => item.Line.Debit - item.Line.Credit != item.Taken);
        var answer = await FinanceLedgerPages.Of(rows.OrderBy(item => item.Line.DueDate ?? item.Date).ThenBy(item => item.Number).ThenBy(item => item.Line.Order).Select(item => new FinanceOpenItemDto
        {
            Id = item.Line.Id, EntryId = item.Line.EntryId, EntryNumber = item.Number!.Value, AccountId = item.Line.AccountId, AccountName = item.Line.Account.Name,
            PartyId = item.Line.PartyId, Party = item.Line.Party == null ? null : item.Line.Party.Name, Date = item.Date, DueDate = item.Line.DueDate, Document = item.Line.Document,
            Description = item.Reason, Side = item.Line.Debit > 0 ? FinanceSide.Debit : FinanceSide.Credit, IsDocument = item.Line.Debit > 0 == documentIsDebit,
            Currency = new FinanceOptionDto { Id = item.Line.Currency.Id, Name = item.Line.Currency.Name, Symbol = item.Line.Currency.Symbol },
            CurrencyAmount = item.Line.CurrencyAmount, CurrencyOpen = item.CurrencyTaken, Amount = item.Line.Debit + item.Line.Credit, Open = item.Taken,
        }), page, pageSize);
        foreach (var item in answer.Data)
        {
            // The query brought back what was taken; here it becomes what is left.
            item.Open = item.Amount - Math.Abs(item.Open);
            item.CurrencyOpen = item.Open == 0 ? 0 : item.CurrencyAmount - Math.Abs(item.CurrencyOpen);
            item.DaysLate = item.IsDocument && item.Open > 0 ? Math.Max(0, asOf.DayNumber - (item.DueDate ?? item.Date).DayNumber) : 0;
        }
        return answer;
    }

    /// <summary>Everything that was matched with one item, oldest first. An item of another area is not found, as each has its own permission.</summary>
    public async Task<Result<List<FinanceItemMatchDto>>> Matches(Guid companyId, Guid id, bool receivable, Guid actor, bool payroll = false)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var uses = payroll ? [.. Uses(FinanceItemArea.Payroll), .. Uses(FinanceItemArea.StaffLoans)] : receivable ? Uses(FinanceItemArea.Customers) : [.. Uses(FinanceItemArea.Suppliers), .. Uses(FinanceItemArea.Claims), .. Uses(FinanceItemArea.StaffAdvances)];
        if (!await Lines(companyId, uses, DateOnly.MaxValue).AnyAsync(line => line.Id == id)) return NoItem;
        var made = await db.FinanceMatchLines.AsNoTracking().Where(part => part.EntryLineId == id).OrderBy(part => part.Match.Date).ThenBy(part => part.Match.CreatedAt).ThenBy(part => part.Id)
            .Select(part => new FinanceItemMatchDto
            {
                Id = part.MatchId, Date = part.Match.Date, CurrencyAmount = part.CurrencyAmount, Amount = part.Amount, IsUndo = part.Match.UndoesMatchId != null,
                IsUndone = db.FinanceMatches.Any(other => other.UndoesMatchId == part.MatchId), Automatic = part.Match.EventId != null || part.Match.ReversalId != null,
                CanUndo = part.Match.UndoesMatchId == null && part.Match.ReversalId == null, Reason = part.Match.Reason,
                CreatedBy = part.Match.CreatedBy.FirstName + " " + part.Match.CreatedBy.LastName, CreatedAt = part.Match.CreatedAt,
                With = part.Match.Lines.Where(other => other.EntryLineId != id).OrderBy(other => other.EntryLine.Entry.Number).Select(other => new FinanceMatchedItemDto
                {
                    EntryId = other.EntryLine.EntryId, EntryNumber = other.EntryLine.Entry.Number!.Value, Document = other.EntryLine.Document, Description = other.EntryLine.Entry.Reason,
                }).ToList(),
            }).ToListAsync();
        var signOf = await db.FinanceEntryLines.Where(line => line.Id == id).Select(line => line.Debit > 0).SingleAsync() ? 1 : -1;
        foreach (var item in made) (item.Amount, item.CurrencyAmount, item.CanUndo) = (signOf * item.Amount, signOf * item.CurrencyAmount, item.CanUndo && !item.IsUndone);
        return made;
    }

    public async Task<Result<FinanceMatchPreviewDto>> Preview(Guid companyId, MatchFinanceItemsRequest request, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var plan = await Plan(companyId, request.Items ?? []);
        return plan.IsFailure ? plan.Error : new FinanceMatchPreviewDto { ExchangeGain = -plan.Value.Parts.Sum(part => part.Amount), EarliestDate = plan.Value.Items.Max(item => item.Earliest) };
    }

    /// <summary>Sets payments and credits against documents. A difference in rates is posted by the approved rule, once the person has seen it.</summary>
    public Task<Result<Guid>> Match(Guid companyId, MatchFinanceItemsRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanAllocateFinancePayment, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await Sent(companyId, request.RequestId) is { } sent) return sent;
            var plan = await Plan(companyId, request.Items ?? []);
            if (plan.IsFailure) return plan.Error;
            var (items, parts) = plan.Value;
            if (items.Max(item => item.Earliest) is var earliest && request.Date < earliest)
                return Error.Validation("FinanceLedger.MatchDate", $"Choose {earliest:d MMMM yyyy} or later. One of these items is not older than that, or was last matched then.");
            var gain = -parts.Sum(part => part.Amount);
            if (gain != request.ExchangeGain)
                return Error.Conflict("FinanceLedger.ExchangeGain", $"This leaves an exchange {(gain < 0 ? "loss" : "gain")} of {Math.Abs(gain):#,##0.00########}. Check it and confirm again.");
            if (gain != 0)
            {
                var posted = await PostDifference(companyId, items[0], gain, request.Date, $"match:{request.RequestId}", "Exchange difference on matching", actor);
                if (posted.IsFailure) return posted.Error;
                parts.Add(posted.Value);
            }
            var match = new FinanceMatch { CompanyId = companyId, RequestId = request.RequestId, Date = request.Date, CreatedById = actor };
            return await FinanceMatching.Save(db, match, parts) is { } refused ? refused : match.Id;
        });

    /// <summary>Opens the items of a match again from a day. The match and its undoing both stay on record.</summary>
    public Task<Result<Guid>> Undo(Guid companyId, Guid id, UndoFinanceMatchRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanReverseFinanceAllocation, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await Sent(companyId, request.RequestId) is { } sent) return sent;
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            return await Undone(companyId, id, request.RequestId, request.Date, reason, actor);
        });

    /// <summary>Undoes a match for a caller that holds the lock and has checked the person's rights, such as a payment that came back.</summary>
    internal async Task<Result<Guid>> Undone(Guid companyId, Guid id, Guid requestId, DateOnly date, string reason, Guid actor)
    {
        var made = await db.FinanceMatches.AsNoTracking().Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (made is null) return Error.NotFound("FinanceLedger.Match", "The match was not found.");
        if (made.UndoesMatchId is not null) return Error.Conflict("FinanceLedger.Undo", "This record already undoes a match. Match the items again instead.");
        if (made.ReversalId is not null) return Error.Conflict("FinanceLedger.Undo", "This match closes a reversed entry, so it stays.");
        if (await db.FinanceMatches.AnyAsync(item => item.UndoesMatchId == id)) return Error.Conflict("FinanceLedger.Undo", "This match is already undone.");
        var items = await FinanceMatching.Items(db, companyId, made.Lines.Select(line => line.EntryLineId).ToList());
        if (items.Max(item => item.Earliest) is var earliest && date < earliest)
            return Error.Validation("FinanceLedger.MatchDate", $"Choose {earliest:d MMMM yyyy} or later. One of these items was last matched then.");
        var undo = new FinanceMatch { CompanyId = companyId, RequestId = requestId, Date = date, UndoesMatchId = id, Reason = reason, CreatedById = actor };
        if (await FinanceMatching.Save(db, undo, made.Lines.Select(line => new FinanceMatchPart(line.EntryLineId, -line.Amount, -line.CurrencyAmount))) is { } closed) return closed;
        // The exchange difference was right only while the items were matched, so the opposite is posted and the two close each other.
        foreach (var item in items.Where(item => item.Source is FinanceEventType.SettlementDifference or FinanceEventType.PayrollDebtDifference))
        {
            var opposite = await PostDifference(companyId, item, item.Signed > 0 ? -item.Signed : Math.Abs(item.Signed), date, $"match:{requestId}", "Exchange difference taken back, matching undone", actor);
            if (opposite.IsFailure) return opposite.Error;
            var pair = new FinanceMatch { CompanyId = companyId, Date = date, CreatedById = actor, EventId = await db.FinanceEvents.Where(fact => fact.CompanyId == companyId && fact.SourceKey == $"match:{requestId}").Select(fact => fact.Id).SingleAsync() };
            if (await FinanceMatching.Save(db, pair, [new(item.Id, item.Signed, item.Signed), opposite.Value]) is { } refusedPair) return refusedPair;
        }
        return undo.Id;
    }

    private async Task<Guid?> Sent(Guid companyId, Guid requestId) =>
        await db.FinanceMatches.Where(item => item.CompanyId == companyId && item.RequestId == requestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();

    private IQueryable<FinanceEntryLine> Lines(Guid companyId, FinanceAccountRole?[] uses, DateOnly asOf) => db.FinanceEntryLines.AsNoTracking()
        .Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= asOf && uses.Contains(line.Account.Control));

    /// <summary>What a match would take from each item, or why it cannot be made.</summary>
    private async Task<Result<(List<FinanceItemState> Items, List<FinanceMatchPart> Parts)>> Plan(Guid companyId, List<MatchFinanceItemRequest> wanted)
    {
        if (wanted.Count is < 2 or > 200 || wanted.DistinctBy(item => item.Id).Count() != wanted.Count) return Error.Validation("FinanceLedger.MatchItems", "Choose from 2 to 200 different items.");
        var items = await FinanceMatching.Items(db, companyId, wanted.Select(item => item.Id).ToList());
        if (items.Count != wanted.Count) return NoItem;
        if (items.DistinctBy(item => (item.AccountId, item.PartyId)).Count() != 1) return Error.Validation("FinanceLedger.MatchItems", "Match items of one customer or supplier, on one account.");
        if (items.All(item => item.Signed > 0) || items.All(item => item.Signed < 0)) return Error.Validation("FinanceLedger.MatchItems", "Choose a payment or a credit, and what it is for.");
        var decimals = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerDecimals).SingleAsync();
        var reserved = await FinancePaymentRules.Reserved(db, items.Select(item => item.Id).ToList());
        var parts = new List<FinanceMatchPart>();
        foreach (var item in items)
        {
            var amount = wanted.Single(other => other.Id == item.Id).Amount;
            if (amount <= 0 || decimal.Round(amount, 10) != amount) return Error.Validation("FinanceLedger.Amount", "Enter an amount above zero, with at most 10 decimals, for every item.");
            if (amount > item.CurrencyOpen) return Error.Conflict("FinanceLedger.MatchAmount", $"Only {item.CurrencyOpen:#,##0.00########} of an item is still open. Refresh and try again.");
            if (reserved.GetValueOrDefault(item.Id) is > 0 and var kept && amount > item.CurrencyOpen - kept)
                return Error.Conflict("FinanceLedger.InPayment", $"Payments that are not finished take {kept:#,##0.00########} of a bill. Only the rest can be matched.");
            var part = item.Part(amount, decimals);
            if (part == 0) return Error.Validation("FinanceLedger.Amount", "An amount is too small to be worth anything in the ledger currency.");
            parts.Add(new(item.Id, part, item.Signed > 0 ? amount : -amount));
        }
        // In one currency both sides must be the same on paper; only between currencies, or between rates, can the ledger amounts differ.
        if (items.DistinctBy(item => item.CurrencyId).Count() == 1 && parts.Sum(part => part.CurrencyAmount) is not 0 and var uneven)
            return Error.Validation("FinanceLedger.MatchAmount", $"The two sides differ by {Math.Abs(uneven):#,##0.00########}. Change an amount so they are the same.");
        return (items, parts);
    }

    /// <summary>Posts an exchange difference on the account of an item, for the same name, and returns the line to match.</summary>
    private async Task<Result<FinanceMatchPart>> PostDifference(Guid companyId, FinanceItemState item, decimal gain, DateOnly date, string key, string words, Guid actor)
    {
        var account = await db.FinanceAccounts.AsNoTracking().SingleAsync(other => other.Id == item.AccountId);
        if (account.Role != account.Control) return Error.Conflict("FinanceLedger.Role", $"{account.Name} is no longer in use, so an exchange difference cannot be posted on it.");
        var party = await db.FinanceParties.AsNoTracking().FirstOrDefaultAsync(other => other.Id == item.PartyId);
        // Payroll debts have a rule of their own, with the account named, so one rule serves every body.
        var payroll = FinanceMatching.HoldsPayroll(account.Control);
        var fact = new FinanceEvent
        {
            Id = Guid.NewGuid(), CompanyId = companyId, Type = payroll ? FinanceEventType.PayrollDebtDifference : FinanceEventType.SettlementDifference, SourceKey = key, EffectKey = key, Date = date, CreatedById = actor,
            Description = party is null ? words : $"{words}: {party.Name}", PartyKey = party?.Key, PartyName = party?.Name,
            Amounts = [new() { Name = payroll ? gain > 0 ? "gain" : "loss" : FinanceEventTypes.Difference(account.Control!.Value, gain > 0), AccountId = payroll ? account.Id : null, Amount = Math.Abs(gain), CurrencyId = await db.FinanceCompanies.Where(other => other.Id == companyId).Select(other => other.LedgerCurrencyId).SingleAsync() }],
        };
        if (!await events.Record(fact)) return Error.Conflict("FinanceLedger.Changed", "This was already posted. Refresh and try again.");
        var posted = await events.Post(companyId, fact.Id);
        if (posted.IsFailure) return posted.Error;
        var line = await db.FinanceEntryLines.AsNoTracking().Where(other => other.Entry.EventId == fact.Id && other.AccountId == item.AccountId).Select(other => new { other.Id, Signed = other.Debit - other.Credit }).SingleAsync();
        return new FinanceMatchPart(line.Id, line.Signed, line.Signed);
    }
}
