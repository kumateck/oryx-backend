using APP.Extensions;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.FinishedGoods;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionSchedules;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Receiving a finished goods transfer (Final Finished Goods Processes, the FGTN receipt dialog): the store counts what arrived
/// and sets aside what is quarantined, damaged or rejected. The saleable rest is the received stock. Quarantined packs stay
/// on site and are not available; damaged and rejected packs are recorded and are not stock. "Adjust" corrects a receipt
/// in the same dialog, its notes giving the reason, keeping the previous figures.
/// </summary>
public partial class ProductionScheduleRepository
{
    private sealed record Counted(decimal Physical, decimal Quarantined, decimal Damaged, decimal Rejected, decimal Saleable);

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

        // Without a count the request is the earlier receipt: everything received is saleable.
        var counted = Count(transferNote, request.PhysicalCount ?? request.QuantityReceived, request.Quarantined, request.Damaged, request.Rejected,
            request.QuantityReceived);
        if (counted.IsFailure) return counted.Error;
        var count = counted.Value;
        if ((count.Physical < transferNote.TotalQuantity || count.Saleable < count.Physical) && string.IsNullOrWhiteSpace(request.Notes))
            return Error.Validation("TransferNote.Discrepancy", "Explain the shortage, quarantine, damage or rejection before receiving this transfer.");
        var denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanApproveFgtn);
        if (denied is not null) return denied;
        transferNote.AcceptedById = context.CurrentActorId;
        transferNote.IsApproved = true;
        transferNote.QuantityReceived = count.Saleable;
        transferNote.PhysicalCount = count.Physical;
        transferNote.QuarantinedAtReceipt = count.Quarantined;
        transferNote.DamagedAtReceipt = count.Damaged;
        transferNote.RejectedAtReceipt = count.Rejected;
        transferNote.Notes = request.Notes;
        transferNote.AcceptedAt = DateTime.UtcNow;
        context.FinishedGoodsTransferNotes.Update(transferNote);
        var actor = context.CurrentActorId.Value;
        var summary = $"FG receipt {transferNote.TransferNoteNumber}; sent {transferNote.TotalQuantity}; counted {count.Physical}; saleable {count.Saleable}"
            + Dispositions(count) + $". {request.Notes}";
        await FinishedGoodsStock.Post(context, transferNote, count.Saleable, "FgReceipt", transferNote.Id.ToString(), actor, summary);
        if (count.Quarantined > 0)
            await FinishedGoodsStock.Post(context, transferNote, count.Quarantined, "FgReceiptQuarantine", transferNote.Id.ToString(), actor,
                $"FG receipt {transferNote.TransferNoteNumber}: {count.Quarantined} held in quarantine. {request.Notes}");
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
        var counted = Count(note, request.PhysicalCount, request.Quarantined, request.Damaged, request.Rejected, request.QuantityReceived);
        if (counted.IsFailure) return counted.Error;
        var count = counted.Value;
        // Packing lists already hold part of the stock: the saleable stock cannot fall below what is allocated or dispatched.
        var stockAfter = count.Saleable + note.AdjustmentQuantity + note.ReleasedReturnQuantity;
        if (stockAfter < note.AllocatedQuantity)
            return Error.Validation("TransferNote.Allocated",
                $"Packing lists hold {note.AllocatedQuantity} of this batch; the saleable quantity after the adjustment would leave {stockAfter}. Release the allocation first.");
        var previousPhysical = note.PhysicalCount ?? note.QuantityReceived;
        if (count.Physical == previousPhysical && count.Saleable == note.QuantityReceived && count.Quarantined == note.QuarantinedAtReceipt
            && count.Damaged == note.DamagedAtReceipt && count.Rejected == note.RejectedAtReceipt)
            return Error.Validation("TransferNote.Unchanged", "Nothing was changed.");
        var denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanAdjustFgtnReceipt);
        if (denied is not null) return denied;
        var actor = context.CurrentActorId.Value;
        context.FinishedGoodsReceiptAdjustments.Add(new FinishedGoodsReceiptAdjustment
        {
            FinishedGoodsTransferNoteId = note.Id, PreviousPhysicalCount = previousPhysical, PreviousReceived = note.QuantityReceived,
            PreviousQuarantined = note.QuarantinedAtReceipt, PreviousDamaged = note.DamagedAtReceipt, PreviousRejected = note.RejectedAtReceipt,
            PhysicalCount = count.Physical, Received = count.Saleable, Quarantined = count.Quarantined, Damaged = count.Damaged, Rejected = count.Rejected,
            Reason = reason, AdjustedById = actor, AdjustedAt = DateTime.UtcNow,
        });
        var saleableChange = count.Saleable - note.QuantityReceived;
        var quarantineChange = count.Quarantined - note.QuarantinedAtReceipt;
        note.QuantityReceived = count.Saleable;
        note.PhysicalCount = count.Physical;
        note.QuarantinedAtReceipt = count.Quarantined;
        note.DamagedAtReceipt = count.Damaged;
        note.RejectedAtReceipt = count.Rejected;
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
    /// Checks a count against what was sent. The count is whole packs or everything sent; each disposition is whole packs;
    /// together they cannot exceed the count; the saleable quantity given must be the count less the dispositions.
    /// </summary>
    private static Result<Counted> Count(FinishedGoodsTransferNote note, decimal physical, decimal quarantined, decimal damaged, decimal rejected, decimal saleable)
    {
        if (physical < 0 || quarantined < 0 || damaged < 0 || rejected < 0)
            return Error.Validation("TransferNote.Received", "Quantities cannot be negative.");
        if (physical > note.TotalQuantity)
            return Error.Validation("TransferNote.Received", $"More was counted ({physical}) than was sent ({note.TotalQuantity}).");
        var unitsPerPack = FinishedGoodsUnits.UnitsPerPack(note);
        if (unitsPerPack is null)
            return Error.Validation("TransferNote.Packing", PackConversion.CannotConvert(note.ProductPacking));
        if (physical != note.TotalQuantity && !PackConversion.IsWholePacks(physical, unitsPerPack.Value))
            return Error.Validation("TransferNote.Received", $"What was received must be whole packs of {unitsPerPack.Value} units, or everything that was sent.");
        if (new[] { quarantined, damaged, rejected }.Any(value => !PackConversion.IsWholePacks(value, unitsPerPack.Value)))
            return Error.Validation("TransferNote.Disposition", $"Quarantined, damaged and rejected quantities must be whole packs of {unitsPerPack.Value} units.");
        var setAside = quarantined + damaged + rejected;
        if (setAside > physical)
            return Error.Validation("TransferNote.Disposition", "Quarantined, damaged and rejected packs together cannot exceed the physical count.");
        if (saleable != physical - setAside)
            return Error.Validation("TransferNote.Reconcile",
                $"The saleable quantity ({saleable}) must be the physical count ({physical}) less what was set aside ({setAside}).");
        return new Counted(physical, quarantined, damaged, rejected, saleable);
    }

    private static string Dispositions(Counted count) =>
        (count.Quarantined > 0 ? $"; quarantined {count.Quarantined}" : "") + (count.Damaged > 0 ? $"; damaged {count.Damaged}" : "")
        + (count.Rejected > 0 ? $"; rejected {count.Rejected}" : "");

    /// <summary>Adds the receiving supervisor, the product's department and, on the detail, the receipt corrections.</summary>
    private async Task DescribeReceipts(IReadOnlyCollection<FinishedGoodsTransferNoteDto> notes, bool withAdjustments)
    {
        if (notes.Count == 0) return;
        var ids = notes.Select(note => note.Id).ToList();
        var facts = await context.FinishedGoodsTransferNotes.IgnoreQueryFilters().AsNoTracking().Where(note => ids.Contains(note.Id))
            .Select(note => new { note.Id, note.AcceptedById, Department = note.BatchManufacturingRecord.ProductionScheduleProduct.Product.Department.Name })
            .ToDictionaryAsync(note => note.Id);
        var adjustments = withAdjustments
            ? await context.FinishedGoodsReceiptAdjustments.AsNoTracking().Where(item => ids.Contains(item.FinishedGoodsTransferNoteId))
                .OrderByDescending(item => item.AdjustedAt).ToListAsync()
            : [];
        var wanted = facts.Values.Select(fact => fact.AcceptedById).Concat(adjustments.Select(item => (Guid?)item.AdjustedById)).OfType<Guid>().Distinct().ToList();
        var people = await context.Users.AsNoTracking().IgnoreQueryFilters().Where(user => wanted.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => (user.FirstName + " " + user.LastName).Trim());
        foreach (var note in notes)
        {
            if (!facts.TryGetValue(note.Id, out var fact)) continue;
            note.DepartmentName = fact.Department;
            note.ReceivedByName = fact.AcceptedById is { } person ? people.GetValueOrDefault(person) : null;
            note.ReceiptAdjustments = adjustments.Where(item => item.FinishedGoodsTransferNoteId == note.Id).Select(item => new FinishedGoodsReceiptAdjustmentDto
            {
                Id = item.Id, PreviousPhysicalCount = item.PreviousPhysicalCount, PreviousReceived = item.PreviousReceived,
                PreviousQuarantined = item.PreviousQuarantined, PreviousDamaged = item.PreviousDamaged, PreviousRejected = item.PreviousRejected,
                PhysicalCount = item.PhysicalCount, Received = item.Received, Quarantined = item.Quarantined, Damaged = item.Damaged,
                Rejected = item.Rejected, Reason = item.Reason, AdjustedBy = people.GetValueOrDefault(item.AdjustedById), AdjustedAt = item.AdjustedAt,
            }).ToList();
        }
    }
}
