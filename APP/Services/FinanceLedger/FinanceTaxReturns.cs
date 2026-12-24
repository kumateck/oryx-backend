using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Monthly returns, the entry that settles each one, the lock on a filed month, and payments to the tax office. ORYX files nothing and
/// moves no money: a person does, and records it here. See docs/finance-ledger.md.
/// </summary>
public sealed class FinanceTaxReturns(ApplicationDbContext db, FinanceLedgerService ledger)
{
    private static readonly Error NoReturn = Error.NotFound("FinanceLedger.TaxReturn", "The return was not found.");
    private static readonly Error Changed = Error.Conflict("FinanceLedger.Changed", "Tax was posted or a proof was added since this return was prepared. Reject it and prepare it again.");
    private static readonly Error NoRequest = Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");

    private sealed record Row(Guid Id, DateOnly Date, FinanceTaxKind Kind, FinanceTaxTreatment Treatment, FinanceTaxRecovery Recovery, bool Claimable, Guid DocumentId, decimal TaxBase, decimal TaxAmount,
        string Evidence, Guid? AccountId, decimal Signed);

    /// <summary>What a return holds: its figures, the lines it takes, and what is left on the accounts.</summary>
    private sealed record Made(FinanceTaxReturnFigures Figures, List<Row> Lines, List<Row> WithoutProof, decimal LostLedger, decimal ExpiredLedger);

    public async Task<Result<List<FinanceTaxReturnChoiceDto>>> Kinds(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return (await FinanceTaxCodes.Pack(db, companyId))?.Returns.Select(item => new FinanceTaxReturnChoiceDto { Key = item.Key, Name = item.Name }).ToList() ?? [];
    }

    public async Task<Result<List<FinanceTaxReturnDto>>> List(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var returns = await db.FinanceTaxReturns.AsNoTracking().Include(item => item.CreatedBy).Include(item => item.DecidedBy).Include(item => item.Entry).Where(item => item.CompanyId == companyId).ToListAsync();
        var payments = await Payments(companyId).Where(item => item.ReturnId != null).ToListAsync();
        var payable = await Payable(companyId);
        return returns.OrderByDescending(item => item.ToDate).ThenBy(item => item.Name).ThenByDescending(item => item.CreatedAt).Select(item => new FinanceTaxReturnDto
        {
            Id = item.Id, Return = item.Return, Name = item.Name, Notice = FinanceTaxCodes.Notice, FromDate = item.FromDate, ToDate = item.ToDate, DueDate = item.DueDate, Due = item.Due, Charged = item.Charged,
            Claimed = item.Claimed, Withheld = item.Withheld, Lost = item.Lost, Expired = item.Expired, TaxableSales = item.TaxableSales, AllSales = item.AllSales, Status = item.Status,
            Entry = item.Entry is null ? null : new() { Id = item.Entry.Id, Number = item.Entry.Number, Status = item.Entry.Status },
            Payable = payable.TryGetValue(item.Id, out var owed) ? owed.Tax : 0, Paid = payments.Where(paid => paid.ReturnId == item.Id && paid.Entry.Status == FinanceEntryStatus.Posted).Sum(paid => paid.Amount),
            CreatedById = item.CreatedById, CreatedBy = $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}", DecidedBy = item.DecidedBy is null ? null : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}",
            DecisionReason = item.DecisionReason, FiledReference = item.FiledReference, FiledOn = item.FiledOn,
        }).ToList();
    }

    public async Task<Result<FinanceTaxReturnPreviewDto>> Preview(Guid companyId, string key, DateOnly month, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var rule = (await FinanceTaxCodes.Pack(db, companyId))?.Returns.FirstOrDefault(item => item.Key == key);
        if (rule is null) return NoReturn;
        var made = await Make(companyId, rule, month);
        var (figures, ids) = (made.Figures, made.Lines.Select(item => item.Id).ToList());
        var lines = await db.FinanceTaxLines.AsNoTracking().Include(item => item.Code).Where(item => ids.Contains(item.Id)).ToListAsync();
        return new FinanceTaxReturnPreviewDto
        {
            Return = rule.Key, Name = rule.Name, Notice = FinanceTaxCodes.Notice, FromDate = figures.FromDate, ToDate = figures.ToDate, DueDate = figures.DueDate, Due = figures.Due, Charged = figures.Charged, Claimed = figures.Claimed,
            Withheld = figures.Withheld, Lost = figures.Lost, Expired = figures.Expired, TaxableSales = figures.TaxableSales, AllSales = figures.AllSales, LineCount = ids.Count,
            WithoutInvoice = made.WithoutProof.DistinctBy(item => item.DocumentId).Count(), WithoutInvoiceAmount = made.WithoutProof.Sum(item => item.TaxAmount), Totals = FinanceTaxReports.Totals(lines),
        };
    }

    /// <summary>Prepares the return and its settling entry. Another person approves both together.</summary>
    public Task<Result<Guid>> Prepare(Guid companyId, PrepareFinanceTaxReturnRequest request, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceTaxReturn, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceTaxReturns.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var rule = (await FinanceTaxCodes.Pack(db, companyId))?.Returns.FirstOrDefault(item => item.Key == request.Return);
            if (rule is null) return NoReturn;
            var made = await Make(companyId, rule, request.Month);
            var figures = made.Figures;
            if (figures.ToDate >= today) return Error.Validation("FinanceLedger.TaxPeriod", "This month has not ended yet.");
            if (request.EntryDate < figures.ToDate) return Error.Validation("FinanceLedger.TaxPeriod", "The settling entry cannot be dated before the last day of the month.");
            var others = await db.FinanceTaxReturns.AsNoTracking().Where(item => item.CompanyId == companyId && item.Return == rule.Key && item.Status != FinanceDecision.Rejected).ToListAsync();
            if (others.Any(item => item.Status == FinanceDecision.AwaitingApproval)) return Error.Conflict("FinanceLedger.TaxReturnWaiting", $"A {rule.Name} is already waiting for approval. Decide it first.");
            if (others.Count > 0 && others.Max(item => item.ToDate).AddDays(1) != figures.FromDate)
                return Error.Conflict("FinanceLedger.TaxPeriod", $"The next {rule.Name} is for {others.Max(item => item.ToDate).AddDays(1):MMMM yyyy}.");
            var filing = new FinanceTaxReturn
            {
                Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, Return = rule.Key, Name = rule.Name, FromDate = figures.FromDate, ToDate = figures.ToDate, DueDate = figures.DueDate,
                Due = figures.Due, Charged = figures.Charged, Claimed = figures.Claimed, Withheld = figures.Withheld, Lost = figures.Lost, Expired = figures.Expired, TaxableSales = figures.TaxableSales,
                AllSales = figures.AllSales, LineCount = made.Lines.Count, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            var entry = await Settling(companyId, filing, made, request.EntryDate, actor);
            if (entry.IsFailure) return entry.Error;
            if (entry.Value is not null) { db.FinanceEntries.Add(entry.Value); filing.EntryId = entry.Value.Id; await db.SaveChangesAsync(); }
            db.FinanceTaxReturns.Add(filing);
            await db.SaveChangesAsync();
            return filing.Id;
        });

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinanceTaxReturn : PermissionKeys.CanRejectFinanceTaxReturn, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var filing = await db.FinanceTaxReturns.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (filing is null) return NoReturn;
            if (filing.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This return is already decided.");
            var entry = filing.EntryId is { } entryId ? await db.FinanceEntries.SingleAsync(item => item.Id == entryId) : null;
            if (decision == FinanceDecision.Approved)
            {
                if (filing.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a return you prepared.");
                var rule = (await FinanceTaxCodes.Pack(db, companyId))?.Returns.FirstOrDefault(item => item.Key == filing.Return);
                if (rule is null) return NoReturn;
                var made = await Make(companyId, rule, filing.FromDate);
                if (made.Lines.Count != filing.LineCount || made.Figures.Due != filing.Due || made.Figures.Lost != filing.Lost || made.Figures.Expired != filing.Expired) return Changed;
                if (entry is not null)
                {
                    var posted = await ledger.PostWaiting(companyId, entry, actor);
                    if (posted.IsFailure) return posted.Error;
                }
                db.FinanceTaxReturnLines.AddRange(made.Lines.Select(item => new FinanceTaxReturnLine { Id = Guid.NewGuid(), CompanyId = companyId, ReturnId = filing.Id, TaxLineId = item.Id }));
                await db.SaveChangesAsync();
            }
            else if (entry is not null) (entry.Status, entry.DecidedAt, entry.DecidedById, entry.DecisionReason) = (FinanceEntryStatus.Rejected, DateTime.UtcNow, actor, reason);
            (filing.Status, filing.DecidedAt, filing.DecidedById, filing.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return filing.Id;
        });

    /// <summary>Notes the receipt of the tax office for a return a person filed there.</summary>
    public Task<Result<Guid>> RecordFiling(Guid companyId, Guid id, RecordFinanceTaxFilingRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRecordFinanceTaxFiling, actor, companyId, async () =>
        {
            var reference = request.Reference?.Trim();
            if (string.IsNullOrEmpty(reference) || reference.Length > 100) return Error.Validation("FinanceLedger.TaxFiling", "Enter the receipt number of the tax office, within 100 characters.");
            var filing = await db.FinanceTaxReturns.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (filing is null) return NoReturn;
            if (filing.Status != FinanceDecision.Approved) return Error.Conflict("FinanceLedger.TaxFiling", "Only an approved return can be filed.");
            if (filing.FiledReference is not null) return Error.Conflict("FinanceLedger.TaxFiling", $"This return is already noted as filed, with receipt {filing.FiledReference}.");
            if (request.Date <= filing.ToDate) return Error.Validation("FinanceLedger.TaxFiling", "The day of filing is after the month it is for.");
            (filing.FiledReference, filing.FiledOn, filing.FiledById) = (reference, request.Date, actor);
            await db.SaveChangesAsync();
            return filing.Id;
        });

    /// <summary>The figures and lines of a return for one month, from posted entries that no return took yet.</summary>
    private async Task<Made> Make(Guid companyId, FinancePackTaxReturnDto rule, DateOnly month)
    {
        DateOnly from = new(month.Year, month.Month, 1), to = from.AddMonths(1).AddDays(-1);
        var rows = await db.FinanceTaxLines.AsNoTracking().Where(item => item.CompanyId == companyId && item.Code.Return == rule.Key && item.Entry.Status == FinanceEntryStatus.Posted && item.Entry.Date <= to
                && !db.FinanceTaxReturnLines.Any(taken => taken.TaxLineId == item.Id))
            .Select(item => new Row(item.Id, item.Entry.Date, item.Code.Kind, item.Code.Treatment, item.Code.Recovery, item.Claimable, item.DocumentId, item.TaxBase, item.TaxAmount, item.Evidence,
                item.EntryLine == null ? null : item.EntryLine.AccountId, item.EntryLine == null ? 0 : item.EntryLine.Debit - item.EntryLine.Credit)).ToListAsync();
        bool Claims(Row row) => FinanceTaxes.OnPurchase(row.Kind) && row.Claimable && row.TaxAmount != 0;
        // The time to claim ends inside the month, so the whole month is too late. A purchase in the month itself never is.
        var expired = rows.Where(row => Claims(row) && rule.ClaimMonths is { } months && row.Date.AddMonths(months) < to).ToList();
        var withoutProof = rows.Except(expired).Where(row => (Claims(row) || row.Kind == FinanceTaxKind.WithheldByCustomer) && row.Evidence is null).ToList();
        var taken = rows.Except(expired).Except(withoutProof).ToList();
        var sales = taken.Where(row => row.Kind == FinanceTaxKind.Sale).DistinctBy(row => row.DocumentId).ToList();
        var (taxable, all) = (sales.Where(row => row.Treatment != FinanceTaxTreatment.Exempt).Sum(row => row.TaxBase), sales.Sum(row => row.TaxBase));
        var shared = taken.Where(row => Claims(row) && row.Recovery == FinanceTaxRecovery.Shared).ToList();
        // Without sales there is no share to work out, so shared tax waits for a month that has them.
        if (all <= 0) { taken = taken.Except(shared).ToList(); shared = []; }
        var share = Share(taxable, all, rule);
        var sharedTax = shared.Sum(row => row.TaxAmount);
        var lost = sharedTax - Math.Round(sharedTax * share, 2, MidpointRounding.AwayFromZero);
        var decimals = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.LedgerDecimals).SingleAsync();
        var sharedLedger = shared.Sum(row => row.Signed);
        var charged = taken.Where(row => row.Kind is FinanceTaxKind.Sale or FinanceTaxKind.WithheldFromSupplier).Sum(row => row.TaxAmount);
        var claimed = taken.Where(Claims).Sum(row => row.TaxAmount) - lost;
        var withheld = taken.Where(row => row.Kind == FinanceTaxKind.WithheldByCustomer).Sum(row => row.TaxAmount);
        var figures = new FinanceTaxReturnFigures
        {
            FromDate = from, ToDate = to, DueDate = DueDate(rule, to), Charged = charged, Claimed = claimed, Withheld = withheld, Due = charged - claimed - withheld, Lost = lost,
            Expired = expired.Sum(row => row.TaxAmount), TaxableSales = taxable, AllSales = all,
        };
        return new(figures, [.. taken, .. expired], withoutProof, sharedLedger - Math.Round(sharedLedger * share, decimals, MidpointRounding.AwayFromZero), expired.Sum(row => row.Signed));
    }

    /// <summary>The part of shared purchase tax that can be claimed: taxable sales over all sales, with the limits of the country.</summary>
    internal static decimal Share(decimal taxable, decimal all, FinancePackTaxReturnDto rule)
    {
        if (all <= 0) return 0;
        var share = Math.Clamp(taxable / all, 0, 1);
        return share * 100 < rule.NothingBelow ? 0 : share * 100 > rule.AllAbove ? 1 : share;
    }

    /// <summary>A fixed day of the next month, or its last working day. Public holidays are not known here.</summary>
    internal static DateOnly DueDate(FinancePackTaxReturnDto rule, DateOnly to)
    {
        var first = to.AddDays(1);
        if (rule.DueDay is { } day) return first.AddDays(Math.Min(day, DateTime.DaysInMonth(first.Year, first.Month)) - 1);
        var last = first.AddMonths(1).AddDays(-1);
        while (last.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) last = last.AddDays(-1);
        return last;
    }

    /// <summary>
    /// Empties the tax accounts of the lines the return takes, at the ledger amounts they were posted at, and puts what is due on one account in the tax
    /// currency. What the exchange rate did in between goes to exchange differences.
    /// </summary>
    private async Task<Result<FinanceEntry>> Settling(Guid companyId, FinanceTaxReturn filing, Made made, DateOnly date, Guid actor)
    {
        var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.Role != null).ToDictionaryAsync(item => item.Role!.Value, item => item.Id);
        var lines = new List<CreateFinanceEntryLineRequest>();
        void InLedger(Guid account, decimal signed, string note)
        {
            if (signed != 0) lines.Add(new FinanceSettledLine { AccountId = account, Side = signed > 0 ? FinanceSide.Debit : FinanceSide.Credit, CurrencyId = company.LedgerCurrencyId, Amount = Math.Abs(signed), Ledger = Math.Abs(signed), Note = note });
        }
        // Tax that is a cost stays an expense. The return only reports it.
        foreach (var account in made.Lines.Where(row => row.AccountId is not null && (row.Claimable || !FinanceTaxes.OnPurchase(row.Kind))).GroupBy(row => row.AccountId!.Value))
            InLedger(account.Key, -account.Sum(row => row.Signed), filing.Name);
        foreach (var (amount, note) in new[] { (made.LostLedger, "Shared purchase tax that cannot be claimed"), (made.ExpiredLedger, "Purchase tax whose time to claim ended") })
        {
            if (amount == 0) continue;
            if (!accounts.TryGetValue(FinanceAccountRole.TaxNotClaimable, out var cost)) return NoAccount(FinanceAccountRole.TaxNotClaimable);
            InLedger(cost, amount, note);
        }
        if (filing.Due != 0)
        {
            if (!accounts.TryGetValue(FinanceAccountRole.TaxDue, out var due)) return NoAccount(FinanceAccountRole.TaxDue);
            lines.Add(new() { AccountId = due, Side = filing.Due > 0 ? FinanceSide.Credit : FinanceSide.Debit, CurrencyId = company.TaxCurrencyId!.Value, Amount = Math.Abs(filing.Due), Note = filing.Name });
        }
        if (lines.Count == 0) return (FinanceEntry)null;
        if (!accounts.TryGetValue(FinanceAccountRole.ExchangeDifference, out var difference)) return NoAccount(FinanceAccountRole.ExchangeDifference);
        // The tax came to nothing but the ledger amounts did not, because two documents had different rates.
        if (lines is [FinanceSettledLine only]) { InLedger(difference, only.Side == FinanceSide.Debit ? -only.Ledger : only.Ledger, filing.Name); }
        return await ledger.Compose(companyId, Guid.NewGuid(), date, $"{filing.Name} for {filing.FromDate:MMMM yyyy}", lines, actor, difference);
    }

    private static Error NoAccount(FinanceAccountRole role) => Error.Conflict("FinanceLedger.Role", $"No open account is set for {FinanceEventTypes.Words(role)}.");

    /// <summary>Payments that count: not rejected, and not taken back.</summary>
    private IQueryable<FinanceTaxPayment> Payments(Guid companyId) => db.FinanceTaxPayments.AsNoTracking().Include(item => item.Entry).Where(item => item.CompanyId == companyId && item.Entry.Status != FinanceEntryStatus.Rejected
        && !db.FinanceEntries.Any(back => back.ReversesEntryId == item.EntryId && back.Status == FinanceEntryStatus.Posted));

    private sealed record Owed(decimal Tax, decimal Ledger, Guid? Account);

    /// <summary>What each approved return leaves to pay, after a credit of an earlier one is used up.</summary>
    private async Task<Dictionary<Guid, Owed>> Payable(Guid companyId)
    {
        var returns = await db.FinanceTaxReturns.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).OrderBy(item => item.ToDate).ToListAsync();
        var entries = returns.Select(item => item.EntryId).OfType<Guid>().ToList();
        var due = (await db.FinanceEntryLines.AsNoTracking().Where(line => entries.Contains(line.EntryId) && line.Account.Role == FinanceAccountRole.TaxDue)
            .Select(line => new { line.EntryId, line.AccountId, Ledger = line.Credit - line.Debit }).ToListAsync()).ToDictionary(line => line.EntryId);
        var payable = new Dictionary<Guid, Owed>();
        foreach (var kind in returns.GroupBy(item => item.Return))
        {
            var (tax, value) = (0m, 0m);
            foreach (var filing in kind)
            {
                var line = filing.EntryId is { } entry ? due.GetValueOrDefault(entry) : null;
                (tax, value) = (tax + filing.Due, value + (line?.Ledger ?? 0));
                payable[filing.Id] = new(Math.Max(0, tax), Math.Max(0, value), line?.AccountId);
                if (tax >= 0) (tax, value) = (0, 0);
            }
        }
        return payable;
    }

    public async Task<Result<List<FinanceTaxPaymentDto>>> PaymentList(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await db.FinanceTaxPayments.AsNoTracking().Where(item => item.CompanyId == companyId).OrderByDescending(item => item.Entry.Date).ThenByDescending(item => item.Entry.CreatedAt).Select(item => new FinanceTaxPaymentDto
        {
            Id = item.Id, Kind = item.Kind, Return = item.Return == null ? null : item.Return.Name, Date = item.Entry.Date, Amount = item.Amount, Reference = item.Reference,
            Entry = new FinanceEntryLinkDto { Id = item.Entry.Id, Number = item.Entry.Number, Status = item.Entry.Status },
        }).ToListAsync();
    }

    /// <summary>Records money a person paid to the tax office. The entry waits for another person like any entry by hand.</summary>
    public Task<Result<Guid>> Pay(Guid companyId, CreateFinanceTaxPaymentRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanCreateFinanceTaxPayment, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return NoRequest;
            if (await db.FinanceTaxPayments.Where(item => item.CompanyId == companyId && item.Entry.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var reference = request.Reference?.Trim();
            if (string.IsNullOrEmpty(reference) || reference.Length > 100) return Error.Validation("FinanceLedger.TaxPayment", "Enter the payment reference, within 100 characters.");
            if (!Enum.IsDefined(request.Kind) || request.Amount <= 0 || decimal.Round(request.Amount, 2) != request.Amount) return Error.Validation("FinanceLedger.TaxPayment", "Enter an amount above zero with at most 2 decimals.");
            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            if (company.TaxCurrencyId is not { } currency) return Error.Conflict("FinanceLedger.TaxCurrency", "Choose the tax currency in the company settings first.");
            var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.Role != null).ToDictionaryAsync(item => item.Role!.Value, item => item.Id);
            if (!accounts.TryGetValue(FinanceAccountRole.Bank, out var bank)) return NoAccount(FinanceAccountRole.Bank);
            CreateFinanceEntryLineRequest debit;
            decimal took = 0;
            if (request.Kind == FinanceTaxPaymentKind.Instalment)
            {
                if (!accounts.TryGetValue(FinanceAccountRole.IncomeTaxPaidInAdvance, out var advance)) return NoAccount(FinanceAccountRole.IncomeTaxPaidInAdvance);
                debit = new() { AccountId = advance, Side = FinanceSide.Debit, CurrencyId = currency, Amount = request.Amount };
            }
            else
            {
                var owed = await Outstanding(companyId, request.Kind, request.ReturnId, request.Date);
                if (owed.IsFailure) return owed.Error;
                if (request.Amount > owed.Value.Tax) return Error.Conflict("FinanceLedger.TaxPayment", $"Only {owed.Value.Tax:#,##0.00} is still to pay.");
                // The last payment takes the rest, so nothing is left on the account.
                took = request.Amount == owed.Value.Tax ? owed.Value.Ledger : Math.Round(owed.Value.Ledger * request.Amount / owed.Value.Tax, company.LedgerDecimals, MidpointRounding.AwayFromZero);
                debit = new FinanceSettledLine { AccountId = owed.Value.Account!.Value, Side = FinanceSide.Debit, CurrencyId = currency, Amount = request.Amount, Ledger = took };
            }
            var name = request.Kind switch { FinanceTaxPaymentKind.Instalment => "Income tax instalment", FinanceTaxPaymentKind.IncomeTax => "Income tax", FinanceTaxPaymentKind.Import => "Import taxes", _ => "Tax return" };
            var composed = await ledger.Compose(companyId, request.RequestId, request.Date, $"{name} paid, {reference}",
                [debit, new() { AccountId = bank, Side = FinanceSide.Credit, CurrencyId = currency, Amount = request.Amount }], actor, accounts.GetValueOrDefault(FinanceAccountRole.ExchangeDifference) is var other && other != Guid.Empty ? other : null);
            if (composed.IsFailure) return composed.Error;
            var payment = new FinanceTaxPayment
            {
                Id = Guid.NewGuid(), CompanyId = companyId, Kind = request.Kind, ReturnId = request.Kind == FinanceTaxPaymentKind.Return ? request.ReturnId : null, EntryId = composed.Value.Id, Amount = request.Amount,
                LedgerAmount = request.Kind == FinanceTaxPaymentKind.Instalment ? composed.Value.Lines[0].Debit : took, Reference = reference,
            };
            db.FinanceEntries.Add(composed.Value);
            await db.SaveChangesAsync();
            db.FinanceTaxPayments.Add(payment);
            await db.SaveChangesAsync();
            return payment.Id;
        });

    /// <summary>What can still be paid, in the tax currency and as the ledger holds it. Payments that wait for approval count.</summary>
    private async Task<Result<Owed>> Outstanding(Guid companyId, FinanceTaxPaymentKind kind, Guid? returnId, DateOnly date)
    {
        var paid = await Payments(companyId).Where(item => item.Kind == kind && (kind != FinanceTaxPaymentKind.Return || item.ReturnId == returnId)).ToListAsync();
        Owed owed;
        if (kind == FinanceTaxPaymentKind.Return)
        {
            if (returnId is not { } id || !(await Payable(companyId)).TryGetValue(id, out owed)) return Error.Validation("FinanceLedger.TaxPayment", "Choose an approved return.");
            var settled = await db.FinanceTaxReturns.Where(item => item.Id == id).Select(item => (DateOnly?)item.Entry.Date).SingleAsync();
            if (date < settled) return Error.Validation("FinanceLedger.TaxPayment", "The payment cannot be dated before the return was settled.");
        }
        else
        {
            var role = kind == FinanceTaxPaymentKind.Import ? FinanceAccountRole.TaxDue : FinanceAccountRole.IncomeTaxPayable;
            var account = await db.FinanceAccounts.Where(item => item.CompanyId == companyId && item.Role == role).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();
            if (account is null) return NoAccount(role);
            if (kind == FinanceTaxPaymentKind.Import)
            {
                var imports = await db.FinanceTaxLines.AsNoTracking().Where(item => item.CompanyId == companyId && item.Code.Kind == FinanceTaxKind.Import && item.EntryLineId != null && item.Entry.Status == FinanceEntryStatus.Posted
                    && item.Entry.Date <= date && item.Entry.Lines.Any(line => line.AccountId == account)).Select(item => new { item.TaxAmount, item.LedgerAmount }).ToListAsync();
                owed = new(imports.Sum(item => item.TaxAmount), imports.Sum(item => item.LedgerAmount), account);
            }
            else
            {
                var papers = await db.FinanceEntryLines.AsNoTracking().Where(line => line.AccountId == account && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= date
                    && db.FinanceIncomeTaxPapers.Any(paper => paper.EntryId == line.EntryId)).Select(line => new { Tax = line.Credit > 0 ? line.CurrencyAmount : -line.CurrencyAmount, Ledger = line.Credit - line.Debit }).ToListAsync();
                owed = new(papers.Sum(item => item.Tax), papers.Sum(item => item.Ledger), account);
            }
        }
        var left = new Owed(owed.Tax - paid.Sum(item => item.Amount), owed.Ledger - paid.Sum(item => item.LedgerAmount), owed.Account);
        return left.Tax > 0 && left.Ledger > 0 && left.Account is not null ? left : Error.Conflict("FinanceLedger.TaxPayment", "Nothing is left to pay here.");
    }

    /// <summary>The days something is due, from the country pack and what is approved.</summary>
    public async Task<Result<List<FinanceTaxDueDto>>> Calendar(Guid companyId, DateOnly today, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await Due(db, companyId, today);
    }

    internal static async Task<List<FinanceTaxDueDto>> Due(ApplicationDbContext db, Guid companyId, DateOnly today)
    {
        var due = new List<FinanceTaxDueDto>();
        if (await FinanceTaxCodes.Pack(db, companyId) is not { } pack) return due;
        var periods = await db.FinancePeriods.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.StartDate).ToListAsync();
        var used = await db.FinanceTaxCodes.Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).Select(item => new { item.Return, item.Kind, item.FromDate }).ToListAsync();
        var filed = await db.FinanceTaxReturns.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).ToListAsync();
        foreach (var rule in pack.Returns.Where(rule => used.Any(code => code.Return == rule.Key)))
        {
            // The first return anyone approved is where this company starts. Months before it were filed elsewhere.
            var starts = filed.Where(item => item.Return == rule.Key).Select(item => (DateOnly?)item.FromDate).Min();
            foreach (var period in periods.Where(item => item.StartDate <= today && (starts is null || item.StartDate >= starts) && used.Any(code => code.Return == rule.Key && code.FromDate <= item.EndDate)))
            {
                var made = filed.FirstOrDefault(item => item.Return == rule.Key && item.FromDate == period.StartDate);
                var day = DueDate(rule, period.EndDate);
                due.Add(new() { Kind = FinanceTaxDueKind.Return, Name = rule.Name, From = period.StartDate, To = period.EndDate, DueDate = day, Amount = made?.Due, Done = made?.FiledReference is not null, Late = made?.FiledReference is null && day < today });
            }
        }
        if (pack.IncomeTax is not { } income || used.All(code => code.Kind != FinanceTaxKind.Profit)) return Sorted(due);
        foreach (var year in periods.GroupBy(item => item.Year))
        {
            DateOnly from = year.Min(item => item.StartDate), to = year.Max(item => item.EndDate);
            var papers = await db.FinanceIncomeTaxPapers.AsNoTracking().Where(item => item.CompanyId == companyId && item.FromDate == from && item.Status == FinanceDecision.Approved).ToListAsync();
            var estimate = papers.Where(item => item.Kind == FinanceIncomeTaxKind.Estimate).MaxBy(item => item.DecidedAt)?.Result.IncomeTaxInTaxCurrency;
            var paid = await db.FinanceTaxPayments.Where(item => item.CompanyId == companyId && item.Kind == FinanceTaxPaymentKind.Instalment && item.Entry.Status == FinanceEntryStatus.Posted && item.Entry.Date >= from && item.Entry.Date <= to
                && !db.FinanceEntries.Any(back => back.ReversesEntryId == item.EntryId && back.Status == FinanceEntryStatus.Posted)).SumAsync(item => item.Amount);
            for (var number = 1; number <= income.Instalments; number++)
            {
                var last = from.AddMonths(12 * number / income.Instalments).AddDays(-1);
                var asked = estimate is { } whole ? Math.Round(whole * number / income.Instalments, 2) - Math.Round(whole * (number - 1) / income.Instalments, 2) : (decimal?)null;
                var done = estimate is { } total && paid >= Math.Round(total * number / income.Instalments, 2);
                due.Add(new() { Kind = FinanceTaxDueKind.Instalment, Name = $"Income tax, instalment {number} of {income.Instalments}", From = from, To = to, DueDate = last, Amount = asked, Done = done, Late = !done && last < today });
            }
            var end = to.AddDays(1).AddMonths(income.ReturnMonths).AddDays(-1);
            var final = papers.Any(item => item.Kind == FinanceIncomeTaxKind.Final && item.ToDate == to);
            due.Add(new() { Kind = FinanceTaxDueKind.IncomeTaxReturn, Name = "Income tax return", From = from, To = to, DueDate = end, Done = final, Late = !final && end < today });
        }
        return Sorted(due);

        static List<FinanceTaxDueDto> Sorted(List<FinanceTaxDueDto> items) => items.OrderBy(item => item.DueDate).ThenBy(item => item.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>The tax part of the readiness check. A company without a country pack that has taxes gets none.</summary>
    internal static async Task<List<FinanceCheckDto>> Checks(ApplicationDbContext db, Guid companyId, DateOnly today)
    {
        if (await FinanceTaxCodes.Pack(db, companyId) is null) return [];
        var codes = await db.FinanceTaxCodes.Where(item => item.CompanyId == companyId).Select(item => new { item.Status, item.Kind }).ToListAsync();
        var ready = codes.Any(item => item.Status == FinanceDecision.Approved && item.Kind == FinanceTaxKind.Sale) && codes.Any(item => item.Status == FinanceDecision.Approved && item.Kind == FinanceTaxKind.Purchase);
        var late = (await Due(db, companyId, today)).Where(item => item.Late).ToList();
        return
        [
            new() { Code = FinanceCheckCode.TaxCodes, State = ready ? FinanceCheckState.Ready : FinanceCheckState.Attention, Detail = ready ? "Tax codes for sales and purchases are approved." : "No tax code for sales and purchases is approved yet. Compare the rates with the law, then have them approved." },
            new() { Code = FinanceCheckCode.TaxReturns, State = late.Count == 0 ? FinanceCheckState.Ready : FinanceCheckState.Attention, Detail = late.Count == 0 ? "No tax return or instalment is late." : $"{late.Count} {(late.Count == 1 ? "tax deadline has" : "tax deadlines have")} passed. The first is {late[0].Name}, due {late[0].DueDate:d MMMM yyyy}." },
        ];
    }
}
