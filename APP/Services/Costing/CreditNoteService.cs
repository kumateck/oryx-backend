using APP.Services.Approvals;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Costing;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Costing;

/// <summary>Credit notes for goods a customer returned. See docs/credit-notes.md.</summary>
public sealed partial class CreditNoteService(ApplicationDbContext db)
{
    public const string ModelType = nameof(CreditNote);
    private static readonly Error Missing = Error.NotFound("CreditNote.NotFound", "The credit note was not found.");

    public Task<Result<Guid>> Create(CreateCreditNoteRequest request, Guid actor) =>
        FinishedGoodsStock.Write<Guid>(db, PermissionKeys.CanCreateCreditNote, actor, async () =>
        {
            var waybills = request.WaybillNumbers?.Trim();
            if (string.IsNullOrEmpty(waybills) || waybills.Length > 200)
                return Error.Validation("CreditNote.Waybill", "Enter the number of the waybill the goods were returned on, within 200 characters.");
            var lines = request.Lines ?? [];
            if (lines.Count == 0) return Error.Validation("CreditNote.Lines", "Add at least one returned batch.");
            if (lines.Any(line => !Enum.IsDefined(line.Type) || !Enum.IsDefined(line.Unit)))
                return Error.Validation("CreditNote.Type", "Choose Sales Return or Re-work, and packs or bottles, for every batch.");
            if (lines.Any(line => line.Quantity <= 0 || line.Quantity != decimal.Truncate(line.Quantity)))
                return Error.Validation("CreditNote.Quantity", "Returned quantities are whole numbers above zero.");
            if (lines.GroupBy(line => (line.PackingListId, line.TransferNoteId, line.Type)).Any(group => group.Count() > 1))
                return Error.Validation("CreditNote.Repeated", "Enter each batch once for each type.");
            var customer = await db.Customers.AsNoTracking().Where(item => item.Id == request.CustomerId)
                .Select(item => new { item.Name, item.BillingAddress, item.Address }).SingleOrDefaultAsync();
            if (customer is null) return Error.NotFound("CreditNote.Customer", "The customer was not found.");

            var sold = (await Sold(request.CustomerId)).ToDictionary(item => (item.PackingListId, item.TransferNoteId));
            var note = new CreditNote
            {
                Id = Guid.NewGuid(), CustomerId = request.CustomerId, CustomerName = customer.Name, WaybillNumbers = waybills, CreatedById = actor,
                CustomerAddress = string.IsNullOrWhiteSpace(customer.BillingAddress) ? customer.Address : customer.BillingAddress,
            };
            foreach (var group in lines.GroupBy(line => (line.PackingListId, line.TransferNoteId)))
            {
                if (!sold.TryGetValue(group.Key, out var batch))
                    return Error.Validation("CreditNote.Batch", "A chosen batch was not sent to this customer. Choose the batches again.");
                if (group.Sum(line => line.Quantity) > batch.SoldPacks - batch.CreditedPacks)
                    return Error.Validation("CreditNote.Quantity",
                        $"Batch {batch.BatchNumber}: {batch.SoldPacks:0.##} were sold on this invoice and {batch.CreditedPacks:0.##} are already credited.");
                foreach (var line in group)
                {
                    var credited = line.Type == CreditNoteType.SalesReturn;
                    if (credited && (batch.UnitPrice is null || batch.CurrencyId is null))
                        return Error.Validation("CreditNote.Price", $"Batch {batch.BatchNumber} has no invoice price, so it cannot be credited as a sales return.");
                    if (credited && note.CurrencyId is { } currency && currency != batch.CurrencyId)
                        return Error.Validation("CreditNote.Currency", "These batches were invoiced in different currencies. Make one credit note for each currency.");
                    if (credited) note.CurrencyId = batch.CurrencyId;
                    var price = credited ? batch.UnitPrice.Value : 0;
                    note.Lines.Add(new CreditNoteLine
                    {
                        Id = Guid.NewGuid(), Order = lines.IndexOf(line), Type = line.Type, Unit = line.Unit, AllocateProductionOrderId = line.PackingListId,
                        FinishedGoodsTransferNoteId = line.TransferNoteId, ProductId = batch.ProductId, ProductPackingId = batch.ProductPackingId,
                        BatchNumber = batch.BatchNumber, ProductName = batch.ProductName, PackingStyle = batch.PackingStyle, InvoiceNumber = batch.InvoiceNumber,
                        InvoicedAt = batch.InvoicedAt, Quantity = line.Quantity, UnitPrice = price,
                        Amount = Math.Round(line.Quantity * price, 2, MidpointRounding.AwayFromZero),
                    });
                }
            }
            note.TotalAmount = note.Lines.Sum(line => line.Amount);
            db.CreditNotes.Add(note);
            await db.SaveChangesAsync();
            await DirectApprovals.AnnounceSubmissions(db, ModelType, [note.Id], actor);
            return note.Id;
        });

    /// <summary>Approves the credit note and gives it the next number of the year.</summary>
    public Task<Result> Approve(Guid id, DecideCreditNoteRequest request, Guid actor) => Decide(id, request, actor, ApprovalStatus.Approved);

    public Task<Result> Reject(Guid id, DecideCreditNoteRequest request, Guid actor) => Decide(id, request, actor, ApprovalStatus.Rejected);

    private Task<Result> Decide(Guid id, DecideCreditNoteRequest request, Guid actor, ApprovalStatus decision)
    {
        var key = decision == ApprovalStatus.Approved ? PermissionKeys.CanApproveCreditNote : PermissionKeys.CanRejectCreditNote;
        return FinishedGoodsStock.Write(db, key, actor, async () =>
        {
            var comments = request.Comments?.Trim();
            if (decision == ApprovalStatus.Rejected && string.IsNullOrEmpty(comments))
                return Error.Validation("CreditNote.Reason", "Give the reason for rejecting.");
            if (comments?.Length > 1000) return Error.Validation("CreditNote.Reason", "Keep the comment within 1,000 characters.");
            var note = await db.CreditNotes.FirstOrDefaultAsync(item => item.Id == id);
            if (note is null) return Missing;
            if (note.Version != request.Version) return FinishedGoodsStock.Changed;
            if (note.Status != CreditNoteStatus.AwaitingApproval)
                return Error.Conflict("CreditNote.Approval", "This credit note is not waiting for approval.");
            var decided = await DirectApprovals.Decide(db, ModelType, id, actor, decision, comments);
            if (decided.IsFailure) return decided.Error;
            var now = DateTime.UtcNow;
            // More than one stage: nothing is final until the last one decides.
            if (decided.Value && decision == ApprovalStatus.Approved)
            {
                var last = await db.CreditNotes.IgnoreQueryFilters().Where(item => item.SerialYear == now.Year).MaxAsync(item => item.Serial) ?? 0;
                (note.Serial, note.SerialYear) = (last + 1, now.Year);
                note.Number = $"{note.Serial:000}/{now:MM}/{now:yy}";
                // Somebody deciding for a manager who is away signs as that manager, as the invoice does.
                var signer = db.ApprovalActionLogs.Local.Last(row => row.ModelId == id).UserId;
                (note.Status, note.ApprovedAt, note.ApprovedById) = (CreditNoteStatus.Approved, now, signer);
            }
            else if (decided.Value)
                (note.Status, note.RejectedAt, note.RejectedById, note.RejectionReason) = (CreditNoteStatus.Rejected, now, actor, comments);
            note.Version++; note.UpdatedAt = now; note.LastUpdatedById = actor;
            await db.SaveChangesAsync();
            return Result.Success();
        });
    }

    /// <summary>Cancels a credit note with a reason. It keeps its number, and its packs can be credited again.</summary>
    public Task<Result> Cancel(Guid id, CancelCreditNoteRequest request, Guid actor) =>
        FinishedGoodsStock.Write(db, PermissionKeys.CanCancelCreditNote, actor, async () =>
        {
            var reason = request.Reason?.Trim();
            if (string.IsNullOrEmpty(reason) || reason.Length > 500)
                return Error.Validation("CreditNote.Reason", "Give the reason for cancelling, within 500 characters.");
            var note = await db.CreditNotes.FirstOrDefaultAsync(item => item.Id == id);
            if (note is null) return Missing;
            if (note.Version != request.Version) return FinishedGoodsStock.Changed;
            if (note.Status is not (CreditNoteStatus.AwaitingApproval or CreditNoteStatus.Approved))
                return Error.Conflict("CreditNote.Cancel", "This credit note is already closed.");
            var now = DateTime.UtcNow;
            (note.Status, note.CancelledAt, note.CancelledById, note.CancellationReason) = (CreditNoteStatus.Cancelled, now, actor, reason);
            note.Version++; note.UpdatedAt = now; note.LastUpdatedById = actor;
            await db.SaveChangesAsync();
            return Result.Success();
        });
}
