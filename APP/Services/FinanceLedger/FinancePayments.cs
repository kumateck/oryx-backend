using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// What happens to approved payments: the file for the bank, sending, and what the bank did with them. Only a payment a person
/// confirms as paid reaches the ledger, in the same transaction, so a payment is never "paid" without its entry.
/// </summary>
public sealed class FinancePayments(ApplicationDbContext db, FinanceLedgerService ledger, FinanceEvents events, FinanceOpenItems items)
{
    private static readonly Error NoPayment = Error.NotFound("FinanceLedger.Payment", "The payment was not found.");

    /// <summary>Makes the file for the bank and marks its payments as sent. Asked again, it gives exactly the same file.</summary>
    public Task<Result<FinancePaymentFileDto>> MakeFile(Guid companyId, Guid runId, MakeFinancePaymentFileRequest request, Guid actor) =>
        FinanceLedgerWork.Write<FinancePaymentFileDto>(db, PermissionKeys.CanExportFinancePaymentFile, actor, companyId, async () =>
        {
            var run = await Whole(companyId, runId);
            if (run is null) return FinancePaymentRuns.NoRun;
            if (run.FileMadeAt is null)
            {
                var setup = await FinancePaymentSetup.File(db, run.BankAccountId);
                if (setup is not null && request.Format is not null && request.Format != setup.Format) return Error.Conflict("FinanceLedger.FileFormat", "This bank account has a payment file set-up of its own. Refresh and try again.");
                var format = setup?.Format ?? request.Format ?? FinancePaymentFileFormat.Csv;
                if (!Enum.IsDefined(format)) return Error.Validation("FinanceLedger.FileFormat", "Choose the format your bank reads.");
                if (run.Status != FinanceDecision.Approved) return Error.Conflict("FinanceLedger.NotApproved", "Another person must approve the run first.");
                if (run.Method == FinancePaymentMethod.Cheque) return Error.Conflict("FinanceLedger.FileMethod", "Cheques are written by hand, so there is no file. Record each cheque number instead.");
                var ready = run.Payments.Where(item => item.Status == FinancePaymentStatus.Approved).ToList();
                if (ready.Count == 0) return Error.Conflict("FinanceLedger.PaymentStep", "No approved payment of this run waits to be sent.");
                if (FinancePaymentFiles.NeedsCurrency(setup) && ready.Any(item => item.CurrencyId != run.BankAccount.CurrencyId))
                    return Error.Conflict("FinanceLedger.FileCurrency", "This run has payments in another currency, and the payment file of this bank account has no column for the currency. Add the column first.");
                var now = Now();
                if (await ToBank(companyId, run, ready, now) is { } refused) return refused;
                foreach (var payment in ready) (payment.Status, payment.SentAt, payment.SentById) = (FinancePaymentStatus.Sent, now, actor);
                (run.FileFormat, run.FileSetupId, run.FileMadeAt, run.FileMadeById) = (format, setup?.Id, now, actor);
                var made = File(run, setup);
                if (made.IsFailure) return made.Error;
                run.FileHash = made.Value.Hash;
                await db.SaveChangesAsync();
                return made;
            }
            var again = File(run, await db.FinancePaymentFileSetups.AsNoTracking().FirstOrDefaultAsync(item => item.Id == run.FileSetupId));
            if (again.IsFailure) return again.Error;
            return again.Value.Hash == run.FileHash ? again : Error.Conflict("FinanceLedger.FileChanged", "This file can no longer be made exactly as it was. Use the file you already have.");
        });

    /// <summary>Says whether a file is the one ORYX made, so a changed account number is found before it reaches the bank.</summary>
    public async Task<Result<FinancePaymentFileCheckDto>> CheckFile(Guid companyId, Guid runId, CheckFinancePaymentFileRequest request, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var run = await db.FinancePaymentRuns.AsNoTracking().Where(item => item.Id == runId && item.CompanyId == companyId).Select(item => new { item.FileHash }).FirstOrDefaultAsync();
        if (run is null) return FinancePaymentRuns.NoRun;
        if (run.FileHash is null) return Error.Conflict("FinanceLedger.NoFile", "No file was made for this run yet.");
        return string.IsNullOrEmpty(request.FileContent) ? Error.Validation("FinanceLedger.File", "Choose the file to check.") : new FinancePaymentFileCheckDto { Same = FinancePaymentFiles.Hash(request.FileContent) == run.FileHash };
    }

    /// <summary>Says that approved payments went to the bank without a file, or that cheques were handed over.</summary>
    public Task<Result<int>> Send(Guid companyId, Guid runId, SendFinancePaymentsRequest request, Guid actor) =>
        FinanceLedgerWork.Write<int>(db, PermissionKeys.CanSendFinancePayment, actor, companyId, async () =>
        {
            var run = await Whole(companyId, runId);
            if (run is null) return FinancePaymentRuns.NoRun;
            var asked = request.Payments ?? [];
            if (asked.Count == 0 || asked.DistinctBy(item => item.Id).Count() != asked.Count) return Error.Validation("FinanceLedger.Payment", "Choose the payments that were sent.");
            var chosen = run.Payments.Where(item => asked.Any(other => other.Id == item.Id)).ToList();
            if (chosen.Count != asked.Count) return NoPayment;
            if (chosen.Any(item => item.Status != FinancePaymentStatus.Approved)) return Error.Conflict("FinanceLedger.PaymentStep", "Only approved payments that are not sent yet can be sent.");
            var references = asked.ToDictionary(item => item.Id, item => FinanceBankAccounts.Text(item.Reference));
            if (references.Values.Any(item => item?.Length > 100)) return Error.Validation("FinanceLedger.Reference", "Keep each reference within 100 characters.");
            if (run.Method == FinancePaymentMethod.Cheque)
            {
                if (references.Values.Any(item => item is null)) return Error.Validation("FinanceLedger.Cheque", "Enter the number of every cheque.");
                var numbers = references.Values.ToList();
                if (numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != numbers.Count || await db.FinancePayments.AnyAsync(item => item.Run.BankAccountId == run.BankAccountId && item.Run.Method == FinancePaymentMethod.Cheque && numbers.Contains(item.BankReference)))
                    return Error.Conflict("FinanceLedger.Cheque", "A cheque number is already used for another payment from this account.");
            }
            var now = Now();
            if (await ToBank(companyId, run, chosen, now) is { } refused) return refused;
            foreach (var payment in chosen) (payment.Status, payment.SentAt, payment.SentById, payment.BankReference) = (FinancePaymentStatus.Sent, now, actor, references[payment.Id]);
            await db.SaveChangesAsync();
            return chosen.Count;
        });

    /// <summary>Records what the bank paid and posts it. Several payments can share one line of the bank, as when it books a whole file at once.</summary>
    public Task<Result<int>> Confirm(Guid companyId, ConfirmFinancePaymentsPaidRequest request, Guid actor) =>
        FinanceLedgerWork.Write<int>(db, PermissionKeys.CanConfirmFinancePaymentPaid, actor, companyId, async () =>
        {
            var ids = (request.PaymentIds ?? []).Distinct().ToList();
            if (ids.Count is < 1 or > 500) return Error.Validation("FinanceLedger.Payment", "Choose the payments that were paid.");
            var payments = await db.FinancePayments.Include(item => item.Run).Include(item => item.Items).Include(item => item.Party).Include(item => item.Account).Where(item => item.CompanyId == companyId && ids.Contains(item.Id)).OrderBy(item => item.Number).ToListAsync();
            if (payments.Count != ids.Count) return NoPayment;
            if (payments.FirstOrDefault(item => item.Status != FinancePaymentStatus.Sent) is { } wrong)
                return Error.Conflict("FinanceLedger.PaymentStep", wrong.Status == FinancePaymentStatus.Paid ? $"Payment {wrong.Number} is already confirmed." : $"Payment {wrong.Number} is not with the bank.");
            if (payments.Any(item => item.Run.DecidedById == actor) && !(await FinancePaymentSetup.Settings(db, companyId)).ApproverMayConfirm)
                return Error.Forbidden("FinanceLedger.OwnWork", "In this company the person who approved a payment run does not confirm its payments. Another person must do it.");
            if (payments.DistinctBy(item => item.Run.BankAccountId).Count() != 1) return Error.Validation("FinanceLedger.Payment", "Choose payments from one bank account.");
            var bank = await db.FinanceBankAccounts.AsNoTracking().SingleAsync(item => item.Id == payments[0].Run.BankAccountId);
            var reference = FinanceBankAccounts.Text(request.BankReference);
            if (reference?.Length > 100) return Error.Validation("FinanceLedger.Reference", "Keep the reference within 100 characters.");
            FinanceBankStatementLine line = null;
            if (request.StatementLineId is { } shown)
            {
                var free = await FinanceBankBooks.FreeLine(db, bank, shown);
                if (free.IsFailure) return free.Error;
                line = free.Value;
                if (line.Amount >= 0) return Error.Validation("FinanceLedger.BankLine", "Money came in on this line of the bank, so it is not a payment.");
            }
            var date = line?.Date ?? request.Date;
            if (date > DateOnly.FromDateTime(DateTime.UtcNow) || payments.Any(item => date < DateOnly.FromDateTime(item.Run.CreatedAt)))
                return Error.Validation("FinanceLedger.PaidDate", "Choose the day the bank paid: not before the payment was prepared, and not after today.");
            var other = payments.Where(item => item.CurrencyId != bank.CurrencyId).ToList();
            if (other.Count > 0 && payments.Count > 1) return Error.Validation("FinanceLedger.BankAmount", "Confirm a payment in another currency by itself, with the amount that left the account.");
            var amount = other.Count == 0 ? (decimal?)null : request.BankAmount ?? -line?.Amount;
            if (other.Count > 0 && (amount is null or <= 0 || decimal.Round(amount.Value, 2) != amount)) return Error.Validation("FinanceLedger.BankAmount", "Enter what left the bank account, above zero, with at most 2 decimals.");
            if (other.Count == 0 && request.BankAmount is { } said && (payments.Count > 1 || said != payments[0].Amount)) return Error.Validation("FinanceLedger.BankAmount", "The bank pays exactly the amount of the payment. Record a charge of the bank by itself.");
            var total = amount ?? payments.Sum(item => item.Amount);
            if (line is not null && -line.Amount != total) return Error.Validation("FinanceLedger.BankMatchAmount", $"The bank shows {-line.Amount:#,##0.00}, and these payments are {total:#,##0.00}. They must be the same.");
            if (amount is { } moved && await FinancePaymentRules.FarFromRate(db, ledger, await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId), bank, moved, payments[0].CurrencyId, payments[0].Amount, date) is { } far) return far;
            if (reference is null && payments.Any(item => item.BankReference is null)) reference = line?.Reference is { Length: > 100 } longer ? longer[..100] : line?.Reference;

            var facts = new List<Guid>();
            foreach (var payment in payments)
            {
                var paid = new FinanceEvent
                {
                    CompanyId = companyId, Type = payment.Account.Control == FinanceAccountRole.OtherCreditors ? FinanceEventType.CreditorPaid : FinanceEventType.SupplierPaid, SourceKey = $"payment:{payment.Id}:paid", EffectKey = $"payment:{payment.Id}:paid",
                    Date = date, CreatedById = actor, Reference = payment.Number, Description = $"Payment {payment.Number} to {payment.Party.Name}", PartyKey = payment.Party.Key, PartyName = payment.Party.Name, BankAccountId = bank.Id,
                    Amounts = [new() { Name = "paid", Amount = amount ?? payment.Amount, CurrencyId = bank.CurrencyId }], Settles = payment.Items.Select(item => new FinanceEventSettles { EntryLineId = item.EntryLineId, Amount = item.Amount }).ToList(),
                };
                if (await Posted(events, paid) is { } refused) return refused;
                (payment.Status, payment.PaidOn, payment.BankAmount, payment.PaidAt, payment.PaidById, payment.PaidEventId) = (FinancePaymentStatus.Paid, date, amount ?? payment.Amount, DateTime.UtcNow, actor, paid.Id);
                payment.BankReference = reference ?? payment.BankReference;
                facts.Add(paid.Id);
            }
            await db.SaveChangesAsync();
            if (line is not null && await FinanceBankBooks.MatchPosted(db, bank, line.Id, facts, actor) is { } unmatched) return unmatched;
            return payments.Count;
        });

    /// <summary>The bank did not carry it out, or it was never sent. Nothing was posted, so its bills are simply free again.</summary>
    public Task<Result<Guid>> Fail(Guid companyId, Guid id, FinanceReasonRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRecordFinancePaymentFailure, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var payment = await db.FinancePayments.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (payment is null) return NoPayment;
            if (payment.Status is not (FinancePaymentStatus.Approved or FinancePaymentStatus.Sent))
                return Error.Conflict("FinanceLedger.PaymentStep", payment.Status == FinancePaymentStatus.Paid ? "This payment is confirmed as paid. If the money came back, record it as returned." : "Only an approved or sent payment can be recorded as not paid.");
            (payment.Status, payment.EndReason, payment.EndedAt, payment.EndedById) = (FinancePaymentStatus.NotPaid, reason, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>The money of a paid payment came back, all of it. Its bills are open again from that day, and the money is back in the bank account.</summary>
    public Task<Result<Guid>> Return(Guid companyId, Guid id, ReturnFinancePaymentRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRecordFinancePaymentReturn, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var payment = await db.FinancePayments.Include(item => item.Run).Include(item => item.Party).Include(item => item.PaidEvent).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (payment is null) return NoPayment;
            if (payment.Status != FinancePaymentStatus.Paid) return Error.Conflict("FinanceLedger.PaymentStep", payment.Status == FinancePaymentStatus.Returned ? "This payment is already returned." : "Only a paid payment can come back.");
            var bank = await db.FinanceBankAccounts.AsNoTracking().SingleAsync(item => item.Id == payment.Run.BankAccountId);
            var type = payment.PaidEvent.Type == FinanceEventType.CreditorPaid ? FinanceEventType.CreditorPaymentReturned : FinanceEventType.SupplierPaymentReturned;
            var back = await MoneyBack(db, events, items, bank, type, payment.PaidEventId!.Value, payment.PaidOn!.Value, payment.BankAmount!.Value, $"payment:{id}:returned", payment.Number, $"Payment {payment.Number} came back from {payment.Party.Name}",
                payment.Party, request.Date, request.StatementLineId, reason, actor);
            if (back.IsFailure) return back.Error;
            (payment.Status, payment.ReturnedOn, payment.ReturnedEventId, payment.EndReason, payment.EndedAt, payment.EndedById) = (FinancePaymentStatus.Returned, back.Value.Date, back.Value.Fact, reason, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>
    /// Posts that the whole amount of a payment or a receipt went back. What it was matched with is opened again first, on the same
    /// day, so the money that went out and the money that came back close each other.
    /// </summary>
    internal static async Task<Result<(DateOnly Date, Guid Fact)>> MoneyBack(ApplicationDbContext db, FinanceEvents events, FinanceOpenItems items, FinanceCompanyBankAccount bank, FinanceEventType type, Guid original, DateOnly from, decimal amount,
        string key, string reference, string words, FinanceParty party, DateOnly day, Guid? statementLine, string reason, Guid actor)
    {
        var date = day;
        if (statementLine is { } shown)
        {
            var line = await FinanceBankBooks.FreeLine(db, bank, shown);
            if (line.IsFailure) return line.Error;
            var expected = type == FinanceEventType.CustomerPaymentReturned ? -amount : amount;
            if (line.Value.Amount != expected) return Error.Validation("FinanceLedger.BankMatchAmount", $"The bank shows {Math.Abs(line.Value.Amount):#,##0.00} {(line.Value.Amount > 0 ? "in" : "out")}, and {amount:#,##0.00} {(expected > 0 ? "in" : "out")} is needed.");
            date = line.Value.Date;
        }
        if (date < from || date > DateOnly.FromDateTime(DateTime.UtcNow)) return Error.Validation("FinanceLedger.ReturnDate", $"Choose the day the money went back: from {from:d MMMM yyyy} to today.");
        var parts = await db.FinanceEntryLines.AsNoTracking().Where(item => item.Entry.EventId == original && item.Account.Control != null).Select(item => new { item.Id, item.CurrencyAmount }).ToListAsync();
        var lines = parts.Select(item => item.Id).ToList();
        var matches = await db.FinanceMatches.Where(item => item.UndoesMatchId == null && item.ReversalId == null && item.Lines.Any(part => lines.Contains(part.EntryLineId)) && !db.FinanceMatches.Any(other => other.UndoesMatchId == item.Id))
            .OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).Select(item => item.Id).ToListAsync();
        foreach (var match in matches)
        {
            var undone = await items.Undone(bank.CompanyId, match, Guid.NewGuid(), date, reason, actor);
            if (undone.IsFailure) return undone.Error;
        }
        var fact = new FinanceEvent
        {
            CompanyId = bank.CompanyId, Type = type, SourceKey = key, EffectKey = key, Date = date, CreatedById = actor, Reference = reference, Description = words, PartyKey = party.Key, PartyName = party.Name, BankAccountId = bank.Id,
            Amounts = [new() { Name = "returned", Amount = amount, CurrencyId = bank.CurrencyId }], Settles = parts.Select(item => new FinanceEventSettles { EntryLineId = item.Id, Amount = item.CurrencyAmount }).ToList(),
        };
        if (await Posted(events, fact) is { } refused) return refused;
        if (statementLine is { } seen && await FinanceBankBooks.MatchPosted(db, bank, seen, [fact.Id], actor) is { } unmatched) return unmatched;
        return (date, fact.Id);
    }

    /// <summary>Saves a fact and posts it at once, for work a person does in finance itself. When it cannot be posted, nothing is kept.</summary>
    internal static async Task<Error> Posted(FinanceEvents events, FinanceEvent fact)
    {
        if (fact.Id == Guid.Empty) fact.Id = Guid.NewGuid();
        if (!await events.Record(fact)) return Error.Conflict("FinanceLedger.Changed", "This was already posted. Refresh and try again.");
        var posted = await events.Post(fact.CompanyId, fact.Id);
        return posted.IsFailure ? posted.Error : null;
    }

    private Task<FinancePaymentRun> Whole(Guid companyId, Guid id) => db.FinancePaymentRuns.Include(item => item.Company).Include(item => item.BankAccount).ThenInclude(item => item.Currency)
        .Include(item => item.Payments).ThenInclude(item => item.Items).ThenInclude(item => item.EntryLine).Include(item => item.Payments).ThenInclude(item => item.BankDetail).Include(item => item.Payments).ThenInclude(item => item.Currency)
        .AsSplitQuery().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);

    /// <summary>The last check before payments leave: they are approved, the account is open, and nothing changed since.</summary>
    private async Task<Error> ToBank(Guid companyId, FinancePaymentRun run, List<FinancePayment> payments, DateTime now)
    {
        var bank = await FinanceBankAccounts.InUse(db, companyId, run.BankAccountId);
        return bank.IsFailure ? bank.Error : await FinancePaymentRules.Refused(db, ledger, run, bank.Value, payments, DateOnly.FromDateTime(now), true);
    }

    /// <summary>The database keeps microseconds, so the time is cut to them before it is compared later.</summary>
    private static DateTime Now() { var now = DateTime.UtcNow; return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond)); }

    private static Result<FinancePaymentFileDto> File(FinancePaymentRun run, FinancePaymentFileSetup setup)
    {
        var lines = new List<FinancePaymentFileLine>();
        foreach (var payment in run.Payments.Where(item => item.SentAt == run.FileMadeAt && item.SentAt != null).OrderBy(item => item.Order))
        {
            if (FinanceBankBooks.Code(payment.Currency) is not { } code) return NoCode(payment.Currency.Name);
            var bills = string.Join(", ", payment.Items.Select(item => item.EntryLine.Document).Where(item => !string.IsNullOrWhiteSpace(item)).Distinct().Order(StringComparer.Ordinal));
            lines.Add(new(payment.Number, payment.Amount, code, payment.BankDetail.AccountName, payment.BankDetail.AccountNumber, payment.BankDetail.BankName, payment.BankDetail.Branch, payment.BankDetail.Swift, bills));
        }
        if (FinanceBankBooks.Code(run.BankAccount.Currency) is not { } own) return NoCode(run.BankAccount.Currency.Name);
        var (id, sent) = ($"PAY{run.Number:000000}", DateOnly.FromDateTime(run.FileMadeAt!.Value));
        var content = FinancePaymentFiles.Write(run.FileFormat!.Value, setup, new(id, run.Company.LegalName, run.BankAccount.AccountNumber, run.BankAccount.Swift, own, run.PayDate > sent ? run.PayDate : sent, run.DecidedAt!.Value), lines);
        return new FinancePaymentFileDto { FileName = FinancePaymentFiles.Name(id, run.FileFormat.Value), Content = content, Hash = FinancePaymentFiles.Hash(content) };
    }

    private static Error NoCode(string currency) => Error.Conflict("FinanceLedger.CurrencyCode", $"ORYX does not know the international code of {currency}. Set its symbol to the three-letter code, such as GHS.");
}
