using APP.Services.Approvals;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.CommercialTransactions;
using DOMAIN.Entities.Products;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.CommercialTransactions;

/// <summary>
/// From a priced commercial transaction to an approved customer order: the PFI and the invoice are generated from the
/// transaction, one approval covers the PFI, invoice and packing lists, the PFI and packing lists then go to the customer, and
/// the customer's purchase order, matching the PFI exactly, makes it an approved customer order without a second approval.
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
            var code = await NextPfiCode(transaction);
            if (code.IsFailure) return Result.Failure<CommercialTransactionCreatedDto>(code.Error);
            (transaction.PfiCode, transaction.PfiGeneratedAt, transaction.PfiGeneratedById) = (code.Value, Now, context.CurrentActorId);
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
            (transaction.InvoiceCode, transaction.InvoiceGeneratedAt, transaction.InvoiceGeneratedById) = (await InvoiceCodeFor(transaction), now, context.CurrentActorId);
            (transaction.RejectedAt, transaction.RejectionReason) = (null, null);
            transaction.Status = CommercialTransactionStatus.AwaitingApproval;
            // The approval document always waits for a person: the founder's process has no automatic approval.
            await DirectApprovals.Restart(context, ModelType, id);
            await DirectApprovals.AnnounceSubmissions(context, ModelType, [id], context.CurrentActorId);
            return Result.Success(new CommercialTransactionCreatedDto { Id = transaction.Id, Code = transaction.InvoiceCode });
        });

    /// <summary>
    /// "Record PO" → "Reconcile Customer PO". Every PFI line must appear on the PO with the same packs, price and currency.
    /// The documents were approved before they were sent, so a matching PO makes the transaction an approved customer order.
    /// A PFI sent before that rule was never approved: its transaction still waits for the approval after the PO.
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
                    $"{(mismatched > 0 ? mismatched : Math.Abs(lines.Count - transaction.Lines.Count))} PO product(s) differ from the PFI. Packs, price and currency must match before the PO is reconciled.");
            var now = Now;
            transaction.CustomerPoNumber = number;
            transaction.CustomerPoDate = DateTime.SpecifyKind(request.CustomerPoDate.Date, DateTimeKind.Utc);
            transaction.CustomerPoAttachmentId = request.AttachmentId;
            transaction.CustomerPoNotes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
            (transaction.CustomerPoReconciledAt, transaction.CustomerPoReconciledById) = (now, context.CurrentActorId);
            if (transaction.DocumentsApprovedAt.HasValue)
                (transaction.Status, transaction.ApprovedAt) = (CommercialTransactionStatus.Approved, now);
            else
            {
                transaction.Status = CommercialTransactionStatus.AwaitingApproval;
                await DirectApprovals.Restart(context, ModelType, id);
                await DirectApprovals.AnnounceSubmissions(context, ModelType, [id], context.CurrentActorId);
            }
            return Result.Success(new CommercialTransactionCreatedDto { Id = transaction.Id, Code = transaction.Code });
        });

    /// <summary>Approves the PFI, invoice and packing lists together: the PFI and packing lists can go to the customer.</summary>
    public Task<Result> Approve(Guid id, DecideCommercialTransactionRequest request) => Decide(id, request, ApprovalStatus.Approved);

    /// <summary>Rejects the documents with a reason. Costing then costs the transaction again or cancels it.</summary>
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
                // A transaction whose PO came first (sent before documents were approved up front) finishes with this approval.
                var afterPo = transaction.CustomerPoReconciledAt.HasValue;
                if (decision == ApprovalStatus.Approved)
                {
                    transaction.DocumentsApprovedAt = now;
                    transaction.Status = afterPo ? CommercialTransactionStatus.Approved : CommercialTransactionStatus.Documented;
                    if (afterPo) transaction.ApprovedAt = now;
                }
                else if (!afterPo) (transaction.Status, transaction.RejectedAt, transaction.RejectionReason) = (CommercialTransactionStatus.Rejected, now, comments);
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

    /// <summary>Customer Purchase Order tabs: "Yet to Send PFI" (documents made, no matching PO yet) or "Approved to Customer Orders".</summary>
    public Task<Paginateable<IEnumerable<CommercialTransactionSummaryDto>>> CustomerOrders(bool approved, Guid? customerId, int page, int pageSize, string search) =>
        Page(context.CommercialTransactions.AsNoTracking().Where(item => approved
            ? item.Status == CommercialTransactionStatus.Approved
            : item.PfiCode != null && item.InvoiceCode != null && item.Status != CommercialTransactionStatus.Approved
              && item.Status != CommercialTransactionStatus.Cancelled), customerId, page, pageSize, search,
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

    /// <summary>
    /// The department's letters in a PFI or invoice number, after ENT for Entrance: B for beta, and for non-beta NT for tablets, NO for
    /// ointments and NL for liquids. Null when the department's name does not say which of them it makes.
    /// </summary>
    internal static string DepartmentLetters(Division? division, string name)
    {
        if (division == Division.BetaLactam) return "B";
        bool Says(params string[] words) => words.Any(word => name?.Contains(word, StringComparison.OrdinalIgnoreCase) == true);
        return Says("tablet") ? "NT" : Says("ointment") ? "NO" : Says("liquid", "syrup") ? "NL" : null;
    }

    /// <summary>The letters of the department that made the goods. A transaction consolidated from several departments before they were kept apart is refused.</summary>
    private async Task<Result<string>> LettersFor(CommercialTransaction transaction)
    {
        var ids = transaction.Lines.Select(line => line.ProductId).Distinct().ToList();
        var departments = await context.Products.IgnoreQueryFilters().AsNoTracking().Where(product => ids.Contains(product.Id) && product.DepartmentId != null)
            .Select(product => new { product.Id, product.DepartmentId, product.Department.Name, product.Department.Division }).ToListAsync();
        if (departments.Count != ids.Count || departments.Count == 0)
            return Error.Validation("CommercialTransaction.Department",
                "A product on this transaction has no department. Set it on the product, so the PFI number can show the department.");
        if (departments.Select(product => product.DepartmentId).Distinct().Count() > 1)
            return Error.Validation("CommercialTransaction.OneDepartment",
                "Each department has its own PFI and invoice. Cancel this transaction and consolidate each department's packing lists separately.");
        var department = departments[0];
        var letters = DepartmentLetters(department.Division, department.Name);
        return letters is not null ? letters : Error.Validation("CommercialTransaction.Department",
            $"The PFI number shows the department, but \"{department.Name}\" is not a beta department and its name does not say tablet, ointment, liquid or syrup.");
    }

    /// <summary>
    /// The next PFI number, as the client writes them: ENT/NT/2351126 is number 235, made in November 2026. Its invoice takes the
    /// same number, so it must be free on both. A PFI made again after a recost keeps its number with the revision: ENT/NT/2351126-R1.
    /// "PFI NO." and "INV.NO." are printed before the number and are never part of it.
    /// </summary>
    private async Task<Result<string>> NextPfiCode(CommercialTransaction transaction)
    {
        if (transaction.RevisionNumber > 0)
        {
            var earlier = await context.CommercialTransactionRevisions.Where(item => item.CommercialTransactionId == transaction.Id && item.PfiCode != null)
                .OrderByDescending(item => item.RevisionNumber).Select(item => item.PfiCode).FirstOrDefaultAsync();
            if (earlier is not null) return $"{earlier.Split("-R")[0]}-R{transaction.RevisionNumber}";
        }
        var letters = await LettersFor(transaction);
        return letters.IsFailure ? letters : await NextDocumentNumber(letters.Value);
    }

    /// <summary>
    /// The PFI's number. Invoices once had their own count, so an old one may already hold the number;
    /// only then does the invoice take the next free one.
    /// </summary>
    private async Task<string> InvoiceCodeFor(CommercialTransaction transaction)
    {
        var code = transaction.PfiCode;
        var taken = await context.CommercialTransactions.IgnoreQueryFilters().AnyAsync(item => item.Id != transaction.Id && item.InvoiceCode == code)
            || await context.CommercialTransactionRevisions.AnyAsync(item => item.InvoiceCode == code);
        return taken ? await NextDocumentNumber(code.Split('/') is [_, var letters, _] ? letters : "NT") : code;
    }

    /// <summary>
    /// One above every PFI and invoice number given this year, including those a recost replaced. All departments share one count,
    /// which starts again from 001 each January. The month and year in the number keep it different from last year's.
    /// </summary>
    private async Task<string> NextDocumentNumber(string letters)
    {
        var codes = await context.CommercialTransactions.IgnoreQueryFilters().Select(item => new { item.PfiCode, item.InvoiceCode }).ToListAsync();
        codes.AddRange(await context.CommercialTransactionRevisions.Select(item => new { item.PfiCode, item.InvoiceCode }).ToListAsync());
        var now = Now;
        var last = codes.SelectMany(item => new[] { item.PfiCode, item.InvoiceCode }).Select(code => RunningNumber(code, now.Year)).Append(0).Max();
        return $"ENT/{letters}/{last + 1:000}{now:MMyy}";
    }

    /// <summary>The running number inside a code of that year: 235 in ENT/NT/2351126 for 2026, otherwise 0.</summary>
    internal static int RunningNumber(string code, int year)
    {
        if (code is null || !code.StartsWith("ENT/", StringComparison.Ordinal)) return 0;
        var number = code.Split("-R")[0];
        number = number[(number.LastIndexOf('/') + 1)..];
        return number.Length > 4 && number.EndsWith($"{year % 100:00}", StringComparison.Ordinal) && int.TryParse(number[..^4], out var value) ? value : 0;
    }
}
