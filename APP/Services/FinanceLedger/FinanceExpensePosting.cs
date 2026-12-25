using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using static DOMAIN.Entities.FinanceLedger.FinanceExpenseRegister;

namespace APP.Services.FinanceLedger;

/// <summary>What an approved document does to the books: the amounts for its posting rule, and what happens to boxes, prepaid costs and projects.</summary>
internal sealed record FinanceExpensePlan(List<FinanceEventAmount> Amounts, List<FinanceExpenseMove> Moves)
{
    public List<FinancePrepaidCost> Prepaid { get; } = [];
    /// <summary>For a fact that comes from no document here. Its own amounts then count, without a record.</summary>
    public static FinanceExpensePlan None => new([], []);
}

/// <summary>
/// Works out the ledger amounts of staff expenses, petty cash, service bills and projects, one fact at a time, from what is posted
/// before it. The caller holds the company's lock. Cash leaves a box, and an advance is used up, at the rate the money came in at.
/// </summary>
internal sealed class FinanceExpensePosting(ApplicationDbContext db, FinanceLedgerService ledger, FinanceCompany company)
{
    /// <summary>The cost centre of the department of the person a document is for. A line without its own takes it.</summary>
    private Guid? home;

    /// <summary>The kinds whose documents ORYX values itself.</summary>
    public static bool Handles(FinanceEventType type) => type is >= FinanceEventType.StaffClaimApproved and <= FinanceEventType.ProjectFinished and not FinanceEventType.StaffClaimPaid;

    /// <summary>The uses whose accounts have a register beside them.</summary>
    public static bool Holds(FinanceAccountRole? role) => role is FinanceAccountRole.PettyCash or FinanceAccountRole.PrepaidCosts;

    /// <summary>What a fact does, or why it must wait.</summary>
    public async Task<Result<FinanceExpensePlan>> Plan(FinanceEvent fact)
    {
        if (fact.Type == FinanceEventType.PrepaidCostUsed && fact.SourceKey.Split(':') is ["prepaid", var item, var month] && Guid.TryParse(item, out var prepaid) && int.TryParse(month, out var number))
            return await Used(prepaid, number);
        if (fact.SourceKey.Split(':') is not ["expense", var key] || !Guid.TryParse(key, out var id)) return FinanceExpensePlan.None;
        var document = await db.FinanceExpenseDocuments.AsNoTracking().Include(row => row.Lines.OrderBy(line => line.Order)).ThenInclude(line => line.Category)
            .Include(row => row.Box).Include(row => row.Project).Include(row => row.Employee).FirstOrDefaultAsync(row => row.Id == id && row.CompanyId == company.Id);
        if (document is null) return FinanceExpensePlan.None;
        if (document.Status != FinanceExpenseStatus.Approved) return Wait("The document behind it is not approved.");
        home = await FinanceCostCentres.OfDepartment(db, company.Id, document.Employee?.DepartmentId);
        return document.Kind switch
        {
            FinanceExpenseKind.Claim => await Claim(document, fact.Date),
            FinanceExpenseKind.Advance => await AdvancePaid(document, fact.Date),
            FinanceExpenseKind.AdvanceReturn => await Returned(document, fact.Date),
            FinanceExpenseKind.PettyCashVoucher => await Spent(document),
            FinanceExpenseKind.PettyCashTopUp => await ToppedUp(document, fact.Date),
            FinanceExpenseKind.PettyCashBanking => await Banked(document),
            FinanceExpenseKind.PettyCashCount => await Counted(document, fact.Date),
            FinanceExpenseKind.ServiceBill => await Billed(document, fact.Date),
            FinanceExpenseKind.PrepaidEnd => await Used(document.PrepaidId!.Value, null),
            FinanceExpenseKind.ProjectFinish => await Finished(document),
            _ => Wait("This document has no entry of its own."),
        };
    }

    private static Error Wait(string reason) => Error.Conflict("FinanceLedger.Expense", reason);

    private async Task<Result<FinanceExpensePlan>> Claim(FinanceExpenseDocument document, DateOnly date)
    {
        var plan = new FinanceExpensePlan([], []);
        FinanceItemState advance = null;
        if (document.AdvanceId is { } used)
        {
            advance = await Advance(used);
            if (advance is null) return Wait("The advance it uses is not in the books yet.");
        }
        var ofClaim = advance is not null && (await FinanceExpenseSetup.SettingsOf(db, company.Id, date)).AdvanceRate == FinanceAdvanceRate.OfClaim;
        foreach (var lines in document.Lines.GroupBy(line => line.CurrencyId))
        {
            var total = lines.Sum(line => line.Amount);
            var taken = advance?.CurrencyId == lines.Key ? Math.Min(total, advance.CurrencyOpen) : 0;
            var worth = 0m;
            Guid? rateId = null;
            if (taken > 0)
            {
                // The advance goes down by what it was recorded at. At the rate of the claim, the rest is an exchange gain or loss.
                worth = Math.Abs(advance.Part(taken, company.LedgerDecimals));
                if (ofClaim)
                {
                    var today = await Worth(taken, lines.Key, date);
                    if (today.IsFailure) return today.Error;
                    worth = today.Value.Ledger;
                }
                plan.Amounts.Add(new() { Name = "advance", CurrencyId = lines.Key, Amount = taken });
            }
            if (total > taken)
            {
                var owed = await Worth(total - taken, lines.Key, date);
                if (owed.IsFailure) return owed.Error;
                worth += owed.Value.Ledger;
                rateId = taken > 0 ? null : owed.Value.RateId;
                plan.Amounts.Add(new() { Name = "owed", CurrencyId = lines.Key, Amount = total - taken });
            }
            if (Cost(plan, [.. lines], worth, rateId) is { } refused) return refused;
        }
        return plan;
    }

    private async Task<Result<FinanceExpensePlan>> AdvancePaid(FinanceExpenseDocument document, DateOnly date)
    {
        var (currency, amount) = (document.CurrencyId!.Value, document.Amount!.Value);
        if (document.BoxId is not null) return await Take(document, "cash");
        var worth = await Worth(amount, currency, date);
        return worth.IsFailure ? worth.Error : new FinanceExpensePlan([Known("bank", currency, amount, worth.Value.Ledger, worth.Value.RateId)], []);
    }

    private async Task<Result<FinanceExpensePlan>> Returned(FinanceExpenseDocument document, DateOnly date)
    {
        var (currency, amount) = (document.CurrencyId!.Value, document.Amount!.Value);
        if (await Advance(document.AdvanceId!.Value) is not { } advance) return Wait("The advance is not in the books yet.");
        if (advance.CurrencyOpen < amount) return Wait($"Only {advance.CurrencyOpen:#,##0.00} of the advance is left.");
        var worth = await Worth(amount, currency, date);
        if (worth.IsFailure) return worth.Error;
        var plan = new FinanceExpensePlan([new() { Name = FinanceEventTypes.Settled, CurrencyId = currency, Amount = amount }, Known(document.BoxId is null ? "bank" : "cash", currency, amount, worth.Value.Ledger, worth.Value.RateId)], []);
        if (document.BoxId is { } box) Add(plan, PettyCash, box, currency, amount, worth.Value.Ledger);
        return plan;
    }

    private async Task<Result<FinanceExpensePlan>> Spent(FinanceExpenseDocument document)
    {
        var total = document.Lines.Sum(line => line.Amount);
        var taken = await Take(document, "cash", total);
        if (taken.IsFailure) return taken.Error;
        return Cost(taken.Value, document.Lines, -taken.Value.Moves[0].Amount, null) is { } refused ? refused : taken;
    }

    private async Task<Result<FinanceExpensePlan>> ToppedUp(FinanceExpenseDocument document, DateOnly date)
    {
        var (currency, amount) = (document.Box.CurrencyId, document.Amount!.Value);
        var worth = await Worth(amount, currency, date);
        if (worth.IsFailure) return worth.Error;
        var plan = new FinanceExpensePlan([Known("added", currency, amount, worth.Value.Ledger, worth.Value.RateId)], []);
        Add(plan, PettyCash, document.Box.Id, currency, amount, worth.Value.Ledger);
        return plan;
    }

    private async Task<Result<FinanceExpensePlan>> Banked(FinanceExpenseDocument document)
    {
        var taken = await Take(document, "taken");
        // The bank gets it at the rate of the day; the difference is an exchange gain or loss.
        if (taken.IsSuccess) taken.Value.Amounts.Add(new() { Name = "banked", CurrencyId = document.Box.CurrencyId, Amount = document.Amount!.Value });
        return taken;
    }

    private async Task<Result<FinanceExpensePlan>> Counted(FinanceExpenseDocument document, DateOnly date)
    {
        var difference = document.Amount!.Value - document.Expected!.Value;
        if (difference < 0)
        {
            var taken = await Take(document, "short", -difference);
            if (taken.IsSuccess) taken.Value.Amounts[0].AccountId = document.AccountId;
            return taken;
        }
        var held = await Held(document.Box.Id);
        // Cash found takes the rate of the cash it lay with, so the box stays at one rate.
        Result<(decimal Ledger, Guid? RateId)> worth = held.Currency > 0 ? (Round(held.Ledger * difference / held.Currency), (Guid?)null) : await Worth(difference, document.Box.CurrencyId, date);
        if (worth.IsFailure) return worth.Error;
        var plan = new FinanceExpensePlan([Known("over", document.Box.CurrencyId, difference, worth.Value.Ledger, worth.Value.RateId, document.AccountId)], []);
        Add(plan, PettyCash, document.Box.Id, document.Box.CurrencyId, difference, worth.Value.Ledger);
        return plan;
    }

    private async Task<Result<FinanceExpensePlan>> Billed(FinanceExpenseDocument document, DateOnly date)
    {
        var plan = new FinanceExpensePlan([], []);
        foreach (var lines in document.Lines.GroupBy(line => line.CurrencyId))
        {
            var total = lines.Sum(line => line.Amount);
            var worth = await Worth(total, lines.Key, date);
            if (worth.IsFailure) return worth.Error;
            plan.Amounts.Add(new() { Name = "billed", CurrencyId = lines.Key, Amount = total });
            if (Cost(plan, [.. lines], worth.Value.Ledger, worth.Value.RateId) is { } refused) return refused;
        }
        return plan;
    }

    /// <summary>Makes a month of a prepaid cost an expense, or without a month all that is left. The parts of all months add up to the last cent.</summary>
    private async Task<Result<FinanceExpensePlan>> Used(Guid id, int? month)
    {
        var item = await db.FinancePrepaidCosts.AsNoTracking().Include(row => row.Line).ThenInclude(line => line.Document).ThenInclude(document => document.Employee).FirstOrDefaultAsync(row => row.Id == id && row.CompanyId == company.Id);
        if (item is null) return Wait("The prepaid cost it is for was not found.");
        // What is left can still be ended by a document after a month was taken back, so nothing stays behind for ever.
        if (month is not null && item.StoppedAt is not null) return Wait("This prepaid cost was ended or corrected, so no month follows. Set this fact aside.");
        var (total, left) = await PrepaidState(db, item);
        var used = total - left;
        if (month > 1 && used < PrepaidDue(total, item.Months, month.Value - 1, company.LedgerDecimals)) return Wait("An earlier month of this cost is not in the books yet.");
        var amount = month is { } number ? PrepaidDue(total, item.Months, number, company.LedgerDecimals) - used : left;
        if (amount <= 0) return Wait("Nothing is left of this prepaid cost. Set this fact aside.");
        var plan = new FinanceExpensePlan([Known("value", company.LedgerCurrencyId, amount, amount, null, item.Line.AccountId, item.Line.Description,
            item.Line.CostCentreId ?? await FinanceCostCentres.OfDepartment(db, company.Id, item.Line.Document.Employee?.DepartmentId))], []);
        Add(plan, PrepaidCost, item.Id, company.LedgerCurrencyId, -amount, -amount, item.LineId);
        if (item.Line.ProjectId is { } project) Add(plan, FinanceExpenseRegister.Project, project, company.LedgerCurrencyId, amount, amount, item.LineId, item.Line.AccountId);
        return plan;
    }

    private async Task<Result<FinanceExpensePlan>> Finished(FinanceExpenseDocument document)
    {
        var project = document.Project;
        if (project.CapitalAccountId is not { } from) return Wait("The costs of this project are not an asset.");
        var amount = await CapitalOf(db, project.Id, from);
        if (amount <= 0) return Wait("The project has no asset to move.");
        var plan = new FinanceExpensePlan([Known("taken", company.LedgerCurrencyId, amount, amount, null, from, project.Name), Known("placed", company.LedgerCurrencyId, amount, amount, null, document.AccountId, project.Name)], []);
        Add(plan, FinanceExpenseRegister.Project, project.Id, company.LedgerCurrencyId, -amount, -amount, null, from);
        Add(plan, FinanceExpenseRegister.Project, project.Id, company.LedgerCurrencyId, amount, amount, null, document.AccountId);
        return plan;
    }

    /// <summary>Shares a ledger amount over the lines, to the last cent, each on the account fixed at approval.</summary>
    private Error Cost(FinanceExpensePlan plan, List<FinanceExpenseLine> lines, decimal worth, Guid? rateId)
    {
        var total = lines.Sum(line => line.Amount);
        decimal passed = 0, given = 0;
        foreach (var line in lines)
        {
            passed += line.Amount;
            var share = Round(worth * passed / total) - given;
            given += share;
            // A line of less than half a cent is in the share of the next one.
            if (share <= 0) continue;
            var spread = line.SpreadMonths > 0;
            var words = line.Description.Length > 300 ? line.Description[..300] : line.Description;
            plan.Amounts.Add(Known(spread ? "prepaid" : "cost", line.CurrencyId, line.Amount, share, rateId, spread ? null : line.AccountId, words, spread ? null : line.CostCentreId ?? home));
            if (spread)
            {
                var item = new FinancePrepaidCost { Id = Guid.NewGuid(), CompanyId = company.Id, LineId = line.Id, FirstMonth = line.SpreadFrom!.Value.AddDays(1 - line.SpreadFrom.Value.Day), Months = line.SpreadMonths!.Value };
                plan.Prepaid.Add(item);
                Add(plan, PrepaidCost, item.Id, line.CurrencyId, line.Amount, share, line.Id);
            }
            else if (line.ProjectId is { } project) Add(plan, FinanceExpenseRegister.Project, project, line.CurrencyId, line.Amount, share, line.Id, line.AccountId);
        }
        return given == worth && given > 0 ? null : Wait("It is worth less than the smallest amount the books keep.");
    }

    private async Task<Result<FinanceExpensePlan>> Take(FinanceExpenseDocument document, string name, decimal? given = null)
    {
        var amount = given ?? document.Amount!.Value;
        var held = await Held(document.Box.Id);
        if (amount > held.Currency) return Wait($"In the books {document.Box.Name} holds only {held.Currency:#,##0.00}. Post its top-up first.");
        var worth = amount == held.Currency ? held.Ledger : Round(held.Ledger * amount / held.Currency);
        if (worth <= 0) return Wait("It is worth less than the smallest amount the books keep.");
        var plan = new FinanceExpensePlan([Known(name, document.Box.CurrencyId, amount, worth, null)], []);
        Add(plan, PettyCash, document.Box.Id, document.Box.CurrencyId, -amount, -worth);
        return plan;
    }

    private async Task<(decimal Currency, decimal Ledger)> Held(Guid box)
    {
        var moves = db.FinanceExpenseMoves.Where(move => move.Register == PettyCash && move.ItemId == box);
        return (await moves.SumAsync(move => move.CurrencyAmount), await moves.SumAsync(move => move.Amount));
    }

    private Task<FinanceItemState> Advance(Guid document) => Advance(db, company.Id, document);

    /// <summary>What is left of an advance, or null while it is not in the books.</summary>
    public static async Task<FinanceItemState> Advance(ApplicationDbContext db, Guid companyId, Guid document)
    {
        var source = FinanceExpenseDocument.Source(document);
        return (await FinanceMatching.States(db, companyId, lines => lines.Where(line => line.Entry.Event.SourceKey == source && line.Account.Control == FinanceAccountRole.StaffAdvances))).FirstOrDefault();
    }

    private async Task<Result<(decimal Ledger, Guid? RateId)>> Worth(decimal amount, Guid currency, DateOnly date)
    {
        var rate = await ledger.RateOn(company, currency, date);
        return rate.IsFailure ? rate.Error : (FinanceLedgerService.InLedger(amount, currency, rate.Value.Rate, company.LedgerDecimals), rate.Value.Rate?.Id);
    }

    private decimal Round(decimal amount) => Math.Round(amount, company.LedgerDecimals, MidpointRounding.AwayFromZero);

    private static FinanceCostedAmount Known(string name, Guid currency, decimal amount, decimal worth, Guid? rateId, Guid? accountId = null, string note = null, Guid? costCentreId = null) =>
        new() { Name = name, CurrencyId = currency, Amount = amount, Ledger = worth, RateId = rateId, AccountId = accountId, Note = note, CostCentreId = costCentreId };

    private void Add(FinanceExpensePlan plan, FinanceExpenseRegister register, Guid item, Guid currency, decimal amount, decimal worth, Guid? line = null, Guid? account = null) => plan.Moves.Add(new()
    {
        Id = Guid.NewGuid(), CompanyId = company.Id, Order = plan.Moves.Count + 1, Register = register, ItemId = item, CurrencyId = currency, CurrencyAmount = amount, Amount = worth, LineId = line, AccountId = account,
    });

    /// <summary>What a prepaid cost was at first and what is left of it now, in the ledger currency.</summary>
    public static async Task<(decimal Total, decimal Left)> PrepaidState(ApplicationDbContext db, FinancePrepaidCost item)
    {
        var moves = db.FinanceExpenseMoves.Where(move => move.Register == PrepaidCost && move.ItemId == item.Id);
        return (await moves.OrderBy(move => move.Entry.Number).Select(move => move.Amount).FirstOrDefaultAsync(), await moves.SumAsync(move => move.Amount));
    }

    /// <summary>How much is an expense by the end of a month, counted from 1.</summary>
    public static decimal PrepaidDue(decimal total, int months, int month, int decimals) =>
        month >= months ? total : Math.Round(total * month / months, decimals, MidpointRounding.AwayFromZero);

    public static Task<decimal> CapitalOf(ApplicationDbContext db, Guid project, Guid account) =>
        db.FinanceExpenseMoves.Where(move => move.Register == FinanceExpenseRegister.Project && move.ItemId == project && move.AccountId == account).SumAsync(move => move.Amount);

    /// <summary>
    /// Why moves do not fit, or null when they do. They must equal the lines of their entry on the accounts with a register, and
    /// no box may hold less than nothing on any day.
    /// </summary>
    public static async Task<Error> Refused(ApplicationDbContext db, FinanceEntry entry, List<FinanceExpenseMove> moves)
    {
        var written = entry.Lines.Count > 0 ? entry.Lines : await db.FinanceEntryLines.AsNoTracking().Where(line => line.EntryId == entry.Id).ToListAsync();
        var accounts = written.Select(line => line.AccountId).Distinct().ToList();
        var kept = await db.FinanceAccounts.AsNoTracking().Where(item => accounts.Contains(item.Id) && item.Register != null).ToDictionaryAsync(item => item.Id, item => item.Register!.Value);
        foreach (var (role, register) in new[] { (FinanceAccountRole.PettyCash, PettyCash), (FinanceAccountRole.PrepaidCosts, PrepaidCost) })
            if (written.Where(line => kept.TryGetValue(line.AccountId, out var use) && use == role).Sum(line => line.Debit - line.Credit) != moves.Where(move => move.Register == register).Sum(move => move.Amount))
                return Error.Conflict("FinanceLedger.Expense", $"The posting rule puts the amount on another account than the one for {FinanceEventTypes.Words(role)}.");
        foreach (var box in moves.Where(move => move.Register == PettyCash).GroupBy(move => move.ItemId))
        {
            var days = await db.FinanceExpenseMoves.AsNoTracking().Where(move => move.Register == PettyCash && move.ItemId == box.Key)
                .GroupBy(move => move.Entry.Date).Select(group => new { Date = group.Key, Amount = group.Sum(move => move.CurrencyAmount) }).ToListAsync();
            var held = 0m;
            foreach (var day in days.Append(new { entry.Date, Amount = box.Sum(move => move.CurrencyAmount) }).GroupBy(day => day.Date).OrderBy(day => day.Key))
            {
                held += day.Sum(item => item.Amount);
                if (held < 0 && day.Key >= entry.Date) return Error.Conflict("FinanceLedger.PettyCash", $"On {day.Key:d MMMM yyyy} the petty cash box would hold less than nothing. The cash must be there before it is spent.");
            }
        }
        return null;
    }

    /// <summary>Saves the moves of a posted entry, and what follows for a project or a prepaid cost that ends.</summary>
    public static async Task Save(ApplicationDbContext db, FinanceEntry entry, FinanceEvent fact, FinanceExpensePlan plan)
    {
        if (plan is null) return;
        db.FinancePrepaidCosts.AddRange(plan.Prepaid);
        foreach (var move in plan.Moves) move.EntryId = entry.Id;
        db.FinanceExpenseMoves.AddRange(plan.Moves);
        var now = DateTime.UtcNow;
        if (fact.SourceKey.StartsWith("expense:") && fact.Type is FinanceEventType.PrepaidCostUsed or FinanceEventType.ProjectFinished)
        {
            var item = plan.Moves[0].ItemId;
            if (fact.Type == FinanceEventType.ProjectFinished) (await db.FinanceProjects.SingleAsync(project => project.Id == item)).ClosedAt = now;
            else (await db.FinancePrepaidCosts.SingleAsync(prepaid => prepaid.Id == item)).StoppedAt ??= now;
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Why an entry cannot be reversed, or null when it can. What was built on it must be reversed first.</summary>
    public static async Task<Error> ReversalRefused(ApplicationDbContext db, Guid entryId)
    {
        var moves = await db.FinanceExpenseMoves.AsNoTracking().Where(move => move.EntryId == entryId && move.Register != PettyCash).Select(move => new { move.Register, move.ItemId, move.AccountId, move.Entry.Number }).ToListAsync();
        foreach (var move in moves)
        {
            var later = await db.FinanceExpenseMoves.Where(other => other.Register == move.Register && other.ItemId == move.ItemId && other.Entry.Number > move.Number && other.Entry.ReversesEntryId == null
                    && (move.Register == PrepaidCost || other.AccountId == move.AccountId && other.Entry.Event.Type == FinanceEventType.ProjectFinished)
                    && !db.FinanceEntries.Any(reversal => reversal.ReversesEntryId == other.EntryId && reversal.Status == FinanceEntryStatus.Posted))
                .OrderByDescending(other => other.Entry.Number).Select(other => other.Entry.Number).FirstOrDefaultAsync();
            if (later is not null)
                return Error.Conflict("FinanceLedger.ExpenseUsed", move.Register == PrepaidCost ? $"This prepaid cost was used again in entry {later}. Reverse that entry first." : $"The project was finished in entry {later}. Reverse that entry first.");
        }
        return null;
    }

    /// <summary>A posted reversal takes back what the entry did, and its document no longer counts.</summary>
    public static async Task<Error> Reverse(ApplicationDbContext db, FinanceEntry reversal)
    {
        var fact = await db.FinanceEntries.AsNoTracking().Where(entry => entry.Id == reversal.ReversesEntryId && entry.Event != null).Select(entry => entry.Event).FirstOrDefaultAsync();
        if (fact is null || !Handles(fact.Type)) return null;
        var moves = (await db.FinanceExpenseMoves.AsNoTracking().Where(move => move.EntryId == reversal.ReversesEntryId).OrderBy(move => move.Order).ToListAsync()).Select(move => new FinanceExpenseMove
        {
            Id = Guid.NewGuid(), CompanyId = move.CompanyId, EntryId = reversal.Id, Order = move.Order, Register = move.Register, ItemId = move.ItemId, AccountId = move.AccountId, LineId = move.LineId,
            CurrencyId = move.CurrencyId, CurrencyAmount = -move.CurrencyAmount, Amount = -move.Amount,
        }).ToList();
        if (moves.Count > 0 && await Refused(db, reversal, moves) is { } refused) return refused;
        db.FinanceExpenseMoves.AddRange(moves);
        var now = DateTime.UtcNow;
        var ofDocument = fact.SourceKey.Split(':') is ["expense", var key] && Guid.TryParse(key, out var id) ? await db.FinanceExpenseDocuments.FirstOrDefaultAsync(item => item.Id == id) : null;
        if (ofDocument is not null) (ofDocument.Status, ofDocument.ReversedAt) = (FinanceExpenseStatus.Reversed, now);
        if (moves.Count > 0 && fact.Type == FinanceEventType.ProjectFinished) (await db.FinanceProjects.SingleAsync(item => item.Id == moves[0].ItemId)).ClosedAt = null;
        // A month taken back means that the cost is being corrected, so no other month follows by itself. Taking back its end starts
        // the months again, unless one of them was taken back before.
        foreach (var move in moves.Where(move => move.Register == PrepaidCost))
        {
            var months = $"prepaid:{move.ItemId}:";
            var goesOn = ofDocument?.Kind == FinanceExpenseKind.PrepaidEnd
                && !await db.FinanceEntries.AnyAsync(entry => entry.Status == FinanceEntryStatus.Posted && entry.ReversesEntry.Event.SourceKey.StartsWith(months));
            var item = await db.FinancePrepaidCosts.SingleAsync(item => item.Id == move.ItemId);
            item.StoppedAt = goesOn ? null : item.StoppedAt ?? now;
        }
        await db.SaveChangesAsync();
        return null;
    }
}
