using System.Text.Json;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Money customers paid into a bank account, and money moved between the company's own accounts. Each is posted when it is recorded, or,
/// in a company that asks for it, when another person approves it. The bank statement proves it later. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceReceipts(ApplicationDbContext db, FinanceLedgerService ledger, FinanceEvents events, FinanceOpenItems openItems)
{
    public async Task<Result<Paginateable<List<FinanceReceiptDto>>>> List(Guid companyId, Guid? bankAccountId, string searchQuery, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var search = searchQuery?.Trim().ToLower();
        var rows = db.FinanceReceipts.AsNoTracking().Where(item => item.CompanyId == companyId && (bankAccountId == null || item.BankAccountId == bankAccountId));
        if (!string.IsNullOrEmpty(search)) rows = rows.Where(item => item.Party.Name.ToLower().Contains(search) || item.Reference.ToLower().Contains(search));
        return await FinanceLedgerPages.Of(rows.OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceReceiptDto
        {
            Id = item.Id, Date = item.Date, PartyId = item.PartyId, Party = item.Party.Name, BankAccount = item.BankAccount.Name, Currency = new FinanceOptionDto { Id = item.BankAccount.Currency.Id, Name = item.BankAccount.Currency.Name, Symbol = item.BankAccount.Currency.Symbol },
            Method = item.Method, Amount = item.Amount, Reference = item.Reference, EntryId = db.FinanceEntries.Where(entry => entry.EventId == item.EventId).Select(entry => entry.Id).First(),
            EntryNumber = db.FinanceEntries.Where(entry => entry.EventId == item.EventId).Select(entry => entry.Number!.Value).First(), CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, ReturnedOn = item.ReturnedOn, ReturnReason = item.ReturnReason,
        }), page, pageSize);
    }

    /// <summary>Records money from a customer and posts it. What the chosen invoices do not take stays on the customer's account, to match later.</summary>
    public Task<Result<FinanceMoneyRecordedDto>> Record(Guid companyId, CreateFinanceReceiptRequest request, Guid actor) =>
        FinanceLedgerWork.Write<FinanceMoneyRecordedDto>(db, PermissionKeys.CanRecordFinanceReceipt, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinanceReceipts.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return new FinanceMoneyRecordedDto { Id = sent };
            if (await Asked(companyId, request.RequestId) is { } asked) return asked;
            return await Receive(companyId, request, actor, !(await FinancePaymentSetup.Settings(db, companyId)).ReceiptsNeedApproval);
        });

    /// <summary>Checks a receipt, and posts it or keeps it for a second person.</summary>
    private async Task<Result<FinanceMoneyRecordedDto>> Receive(Guid companyId, CreateFinanceReceiptRequest request, Guid actor, bool post)
    {
        var found = await FinanceBankAccounts.InUse(db, companyId, request.BankAccountId);
        if (found.IsFailure) return found.Error;
        var bank = found.Value;
        if (!Enum.IsDefined(request.Method)) return Error.Validation("FinanceLedger.Method", "Choose how the money was paid.");
        var party = await db.FinanceParties.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.PartyId && item.CompanyId == companyId);
        var waiting = db.FinanceMoneyRequests.Where(item => item.CompanyId == companyId && item.RequestId != request.RequestId && item.Status == FinanceDecision.AwaitingApproval && item.Kind == FinanceMoneyRequestKind.Receipt);
        if (party is null) return Error.Validation("FinanceLedger.Party", "Choose a customer of this company.");
        var (date, amount, reference) = (request.Date, request.Amount, FinanceBankAccounts.Text(request.Reference));
        if (request.StatementLineId is { } shown)
        {
            var line = await FinanceBankBooks.FreeLine(db, bank, shown);
            if (line.IsFailure) return line.Error;
            if (line.Value.Amount <= 0) return Error.Validation("FinanceLedger.BankLine", "Money went out on this line of the bank, so it is not a receipt.");
            if (await waiting.AnyAsync(item => item.StatementLineId == shown)) return Error.Conflict("FinanceLedger.ReceiptTwice", "A receipt for this line of the bank already waits for approval.");
            (date, amount) = (line.Value.Date, line.Value.Amount);
            reference ??= FinanceBankAccounts.Text(line.Value.Reference) ?? FinanceBankAccounts.Text(line.Value.Description);
            if (reference?.Length > 100) reference = reference[..100];
        }
        if (amount <= 0 || decimal.Round(amount, 2) != amount) return Error.Validation("FinanceLedger.Amount", "Enter an amount above zero, with at most 2 decimals.");
        if (date > DateOnly.FromDateTime(DateTime.UtcNow)) return Error.Validation("FinanceLedger.ReceiptDate", "Choose the day the money arrived, not later than today.");
        if (reference is not { Length: <= 100 }) return Error.Validation("FinanceLedger.Reference", "Enter the reference of the payment, such as the cheque number or what the bank shows, within 100 characters.");
        if (await db.FinanceReceipts.AnyAsync(item => item.BankAccountId == bank.Id && item.PartyId == party.Id && item.Date == date && item.Amount == amount && item.Reference == reference && item.ReturnedOn == null)
            || await waiting.AnyAsync(item => item.BankAccountId == bank.Id && item.PartyId == party.Id && item.Date == date && item.Amount == amount && item.Reference == reference))
            return Error.Conflict("FinanceLedger.ReceiptTwice", "The same amount from this customer, on this day and with this reference, is already recorded. Use another reference if it is a different payment.");
        var settles = await Invoices(companyId, bank, party.Id, amount, date, request.Items ?? []);
        if (settles.IsFailure) return settles.Error;
        if (!post)
            return await Wait(new FinanceMoneyRequest
            {
                CompanyId = companyId, RequestId = request.RequestId, Kind = FinanceMoneyRequestKind.Receipt, Content = JsonSerializer.Serialize(request), BankAccountId = bank.Id, PartyId = party.Id, StatementLineId = request.StatementLineId,
                Date = date, Amount = amount, Reference = reference, CreatedById = actor,
            });

        var receipt = new FinanceReceipt
        {
            Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, BankAccountId = bank.Id, PartyId = party.Id, Date = date, Method = request.Method, Amount = amount, Reference = reference, CreatedAt = DateTime.UtcNow, CreatedById = actor,
        };
        var fact = new FinanceEvent
        {
            CompanyId = companyId, Type = FinanceEventType.CustomerPaid, SourceKey = $"receipt:{receipt.Id}:received", EffectKey = $"receipt:{receipt.Id}:received", Date = date, CreatedById = actor, Reference = reference, Description = $"Received from {party.Name}",
            PartyKey = party.Key, PartyName = party.Name, BankAccountId = bank.Id, Amounts = [new() { Name = "received", Amount = amount, CurrencyId = bank.CurrencyId }], Settles = settles.Value,
        };
        if (await FinancePayments.Posted(events, fact) is { } refused) return refused;
        receipt.EventId = fact.Id;
        db.FinanceReceipts.Add(receipt);
        await db.SaveChangesAsync();
        if (request.StatementLineId is { } seen && await FinanceBankBooks.MatchPosted(db, bank, seen, [fact.Id], actor) is { } unmatched) return unmatched;
        return new FinanceMoneyRecordedDto { Id = receipt.Id };
    }

    /// <summary>What was already sent with this request number and waits, or was decided.</summary>
    private Task<FinanceMoneyRecordedDto> Asked(Guid companyId, Guid requestId) =>
        db.FinanceMoneyRequests.Where(item => item.CompanyId == companyId && item.RequestId == requestId).Select(item => new FinanceMoneyRecordedDto { Id = item.Id, Waits = item.Status == FinanceDecision.AwaitingApproval }).FirstOrDefaultAsync();

    private async Task<Result<FinanceMoneyRecordedDto>> Wait(FinanceMoneyRequest request)
    {
        (request.Id, request.CreatedAt) = (Guid.NewGuid(), DateTime.UtcNow);
        db.FinanceMoneyRequests.Add(request);
        await db.SaveChangesAsync();
        return new FinanceMoneyRecordedDto { Id = request.Id, Waits = true };
    }

    /// <summary>Receipts or transfers that a second person must approve, or decided. The waiting ones come first.</summary>
    public async Task<Result<Paginateable<List<FinanceMoneyRequestDto>>>> Requests(Guid companyId, FinanceMoneyRequestKind kind, FinanceDecision? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rows = db.FinanceMoneyRequests.AsNoTracking().Where(item => item.CompanyId == companyId && item.Kind == kind && (status == null || item.Status == status));
        return await FinanceLedgerPages.Of(rows.OrderBy(item => item.Status != FinanceDecision.AwaitingApproval).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceMoneyRequestDto
        {
            Id = item.Id, Date = item.Date, Party = item.Party == null ? null : item.Party.Name, BankAccount = item.BankAccount.Name, Currency = new FinanceOptionDto { Id = item.BankAccount.Currency.Id, Name = item.BankAccount.Currency.Name, Symbol = item.BankAccount.Currency.Symbol },
            Amount = item.Amount, ToBankAccount = item.ToBankAccount == null ? null : item.ToBankAccount.Name, ToCurrency = item.ToBankAccount == null ? null : new FinanceOptionDto { Id = item.ToBankAccount.Currency.Id, Name = item.ToBankAccount.Currency.Name, Symbol = item.ToBankAccount.Currency.Symbol },
            ReceivedAmount = item.ReceivedAmount, Reference = item.Reference, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
            DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason,
        }), page, pageSize);
    }

    /// <summary>Approves or rejects a waiting receipt or transfer. An approved one is checked again as if it were new, and then posted.</summary>
    public Task<Result<Guid>> Decide(Guid companyId, FinanceMoneyRequestKind kind, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, (kind, decision) switch
        {
            (FinanceMoneyRequestKind.Receipt, FinanceDecision.Approved) => PermissionKeys.CanApproveFinanceReceipt,
            (FinanceMoneyRequestKind.Receipt, _) => PermissionKeys.CanRejectFinanceReceipt,
            (_, FinanceDecision.Approved) => PermissionKeys.CanApproveFinanceBankTransfer,
            _ => PermissionKeys.CanRejectFinanceBankTransfer,
        }, actor, companyId, async () =>
        {
            var asked = await db.FinanceMoneyRequests.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.Kind == kind);
            if (asked is null) return Error.NotFound("FinanceLedger.MoneyRequest", "This was not found among what waits for approval.");
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (FinancePaymentSetup.Undecidable(asked.Status, asked.CreatedById, decision, reason, actor) is { } refused) return refused;
            if (decision == FinanceDecision.Approved)
            {
                var posted = kind == FinanceMoneyRequestKind.Receipt ? await Receive(companyId, JsonSerializer.Deserialize<CreateFinanceReceiptRequest>(asked.Content), asked.CreatedById, true)
                    : await Move(companyId, JsonSerializer.Deserialize<RecordFinanceBankTransferRequest>(asked.Content), asked.CreatedById, true);
                if (posted.IsFailure) return posted.Error;
            }
            (asked.Status, asked.DecidedAt, asked.DecidedById, asked.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>What the receipt settles: open invoices of this customer, in one currency, and no more than was paid.</summary>
    private async Task<Result<List<FinanceEventSettles>>> Invoices(Guid companyId, FinanceCompanyBankAccount bank, Guid party, decimal received, DateOnly date, List<FinancePaymentRequestItem> chosen)
    {
        if (chosen.Count == 0) return new List<FinanceEventSettles>();
        if (chosen.Count > 200 || chosen.DistinctBy(item => item.Id).Count() != chosen.Count) return Error.Validation("FinanceLedger.PaymentItems", "Choose at most 200 different invoices.");
        var states = await FinanceMatching.Items(db, companyId, chosen.Select(item => item.Id).ToList());
        var accounts = states.Select(item => item.AccountId).Distinct().ToList();
        if (states.Count != chosen.Count || states.Any(item => item.PartyId != party || item.Signed < 0) || await db.FinanceAccounts.AnyAsync(item => accounts.Contains(item.Id) && item.Control != FinanceAccountRole.Customers))
            return Error.Validation("FinanceLedger.Item", "Choose open invoices of this customer.");
        if (states.DistinctBy(item => item.CurrencyId).Count() != 1) return Error.Validation("FinanceLedger.Item", "Choose invoices in one currency. Record the others as another receipt, or match them later.");
        foreach (var item in chosen)
        {
            if (item.Amount <= 0 || decimal.Round(item.Amount, 2) != item.Amount) return Error.Validation("FinanceLedger.Amount", "Enter an amount above zero, with at most 2 decimals, for every invoice.");
            if (states.Single(other => other.Id == item.Id).CurrencyOpen is var open && item.Amount > open) return Error.Conflict("FinanceLedger.MatchAmount", $"Only {open:#,##0.00########} of an invoice is still open. Refresh and try again.");
        }
        var (total, currency) = (chosen.Sum(item => item.Amount), states[0].CurrencyId);
        if (currency == bank.CurrencyId && total > received) return Error.Validation("FinanceLedger.MatchAmount", $"The invoices take {total:#,##0.00}, and {received:#,##0.00} was received.");
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        if (await FinancePaymentRules.FarFromRate(db, ledger, company, bank, received, currency, total, date) is { } far) return far;
        return chosen.Select(item => new FinanceEventSettles { EntryLineId = item.Id, Amount = item.Amount }).ToList();
    }

    /// <summary>A cheque bounced or a transfer was taken back, all of it. The invoices it paid are open again from that day.</summary>
    public Task<Result<Guid>> Return(Guid companyId, Guid id, ReturnFinancePaymentRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRecordFinanceReceiptReturn, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var receipt = await db.FinanceReceipts.Include(item => item.Party).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (receipt is null) return Error.NotFound("FinanceLedger.Receipt", "The receipt was not found.");
            if (receipt.ReturnedOn is not null) return Error.Conflict("FinanceLedger.PaymentStep", "This receipt is already returned.");
            var bank = await db.FinanceBankAccounts.AsNoTracking().SingleAsync(item => item.Id == receipt.BankAccountId);
            var back = await FinancePayments.MoneyBack(db, events, openItems, bank, FinanceEventType.CustomerPaymentReturned, receipt.EventId, receipt.Date, receipt.Amount, $"receipt:{id}:returned", receipt.Reference, $"Payment of {receipt.Party.Name} went back",
                receipt.Party, request.Date, request.StatementLineId, reason, actor);
            if (back.IsFailure) return back.Error;
            (receipt.ReturnedOn, receipt.ReturnedEventId, receipt.ReturnReason, receipt.ReturnedAt, receipt.ReturnedById) = (back.Value.Date, back.Value.Fact, reason, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>
    /// Records money moved between two of the company's accounts. It leaves one on its day and reaches the other on its own day; in
    /// between it is on an account of its own, so neither bank account is wrong at a month end.
    /// </summary>
    public Task<Result<FinanceMoneyRecordedDto>> Transfer(Guid companyId, RecordFinanceBankTransferRequest request, Guid actor) =>
        FinanceLedgerWork.Write<FinanceMoneyRecordedDto>(db, PermissionKeys.CanRecordFinanceBankTransfer, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinanceEvents.Where(item => item.CompanyId == companyId && item.SourceKey == $"transfer:{request.RequestId}:sent").Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } done) return new FinanceMoneyRecordedDto { Id = done };
            if (await Asked(companyId, request.RequestId) is { } asked) return asked;
            return await Move(companyId, request, actor, !(await FinancePaymentSetup.Settings(db, companyId)).TransfersNeedApproval);
        });

    /// <summary>Checks a transfer, and posts it or keeps it for a second person.</summary>
    private async Task<Result<FinanceMoneyRecordedDto>> Move(Guid companyId, RecordFinanceBankTransferRequest request, Guid actor, bool post)
    {
        var key = $"transfer:{request.RequestId}";
        var (from, to) = (await FinanceBankAccounts.InUse(db, companyId, request.FromId), await FinanceBankAccounts.InUse(db, companyId, request.ToId));
        if (from.IsFailure) return from.Error;
        if (to.IsFailure) return to.Error;
        if (request.FromId == request.ToId) return Error.Validation("FinanceLedger.Transfer", "Choose two different bank accounts.");
        if (request.SentAmount <= 0 || request.ReceivedAmount <= 0 || decimal.Round(request.SentAmount, 2) != request.SentAmount || decimal.Round(request.ReceivedAmount, 2) != request.ReceivedAmount)
            return Error.Validation("FinanceLedger.Amount", "Enter both amounts, above zero, with at most 2 decimals.");
        if (request.ReceivedOn < request.SentOn || request.ReceivedOn > DateOnly.FromDateTime(DateTime.UtcNow)) return Error.Validation("FinanceLedger.TransferDate", "The money arrives on the day it left or later, and not after today.");
        if (from.Value.CurrencyId == to.Value.CurrencyId && request.SentAmount != request.ReceivedAmount) return Error.Validation("FinanceLedger.Transfer", "In one currency both amounts are the same. Record a charge of the bank by itself.");
        var reference = FinanceBankAccounts.Text(request.Reference);
        if (reference?.Length > 100) return Error.Validation("FinanceLedger.Reference", "Keep the reference within 100 characters.");
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        if (await FinancePaymentRules.FarFromRate(db, ledger, company, to.Value, request.ReceivedAmount, from.Value.CurrencyId, request.SentAmount, request.ReceivedOn) is { } far) return far;
        if (!post)
            return await Wait(new FinanceMoneyRequest
            {
                CompanyId = companyId, RequestId = request.RequestId, Kind = FinanceMoneyRequestKind.Transfer, Content = JsonSerializer.Serialize(request), BankAccountId = request.FromId, ToBankAccountId = request.ToId, Date = request.SentOn,
                Amount = request.SentAmount, ReceivedAmount = request.ReceivedAmount, Reference = reference, CreatedById = actor,
            });
        var words = $"Transfer from {from.Value.Name} to {to.Value.Name}";
        FinanceEvent Fact(FinanceEventType type, string step, DateOnly date, Guid bank, params FinanceEventAmount[] amounts) => new()
        {
            Id = Guid.NewGuid(), CompanyId = companyId, Type = type, SourceKey = $"{key}:{step}", EffectKey = $"{key}:{step}", Date = date, CreatedById = actor, Reference = reference, Description = words, BankAccountId = bank, Amounts = [.. amounts],
        };
        var out_ = Fact(FinanceEventType.BankTransferSent, "sent", request.SentOn, request.FromId, new FinanceEventAmount { Name = "sent", Amount = request.SentAmount, CurrencyId = from.Value.CurrencyId });
        if (await FinancePayments.Posted(events, out_) is { } refused) return refused;
        // What arrives takes away exactly what was sent, at the value it was sent at. Any rate difference is an exchange difference.
        var value = await db.FinanceEntryLines.Where(item => item.Entry.EventId == out_.Id && item.AccountId == from.Value.LedgerAccountId).SumAsync(item => item.Credit);
        var into = Fact(FinanceEventType.BankTransferReceived, "received", request.ReceivedOn, request.ToId, new FinanceEventAmount { Name = "received", Amount = request.ReceivedAmount, CurrencyId = to.Value.CurrencyId },
            new FinanceEventAmount { Name = "sent", Amount = value, CurrencyId = company.LedgerCurrencyId });
        return await FinancePayments.Posted(events, into) is { } unposted ? unposted : new FinanceMoneyRecordedDto { Id = out_.Id };
    }

    public async Task<Result<Paginateable<List<FinanceBankTransferDto>>>> Transfers(Guid companyId, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var sent = await FinanceLedgerPages.Of(db.FinanceEvents.AsNoTracking().Include(item => item.CreatedBy).Where(item => item.CompanyId == companyId && item.Type == FinanceEventType.BankTransferSent && item.Status == FinanceEventStatus.Posted)
            .OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id), page, pageSize);
        var keys = sent.Data.Select(item => item.SourceKey.Replace(":sent", ":received")).ToList();
        var received = await db.FinanceEvents.AsNoTracking().Where(item => item.CompanyId == companyId && keys.Contains(item.SourceKey)).ToDictionaryAsync(item => item.SourceKey);
        var facts = sent.Data.Concat(received.Values).Select(item => item.Id).ToList();
        var entries = await db.FinanceEntries.Where(item => item.EventId != null && facts.Contains(item.EventId.Value)).ToDictionaryAsync(item => item.EventId!.Value, item => item.Id);
        var banks = await db.FinanceBankAccounts.AsNoTracking().Include(item => item.Currency).Where(item => item.CompanyId == companyId).ToDictionaryAsync(item => item.Id);
        static FinanceOptionDto Currency(FinanceCompanyBankAccount bank) => new() { Id = bank.Currency.Id, Name = bank.Currency.Name, Symbol = bank.Currency.Symbol };
        return new Paginateable<List<FinanceBankTransferDto>>
        {
            PageIndex = sent.PageIndex, PageCount = sent.PageCount, TotalRecordCount = sent.TotalRecordCount, NumberOfPagesToShow = sent.NumberOfPagesToShow, StartPageIndex = sent.StartPageIndex, StopPageIndex = sent.StopPageIndex,
            Data = sent.Data.Select(item =>
            {
                var other = received[item.SourceKey.Replace(":sent", ":received")];
                var (from, to) = (banks[item.BankAccountId!.Value], banks[other.BankAccountId!.Value]);
                return new FinanceBankTransferDto
                {
                    Id = item.Id, From = from.Name, To = to.Name, SentOn = item.Date, SentAmount = item.Amounts.Single(row => row.Name == "sent").Amount, SentCurrency = Currency(from), ReceivedOn = other.Date,
                    ReceivedAmount = other.Amounts.Single(row => row.Name == "received").Amount, ReceivedCurrency = Currency(to), Reference = item.Reference, SentEntryId = entries[item.Id], ReceivedEntryId = entries[other.Id],
                    CreatedBy = $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}", CreatedAt = item.CreatedAt,
                };
            }).ToList(),
        };
    }
}
