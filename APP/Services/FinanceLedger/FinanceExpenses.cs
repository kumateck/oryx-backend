using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Expense claims, advances, petty cash, bills for services, prepaid costs and project decisions: one person prepares a document and
/// another approves it. Approval saves a fact, and <see cref="FinanceExpensePosting"/> works out its entry. See docs/finance-ledger.md.
/// </summary>
public sealed partial class FinanceExpenses(ApplicationDbContext db, FinanceLedgerService ledger, FinanceEvents events)
{
    private static readonly Error NoDocument = Error.NotFound("FinanceLedger.Expense", "The document was not found.");
    private static readonly Error NotOpen = Error.Conflict("FinanceLedger.Decided", "This document is already decided or taken back.");

    /// <summary>The key that prepares, approves or rejects each kind.</summary>
    private static (string Create, string Approve, string Reject) Keys(FinanceExpenseKind kind) => kind switch
    {
        FinanceExpenseKind.Claim => (PermissionKeys.CanCreateFinanceExpenseClaim, PermissionKeys.CanApproveFinanceExpenseClaim, PermissionKeys.CanRejectFinanceExpenseClaim),
        FinanceExpenseKind.Advance => (PermissionKeys.CanCreateFinanceStaffAdvance, PermissionKeys.CanApproveFinanceStaffAdvance, PermissionKeys.CanRejectFinanceStaffAdvance),
        FinanceExpenseKind.AdvanceReturn => (PermissionKeys.CanCreateFinanceAdvanceReturn, PermissionKeys.CanApproveFinanceAdvanceReturn, PermissionKeys.CanRejectFinanceAdvanceReturn),
        FinanceExpenseKind.PettyCashVoucher => (PermissionKeys.CanCreateFinancePettyCashVoucher, PermissionKeys.CanApproveFinancePettyCashVoucher, PermissionKeys.CanRejectFinancePettyCashVoucher),
        FinanceExpenseKind.PettyCashTopUp or FinanceExpenseKind.PettyCashBanking =>
            (PermissionKeys.CanCreateFinancePettyCashTransfer, PermissionKeys.CanApproveFinancePettyCashTransfer, PermissionKeys.CanRejectFinancePettyCashTransfer),
        FinanceExpenseKind.PettyCashCount => (PermissionKeys.CanCreateFinancePettyCashCount, PermissionKeys.CanApproveFinancePettyCashCount, PermissionKeys.CanRejectFinancePettyCashCount),
        FinanceExpenseKind.ServiceBill => (PermissionKeys.CanCreateFinanceServiceBill, PermissionKeys.CanApproveFinanceServiceBill, PermissionKeys.CanRejectFinanceServiceBill),
        FinanceExpenseKind.PrepaidEnd => (PermissionKeys.CanCreateFinancePrepaidEnd, PermissionKeys.CanApproveFinancePrepaidEnd, PermissionKeys.CanRejectFinancePrepaidEnd),
        _ => (PermissionKeys.CanCreateFinanceProjectTreatment, PermissionKeys.CanApproveFinanceProjectTreatment, PermissionKeys.CanRejectFinanceProjectTreatment),
    };

    /// <summary>The fact an approved document saves. A decision to record costs as an asset saves none, and an advance saves its own when it is paid.</summary>
    private static FinanceEventType? Fact(FinanceExpenseKind kind) => kind switch
    {
        FinanceExpenseKind.Claim => FinanceEventType.StaffClaimApproved,
        FinanceExpenseKind.Advance => FinanceEventType.StaffAdvancePaid,
        FinanceExpenseKind.AdvanceReturn => FinanceEventType.StaffAdvanceReturned,
        FinanceExpenseKind.PettyCashVoucher => FinanceEventType.PettyCashSpent,
        FinanceExpenseKind.PettyCashTopUp or FinanceExpenseKind.PettyCashBanking => FinanceEventType.PettyCashMoved,
        FinanceExpenseKind.PettyCashCount => FinanceEventType.PettyCashCounted,
        FinanceExpenseKind.ServiceBill => FinanceEventType.ServiceBilled,
        FinanceExpenseKind.PrepaidEnd => FinanceEventType.PrepaidCostUsed,
        FinanceExpenseKind.ProjectFinish => FinanceEventType.ProjectFinished,
        _ => null,
    };

    /// <summary>Whoever made a document, gets its money or keeps its cash may not approve it.</summary>
    internal static bool IsOwnWork(FinanceExpenseDocument document, Guid actor) =>
        document.CreatedById == actor || document.Employee?.UserId == actor || document.Box?.KeeperId == actor;

    private IQueryable<FinanceExpenseDocument> Whole(Guid companyId) => db.FinanceExpenseDocuments.IgnoreAutoIncludes().Where(item => item.CompanyId == companyId)
        .Include(item => item.Lines.OrderBy(line => line.Order)).ThenInclude(line => line.Category).Include(item => item.Lines).ThenInclude(line => line.Project).Include(item => item.Lines).ThenInclude(line => line.Receipt)
        .Include(item => item.Employee).Include(item => item.Box).Include(item => item.Project).Include(item => item.Receipt).Include(item => item.Advance).AsSplitQuery();

    /// <summary>Saves a new document. A claim is a draft; every other kind goes to the approver at once.</summary>
    public Task<Result<Guid>> Create(Guid companyId, FinanceExpenseKind kind, SaveFinanceExpenseRequest request, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, Keys(kind).Create, actor, companyId, async () =>
        {
            if (request.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
            if (await db.FinanceExpenseDocuments.Where(item => item.CompanyId == companyId && item.RequestId == request.RequestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync() is { } sent) return sent;
            var document = new FinanceExpenseDocument { Id = Guid.NewGuid(), CompanyId = companyId, RequestId = request.RequestId, Kind = kind, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            if (await Fill(document, request, today, actor) is { } refused) return refused;
            document.Number = (await db.FinanceExpenseDocuments.Where(item => item.CompanyId == companyId && item.Kind == kind).MaxAsync(item => (int?)item.Number) ?? 0) + 1;
            // A count that finds what the books say needs no decision.
            if (kind == FinanceExpenseKind.PettyCashCount && document.Amount == document.Expected) (document.Status, document.SubmittedAt, document.DecidedAt) = (FinanceExpenseStatus.Approved, document.CreatedAt, document.CreatedAt);
            db.FinanceExpenseDocuments.Add(document);
            // The database lets lines in only while the document is a draft, so it is sent in a second step of the same transaction.
            await db.SaveChangesAsync();
            if (kind == FinanceExpenseKind.Claim || document.Status == FinanceExpenseStatus.Approved) return document.Id;
            (document.Status, document.SubmittedAt) = (FinanceExpenseStatus.Submitted, DateTime.UtcNow);
            document.Version++;
            await db.SaveChangesAsync();
            return document.Id;
        });

    /// <summary>Changes one's own claim while it is a draft.</summary>
    public Task<Result<Guid>> Edit(Guid companyId, Guid id, SaveFinanceExpenseRequest request, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinanceExpenseClaim, actor, companyId, async () =>
        {
            var document = await db.FinanceExpenseDocuments.Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.Kind == FinanceExpenseKind.Claim && item.CreatedById == actor);
            if (document is null) return NoDocument;
            if (document.Status != FinanceExpenseStatus.Draft) return Error.Conflict("FinanceLedger.Expense", "Only a claim that was not sent yet can change.");
            if (document.Version != request.Version) return FinanceExpenseSetup.Changed;
            var before = document.Lines.ToList();
            document.Lines = [];
            if (await Fill(document, request, today, actor, before.Select(line => line.ReceiptId).OfType<Guid>().ToHashSet()) is { } refused) return refused;
            db.FinanceExpenseLines.AddRange(document.Lines);
            db.FinanceExpenseLines.RemoveRange(before);
            document.Version++;
            await db.SaveChangesAsync();
            return document.Id;
        });

    public Task<Result<Guid>> Submit(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanSubmitFinanceExpenseClaim, actor, companyId, async () =>
        {
            var document = await Whole(companyId).FirstOrDefaultAsync(item => item.Id == id && item.Kind == FinanceExpenseKind.Claim && item.CreatedById == actor);
            if (document is null) return NoDocument;
            if (document.Status != FinanceExpenseStatus.Draft) return Error.Conflict("FinanceLedger.Expense", "This claim was already sent.");
            if (await Stale(document) is { } stale) return stale;
            if (document.Lines.FirstOrDefault(line => line.ReceiptId is null && line.AllowanceId is null && line.NoReceiptReason is null) is { } bare)
                return Error.Validation("FinanceLedger.Receipt", $"Add the receipt to line {bare.Order}, or say why there is none.");
            (document.Status, document.SubmittedAt) = (FinanceExpenseStatus.Submitted, DateTime.UtcNow);
            document.Version++;
            await db.SaveChangesAsync();
            return document.Id;
        });

    /// <summary>Takes one's own document back before it is decided, or an approved advance before it is paid.</summary>
    public Task<Result<Guid>> Withdraw(Guid companyId, Guid id, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanWithdrawFinanceExpenseDocument, actor, companyId, async () =>
        {
            var document = await db.FinanceExpenseDocuments.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.CreatedById == actor);
            if (document is null) return NoDocument;
            if (document.Status is not (FinanceExpenseStatus.Draft or FinanceExpenseStatus.Submitted) && document is not { Kind: FinanceExpenseKind.Advance, Status: FinanceExpenseStatus.Approved, PaidOn: null }) return NotOpen;
            document.Status = FinanceExpenseStatus.Cancelled;
            document.Version++;
            await db.SaveChangesAsync();
            return document.Id;
        });

    /// <param name="kinds">The kinds this address is for. A document of another kind is not found.</param>
    public async Task<Result<Guid>> Approve(Guid companyId, Guid id, FinanceExpenseKind[] kinds, ApproveFinanceExpenseRequest request, DateOnly today, Guid actor)
    {
        if (await KindOf(companyId, id, kinds) is not { } kind) return NoDocument;
        return await FinanceLedgerWork.Write<Guid>(db, Keys(kind).Approve, actor, companyId, async () =>
        {
            var document = await Whole(companyId).FirstAsync(item => item.Id == id);
            if (document.Status != FinanceExpenseStatus.Submitted) return NotOpen;
            if (IsOwnWork(document, actor)) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve this. You made it, it is your own money, or you keep the box.");
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(false, reason) is { } wrong) return wrong;
            var date = document.Date;
            if (kind == FinanceExpenseKind.Claim)
            {
                date = request?.Date ?? today;
                if (date > today || date < document.Lines.Max(line => line.Date))
                    return Error.Validation("FinanceLedger.Date", $"Choose a day from {document.Lines.Max(line => line.Date):d MMMM yyyy}, the last cost, to today.");
            }
            if (await Stale(document) is { } stale) return stale;
            if (await StillFits(document) is { } unfit) return unfit;
            if (kind == FinanceExpenseKind.PettyCashCount && string.IsNullOrEmpty(reason)) return Error.Validation("FinanceLedger.Reason", "Say what explains the difference, or what you did to find it.");

            var company = await db.FinanceCompanies.AsNoTracking().SingleAsync(item => item.Id == companyId);
            var warnings = await new FinanceExpenseWarnings(db, ledger, company).Of(document, today);
            if (warnings.Count > 0)
            {
                if (!(await CurrentPermissionSet.Load(db, actor)).Contains(PermissionKeys.CanApproveFinanceExpenseException))
                    return Error.Forbidden("FinanceLedger.Permission", $"This document has warnings. You need {PermissionKeys.CanApproveFinanceExpenseException} to approve it.");
                if (warnings.FirstOrDefault(item => request?.AcceptedWarnings?.Contains(item.Key) != true) is { } unseen)
                    return Error.Conflict("FinanceLedger.Warnings", $"There is a warning you have not accepted: {unseen.Detail} Refresh and look at it first.");
                if (string.IsNullOrEmpty(reason)) return Error.Validation("FinanceLedger.Reason", "Say why you approve it in spite of the warnings.");
            }

            var difference = kind == FinanceExpenseKind.PettyCashCount ? (await FinanceExpenseSetup.SettingsOf(db, companyId)).CashDifferenceAccountId : null;
            if (kind == FinanceExpenseKind.PettyCashCount && difference is null) return Error.Conflict("FinanceLedger.PettyCash", "Choose the account for cash differences in the expense setup first.");
            // The lines are fixed first: once the document is approved the database lets nothing change.
            foreach (var line in document.Lines) line.AccountId = AccountFor(line);
            await db.SaveChangesAsync();
            document.Date = date;
            document.AccountId = difference ?? document.AccountId;
            (document.Status, document.DecidedAt, document.DecidedById, document.DecisionReason) = (FinanceExpenseStatus.Approved, DateTime.UtcNow, actor, reason);
            document.AcceptedWarnings = warnings.Select(item => item.Line is { } line ? $"Line {line}: {item.Detail}" : item.Detail).ToList();
            document.Version++;
            if (kind == FinanceExpenseKind.ProjectCapitalise) (document.Project.CapitaliseFrom, document.Project.CapitalAccountId, document.Project.Version) = (document.Date, document.AccountId, document.Project.Version + 1);
            // A project whose costs were all expenses has nothing to move, so it only closes.
            var closes = kind == FinanceExpenseKind.ProjectFinish && document.AccountId is null;
            if (closes) (document.Project.ClosedAt, document.Project.Version) = (document.DecidedAt, document.Project.Version + 1);
            await db.SaveChangesAsync();
            if (kind is not (FinanceExpenseKind.Advance or FinanceExpenseKind.ProjectCapitalise) && !closes) await Record(document, document.Date, actor);
            return document.Id;
        });
    }

    public async Task<Result<Guid>> Reject(Guid companyId, Guid id, FinanceExpenseKind[] kinds, FinanceDecisionRequest request, Guid actor)
    {
        if (await KindOf(companyId, id, kinds) is not { } kind) return NoDocument;
        return await FinanceLedgerWork.Write<Guid>(db, Keys(kind).Reject, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var document = await db.FinanceExpenseDocuments.FirstAsync(item => item.Id == id);
            if (document.Status != FinanceExpenseStatus.Submitted) return NotOpen;
            (document.Status, document.DecidedAt, document.DecidedById, document.DecisionReason) = (FinanceExpenseStatus.Rejected, DateTime.UtcNow, actor, reason);
            document.Version++;
            await db.SaveChangesAsync();
            return document.Id;
        });
    }

    /// <summary>Records that the money of an approved advance was handed over. Only then is it in the books.</summary>
    public Task<Result<Guid>> Pay(Guid companyId, Guid id, PayFinanceAdvanceRequest request, DateOnly today, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanPayFinanceStaffAdvance, actor, companyId, async () =>
        {
            var document = await db.FinanceExpenseDocuments.IgnoreAutoIncludes().Include(item => item.Employee).FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.Kind == FinanceExpenseKind.Advance);
            if (document is null) return NoDocument;
            if (document.Status != FinanceExpenseStatus.Approved) return Error.Conflict("FinanceLedger.Expense", "Only an approved advance can be paid.");
            if (document.PaidOn is not null) return Error.Conflict("FinanceLedger.Expense", "This advance is already paid.");
            if (document.Employee.UserId == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must pay out your own advance.");
            if (request.Date > today || request.Date < document.Date) return Error.Validation("FinanceLedger.Date", $"Choose a day from {document.Date:d MMMM yyyy} to today.");
            if (request.BoxId is { } boxId)
            {
                var box = await Box(companyId, boxId);
                if (box.IsFailure) return box.Error;
                if (box.Value.CurrencyId != document.CurrencyId) return Error.Validation("FinanceLedger.PettyCash", "This box holds another currency.");
                if (await TooLittle(box.Value, document.Amount!.Value) is { } empty) return empty;
            }
            (document.BoxId, document.PaidOn, document.PaidById) = (request.BoxId, request.Date, actor);
            document.Version++;
            await db.SaveChangesAsync();
            await Record(document, request.Date, actor);
            return document.Id;
        });

    private async Task<FinanceExpenseKind?> KindOf(Guid companyId, Guid id, FinanceExpenseKind[] kinds) =>
        await db.FinanceExpenseDocuments.Where(item => item.Id == id && item.CompanyId == companyId && kinds.Contains(item.Kind)).Select(item => (FinanceExpenseKind?)item.Kind).FirstOrDefaultAsync();

    private async Task Record(FinanceExpenseDocument document, DateOnly date, Guid actor)
    {
        var source = FinanceExpenseDocument.Source(document.Id);
        var usesAdvance = document.Kind is FinanceExpenseKind.Claim or FinanceExpenseKind.AdvanceReturn && document.AdvanceId is not null;
        var person = document.Employee is null ? null : $"{document.Employee.FirstName} {document.Employee.LastName}";
        await events.Record(new FinanceEvent
        {
            CompanyId = document.CompanyId, Type = Fact(document.Kind)!.Value, SourceKey = source, EffectKey = source, Date = date, CreatedById = actor,
            Reference = document.Kind == FinanceExpenseKind.ServiceBill ? document.Document : FinanceExpenseDocument.NumberOf(document.Kind, document.Number), Description = document.Title,
            PartyKey = document.EmployeeId is { } employee ? $"employee:{employee}" : document.PartyKey, PartyName = person ?? document.PartyName, DueDate = document.DueDate,
            Settles = usesAdvance ? [new() { SourceKey = FinanceExpenseDocument.Source(document.AdvanceId!.Value) }] : [],
        });
    }
}
