using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Materials.Batch;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinishedGoods;

/// <summary>
/// Returns, recalls, rework and other exceptions. Packs are logged into restricted stock (the transfer note's quarantined returns:
/// on site, never saleable) and leave it only by an authorised decision. See docs/returns-and-customer-transfers.md.
/// </summary>
public sealed partial class FinishedGoodsExceptions(ApplicationDbContext db)
{
    /// <summary>Ledger entries of restricted stock. They never change what can be sold.</summary>
    internal const string Held = "FgExceptionHeld", Released = "FgExceptionReleased";
    /// <summary>Ledger entry of the store's own stock set aside, or put back when that was a mistake.</summary>
    internal const string SetAside = "FgExceptionSetAside";
    private static readonly Error Missing = Error.NotFound("Exception.NotFound", "The record was not found.");
    private static DateTime Now => DateTime.UtcNow;
    private Guid Actor => db.CurrentActorId ?? Guid.Empty;

    public Task<Result<Guid>> Log(LogFinishedGoodsExceptionRequest request) => FinishedGoodsStock.Write<Guid>(db, PermissionKeys.CanLogFinishedGoodsException, null, async () =>
    {
        if (request is null || !Enum.IsDefined(request.Type)) return Error.Validation("Exception.Type", "Choose the exception type.");
        var reason = request.Reason?.Trim(); var notes = request.Notes?.Trim(); var waybill = request.OriginalWaybill?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 500) return Error.Validation("Exception.Reason", "Enter the reason, within 500 characters.");
        if (notes?.Length > 2000) return Error.Validation("Exception.Notes", "Keep the notes within 2,000 characters.");
        if (waybill?.Length > 100) return Error.Validation("Exception.Waybill", "Keep the waybill number within 100 characters.");
        if (!Whole(request.Packs)) return Error.Validation("Exception.Packs", "Enter a whole number of packs above zero.");
        if (request.CustomerId is null && request.Type is (FinishedGoodsExceptionType.CustomerReturn or FinishedGoodsExceptionType.TransportDamage or FinishedGoodsExceptionType.BatchRecall))
            return Error.Validation("Exception.Customer", "Choose the customer the packs came back from.");
        var note = await CustomerHoldings.Notes(db).FirstOrDefaultAsync(item => item.Id == request.FinishedGoodsTransferNoteId);
        if (note is null || !note.IsApproved) return Error.NotFound("Exception.Batch", "The batch was not found in finished goods.");
        if (note.RequiresStockReconciliation) return Error.Validation("Exception.Reconciliation", "Reconcile this batch's historical stock before recording an exception.");
        if (FinishedGoodsUnits.UnitsPerPack(note) is not (> 0 and var units)) return Error.Validation("Exception.Packing", PackConversion.CannotConvert(note.ProductPacking));
        var batch = note.BatchManufacturingRecord.BatchNumber;
        var recall = await db.FinishedGoodsRecalls.FirstOrDefaultAsync(item => item.BatchManufacturingRecordId == note.BatchManufacturingRecordId);
        if (recall?.Closed == true) return Error.Validation("Exception.RecallClosed", $"The recall of batch {batch} is closed. QA must reopen it before more packs are recorded.");
        if (request.Type == FinishedGoodsExceptionType.BatchRecall && recall is null)
            return Error.Validation("Exception.NoRecall", $"Batch {batch} has no recall. Open one under Product Recalls first.");
        if (request.CustomerId is not null && recall is not null && request.Type != FinishedGoodsExceptionType.BatchRecall)
            return Error.Validation("Exception.Recalled", $"Batch {batch} is being recalled ({recall.Code}). Record its returns as Batch Recall.");

        var consignments = await CustomerHoldings.Consignments(db, [note.Id]);
        var source = request.PackingListId is { } list ? consignments.FirstOrDefault(item => item.PackingListId == list) : null;
        if (request.PackingListId is not null && source is null) return Error.Validation("Exception.Waybill", $"Batch {batch} did not leave on the chosen waybill.");
        if (request.Type == FinishedGoodsExceptionType.BatchRecall && source is null) return Error.Validation("Exception.Waybill", "Choose the waybill the recalled packs left on.");
        var record = new FinishedGoodsException
        {
            Id = Guid.NewGuid(), Code = await CustomerHoldings.NextCode("EX", db.FinishedGoodsExceptions.IgnoreQueryFilters().Select(item => item.Code)), Type = request.Type,
            BatchManufacturingRecordId = note.BatchManufacturingRecordId, FinishedGoodsTransferNoteId = note.Id, CustomerId = request.CustomerId,
            AllocateProductionOrderId = source?.PackingListId, OriginalWaybill = string.IsNullOrEmpty(waybill) ? source?.WaybillCode : waybill,
            Packs = request.Packs, UnitsPerPack = units, Reason = reason, Notes = string.IsNullOrEmpty(notes) ? null : notes, CreatedById = Actor, CreatedAt = Now,
        };
        var quantity = request.Packs * units;
        if (request.CustomerId is { } customerId)
        {
            var customer = await db.Customers.AsNoTracking().Where(item => item.Id == customerId).Select(item => item.Name).FirstOrDefaultAsync();
            if (customer is null) return Error.NotFound("Exception.Customer", "The customer was not found.");
            var holding = (await CustomerHoldings.Load(db, [note.Id], consignments)).FirstOrDefault(item => item.CustomerId == customerId);
            var most = holding is null ? 0 : CustomerHoldings.Refusal(request.Type) ? holding.Refusable : holding.Held;
            if (request.Packs > most) return Error.Validation("Exception.Packs", CustomerHoldings.NotHeld(customer, batch, most));
            if (request.Type == FinishedGoodsExceptionType.BatchRecall)
            {
                var recovered = await db.FinishedGoodsRecallRecoveries.Where(item => item.FinishedGoodsRecallId == recall.Id && item.AllocationId == source.PackingListId
                    && item.FinishedGoodsTransferNoteId == note.Id).SumAsync(item => item.Quantity);
                var left = consignments.Where(item => item.PackingListId == source.PackingListId).Sum(item => item.DispatchedPacks) - recovered / units;
                if (request.Packs > left) return Error.Validation("Exception.Packs", $"Only {Math.Max(0, left):0.####} packs of this waybill are still to be recovered.");
                record.RecallRecovery = new FinishedGoodsRecallRecovery
                {
                    Id = Guid.NewGuid(), FinishedGoodsRecallId = recall.Id, AllocationId = source.PackingListId, FinishedGoodsTransferNoteId = note.Id, Quantity = quantity,
                    Evidence = $"{record.Code}{(record.OriginalWaybill is null ? "" : $", waybill {record.OriginalWaybill}")}", Condition = reason, CreatedById = Actor, CreatedAt = Now,
                };
            }
        }
        else
        {
            if (quantity > note.RemainingQuantity)
                return Error.Validation("Exception.Packs", $"The store has {Math.Floor(note.RemainingQuantity / units):0.####} packs of batch {batch} not reserved for a packing list. Enter at most that.");
            note.AdjustmentQuantity -= quantity;
            await Post(note, -quantity, SetAside, record, "set aside from stock");
        }
        note.QuarantinedReturnQuantity += quantity;
        await Post(note, quantity, Held, record, request.CustomerId is null ? "held in restricted stock" : "returned, held in restricted stock");
        db.FinishedGoodsExceptions.Add(record);
        await db.SaveChangesAsync();
        return record.Id;
    });

    /// <summary>Withdraws a record logged by mistake, while nothing has been decided about its packs.</summary>
    public Task<Result> Cancel(Guid id, CancelExceptionRequest request) => FinishedGoodsStock.Write(db, PermissionKeys.CanCancelFinishedGoodsException, null, async () =>
    {
        var reason = request?.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 500) return Error.Validation("Exception.Reason", "Give the reason for cancelling, within 500 characters.");
        var record = await Find(id);
        if (record is null) return Missing;
        if (record.CancelledAt.HasValue || record.RestrictedPacks != record.Packs) return Error.Conflict("Exception.Decided", "Something was already decided about these packs, so the record cannot be cancelled.");
        if (record.Type == FinishedGoodsExceptionType.BatchRecall) return Error.Validation("Exception.Recall", "Packs recovered on a recall are part of its record and cannot be cancelled.");
        await Release(record, record.Packs, "cancelled: " + reason);
        if (record.CustomerId is null)
        {
            var quantity = record.Packs * record.UnitsPerPack;
            record.FinishedGoodsTransferNote.AdjustmentQuantity += quantity;
            await Post(record.FinishedGoodsTransferNote, quantity, SetAside, record, "put back in stock: " + reason);
        }
        (record.CancelledAt, record.CancelledById, record.CancellationReason) = (Now, Actor, reason);
        await db.SaveChangesAsync();
        return Result.Success();
    });

    public Task<Result> Repackage(Guid id, SendExceptionToDepartmentRequest request) => ToDepartment(id, request, PermissionKeys.CanSendExceptionForRepackaging, false);

    public Task<Result> Rework(Guid id, SendExceptionToDepartmentRequest request) => ToDepartment(id, request, PermissionKeys.CanAuthorizeExceptionRework, true);

    /// <summary>
    /// Gives restricted packs to the department on a repackaging record. A customer's packs stay in restricted stock until they are
    /// back with the customer; the store's own leave it and return on a new transfer note, as damaged receipts do.
    /// </summary>
    private Task<Result> ToDepartment(Guid id, SendExceptionToDepartmentRequest request, string key, bool rework) => FinishedGoodsStock.Write(db, key, null, async () =>
    {
        var record = await Find(id);
        if (record is null) return Missing;
        if (Decidable(record, request?.Packs ?? 0) is { } problem) return problem;
        if (request.Notes?.Trim().Length > 500) return Error.Validation("Exception.Notes", "Keep the notes within 500 characters.");
        if (record.Type == FinishedGoodsExceptionType.BatchRecall || await db.FinishedGoodsRecalls.AnyAsync(item => item.BatchManufacturingRecordId == record.BatchManufacturingRecordId))
            return Error.Validation("Exception.Recalled", "This batch was recalled, so its packs can only be destroyed.");
        var note = record.FinishedGoodsTransferNote;
        var customer = record.CustomerId.HasValue;
        var work = await FinishedGoodsRepackagings.New(db, note, customer ? FinishedGoodsRepackagingSource.CustomerReturn : FinishedGoodsRepackagingSource.Warehouse,
            request.Packs * record.UnitsPerPack, 0, string.IsNullOrWhiteSpace(request.Notes) ? record.Reason : request.Notes);
        (work.FinishedGoodsExceptionId, work.Rework, work.UnitsPerPack) = (record.Id, rework, record.UnitsPerPack);
        db.FinishedGoodsRepackagings.Add(work);
        if (customer) record.WithDepartmentPacks += request.Packs;
        else
        {
            await Release(record, request.Packs, $"to the department for {(rework ? "rework" : "repackaging")} {work.Code}");
            record.ReturnedToDepartmentPacks += request.Packs;
        }
        await db.SaveChangesAsync();
        return Result.Success();
    });

    /// <summary>Records packs destroyed, with the destruction reference. For a recall this also closes its recovery.</summary>
    public Task<Result> Destroy(Guid id, DestroyExceptionRequest request) => FinishedGoodsStock.Write(db, PermissionKeys.CanDestroyExceptionGoods, null, async () =>
    {
        var evidence = request?.Evidence?.Trim();
        if (string.IsNullOrEmpty(evidence) || evidence.Length > 200) return Error.Validation("Exception.Evidence", "Enter the destruction reference and who authorised it, within 200 characters.");
        var record = await Find(id);
        if (record is null) return Missing;
        if (Decidable(record, request.Packs) is { } problem) return problem;
        if (record.RecallRecoveryId is { } recoveryId)
        {
            if (request.Packs != record.Packs) return Error.Validation("Exception.Packs", "Destroy all the packs of a recalled return together.");
            var recovery = await db.FinishedGoodsRecallRecoveries.FirstAsync(item => item.Id == recoveryId);
            (recovery.Disposed, recovery.DisposedAt, recovery.DisposedById, recovery.DispositionEvidence) = (true, Now, Actor, evidence);
        }
        await Release(record, request.Packs, "destroyed: " + evidence);
        record.DestroyedPacks += request.Packs;
        var all = string.IsNullOrEmpty(record.DestructionEvidence) ? evidence : $"{record.DestructionEvidence}; {evidence}";
        if (all.Length > 700) return Error.Validation("Exception.Evidence", "The destruction references of this record are too long together. Use a shorter one.");
        (record.DestructionEvidence, record.DestroyedAt, record.DestroyedById) = (all, Now, Actor);
        await db.SaveChangesAsync();
        return Result.Success();
    });

    /// <summary>
    /// The department finishes a customer's packs. Those it could repackage or rework wait to be loaded for the customer; the rest
    /// go back to restricted stock to be decided again.
    /// </summary>
    public Task<Result> Complete(Guid repackagingId, CompleteRepackagingRequest request) => FinishedGoodsStock.Write(db, PermissionKeys.CanCompleteReturnRepackaging, null, async () =>
    {
        var work = await db.FinishedGoodsRepackagings.FirstOrDefaultAsync(item => item.Id == repackagingId);
        if (work is null) return Error.NotFound("Repackaging.NotFound", "The returned shippers were not found.");
        if (work.Source != FinishedGoodsRepackagingSource.CustomerReturn || work.FinishedGoodsExceptionId is null)
            return Error.Validation("Repackaging.Direct", "These packs return to stock. Send them again on a transfer note.");
        if (await FinishedGoodsRepackagings.OtherDepartment(db, work)) return Error.Forbidden("Repackaging.Department", "These packs belong to another department.");
        if (work.CompletedAt.HasValue) return Error.Conflict("Repackaging.Complete", "This repackaging record is already finished.");
        var total = work.Quantity / work.UnitsPerPack;
        var packs = request?.RepackedPacks ?? -1; var notes = request?.Notes?.Trim();
        if (packs < 0 || packs != decimal.Truncate(packs) || packs > total) return Error.Validation("Repackaging.Quantity", $"Enter the packs that can go back to the customer: a whole number, at most {total:0.####}.");
        if (packs < total && string.IsNullOrEmpty(notes)) return Error.Validation("Repackaging.Notes", "Say why some packs could not be recovered.");
        if (notes?.Length > 500) return Error.Validation("Repackaging.Notes", "Keep the notes within 500 characters.");
        var record = await db.FinishedGoodsExceptions.FirstAsync(item => item.Id == work.FinishedGoodsExceptionId);
        record.WithDepartmentPacks -= total;
        record.ReadyPacks += packs;
        (work.RepackedQuantity, work.CompletedAt, work.CompletedById, work.CompletionNotes) = (packs * work.UnitsPerPack, Now, Actor, string.IsNullOrEmpty(notes) ? null : notes);
        await db.SaveChangesAsync();
        return Result.Success();
    });

    private static bool Whole(decimal packs) => packs > 0 && packs == decimal.Truncate(packs);

    private static Error Decidable(FinishedGoodsException record, decimal packs)
    {
        if (record.CancelledAt.HasValue) return Error.Conflict("Exception.Cancelled", "This record was cancelled.");
        if (record.RestrictedPacks <= 0) return Error.Conflict("Exception.Decided", "No packs of this record are waiting for a decision.");
        return Whole(packs) && packs <= record.RestrictedPacks ? null
            : Error.Validation("Exception.Packs", $"Enter a whole number of packs, at most the {record.RestrictedPacks:0.####} in restricted stock.");
    }

    private Task<FinishedGoodsException> Find(Guid id) => db.FinishedGoodsExceptions.Include(item => item.FinishedGoodsTransferNote).ThenInclude(note => note.BatchManufacturingRecord)
        .ThenInclude(batch => batch.ProductionScheduleProduct).FirstOrDefaultAsync(item => item.Id == id);

    /// <summary>Takes packs out of restricted stock.</summary>
    private async Task Release(FinishedGoodsException record, decimal packs, string what, string waybill = null)
    {
        var quantity = packs * record.UnitsPerPack;
        record.FinishedGoodsTransferNote.QuarantinedReturnQuantity -= quantity;
        await Post(record.FinishedGoodsTransferNote, -quantity, Released, record, what, waybill);
    }

    private Task Post(FinishedGoodsTransferNote note, decimal change, string type, FinishedGoodsException record, string what, string waybill = null) =>
        FinishedGoodsStock.Post(db, note, change, type, record.Id.ToString(), Actor, $"{record.Code} {what}", waybill ?? record.OriginalWaybill);
}
