using System.Text.Json;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Shows, for any day, why a bank account and its ledger account differ, and keeps what two people agreed. The statement is worked out
/// from the lines each time, so it can be made for a day long past and still be what was true then.
/// </summary>
public sealed class FinanceBankReconciliations(ApplicationDbContext db)
{
    private static readonly Error NoRecord = Error.NotFound("FinanceLedger.Reconciliation", "The reconciliation was not found.");

    public async Task<Result<FinanceBankReportDto>> Report(Guid companyId, Guid bankAccountId, DateOnly asOf, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var bank = await Bank(companyId, bankAccountId);
        return bank is null ? FinanceBankAccounts.NoBank : await On(bank, asOf);
    }

    /// <summary>The lines of matches with their days; the bank's side is above zero and the ledger's below, so a complete match adds up to nothing.</summary>
    internal static async Task<List<(Guid Match, DateOnly Date, decimal Signed)>> Dated(ApplicationDbContext db, IReadOnlyCollection<Guid> matches) =>
        (await db.FinanceBankMatchLines.Where(item => matches.Contains(item.MatchId)).Select(item => new { item.MatchId, Date = item.StatementLineId != null ? item.StatementLine.Date : item.EntryLine.Entry.Date, Signed = item.StatementLineId != null ? item.Amount : -item.Amount }).ToListAsync())
        .Select(item => (item.MatchId, item.Date, item.Signed)).ToList();

    private async Task<FinanceBankReportDto> On(FinanceCompanyBankAccount bank, DateOnly asOf)
    {
        var books = FinanceBankBooks.Lines(db, bank, await FinanceBankBooks.LedgerCurrency(db, bank.CompanyId)).Where(item => item.Date <= asOf);
        var lines = db.FinanceBankStatementLines.AsNoTracking().Where(item => item.BankAccountId == bank.Id && item.Date <= asOf);
        // A match with lines on both sides of the day counts only when the part up to that day is complete by itself.
        var matched = db.FinanceBankMatchLines.Where(item => item.IsLive && item.Match.BankAccountId == bank.Id);
        var across = await matched.Where(item => (item.StatementLineId != null ? item.StatementLine.Date : item.EntryLine.Entry.Date) > asOf).Select(item => item.MatchId).Distinct().ToListAsync();
        var open = (await Dated(db, across)).Where(item => item.Date <= asOf).GroupBy(item => item.Match).Where(group => group.Sum(item => item.Signed) != 0).Select(group => group.Key).ToList();
        var ledgerOnly = await books.Where(item => item.Amount != 0 && !db.FinanceBankMatchLines.Any(line => line.IsLive && line.EntryLineId == item.Id && !open.Contains(line.MatchId))).OrderBy(item => item.Date).ThenBy(item => item.Number).ThenBy(item => item.Id)
            .Select(item => new FinanceBankLedgerLineDto { Id = item.Id, EntryId = item.EntryId, EntryNumber = item.Number, Date = item.Date, Description = item.Description, Reference = item.Reference, Amount = item.Amount }).ToListAsync();
        var statementOnly = await lines.Where(item => !db.FinanceBankMatchLines.Any(line => line.IsLive && line.StatementLineId == item.Id && !open.Contains(line.MatchId))).OrderBy(item => item.Date).ThenBy(item => item.Order).ThenBy(item => item.Id)
            .Select(item => new FinanceStatementLineDto
            {
                Id = item.Id, Date = item.Date, Amount = item.Amount, Reference = item.Reference, Description = item.Description, IsOpening = item.Order == 0, Explanation = item.Explanation, ExplainedBy = item.ExplainedBy == null ? null : item.ExplainedBy.FirstName + " " + item.ExplainedBy.LastName,
                MatchId = db.FinanceBankMatchLines.Where(line => line.IsLive && line.StatementLineId == item.Id).Select(line => (Guid?)line.MatchId).FirstOrDefault(),
            }).ToListAsync();
        var report = new FinanceBankReportDto
        {
            BankAccountId = bank.Id, BankAccount = bank.Name, Currency = new() { Id = bank.Currency.Id, Name = bank.Currency.Name, Symbol = bank.Currency.Symbol }, AsOf = asOf,
            CoveredTo = await db.FinanceBankStatements.Where(item => item.BankAccountId == bank.Id).MaxAsync(item => (DateOnly?)item.ToDate), LedgerBalance = await books.SumAsync(item => item.Amount), LedgerValue = await books.SumAsync(item => item.Value),
            StatementBalance = await lines.SumAsync(item => item.Amount), LedgerOnly = ledgerOnly, StatementOnly = statementOnly, NotAtBank = ledgerOnly.Sum(item => item.Amount), NotInBooks = statementOnly.Sum(item => item.Amount),
        };
        report.Agrees = report.LedgerBalance - report.NotAtBank + report.NotInBooks == report.StatementBalance;
        // A line that is matched with an entry of a later day explains itself: the books have it, only later.
        var left = statementOnly.Count(item => item.Explanation is null && item.MatchId is null);
        report.Blocked = report.CoveredTo is null || report.CoveredTo < asOf ? "No statement covers this day yet."
            : left > 0 ? $"{left} {(left == 1 ? "line" : "lines")} of the bank must still be matched, posted or explained." : report.Agrees ? null : "The two sides do not agree.";
        return report;
    }

    public async Task<Result<Paginateable<List<FinanceBankReconciliationDto>>>> List(Guid companyId, Guid bankAccountId, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var bank = await Bank(companyId, bankAccountId);
        if (bank is null) return FinanceBankAccounts.NoBank;
        var found = await FinanceLedgerPages.Of(db.FinanceBankReconciliations.AsNoTracking().Where(item => item.BankAccountId == bankAccountId).OrderByDescending(item => item.AsOf).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinanceBankReconciliationDto
        {
            Id = item.Id, AsOf = item.AsOf, LedgerBalance = item.LedgerBalance, StatementBalance = item.StatementBalance, Status = item.Status, Note = item.Note, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
            DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason, ReopenReason = item.ReopenReason,
        }), page, pageSize);
        var books = FinanceBankBooks.Lines(db, bank, await FinanceBankBooks.LedgerCurrency(db, companyId));
        foreach (var item in found.Data.Where(item => item.Status is FinanceReconciliationStatus.Approved or FinanceReconciliationStatus.AwaitingApproval))
            item.LedgerChanged = await books.Where(line => line.Date <= item.AsOf).SumAsync(line => line.Amount) != item.LedgerBalance;
        return found;
    }

    /// <summary>The statement of differences exactly as it was when it was prepared.</summary>
    public async Task<Result<FinanceBankReportDto>> Kept(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var report = await db.FinanceBankReconciliations.Where(item => item.Id == id && item.CompanyId == companyId).Select(item => item.Report).FirstOrDefaultAsync();
        return report is null ? NoRecord : JsonSerializer.Deserialize<FinanceBankReportDto>(report, JsonSerializerOptions.Web);
    }

    public Task<Result<Guid>> Prepare(Guid companyId, Guid bankAccountId, PrepareFinanceBankReconciliationRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanPrepareFinanceBankReconciliation, actor, companyId, async () =>
        {
            var bank = await Bank(companyId, bankAccountId);
            if (bank is null) return FinanceBankAccounts.NoBank;
            var note = FinanceBankAccounts.Text(request.Note);
            if (note?.Length > 500) return Error.Validation("FinanceLedger.Note", "Keep the note within 500 characters.");
            if (request.AsOf > DateOnly.FromDateTime(DateTime.UtcNow)) return Error.Validation("FinanceLedger.AsOf", "Choose a day that has passed.");
            if (await db.FinanceBankReconciliations.AnyAsync(item => item.BankAccountId == bankAccountId && item.Status == FinanceReconciliationStatus.AwaitingApproval)) return Error.Conflict("FinanceLedger.Reconciliation", "Another reconciliation of this account waits for approval. Decide that one first.");
            if (await FinanceBankBooks.SignedTo(db, bankAccountId) is { } signed && request.AsOf <= signed) return Error.Conflict("FinanceLedger.Signed", $"This account is already agreed up to {signed:d MMMM yyyy}.");
            var report = await On(bank, request.AsOf);
            if (report.Blocked is not null) return Error.Conflict("FinanceLedger.Reconciliation", report.Blocked);
            var record = new FinanceBankReconciliation
            {
                Id = Guid.NewGuid(), CompanyId = companyId, BankAccountId = bankAccountId, AsOf = request.AsOf, LedgerBalance = report.LedgerBalance, StatementBalance = report.StatementBalance, Report = JsonSerializer.Serialize(report, JsonSerializerOptions.Web), Note = note, CreatedAt = DateTime.UtcNow, CreatedById = actor,
            };
            db.FinanceBankReconciliations.Add(record);
            await db.SaveChangesAsync();
            return record.Id;
        });

    /// <summary>A second person signs it. When anything of that day changed after it was prepared, it must be prepared again.</summary>
    public Task<Result<Guid>> Approve(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanApproveFinanceBankReconciliation, actor, companyId, async () =>
        {
            var found = await Waiting(companyId, id);
            if (found.IsFailure) return found.Error;
            var record = found.Value;
            if (record.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a reconciliation you prepared.");
            var (now, kept) = (await On(await Bank(companyId, record.BankAccountId), record.AsOf), JsonSerializer.Deserialize<FinanceBankReportDto>(record.Report, JsonSerializerOptions.Web));
            if (now.Blocked is not null || now.LedgerBalance != record.LedgerBalance || now.StatementBalance != record.StatementBalance || !Same(now.LedgerOnly.Select(item => item.Id), kept.LedgerOnly.Select(item => item.Id)) || !Same(now.StatementOnly.Select(item => item.Id), kept.StatementOnly.Select(item => item.Id)))
                return Error.Conflict("FinanceLedger.Changed", "Something of that day changed after this was prepared. Reject it and prepare it again.");
            (record.Status, record.DecidedAt, record.DecidedById) = (FinanceReconciliationStatus.Approved, DateTime.UtcNow, actor);
            await db.SaveChangesAsync();
            return id;
        });

    private static bool Same(IEnumerable<Guid> one, IEnumerable<Guid> other) => one.ToHashSet().SetEquals(other);

    public Task<Result<Guid>> Reject(Guid companyId, Guid id, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanRejectFinanceBankReconciliation, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var found = await Waiting(companyId, id);
            if (found.IsFailure) return found.Error;
            (found.Value.Status, found.Value.DecidedAt, found.Value.DecidedById, found.Value.DecisionReason) = (FinanceReconciliationStatus.Rejected, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    /// <summary>Opens the newest signed reconciliation again. What was signed stays on record.</summary>
    public Task<Result<Guid>> Reopen(Guid companyId, Guid id, FinanceReasonRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanReopenFinanceBankReconciliation, actor, companyId, async () =>
        {
            var reason = FinanceBankAccounts.Text(request?.Reason);
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var record = await db.FinanceBankReconciliations.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (record is null) return NoRecord;
            if (record.Status != FinanceReconciliationStatus.Approved) return Error.Conflict("FinanceLedger.Reconciliation", "Only an approved reconciliation can be opened again.");
            if (await FinanceBankBooks.SignedTo(db, record.BankAccountId) != record.AsOf) return Error.Conflict("FinanceLedger.Signed", "A later day is agreed too. Open the newest one first.");
            if (await db.FinanceBankReconciliations.AnyAsync(item => item.BankAccountId == record.BankAccountId && item.Status == FinanceReconciliationStatus.AwaitingApproval)) return Error.Conflict("FinanceLedger.Reconciliation", "A later reconciliation waits for approval. Decide that one first.");
            (record.Status, record.ReopenedAt, record.ReopenedById, record.ReopenReason) = (FinanceReconciliationStatus.Reopened, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return id;
        });

    private Task<FinanceCompanyBankAccount> Bank(Guid companyId, Guid id) => db.FinanceBankAccounts.AsNoTracking().Include(item => item.Currency).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);

    private async Task<Result<FinanceBankReconciliation>> Waiting(Guid companyId, Guid id)
    {
        var record = await db.FinanceBankReconciliations.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
        if (record is null) return NoRecord;
        return record.Status == FinanceReconciliationStatus.AwaitingApproval ? record : Error.Conflict("FinanceLedger.Decided", "This reconciliation is already decided.");
    }
}
