using APP.Services.Approvals;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.CommercialTransactions;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.CommercialTransactions;

/// <summary>
/// From a priced commercial transaction to an approved customer order: the PFI and the invoice are generated from the
/// transaction, the PFI is sent, the customer's purchase order is reconciled against it, and one approval covers the PFI,
/// invoice, PO and packing lists.
/// </summary>
public sealed partial class CommercialTransactionService
{
    public const string ModelType = "CommercialTransaction";

    /// <summary>"Generate PFI" (Costing → Commercial Transactions).</summary>
    public Task<Result<CommercialTransactionCreatedDto>> GeneratePfi(Guid id, CommercialTransactionStepRequest request) =>
        Step(id, request, PermissionKeys.CanGenerateProformaInvoice, async transaction =>
        {
            if (transaction.Status != CommercialTransactionStatus.Priced || transaction.PfiCode != null)
                return Error.Conflict("CommercialTransaction.Pfi", "The PFI has already been generated for this transaction.");
            if (await ChangedLists(transaction) is { } changed) return changed;
            var now = Now;
            (transaction.PfiCode, transaction.PfiGeneratedAt, transaction.PfiGeneratedById) = (await NextDocumentCode("PFI", now), now, context.CurrentActorId);
            return Result.Success(new CommercialTransactionCreatedDto { Id = transaction.Id, Code = transaction.PfiCode });
        });

    /// <summary>"Generate Invoice", from the same transaction once its PFI exists. Prices are those of the PFI.</summary>
    public Task<Result<CommercialTransactionCreatedDto>> GenerateInvoice(Guid id, CommercialTransactionStepRequest request) =>
        Step(id, request, PermissionKeys.CanCreateInvoice, async transaction =>
        {
            if (transaction.Status != CommercialTransactionStatus.Priced || transaction.PfiCode == null)
                return Error.Conflict("CommercialTransaction.Invoice", "Generate the PFI first. The invoice is generated once, from the PFI's prices.");
            if (await ChangedLists(transaction) is { } changed) return changed;
            var now = Now;
            (transaction.InvoiceCode, transaction.InvoiceGeneratedAt, transaction.InvoiceGeneratedById) = (await NextDocumentCode("INV", now), now, context.CurrentActorId);
            transaction.Status = CommercialTransactionStatus.Documented;
            return Result.Success(new CommercialTransactionCreatedDto { Id = transaction.Id, Code = transaction.InvoiceCode });
        });

    /// <summary>"Send PFI" (Customer Purchase Order → Yet to Send PFI).</summary>
    public Task<Result<CommercialTransactionCreatedDto>> SendPfi(Guid id, CommercialTransactionStepRequest request) =>
        Step(id, request, PermissionKeys.CanSendProformaInvoice, transaction =>
        {
            if (transaction.Status != CommercialTransactionStatus.Documented)
                return Task.FromResult<Result<CommercialTransactionCreatedDto>>(
                    Error.Conflict("CommercialTransaction.Send", "Only a PFI that has not been sent yet can be sent."));
            (transaction.PfiSentAt, transaction.PfiSentById, transaction.Status) = (Now, context.CurrentActorId, CommercialTransactionStatus.PfiSent);
            return Task.FromResult(Result.Success(new CommercialTransactionCreatedDto { Id = transaction.Id, Code = transaction.PfiCode }));
        });

    /// <summary>
    /// "Record PO" → "Reconcile Customer PO". Every PFI line must appear on the PO with the same packs, price and currency.
    /// The transaction then waits for the one approval of PFI, invoice, PO and packing lists; with no workflow set up in
    /// Settings the system approves it now, as every direct approval does.
    /// </summary>
    public Task<Result<CommercialTransactionCreatedDto>> RecordCustomerPo(Guid id, RecordCustomerPoRequest request) =>
        Step(id, request is null ? null : new CommercialTransactionStepRequest { Version = request.Version }, PermissionKeys.CanVerifyFinishedGoodsCustomerPo, async transaction =>
        {
            if (transaction.Status != CommercialTransactionStatus.PfiSent)
                return Error.Conflict("CommercialTransaction.Po", "Record the customer's PO once the PFI has been sent and before approval.");
            var number = request.CustomerPoNumber?.Trim();
            if (string.IsNullOrEmpty(number) || number.Length > 100 || request.CustomerPoDate == default || request.CustomerPoDate.Date > Now.Date)
                return Error.Validation("CommercialTransaction.PoNumber", "Enter the customer's PO number and a PO date that is not in the future.");
            if (request.Notes?.Length > 2000) return Error.Validation("CommercialTransaction.PoNotes", "Keep the notes within 2,000 characters.");
            if (!await context.Attachments.AnyAsync(item => item.Id == request.AttachmentId && item.ModelId == id && item.ModelType == ModelType))
                return Error.Validation("CommercialTransaction.PoFile", "Attach the customer's purchase order to this transaction first.");
            if (await ChangedLists(transaction) is { } changed) return changed;
            var lines = request.Lines ?? [];
            var mismatched = transaction.Lines.Where(line => lines.Count(item => item.LineId == line.Id) != 1
                || lines.Single(item => item.LineId == line.Id) is var po && (po.Packs != line.Quantity || po.UnitPrice != line.UnitPrice || po.CurrencyId != line.CurrencyId))
                .Count();
            if (mismatched > 0 || lines.Count != transaction.Lines.Count)
                return Error.Validation("CommercialTransaction.PoMatch",
                    $"{(mismatched > 0 ? mismatched : Math.Abs(lines.Count - transaction.Lines.Count))} PO line(s) differ from the PFI. Packs, price and currency must match before the PO is reconciled.");
            var now = Now;
            transaction.CustomerPoNumber = number;
            transaction.CustomerPoDate = DateTime.SpecifyKind(request.CustomerPoDate.Date, DateTimeKind.Utc);
            transaction.CustomerPoAttachmentId = request.AttachmentId;
            transaction.CustomerPoNotes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
            (transaction.CustomerPoReconciledAt, transaction.CustomerPoReconciledById) = (now, context.CurrentActorId);
            transaction.Status = CommercialTransactionStatus.AwaitingApproval;
            // The approval document always waits for a person: the founder's process has no automatic approval.
            await DirectApprovals.Restart(context, ModelType, id);
            await DirectApprovals.AnnounceSubmissions(context, ModelType, [id], context.CurrentActorId);
            return Result.Success(new CommercialTransactionCreatedDto { Id = transaction.Id, Code = transaction.Code });
        });

    /// <summary>Approves the PFI, invoice, customer PO and packing lists together: the transaction moves to customer orders.</summary>
    public Task<Result> Approve(Guid id, DecideCommercialTransactionRequest request) => Decide(id, request, ApprovalStatus.Approved);

    /// <summary>Rejects the reconciliation with a reason. The PFI stays sent and the PO can be recorded again.</summary>
    public Task<Result> Reject(Guid id, DecideCommercialTransactionRequest request) => Decide(id, request, ApprovalStatus.Rejected);

    private Task<Result> Decide(Guid id, DecideCommercialTransactionRequest request, ApprovalStatus decision)
    {
        var key = decision == ApprovalStatus.Approved ? PermissionKeys.CanApproveCommercialTransaction : PermissionKeys.CanRejectCommercialTransaction;
        return FinishedGoodsStock.Write(context, key, null, async () =>
        {
            var comments = request?.Comments?.Trim();
            if (decision == ApprovalStatus.Rejected && string.IsNullOrEmpty(comments))
                return Error.Validation("CommercialTransaction.Reason", "Give the reason for rejecting.");
            if (comments?.Length > 1000) return Error.Validation("CommercialTransaction.Reason", "Keep the comment within 1,000 characters.");
            var transaction = await context.CommercialTransactions.Include(item => item.PackingLists).FirstOrDefaultAsync(item => item.Id == id);
            if (transaction is null) return Missing;
            if (transaction.Version != request.Version) return FinishedGoodsStock.Changed;
            if (transaction.Status != CommercialTransactionStatus.AwaitingApproval)
                return Error.Conflict("CommercialTransaction.Approval", "This transaction is not waiting for approval.");
            if (decision == ApprovalStatus.Approved && await ChangedLists(transaction) is { } changed) return changed;
            var decided = await DirectApprovals.Decide(context, ModelType, id, context.CurrentActorId ?? Guid.Empty, decision, comments);
            if (decided.IsFailure) return decided.Error;
            var now = Now;
            if (decided.Value)
            {
                if (decision == ApprovalStatus.Approved) (transaction.Status, transaction.ApprovedAt) = (CommercialTransactionStatus.Approved, now);
                else
                {
                    (transaction.Status, transaction.RejectedAt, transaction.RejectionReason) = (CommercialTransactionStatus.PfiSent, now, comments);
                    (transaction.CustomerPoReconciledAt, transaction.CustomerPoReconciledById) = (null, null);
                }
            }
            transaction.Version++; transaction.UpdatedAt = now; transaction.LastUpdatedById = context.CurrentActorId;
            var denied = await FinishedGoodsStock.Require(context, key);
            if (denied is not null) return denied;
            await context.SaveChangesAsync();
            return Result.Success();
        });
    }

    /// <summary>Customer Purchase Order tabs: "Yet to Send PFI" (documents out, PO not yet approved) or "Approved to Customer Orders".</summary>
    public Task<Paginateable<IEnumerable<CommercialTransactionSummaryDto>>> CustomerOrders(bool approved, Guid? customerId, int page, int pageSize, string search) =>
        Page(context.CommercialTransactions.AsNoTracking().Where(item => approved
            ? item.Status == CommercialTransactionStatus.Approved
            : item.Status == CommercialTransactionStatus.Documented || item.Status == CommercialTransactionStatus.PfiSent
              || item.Status == CommercialTransactionStatus.AwaitingApproval), customerId, page, pageSize, search,
            approved ? query => query.OrderByDescending(item => item.ApprovedAt) : query => query.OrderBy(item => item.InvoiceGeneratedAt));

    private Task<Result<CommercialTransactionCreatedDto>> Step(Guid id, CommercialTransactionStepRequest request, string key,
        Func<CommercialTransaction, Task<Result<CommercialTransactionCreatedDto>>> change) =>
        FinishedGoodsStock.Write(context, key, null, async () =>
        {
            var transaction = await context.CommercialTransactions.Include(item => item.PackingLists).Include(item => item.Lines)
                .FirstOrDefaultAsync(item => item.Id == id);
            if (transaction is null) return Missing;
            if (request is null || transaction.Version != request.Version) return FinishedGoodsStock.Changed;
            var result = await change(transaction);
            if (result.IsFailure) return result;
            transaction.Version++; transaction.UpdatedAt = Now; transaction.LastUpdatedById = context.CurrentActorId;
            var denied = await FinishedGoodsStock.Require(context, key);
            if (denied is not null) return denied;
            await context.SaveChangesAsync();
            return result;
        });

    /// <summary>A packing list cancelled or sent for revision after consolidation stops the documents: cancel and consolidate again.</summary>
    private async Task<Error> ChangedLists(CommercialTransaction transaction)
    {
        var ids = transaction.PackingLists.Where(item => item.ReleasedAt == null).Select(item => item.AllocateProductionOrderId).ToList();
        var changed = await context.AllocateProductionOrders.IgnoreQueryFilters().Where(item => ids.Contains(item.Id)
                && (item.DeletedAt != null || item.CancelledAt != null || item.RevisionRequiredAt != null))
            .Select(item => item.Code).ToListAsync();
        if (changed.Count == 0) return null;
        return Error.Conflict("CommercialTransaction.ListChanged",
                $"Packing list {string.Join(", ", changed)} changed after consolidation. Cancel this transaction and consolidate again.");
    }

    /// <summary>The next PFI or invoice number, as the process document writes them: PFI-0005, INV-0005.</summary>
    private async Task<string> NextDocumentCode(string kind, DateTime at)
    {
        var prefix = $"{kind}-";
        var codes = await context.CommercialTransactions.IgnoreQueryFilters()
            .Select(item => kind == "PFI" ? item.PfiCode : item.InvoiceCode).Where(code => code != null && code.StartsWith(prefix)).ToListAsync();
        var last = codes.Select(code => int.TryParse(code[prefix.Length..], out var number) ? number : 0).DefaultIfEmpty(0).Max();
        return $"{prefix}{last + 1:0000}";
    }
}
