using APP.Extensions;
using APP.Services.FinishedGoods;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionSchedules;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Receiving a finished goods transfer (Final Finished Goods Processes, the FGTN receipt dialog): the store counts what arrived
/// and the shippers that are damaged or have no label. The saleable rest is the received stock. Damaged and unlabelled shippers are
/// not stock: they go back to the sending department as a repackaging record (see FinishedGoodsRepackagings). "Adjust" corrects a
/// receipt in the same dialog, its notes giving the reason, keeping the previous figures. A transfer sent by mistake is returned
/// whole before it is received. Quarantined and rejected packs exist only on receipts made before 21 December 2026.
/// </summary>
public partial class ProductionScheduleRepository
{
    private sealed record Counted(decimal Physical, decimal Damaged, decimal NoLabel, decimal Quarantined, decimal Rejected, decimal Saleable);

    private async Task<Result> ReceiveFinishedGoods(Guid id, ApproveTransferNoteRequest request)
    {
        if (request.Notes?.Length > 500)
            return Error.Validation("TransferNote.Notes", "Keep the receipt notes within 500 characters and cite any supporting discrepancy report.");
        var transferNote = await context.FinishedGoodsTransferNotes.AsSplitQuery()
            .Include(f => f.ProductPacking).ThenInclude(p => p.PackingLists).ThenInclude(l => l.Uom)
            .FirstOrDefaultAsync(f => f.Id == id);
        if (transferNote == null)
            return Error.NotFound("TransferNote.NotFound", "Transfer note not found");
        var approvalGate = transferNote.EnsureApprovedForProgression("Finished goods transfer note");
        if (approvalGate.IsFailure)
            return approvalGate;
        if (transferNote.IsApproved)
            return Error.Validation("TransferNote.Approved", "This transfer has already been received.");
        if (transferNote.ReturnedAt.HasValue)
            return Error.Validation("TransferNote.Returned", "This transfer was returned to the department and cannot be received.");

        // Without a count the request is the earlier receipt: everything received is saleable.
        var counted = Count(transferNote, request.PhysicalCount ?? request.QuantityReceived, request.Damaged, request.NoLabel, 0, 0, request.QuantityReceived);
        if (counted.IsFailure) return counted.Error;
        var count = counted.Value;
        if ((count.Physical < transferNote.TotalQuantity || count.Saleable < count.Physical) && string.IsNullOrWhiteSpace(request.Notes))
            return Error.Validation("TransferNote.Discrepancy", "Explain the shortage, damage or missing labels before receiving this transfer.");
        var denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanApproveFgtn);
        if (denied is not null) return denied;
        transferNote.AcceptedById = context.CurrentActorId;
        transferNote.IsApproved = true;
        transferNote.QuantityReceived = count.Saleable;
        transferNote.PhysicalCount = count.Physical;
        transferNote.DamagedAtReceipt = count.Damaged;
        transferNote.NoLabelAtReceipt = count.NoLabel;
        transferNote.Notes = request.Notes;
        transferNote.AcceptedAt = DateTime.UtcNow;
        context.FinishedGoodsTransferNotes.Update(transferNote);
        var actor = context.CurrentActorId.Value;
        var summary = $"FG receipt {transferNote.TransferNoteNumber}; sent {transferNote.TotalQuantity}; counted {count.Physical}; saleable {count.Saleable}"
            + Dispositions(count) + $". {request.Notes}";
        await FinishedGoodsStock.Post(context, transferNote, count.Saleable, "FgReceipt", transferNote.Id.ToString(), actor, summary);
        if (await FinishedGoodsRepackagings.FromReceipt(context, transferNote, count.Damaged, count.NoLabel, request.Notes) is { } problem) return problem;
        denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanApproveFgtn);
        if (denied is not null) return denied;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public Task<Result> AdjustTransferNoteReceipt(Guid id, AdjustTransferNoteReceiptRequest request) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanAdjustFgtnReceipt, null, () => AdjustReceipt(id, request));

    private async Task<Result> AdjustReceipt(Guid id, AdjustTransferNoteReceiptRequest request)
    {
        var reason = request.Notes?.Trim();
        if (string.IsNullOrEmpty(reason))
            return Error.Validation("TransferNote.Discrepancy", "Explain the adjustment in the receipt / discrepancy notes.");
        if (reason.Length > 500)
            return Error.Validation("TransferNote.Notes", "Keep the receipt notes within 500 characters and cite any supporting discrepancy report.");
        var note = await context.FinishedGoodsTransferNotes.AsSplitQuery()
            .Include(f => f.ProductPacking).ThenInclude(p => p.PackingLists).ThenInclude(l => l.Uom)
            .FirstOrDefaultAsync(f => f.Id == id);
        if (note == null)
            return Error.NotFound("TransferNote.NotFound", "Transfer note not found");
        if (!note.IsApproved)
            return Error.Validation("TransferNote.NotReceived", "Receive this transfer before adjusting its receipt.");
        if (note.QuantityReceived != request.SeenQuantityReceived || note.QuarantinedAtReceipt != request.SeenQuarantined)
            return Error.Conflict("TransferNote.Changed", "This receipt changed since you opened it. Reload it and adjust again.");
        var counted = Count(note, request.PhysicalCount, request.Damaged, request.NoLabel, request.Quarantined, request.Rejected, request.QuantityReceived);
        if (counted.IsFailure) return counted.Error;
        var count = counted.Value;
        if (count.Quarantined > note.QuarantinedAtReceipt || count.Rejected > note.RejectedAtReceipt)
            return Error.Validation("TransferNote.Disposition", "Packs are no longer quarantined or rejected at receipt. Record them as damaged or without a label.");
        // Packing lists already hold part of the stock: the saleable stock cannot fall below what is allocated or dispatched.
        var stockAfter = count.Saleable + note.AdjustmentQuantity + note.ReleasedReturnQuantity;
        if (stockAfter < note.AllocatedQuantity)
            return Error.Validation("TransferNote.Allocated",
                $"Packing lists hold {note.AllocatedQuantity} of this batch; the saleable quantity after the adjustment would leave {stockAfter}. Release the allocation first.");
        var previousPhysical = note.PhysicalCount ?? note.QuantityReceived;
        if (count.Physical == previousPhysical && count.Saleable == note.QuantityReceived && count.Quarantined == note.QuarantinedAtReceipt
            && count.Damaged == note.DamagedAtReceipt && count.NoLabel == note.NoLabelAtReceipt && count.Rejected == note.RejectedAtReceipt)
            return Error.Validation("TransferNote.Unchanged", "Nothing was changed.");
        var denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanAdjustFgtnReceipt);
        if (denied is not null) return denied;
        var actor = context.CurrentActorId.Value;
        context.FinishedGoodsReceiptAdjustments.Add(new FinishedGoodsReceiptAdjustment
        {
            FinishedGoodsTransferNoteId = note.Id, PreviousPhysicalCount = previousPhysical, PreviousReceived = note.QuantityReceived,
            PreviousQuarantined = note.QuarantinedAtReceipt, PreviousDamaged = note.DamagedAtReceipt, PreviousNoLabel = note.NoLabelAtReceipt, PreviousRejected = note.RejectedAtReceipt,
            PhysicalCount = count.Physical, Received = count.Saleable, Quarantined = count.Quarantined, Damaged = count.Damaged, NoLabel = count.NoLabel,
            Rejected = count.Rejected,
            Reason = reason, AdjustedById = actor, AdjustedAt = DateTime.UtcNow,
        });
        var saleableChange = count.Saleable - note.QuantityReceived;
        var quarantineChange = count.Quarantined - note.QuarantinedAtReceipt;
        note.QuantityReceived = count.Saleable;
        note.PhysicalCount = count.Physical;
        note.QuarantinedAtReceipt = count.Quarantined;
        note.DamagedAtReceipt = count.Damaged;
        note.NoLabelAtReceipt = count.NoLabel;
        note.RejectedAtReceipt = count.Rejected;
        if (await FinishedGoodsRepackagings.FromReceipt(context, note, count.Damaged, count.NoLabel, reason) is { } problem) return problem;
        if (saleableChange != 0)
            await FinishedGoodsStock.Post(context, note, saleableChange, "FgReceiptAdjustment", note.Id.ToString(), actor,
                $"FG receipt {note.TransferNoteNumber} adjusted: saleable {saleableChange:+0.####;-0.####}. {reason}");
        if (quarantineChange != 0)
            await FinishedGoodsStock.Post(context, note, quarantineChange, "FgReceiptQuarantine", note.Id.ToString(), actor,
                $"FG receipt {note.TransferNoteNumber} adjusted: quarantine {quarantineChange:+0.####;-0.####}. {reason}");
        denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanAdjustFgtnReceipt);
        if (denied is not null) return denied;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    /// <summary>
    /// "Return to department": the whole transfer was sent by mistake. It is only possible before receipt, so no stock moves. The
    /// department's production step opens again and what was sent can be transferred on a new note.
    /// </summary>
    public Task<Result> ReturnTransferNote(Guid id, ReturnTransferNoteRequest request) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanReturnFgtn, null, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (string.IsNullOrEmpty(reason) || reason.Length > 500)
                return Error.Validation("TransferNote.ReturnReason", "Give the reason for returning this transfer, within 500 characters.");
            var note = await context.FinishedGoodsTransferNotes.FirstOrDefaultAsync(item => item.Id == id);
            if (note is null) return Error.NotFound("TransferNote.NotFound", "Transfer note not found");
            if (note.IsApproved)
                return Error.Validation("TransferNote.Approved", "This transfer has already been received. Only a transfer still waiting for receipt can be returned.");
            if (note.ReturnedAt.HasValue) return Error.Conflict("TransferNote.Returned", "This transfer has already been returned.");
            (note.ReturnedAt, note.ReturnedById, note.ReturnReason) = (DateTime.UtcNow, context.CurrentActorId, reason);
            note.IsFulfilled = false;
            // A resend goes back to its repackaging record; a normal transfer opens its production step again.
            if (note.RepackagingId is null)
            {
                foreach (var other in await context.FinishedGoodsTransferNotes.Where(item => item.BatchManufacturingRecordId == note.BatchManufacturingRecordId
                             && item.IsFulfilled && item.RepackagingId == null && item.Id != note.Id).ToListAsync())
                    other.IsFulfilled = false;
                var step = await context.ProductionActivitySteps.Include(item => item.ProductionActivity).FirstOrDefaultAsync(item => item.Id == note.ProductionActivityStepId);
                if (step is { Status: ProductionStatus.Completed })
                {
                    (step.Status, step.CompletedAt) = (ProductionStatus.InProgress, null);
                    if (step.ProductionActivity is { Status: ProductionStatus.Completed } activity)
                        (activity.Status, activity.CompletedAt) = (ProductionStatus.InProgress, null);
                }
            }
            var denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanReturnFgtn);
            if (denied is not null) return denied;
            await context.SaveChangesAsync();
            return Result.Success();
        });

    /// <summary>
    /// Checks a count against what was sent. The count is whole packs or everything sent; each disposition is whole packs;
    /// together they cannot exceed the count; the saleable quantity given must be the count less the dispositions.
    /// </summary>
    private static Result<Counted> Count(FinishedGoodsTransferNote note, decimal physical, decimal damaged, decimal noLabel,
        decimal quarantined, decimal rejected, decimal saleable)
    {
        if (physical < 0 || quarantined < 0 || damaged < 0 || noLabel < 0 || rejected < 0)
            return Error.Validation("TransferNote.Received", "Quantities cannot be negative.");
        if (physical > note.TotalQuantity)
            return Error.Validation("TransferNote.Received", $"More was counted ({physical}) than was sent ({note.TotalQuantity}).");
        var unitsPerPack = FinishedGoodsUnits.UnitsPerPack(note);
        if (unitsPerPack is null)
            return Error.Validation("TransferNote.Packing", PackConversion.CannotConvert(note.ProductPacking));
        if (physical != note.TotalQuantity && !PackConversion.IsWholePacks(physical, unitsPerPack.Value))
            return Error.Validation("TransferNote.Received", $"What was received must be whole packs of {unitsPerPack.Value} units, or everything that was sent.");
        if (new[] { quarantined, damaged, noLabel, rejected }.Any(value => !PackConversion.IsWholePacks(value, unitsPerPack.Value)))
            return Error.Validation("TransferNote.Disposition", $"Damaged and unlabelled quantities must be whole packs of {unitsPerPack.Value} units.");
        var setAside = quarantined + damaged + noLabel + rejected;
        if (setAside > physical)
            return Error.Validation("TransferNote.Disposition", "Damaged and unlabelled packs together cannot exceed the physical count.");
        if (saleable != physical - setAside)
            return Error.Validation("TransferNote.Reconcile",
                $"The saleable quantity ({saleable}) must be the physical count ({physical}) less what was set aside ({setAside}).");
        return new Counted(physical, damaged, noLabel, quarantined, rejected, saleable);
    }

    private static string Dispositions(Counted count) =>
        (count.Quarantined > 0 ? $"; quarantined {count.Quarantined}" : "") + (count.Damaged > 0 ? $"; damaged {count.Damaged}" : "")
        + (count.NoLabel > 0 ? $"; no label {count.NoLabel}" : "")
        + (count.Rejected > 0 ? $"; rejected {count.Rejected}" : "");

    /// <summary>Adds the receiving supervisor, the product's department and, on the detail, the receipt corrections.</summary>
    private async Task DescribeReceipts(IReadOnlyCollection<FinishedGoodsTransferNoteDto> notes, bool withAdjustments)
    {
        if (notes.Count == 0) return;
        var ids = notes.Select(note => note.Id).ToList();
        var facts = await context.FinishedGoodsTransferNotes.IgnoreQueryFilters().AsNoTracking().Where(note => ids.Contains(note.Id))
            .Select(note => new { note.Id, note.AcceptedById, note.ReturnedById, RepackagingCode = note.Repackaging.Code, Department = note.BatchManufacturingRecord.ProductionScheduleProduct.Product.Department.Name })
            .ToDictionaryAsync(note => note.Id);
        var adjustments = withAdjustments
            ? await context.FinishedGoodsReceiptAdjustments.AsNoTracking().Where(item => ids.Contains(item.FinishedGoodsTransferNoteId))
                .OrderByDescending(item => item.AdjustedAt).ToListAsync()
            : [];
        var wanted = facts.Values.SelectMany(fact => new[] { fact.AcceptedById, fact.ReturnedById }).Concat(adjustments.Select(item => (Guid?)item.AdjustedById)).OfType<Guid>().Distinct().ToList();
        var people = await context.Users.AsNoTracking().IgnoreQueryFilters().Where(user => wanted.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => (user.FirstName + " " + user.LastName).Trim());
        foreach (var note in notes)
        {
            if (!facts.TryGetValue(note.Id, out var fact)) continue;
            note.DepartmentName = fact.Department;
            note.RepackagingCode = fact.RepackagingCode;
            note.ReturnedByName = fact.ReturnedById is { } returner ? people.GetValueOrDefault(returner) : null;
            note.ReceivedByName = fact.AcceptedById is { } person ? people.GetValueOrDefault(person) : null;
            note.ReceiptAdjustments = adjustments.Where(item => item.FinishedGoodsTransferNoteId == note.Id).Select(item => new FinishedGoodsReceiptAdjustmentDto
            {
                Id = item.Id, PreviousPhysicalCount = item.PreviousPhysicalCount, PreviousReceived = item.PreviousReceived,
                PreviousQuarantined = item.PreviousQuarantined, PreviousDamaged = item.PreviousDamaged, PreviousNoLabel = item.PreviousNoLabel, PreviousRejected = item.PreviousRejected,
                PhysicalCount = item.PhysicalCount, Received = item.Received, Quarantined = item.Quarantined, Damaged = item.Damaged, NoLabel = item.NoLabel,
                Rejected = item.Rejected, Reason = item.Reason, AdjustedBy = people.GetValueOrDefault(item.AdjustedById), AdjustedAt = item.AdjustedAt,
            }).ToList();
        }
    }
}
