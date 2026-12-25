using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Work on what customers owe: who to remind, what was said, what was promised. ORYX prepares a reminder or a statement and a
/// person sends it. Nothing here ever goes to a customer by itself.
/// </summary>
public sealed class FinanceCollections(ApplicationDbContext db)
{
    private static readonly Error NoReminder = Error.NotFound("FinanceLedger.Reminder", "The reminder was not found.");

    private Task<bool> HasCustomer(Guid companyId, Guid partyId) => db.FinanceParties.AnyAsync(item => item.Id == partyId && item.CompanyId == companyId);

    /// <summary>Customers with something open, the oldest late invoice first.</summary>
    public async Task<Result<FinanceCollectionsDto>> Worklist(Guid companyId, Guid actor, DateOnly? asOf = null)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var day = asOf ?? FinanceCreditWork.Today;
        var items = (await FinanceCustomerItem.On(db, companyId, day)).Where(item => item.PartyId is not null).ToList();
        var parties = items.Select(item => item.PartyId!.Value).Distinct().ToList();
        var levels = await db.FinanceReminderLevels.AsNoTracking().Where(item => item.CompanyId == companyId && item.InUse).OrderBy(item => item.Level).ToListAsync();
        var reminders = (await db.FinanceReminders.AsNoTracking().Where(item => item.CompanyId == companyId && parties.Contains(item.PartyId) && item.Status != FinanceReminderStatus.Cancelled)
            .Select(item => new { item.PartyId, item.Level, item.Status, item.SentOn, item.CreatedAt }).ToListAsync()).ToLookup(item => item.PartyId);
        var notes = await db.FinanceCollectionNotes.AsNoTracking().Where(item => item.CompanyId == companyId && parties.Contains(item.PartyId) && item.CancelledAt == null).OrderByDescending(item => item.CreatedAt).ToListAsync();
        var promises = notes.Where(item => item.PromisedOn is not null).GroupBy(item => item.PartyId).Select(group => group.First()).ToList();
        var received = await Received(promises);
        var rule = await FinanceCreditSetup.Rule(db, companyId, day);
        var rows = items.GroupBy(item => item.PartyId!.Value).Select(group =>
        {
            var row = FinanceCustomerItem.Fill(new FinanceCollectionRowDto { PartyId = group.Key, Name = group.First().Name }, group, day, item => item.Open);
            row.Late = group.Where(item => item.Late(day) > 0).Sum(item => item.Open);
            row.Disputed = group.Sum(item => item.DisputedLedger);
            row.DaysLate = group.Max(item => item.Late(day));
            var sent = reminders[group.Key].Where(item => item.Status == FinanceReminderStatus.Sent).OrderByDescending(item => item.SentOn).ThenByDescending(item => item.CreatedAt).FirstOrDefault();
            (row.LastReminderOn, row.LastReminderLevel, row.ReminderWaits) = (sent?.SentOn, sent?.Level, reminders[group.Key].Any(item => item.Status == FinanceReminderStatus.Prepared));
            // What the customer can still be reminded of: late, not in dispute, and not covered by money that waits to be matched.
            var due = group.Where(item => item.Late(day) > 0 && (!rule.DisputedOutOfReminders || item.CurrencyOpen > item.Disputed)).ToList();
            if (due.Count > 0 && due.Sum(item => item.Open) + row.Unmatched > 0) row.NextLevel = Next(levels, due.Max(item => item.Late(day)), sent?.Level, sent?.SentOn, day);
            if (promises.FirstOrDefault(item => item.PartyId == group.Key) is { } promise) (row.Promise, row.PromisedOn) = (State(promise, received.GetValueOrDefault(promise.Id), day), promise.PromisedOn);
            row.NextOn = notes.Where(item => item.PartyId == group.Key).Select(item => item.NextOn).FirstOrDefault();
            return row;
        }).OrderByDescending(row => row.DaysLate).ThenByDescending(row => row.Late).ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return new FinanceCollectionsDto
        {
            AsOf = day, Rows = rows, Total = FinanceCustomerItem.Fill(new FinanceAgeingAmountsDto(), items, day, item => item.Open),
            Currency = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => new FinanceOptionDto { Id = item.LedgerCurrency.Id, Name = item.LedgerCurrency.Name, Symbol = item.LedgerCurrency.Symbol }).SingleAsync(),
        };
    }

    /// <summary>
    /// The level that is due. Levels are taken one after the other, however late the invoice is, with the days between two levels in
    /// between, so a customer never gets the final reminder first.
    /// </summary>
    internal static int? Next(List<FinanceReminderLevel> levels, int daysLate, int? lastLevel, DateOnly? lastOn, DateOnly day)
    {
        var last = levels.LastOrDefault(item => item.Level <= lastLevel);
        var next = levels.FirstOrDefault(item => lastLevel is null || item.Level > lastLevel);
        if (next is null || daysLate < next.DaysLate) return null;
        return last is null || lastOn is null || day.DayNumber - lastOn.Value.DayNumber >= next.DaysLate - last.DaysLate ? next.Level : null;
    }

    // ---- Notes and promises ----

    public async Task<Result<Paginateable<List<FinanceCollectionNoteDto>>>> Notes(Guid companyId, Guid partyId, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await FinanceLedgerPages.Of(db.FinanceCollectionNotes.AsNoTracking().Include(item => item.Currency).Include(item => item.CreatedBy).Where(item => item.CompanyId == companyId && item.PartyId == partyId)
            .OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        var received = await Received(rows.Data.Where(item => item.PromisedOn is not null).ToList());
        return FinanceCreditWork.Page(rows, item => new FinanceCollectionNoteDto
        {
            Id = item.Id, Date = item.Date, Contact = item.Contact, Text = item.Text, NextOn = item.NextOn, PromisedAmount = item.PromisedAmount, Currency = FinanceCreditWork.Option(item.Currency), PromisedOn = item.PromisedOn,
            Received = received.GetValueOrDefault(item.Id), State = item.PromisedOn is null ? null : State(item, received.GetValueOrDefault(item.Id), FinanceCreditWork.Today), CreatedBy = FinanceCreditWork.Name(item.CreatedBy), CreatedAt = item.CreatedAt, CancelReason = item.CancelReason,
        });
    }

    internal static FinancePromiseState State(FinanceCollectionNote promise, decimal received, DateOnly day) =>
        promise.CancelledAt is not null ? FinancePromiseState.Cancelled : received >= promise.PromisedAmount ? FinancePromiseState.Kept : day <= promise.PromisedOn ? FinancePromiseState.Open
            : received > 0 ? FinancePromiseState.PartKept : FinancePromiseState.Broken;

    /// <summary>
    /// The money of each promise: receipts of the customer in its currency that were recorded after it was made and dated up to its day,
    /// less what the bank took back. A customer has one promise at a time in a currency, so no receipt counts twice.
    /// </summary>
    private async Task<Dictionary<Guid, decimal>> Received(List<FinanceCollectionNote> promises)
    {
        var found = new Dictionary<Guid, decimal>();
        foreach (var promise in promises)
        {
            // Money that keeps one promise is never counted for the next.
            var until = await db.FinanceCollectionNotes.Where(item => item.CompanyId == promise.CompanyId && item.PartyId == promise.PartyId && item.CurrencyId == promise.CurrencyId && item.PromisedOn != null && item.CreatedAt > promise.CreatedAt)
                .MinAsync(item => (DateTime?)item.CreatedAt);
            found[promise.Id] = await db.FinanceEntryLines.Where(line => line.Entry.CompanyId == promise.CompanyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Account.Control == FinanceAccountRole.Customers && line.PartyId == promise.PartyId
                    && line.CurrencyId == promise.CurrencyId && line.Entry.CreatedAt > promise.CreatedAt && (until == null || line.Entry.CreatedAt <= until) && line.Entry.Date <= promise.PromisedOn
                    && (line.Entry.Event.Type == FinanceEventType.CustomerPaid || line.Entry.Event.Type == FinanceEventType.CustomerPaymentReturned || line.Entry.ReversesEntry.Event.Type == FinanceEventType.CustomerPaid))
                .SumAsync(line => line.Credit > 0 ? line.CurrencyAmount : -line.CurrencyAmount);
        }
        return found;
    }

    public Task<Result<Guid>> AddNote(Guid companyId, CreateFinanceCollectionNoteRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceCollectionNote, actor, companyId, () => Add(companyId, request, null, actor));

    public Task<Result<Guid>> AddPromise(Guid companyId, CreateFinancePromiseRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinancePromise, actor, companyId, () => Add(companyId, request, request, actor));

    private async Task<Result<Guid>> Add(Guid companyId, CreateFinanceCollectionNoteRequest request, CreateFinancePromiseRequest promise, Guid actor)
    {
        if (request.RequestId == Guid.Empty) return FinanceCreditWork.NoRequest;
        if (await db.FinanceCollectionNotes.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
        var (text, contact, today) = (request.Text?.Trim(), request.Contact?.Trim(), FinanceCreditWork.Today);
        if (FinanceCreditWork.Text(text, 2000, "FinanceLedger.Note", "Write what was said.") is { } refused) return refused;
        if (contact?.Length > 200) return Error.Validation("FinanceLedger.Contact", "Keep the name of the contact within 200 characters.");
        if (request.Date > today || request.Date < today.AddYears(-1)) return Error.Validation("FinanceLedger.NoteDate", "Choose the day it was said, today or before.");
        if (request.NextOn < request.Date) return Error.Validation("FinanceLedger.NextOn", "Look again on that day or later.");
        if (!await HasCustomer(companyId, request.PartyId)) return FinanceCreditWork.NoCustomer;
        if (promise is not null)
        {
            if (FinanceCreditWork.Amount(promise.Amount) is { } wrong) return wrong;
            if (promise.PromisedOn < request.Date || promise.PromisedOn > today.AddYears(1)) return Error.Validation("FinanceLedger.PromisedOn", "Choose the day the customer will pay, up to a year ahead.");
            if (!await db.Currencies.AnyAsync(item => item.Id == promise.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency of the promise.");
            var earlier = await db.FinanceCollectionNotes.AsNoTracking().Where(item => item.CompanyId == companyId && item.PartyId == request.PartyId && item.CurrencyId == promise.CurrencyId && item.PromisedOn != null && item.CancelledAt == null)
                .OrderByDescending(item => item.CreatedAt).FirstOrDefaultAsync();
            if (earlier is not null && State(earlier, (await Received([earlier]))[earlier.Id], today) == FinancePromiseState.Open)
                return Error.Conflict("FinanceLedger.Promise", $"The customer already promised to pay by {earlier.PromisedOn:d MMMM yyyy}. Cancel that promise first if this one replaces it.");
        }
        var made = new FinanceCollectionNote
        {
            Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, PartyId = request.PartyId, Date = request.Date, Contact = string.IsNullOrEmpty(contact) ? null : contact, Text = text, NextOn = request.NextOn ?? promise?.PromisedOn,
            PromisedAmount = promise?.Amount, CurrencyId = promise?.CurrencyId, PromisedOn = promise?.PromisedOn, CreatedAt = DateTime.UtcNow, CreatedById = actor,
        };
        db.FinanceCollectionNotes.Add(made);
        await db.SaveChangesAsync();
        return made.Id;
    }

    public Task<Result<Guid>> CancelPromise(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCancelFinancePromise, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var item = await db.FinanceCollectionNotes.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId && other.PromisedOn != null);
            if (item is null) return Error.NotFound("FinanceLedger.Promise", "The promise was not found.");
            if (State(item, (await Received([item]))[item.Id], FinanceCreditWork.Today) != FinancePromiseState.Open) return Error.Conflict("FinanceLedger.Promise", "Only a promise that is still open can be cancelled.");
            (item.CancelledAt, item.CancelledById, item.CancelReason) = (DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return item.Id;
        });

    // ---- Reminders ----

    public async Task<Result<Paginateable<List<FinanceReminderDto>>>> Reminders(Guid companyId, Guid? partyId, FinanceReminderStatus? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = await FinanceLedgerPages.Of(db.FinanceReminders.AsNoTracking().Include(item => item.Party).Include(item => item.CreatedBy).Include(item => item.ClosedBy)
            .Where(item => item.CompanyId == companyId && (partyId == null || item.PartyId == partyId) && (status == null || item.Status == status)).OrderBy(item => item.Status).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        return FinanceCreditWork.Page(rows, item => new FinanceReminderDto
        {
            Id = item.Id, PartyId = item.PartyId, Customer = item.Party.Name, Level = item.Level, LevelName = item.LevelName, Date = item.Date, Subject = item.Subject, Body = item.Body, Items = item.Items, Status = item.Status,
            CreatedBy = FinanceCreditWork.Name(item.CreatedBy), CreatedAt = item.CreatedAt, SentOn = item.SentOn, SentHow = item.SentHow, ClosedBy = FinanceCreditWork.Name(item.ClosedBy), CancelReason = item.CancelReason,
        });
    }

    /// <summary>The reminder as it would be today, or why there is nothing to remind of.</summary>
    public async Task<Result<FinanceReminderDraftDto>> Draft(Guid companyId, Guid partyId, int level, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await Draft(companyId, partyId, level);
    }

    private async Task<Result<FinanceReminderDraftDto>> Draft(Guid companyId, Guid partyId, int level)
    {
        var step = await db.FinanceReminderLevels.AsNoTracking().FirstOrDefaultAsync(item => item.CompanyId == companyId && item.Level == level && item.InUse);
        if (step is null) return Error.NotFound("FinanceLedger.ReminderLevel", "The reminder level was not found.");
        if (!await HasCustomer(companyId, partyId)) return FinanceCreditWork.NoCustomer;
        var day = FinanceCreditWork.Today;
        var open = await FinanceCustomerItem.On(db, companyId, day, [partyId]);
        var leaveOut = (await FinanceCreditSetup.Rule(db, companyId, day)).DisputedOutOfReminders;
        var late = open.Where(item => item.Late(day) > 0).Select(item => (Item: item, Left: item.CurrencyOpen - (leaveOut ? item.Disputed : 0))).Where(item => item.Left > 0).ToList();
        if (late.Count == 0) return Error.Conflict("FinanceLedger.NothingLate", open.Any(item => item.Late(day) > 0) ? "Everything that is late is in dispute, and this company leaves disputed amounts out of reminders." : "Nothing of this customer is late.");
        if (late.Max(item => item.Item.Late(day)) < step.DaysLate) return Error.Conflict("FinanceLedger.TooEarly", $"This level starts after {step.DaysLate} days late.");
        // Money that is not matched yet may be for these invoices. Asking for it again would be wrong.
        if (late.Sum(item => item.Item.Open) + open.Where(item => !item.IsInvoice).Sum(item => item.Open) <= 0)
            return Error.Conflict("FinanceLedger.Unmatched", "Money of this customer that is not matched yet covers these invoices. Match it first.");
        var items = late.Select(item => new FinanceReminderItem
        {
            EntryLineId = item.Item.Id, Document = item.Item.Document ?? item.Item.Description, Date = item.Item.Date, DueDate = item.Item.DueDate, DaysLate = item.Item.Late(day), CurrencyId = item.Item.CurrencyId, Currency = item.Item.Currency,
            Open = item.Left, Disputed = leaveOut ? item.Item.Disputed : 0,
        }).ToList();
        var (customer, company) = (await db.FinanceParties.Where(item => item.Id == partyId).Select(item => item.Name).SingleAsync(), await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LegalName).SingleAsync());
        string Fill(string text) => text.Replace("{customer}", customer).Replace("{company}", company).Replace("{date}", $"{day:d MMMM yyyy}")
            .Replace("{invoices}", string.Join("\n", items.Select(item => $"{item.Document}, due {item.DueDate:d MMMM yyyy}: {FinanceCreditWork.Money(item.Open)} {item.Currency}")))
            .Replace("{total}", string.Join(" and ", items.GroupBy(item => item.Currency).Select(group => $"{FinanceCreditWork.Money(group.Sum(item => item.Open))} {group.Key}")));
        var subject = Fill(step.Subject);
        return new FinanceReminderDraftDto { Level = step.Level, LevelName = step.Name, Subject = subject.Length > 200 ? subject[..200] : subject, Body = Fill(step.Body), Items = items };
    }

    public Task<Result<Guid>> Prepare(Guid companyId, PrepareFinanceReminderRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceReminder, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return FinanceCreditWork.NoRequest;
            if (await db.FinanceReminders.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var (subject, body) = (request.Subject?.Trim(), request.Body?.Trim());
            if ((FinanceCreditWork.Text(subject, 200, "FinanceLedger.ReminderSubject", "Enter the subject.") ?? FinanceCreditWork.Text(body, 8000, "FinanceLedger.ReminderBody", "Enter the text.")) is { } refused) return refused;
            var draft = await Draft(companyId, request.PartyId, request.Level);
            if (draft.IsFailure) return draft.Error;
            if (await db.FinanceReminders.AnyAsync(item => item.CompanyId == companyId && item.PartyId == request.PartyId && item.Status == FinanceReminderStatus.Prepared))
                return Error.Conflict("FinanceLedger.ReminderWaits", "A reminder for this customer is prepared already. Say that it was sent, or cancel it.");
            var made = new FinanceReminder
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, PartyId = request.PartyId, Level = draft.Value.Level, LevelName = draft.Value.LevelName, Date = FinanceCreditWork.Today,
                Subject = subject, Body = body, Items = draft.Value.Items, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceReminders.Add(made);
            await db.SaveChangesAsync();
            return made.Id;
        });

    /// <summary>A person sent it. ORYX only keeps that they did.</summary>
    public Task<Result<Guid>> Confirm(Guid companyId, Guid id, ConfirmFinanceReminderRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanConfirmFinanceReminder, actor, companyId, async () =>
        {
            var how = request.SentHow?.Trim();
            if (FinanceCreditWork.Text(how, 200, "FinanceLedger.SentHow", "Say how and to whom it was sent.") is { } refused) return refused;
            var item = await db.FinanceReminders.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return NoReminder;
            if (item.Status != FinanceReminderStatus.Prepared) return Closed;
            if (request.SentOn < item.Date || request.SentOn > FinanceCreditWork.Today) return Error.Validation("FinanceLedger.SentOn", "Choose the day it was sent, from the day it was prepared to today.");
            (item.Status, item.SentOn, item.SentHow, item.ClosedAt, item.ClosedById) = (FinanceReminderStatus.Sent, request.SentOn, how, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return item.Id;
        });

    public Task<Result<Guid>> Cancel(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCancelFinanceReminder, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var item = await db.FinanceReminders.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
            if (item is null) return NoReminder;
            if (item.Status != FinanceReminderStatus.Prepared) return Closed;
            (item.Status, item.CancelReason, item.ClosedAt, item.ClosedById) = (FinanceReminderStatus.Cancelled, reason, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return item.Id;
        });

    private static readonly Error Closed = Error.Conflict("FinanceLedger.Reminder", "This reminder is already sent or cancelled.");

    // ---- Statements ----

    /// <summary>
    /// What a customer is shown: every invoice, credit and payment, in the currency it was made in. Exchange differences are the company's
    /// own and stay out. Built from the books each time, so it is always as they are now.
    /// </summary>
    public async Task<Result<FinanceCustomerStatementDto>> Statement(Guid companyId, Guid partyId, DateOnly from, DateOnly to, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        if (from > to || to.DayNumber - from.DayNumber > 1100) return Error.Validation("FinanceLedger.StatementDays", "Choose a first and a last day, at most three years apart.");
        var name = await db.FinanceParties.Where(item => item.Id == partyId && item.CompanyId == companyId).Select(item => item.Name).FirstOrDefaultAsync();
        if (name is null) return FinanceCreditWork.NoCustomer;
        const FinanceEventType difference = FinanceEventType.SettlementDifference;
        var lines = await db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= to && line.Account.Control == FinanceAccountRole.Customers && line.PartyId == partyId
                && (line.Entry.EventId == null || line.Entry.Event.Type != difference))
            .Select(line => new { line.Id, line.Entry.Date, line.Entry.Number, line.Order, line.CurrencyId, line.CurrencyAmount, IsCharge = line.Debit > 0, line.Document, line.Entry.Reason, line.DueDate }).ToListAsync();
        var moves = lines.Select(line => (line.CurrencyId, line.Date, Order: (long)(line.Number ?? 0) * 1000 + line.Order, Signed: line.IsCharge ? line.CurrencyAmount : -line.CurrencyAmount, line.Document, line.Reason, line.DueDate)).ToList();
        // Money in one currency set against an invoice in another leaves both currencies, so both sections still add up.
        var ids = lines.ToDictionary(line => line.Id, line => line.CurrencyId);
        var matched = await db.FinanceMatchLines.AsNoTracking().Where(part => part.Match.CompanyId == companyId && part.Match.Date <= to && part.EntryLine.PartyId == partyId && part.EntryLine.Account.Control == FinanceAccountRole.Customers)
            .Select(part => new { part.MatchId, part.Match.Date, part.EntryLineId, part.CurrencyAmount }).ToListAsync();
        foreach (var match in matched.Where(part => ids.ContainsKey(part.EntryLineId)).GroupBy(part => (part.MatchId, part.Date)))
            foreach (var side in match.GroupBy(part => ids[part.EntryLineId]).Select(group => (Currency: group.Key, Left: group.Sum(part => part.CurrencyAmount))).Where(side => side.Left != 0))
                moves.Add((side.Currency, match.Key.Date, long.MaxValue, -side.Left, null, "Settled against another currency", null));
        var open = (await FinanceCustomerItem.On(db, companyId, to, [partyId])).ToLookup(item => item.CurrencyId);
        var used = moves.Select(move => move.CurrencyId).Distinct().ToList();
        var currencies = await db.Currencies.AsNoTracking().Where(item => used.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var statement = new FinanceCustomerStatementDto { Company = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LegalName).SingleAsync(), Customer = name, From = from, To = to };
        foreach (var group in moves.GroupBy(move => move.CurrencyId).OrderBy(group => currencies[group.Key].Name, StringComparer.Ordinal))
        {
            var part = FinanceCustomerItem.Fill(new FinanceCustomerStatementPartDto { Currency = FinanceCreditWork.Option(currencies[group.Key]), Opening = group.Where(move => move.Date < from).Sum(move => move.Signed) }, open[group.Key], to, item => item.CurrencyOpen);
            var balance = part.Opening;
            foreach (var move in group.Where(move => move.Date >= from).OrderBy(move => move.Date).ThenBy(move => move.Order))
            {
                balance += move.Signed;
                part.Lines.Add(new() { Date = move.Date, Document = move.Document, Description = move.Reason, DueDate = move.Signed > 0 ? move.DueDate : null, Charged = Math.Max(0, move.Signed), Paid = Math.Max(0, -move.Signed), Balance = balance });
            }
            (part.Charged, part.Paid, part.Closing) = (part.Lines.Sum(line => line.Charged), part.Lines.Sum(line => line.Paid), balance);
            if (part.Lines.Count > 0 || part.Opening != 0) statement.Parts.Add(part);
        }
        return statement;
    }
}
