using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Bills to pay, holds, and payment runs up to their approval. A run is prepared by one person and approved by another; there is no
/// setting that skips it. What happens after approval is in <see cref="FinancePayments"/>. See docs/finance-ledger.md.
/// </summary>
public sealed class FinancePaymentRuns(ApplicationDbContext db, FinanceLedgerService ledger)
{
    internal static readonly Error NoRun = Error.NotFound("FinanceLedger.PaymentRun", "The payment run was not found.");
    private static readonly FinanceAccountRole?[] Payables = [FinanceAccountRole.Suppliers, FinanceAccountRole.OtherCreditors];

    /// <summary>Open bills due up to a day, with what other payments already take and why a bill cannot be paid now.</summary>
    public async Task<Result<Paginateable<List<FinancePayableChoiceDto>>>> Choices(Guid companyId, DateOnly dueTo, FinancePaymentMethod method, DateOnly payDate, Guid? currencyId, Guid? partyId, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var bills = db.FinanceEntryLines.AsNoTracking().Where(line => line.Entry.CompanyId == companyId && line.Entry.Status == FinanceEntryStatus.Posted && Payables.Contains(line.Account.Control) && line.Credit > 0
            && (line.DueDate ?? line.Entry.Date) <= dueTo && (currencyId == null || line.CurrencyId == currencyId) && (partyId == null || line.PartyId == partyId)
            && line.Credit != -(db.FinanceMatchLines.Where(part => part.EntryLineId == line.Id).Sum(part => (decimal?)part.Amount) ?? 0));
        if (!string.IsNullOrEmpty(search)) bills = bills.Where(line => line.Party.Name.ToLower().Contains(search) || line.Document.ToLower().Contains(search));
        var found = await FinanceLedgerPages.Of(bills.OrderBy(line => line.DueDate ?? line.Entry.Date).ThenBy(line => line.Entry.Number).ThenBy(line => line.Order).Select(line => new FinancePayableChoiceDto
        {
            Id = line.Id, PartyId = line.PartyId, Party = line.Party == null ? null : line.Party.Name, AccountId = line.AccountId, AccountName = line.Account.Name, EntryId = line.EntryId, Document = line.Document, Description = line.Entry.Reason,
            Date = line.Entry.Date, DueDate = line.DueDate ?? line.Entry.Date, Currency = new FinanceOptionDto { Id = line.Currency.Id, Name = line.Currency.Name, Symbol = line.Currency.Symbol },
        }), page, pageSize);
        var looks = (await FinancePaymentRules.Look(db, companyId, found.Data.Select(item => item.Id).ToList(), method)).ToDictionary(item => item.Item.Id);
        var names = found.Data.Select(item => item.PartyId).OfType<Guid>().Distinct().ToList();
        // Money already paid and claims of the same supplier are shown, so nobody pays a bill that a credit should settle.
        var other = (await FinanceMatching.States(db, companyId, lines => lines.Where(line => line.Debit > 0 && line.PartyId != null && names.Contains(line.PartyId.Value)
            && (Payables.Contains(line.Account.Control) || line.Account.Control == FinanceAccountRole.SupplierClaims)))).Where(item => item.Open != 0).ToList();
        var payable = (await db.FinanceAccounts.Where(item => item.CompanyId == companyId && Payables.Contains(item.Control)).Select(item => item.Id).ToListAsync()).ToHashSet();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var days = (await FinancePaymentSetup.Settings(db, companyId)).NewBankDetailDays;
        foreach (var bill in found.Data)
        {
            var look = looks[bill.Id];
            (bill.Open, bill.InPayments, bill.Available) = (look.Item.CurrencyOpen, look.InPayments, look.Available);
            (bill.HoldId, bill.HoldReason) = (look.Hold?.Id, look.Hold?.Reason);
            bill.DaysLate = Math.Max(0, today.DayNumber - bill.DueDate.DayNumber);
            bill.NotMatched = other.Where(item => item.PartyId == bill.PartyId && item.CurrencyId == bill.Currency.Id && payable.Contains(item.AccountId)).Sum(item => item.CurrencyOpen);
            bill.Claims = other.Where(item => item.PartyId == bill.PartyId && item.CurrencyId == bill.Currency.Id && !payable.Contains(item.AccountId)).Sum(item => item.CurrencyOpen);
            bill.Blocked = FinancePaymentRules.Blocked(look, method, payDate, days);
        }
        return found;
    }

    public async Task<Result<Paginateable<List<FinancePaymentHoldDto>>>> Holds(Guid companyId, bool releasedToo, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(db.FinancePaymentHolds.AsNoTracking().Where(item => item.CompanyId == companyId && (releasedToo || item.ReleasedAt == null)).OrderBy(item => item.ReleasedAt != null).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new FinancePaymentHoldDto
            {
                Id = item.Id, PartyId = item.PartyId, Party = item.Party.Name, Document = item.EntryLine == null ? null : item.EntryLine.Document ?? item.EntryLine.Entry.Reason, IsWholeSupplier = item.EntryLineId == null, Reason = item.Reason,
                CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt, ReleasedBy = item.ReleasedBy == null ? null : item.ReleasedBy.FirstName + " " + item.ReleasedBy.LastName,
                ReleasedAt = item.ReleasedAt, ReleaseReason = item.ReleaseReason,
            }), page, pageSize);
    }

    /// <summary>Stops one bill, or everything owed to one supplier. A payment that is already approved stops too, when it is about to go to the bank.</summary>
    public Task<Result<Guid>> Hold(Guid companyId, CreateFinancePaymentHoldRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanHoldFinancePayment, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            if (!await db.FinanceParties.AnyAsync(item => item.Id == request.PartyId && item.CompanyId == companyId)) return Error.Validation("FinanceLedger.Party", "Choose a supplier of this company.");
            if (request.ItemId is { } line && !(await FinanceMatching.Items(db, companyId, [line])).Any(item => item.Signed < 0 && item.PartyId == request.PartyId)) return Error.Validation("FinanceLedger.Item", "Choose a bill of this supplier.");
            if (await db.FinancePaymentHolds.AnyAsync(other => other.CompanyId == companyId && other.ReleasedAt == null && other.PartyId == request.PartyId && other.EntryLineId == request.ItemId))
                return Error.Conflict("FinanceLedger.Held", "This is already stopped.");
            var hold = new FinancePaymentHold { Id = Guid.NewGuid(), CompanyId = companyId, PartyId = request.PartyId, EntryLineId = request.ItemId, Reason = reason, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinancePaymentHolds.Add(hold);
            await db.SaveChangesAsync();
            return hold.Id;
        });

    public Task<Result<Guid>> Release(Guid companyId, Guid id, FinanceReasonRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanReleaseFinancePaymentHold, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var hold = await db.FinancePaymentHolds.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (hold is null) return Error.NotFound("FinanceLedger.Hold", "The hold was not found.");
            if (hold.ReleasedAt is not null) return Error.Conflict("FinanceLedger.Held", "This is already released.");
            (hold.ReleasedAt, hold.ReleasedById, hold.ReleaseReason) = (DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Prepares payments from chosen bills, one for each supplier, account and currency. From now on no other payment can take these amounts.</summary>
    public Task<Result<Guid>> Create(Guid companyId, CreateFinancePaymentRunRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinancePaymentRun, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinancePaymentRuns.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            if (!Enum.IsDefined(request.Method)) return Error.Validation("FinanceLedger.Method", "Choose how the money is paid.");
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (request.PayDate < today || request.PayDate > today.AddYears(1)) return Error.Validation("FinanceLedger.PayDate", "Choose a payment day from today to one year ahead.");
            var wanted = request.Items ?? [];
            if (wanted.Count is < 1 or > 500 || wanted.DistinctBy(item => item.Id).Count() != wanted.Count) return Error.Validation("FinanceLedger.PaymentItems", "Choose from 1 to 500 different bills.");
            if (wanted.Any(item => item.Amount <= 0 || decimal.Round(item.Amount, 2) != item.Amount)) return Error.Validation("FinanceLedger.Amount", "Enter an amount above zero, with at most 2 decimals, for every bill.");
            var bank = await FinanceBankAccounts.InUse(db, companyId, request.BankAccountId);
            if (bank.IsFailure) return bank.Error;
            var bills = (await FinancePaymentRules.Look(db, companyId, wanted.Select(item => item.Id).ToList(), request.Method)).ToDictionary(item => item.Item.Id);
            var days = (await FinancePaymentSetup.Settings(db, companyId)).NewBankDetailDays;
            foreach (var item in wanted)
            {
                if (!bills.TryGetValue(item.Id, out var bill)) return Error.NotFound("FinanceLedger.Item", "A bill was not found.");
                if (FinancePaymentRules.Blocked(bill, request.Method, request.PayDate, days) is { } why) return Error.Conflict("FinanceLedger.PaymentBlocked", $"A bill cannot be paid: {why}");
                if (item.Amount > bill.Available) return Error.Conflict("FinanceLedger.PaymentAmount", $"Only {bill.Available:#,##0.00########} of a bill can still be paid. Refresh and try again.");
            }
            var number = (await db.FinancePaymentRuns.Where(item => item.CompanyId == companyId).MaxAsync(item => (int?)item.Number) ?? 0) + 1;
            var run = new FinancePaymentRun
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, Number = number, BankAccountId = bank.Value.Id, PayDate = request.PayDate, Method = request.Method, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            var names = await db.FinanceParties.Where(item => item.CompanyId == companyId).Select(item => new { item.Id, item.Name }).ToDictionaryAsync(item => item.Id, item => item.Name);
            foreach (var group in wanted.GroupBy(item => (Party: bills[item.Id].Item.PartyId!.Value, bills[item.Id].Item.AccountId, bills[item.Id].Item.CurrencyId)).OrderBy(group => names[group.Key.Party], StringComparer.OrdinalIgnoreCase).ThenBy(group => group.Key.AccountId).ThenBy(group => group.Key.CurrencyId))
                run.Payments.Add(new FinancePayment
                {
                    Id = Guid.NewGuid(), CompanyId = companyId, Order = run.Payments.Count + 1, Number = $"PAY{number:000000}-{run.Payments.Count + 1:00}", PartyId = group.Key.Party, AccountId = group.Key.AccountId, CurrencyId = group.Key.CurrencyId,
                    Amount = group.Sum(item => item.Amount), BankDetailId = bills[group.First().Id].Detail?.Id,
                    Items = group.Select(item => new FinancePaymentItem { Id = Guid.NewGuid(), CompanyId = companyId, EntryLineId = item.Id, Amount = item.Amount }).ToList(),
                });
            if (await FinancePaymentRules.OverLimit(db, ledger, await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId), bank.Value, run.Payments, request.PayDate, false) is { } over) return over;
            db.FinancePaymentRuns.Add(run);
            await db.SaveChangesAsync();
            return run.Id;
        });

    /// <summary>Approves the payments, except those the approver leaves out with a reason. Everything is checked again as it is now.</summary>
    public Task<Result<Guid>> Approve(Guid companyId, Guid id, ApproveFinancePaymentRunRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanApproveFinancePaymentRun, actor, companyId, async () =>
        {
            var found = await Waiting(companyId, id);
            if (found.IsFailure) return found.Error;
            var run = found.Value;
            if (run.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a payment run you prepared.");
            var (leave, reason) = ((request?.LeaveOut ?? []).ToHashSet(), FinanceBankAccounts.Text(request?.Reason));
            if (FinanceLedgerService.ReasonRefused(leave.Count > 0, reason) is { } refused) return refused;
            if (leave.Any(item => run.Payments.All(payment => payment.Id != item))) return Error.Validation("FinanceLedger.Payment", "A payment to leave out is not in this run.");
            var stay = run.Payments.Where(item => !leave.Contains(item.Id)).ToList();
            if (stay.Count == 0) return Error.Validation("FinanceLedger.Payment", "Every payment is left out. Reject the run instead.");
            var bank = await FinanceBankAccounts.InUse(db, companyId, run.BankAccountId);
            if (bank.IsFailure) return bank.Error;
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (await FinancePaymentRules.Refused(db, ledger, run, bank.Value, stay, run.PayDate > today ? run.PayDate : today, false) is { } blocked) return blocked;
            var now = DateTime.UtcNow;
            foreach (var payment in run.Payments.Except(stay)) (payment.Status, payment.EndReason, payment.EndedAt, payment.EndedById) = (FinancePaymentStatus.LeftOut, reason, now, actor);
            foreach (var payment in stay) payment.Status = FinancePaymentStatus.Approved;
            (run.Status, run.DecidedAt, run.DecidedById, run.DecisionReason) = (FinanceDecision.Approved, now, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Refuses a whole run and frees its bills. The person who prepared it may withdraw it this way too.</summary>
    public Task<Result<Guid>> Reject(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRejectFinancePaymentRun, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var found = await Waiting(companyId, id);
            if (found.IsFailure) return found.Error;
            var (run, now) = (found.Value, DateTime.UtcNow);
            foreach (var payment in run.Payments) (payment.Status, payment.EndReason, payment.EndedAt, payment.EndedById) = (FinancePaymentStatus.LeftOut, reason, now, actor);
            (run.Status, run.DecidedAt, run.DecidedById, run.DecisionReason) = (FinanceDecision.Rejected, now, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    private async Task<Result<FinancePaymentRun>> Waiting(Guid companyId, Guid id)
    {
        var run = await db.FinancePaymentRuns.Include(item => item.Payments).ThenInclude(item => item.Items).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (run is null) return NoRun;
        return run.Status == FinanceDecision.AwaitingApproval ? run : Error.Conflict("FinanceLedger.Decided", "This payment run is already decided.");
    }

    public async Task<Result<Paginateable<List<FinancePaymentRunSummaryDto>>>> List(Guid companyId, FinanceDecision? status, bool unfinished, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var runs = db.FinancePaymentRuns.AsNoTracking().Where(item => item.CompanyId == companyId && (status == null || item.Status == status) && (!unfinished || item.Payments.Any(payment => FinancePaymentRules.Live.Contains(payment.Status))));
        var found = await FinanceLedgerPages.Of(runs.OrderByDescending(item => item.Number).Select(item => new FinancePaymentRunSummaryDto
        {
            Id = item.Id, Number = item.Number, BankAccount = item.BankAccount.Name, PayDate = item.PayDate, Method = item.Method, Status = item.Status, Payments = item.Payments.Count,
            Unfinished = item.Payments.Count(payment => FinancePaymentRules.Live.Contains(payment.Status)), CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
        }), page, pageSize);
        var totals = await Totals(found.Data.Select(item => item.Id).ToList());
        foreach (var run in found.Data) run.Totals = totals.GetValueOrDefault(run.Id) ?? [];
        return found;
    }

    private async Task<Dictionary<Guid, List<FinanceCurrencyAmountDto>>> Totals(List<Guid> runs) =>
        (await db.FinancePayments.Where(item => runs.Contains(item.RunId)).GroupBy(item => new { item.RunId, item.Currency.Id, item.Currency.Name, item.Currency.Symbol }).Select(group => new { group.Key, Amount = group.Sum(item => item.Amount) }).ToListAsync())
        .GroupBy(item => item.Key.RunId).ToDictionary(group => group.Key, group => group.OrderBy(item => item.Key.Name).Select(item => new FinanceCurrencyAmountDto { Currency = new() { Id = item.Key.Id, Name = item.Key.Name, Symbol = item.Key.Symbol }, Amount = item.Amount }).ToList());

    public async Task<Result<FinancePaymentRunDto>> Run(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var run = await db.FinancePaymentRuns.AsNoTracking().Where(item => item.Id == id && item.CompanyId == companyId).Select(item => new FinancePaymentRunDto
        {
            Id = item.Id, Number = item.Number, BankAccountId = item.BankAccountId, BankAccount = item.BankAccount.Name, BankCurrency = new FinanceOptionDto { Id = item.BankAccount.Currency.Id, Name = item.BankAccount.Currency.Name, Symbol = item.BankAccount.Currency.Symbol },
            PayDate = item.PayDate, Method = item.Method, Status = item.Status, Payments = item.Payments.Count, Unfinished = item.Payments.Count(payment => FinancePaymentRules.Live.Contains(payment.Status)),
            CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt, DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason,
            DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, FileFormat = item.FileFormat, FileHash = item.FileHash, FileMadeAt = item.FileMadeAt,
            FileMadeBy = item.FileMadeBy == null ? null : item.FileMadeBy.FirstName + " " + item.FileMadeBy.LastName,
        }).FirstOrDefaultAsync();
        if (run is null) return NoRun;
        if (run.FileMadeAt is null) run.AccountFileFormat = (await FinancePaymentSetup.File(db, run.BankAccountId))?.Format;
        run.Totals = (await Totals([id])).GetValueOrDefault(id) ?? [];
        run.Lines = await db.FinancePayments.AsNoTracking().Where(item => item.RunId == id).OrderBy(item => item.Order).Select(item => new FinancePaymentDto
        {
            Id = item.Id, Number = item.Number, PartyId = item.PartyId, Party = item.Party.Name, Currency = new FinanceOptionDto { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol }, Amount = item.Amount, Status = item.Status,
            BankReference = item.BankReference, PaidOn = item.PaidOn, BankAmount = item.BankAmount, PaidBy = item.PaidBy == null ? null : item.PaidBy.FirstName + " " + item.PaidBy.LastName, EndReason = item.EndReason,
            EndedBy = item.EndedBy == null ? null : item.EndedBy.FirstName + " " + item.EndedBy.LastName, ReturnedOn = item.ReturnedOn,
            PaidEntryId = db.FinanceEntries.Where(entry => entry.EventId != null && entry.EventId == item.PaidEventId).Select(entry => (Guid?)entry.Id).FirstOrDefault(),
            ReturnedEntryId = db.FinanceEntries.Where(entry => entry.EventId != null && entry.EventId == item.ReturnedEventId).Select(entry => (Guid?)entry.Id).FirstOrDefault(),
            Items = item.Items.OrderBy(bill => bill.EntryLine.Entry.Number).ThenBy(bill => bill.EntryLine.Order).Select(bill => new FinancePaymentItemDto { Id = bill.EntryLineId, Document = bill.EntryLine.Document, Description = bill.EntryLine.Entry.Reason, DueDate = bill.EntryLine.DueDate, Amount = bill.Amount }).ToList(),
        }).ToListAsync();
        var details = await db.FinancePayments.AsNoTracking().Where(item => item.RunId == id && item.BankDetailId != null).Select(item => new { item.Id, item.BankDetail.BankName, item.BankDetail.AccountNumber, item.BankDetail.AccountName, item.BankDetail.DecidedAt, item.BankDetail.EndedAt }).ToDictionaryAsync(item => item.Id);
        var waiting = run.Lines.Where(item => item.Status is FinancePaymentStatus.Proposed or FinancePaymentStatus.Approved).ToList();
        var looks = (await FinancePaymentRules.Look(db, companyId, waiting.SelectMany(item => item.Items).Select(item => item.Id).Distinct().ToList(), run.Method, waiting.Select(item => item.Id).ToList())).ToDictionary(item => item.Item.Id);
        var settings = await FinancePaymentSetup.Settings(db, companyId);
        foreach (var payment in run.Lines)
        {
            var detail = details.GetValueOrDefault(payment.Id);
            if (detail is not null) payment.PaidTo = $"{detail.AccountName}, {detail.BankName}, {FinanceBankAccounts.Mask(detail.AccountNumber)}";
            if (!waiting.Contains(payment)) continue;
            payment.Warning = payment.Items.Select(item => looks.GetValueOrDefault(item.Id) is { } look ? FinancePaymentRules.Blocked(look, run.Method, run.PayDate, settings.NewBankDetailDays) ?? (item.Amount > look.Available ? "Less is open on a bill than this payment takes." : null) : null).FirstOrDefault(item => item is not null)
                ?? (detail?.EndedAt is not null ? "The bank details it was prepared with are no longer in use." : detail?.DecidedAt > DateTime.UtcNow.AddDays(-settings.NewBankDetailWarningDays) ? $"New bank details, approved on {detail.DecidedAt:d MMMM yyyy}." : null);
        }
        return run;
    }
}
