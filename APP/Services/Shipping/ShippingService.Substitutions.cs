using APP.Services.Approvals;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.Shipping;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Shipping;

public sealed partial class ShippingService
{
    /// <summary>The packs a list holds from a batch that have not left: on the list, less those on dispatched waybills.</summary>
    private async Task<decimal> UndispatchedPacks(AllocateProductionOrder list, Guid noteId)
    {
        var held = list.Products.SelectMany(product => product.FulfilledQuantities).Where(line => line.FinishedGoodsTransferNoteId == noteId).Sum(line => line.Quantity);
        var gone = await context.ShipmentWaybillLines.Where(line => line.LoadingRecordLine.AllocateProductionOrderId == list.Id
                && line.LoadingRecordLine.FinishedGoodsTransferNoteId == noteId && line.ShipmentWaybill.Status != ShipmentWaybillStatus.ReadyForDispatch)
            .SumAsync(line => line.LoadedPacks);
        return held - gone;
    }

    private static string Swappable(AllocateProductionOrder list) =>
        list is null ? "Packing list not found."
        : list.CancelledAt.HasValue ? "This packing list has been cancelled."
        : list.DispatchedAt.HasValue ? "This packing list has been dispatched; its batches can no longer change."
        : null;

    /// <summary>
    /// Why a replacement cannot stand in for the original: it must be another released batch of the same product and packing
    /// style with the packs free.
    /// </summary>
    private static string Unsuitable(FinishedGoodsTransferNote original, FinishedGoodsTransferNote replacement, decimal yield, Guid? customerId)
    {
        if (replacement is null || replacement.Id == original.Id) return "Choose another batch to substitute in.";
        if (replacement.BatchManufacturingRecord?.ProductionScheduleProduct?.ProductId != original.BatchManufacturingRecord?.ProductionScheduleProduct?.ProductId
            || replacement.ProductPackingId != original.ProductPackingId)
            return "The replacement batch must be the same product and packing style.";
        if (FinishedGoodsStock.Eligible(replacement) is { } problem) return problem.Description;
        if (FinishedGoodsStock.HeldForAnother(replacement, customerId) is { } held) return held.Description;
        return replacement.AvailableQuantity < yield ? $"Batch {replacement.BatchManufacturingRecord?.BatchNumber} does not have the packs free." : null;
    }

    private Task<Guid?> CustomerOf(AllocateProductionOrder list) => context.ProductionOrders.IgnoreQueryFilters()
        .Where(order => order.Id == list.ProductionOrderId).Select(order => (Guid?)order.CustomerId).FirstOrDefaultAsync();

    private IQueryable<FinishedGoodsTransferNote> Notes => context.FinishedGoodsTransferNotes
        .Include(note => note.BatchManufacturingRecord).ThenInclude(batch => batch.ProductionScheduleProduct)
        .Include(note => note.ProductPacking).ThenInclude(packing => packing.PackingLists).ThenInclude(row => row.Uom);

    /// <summary>Record a batch substitution request. It changes nothing until approved.</summary>
    public Task<Result<ShippingCreatedDto>> RequestSubstitution(RequestBatchSubstitution request) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanRequestBatchSubstitution, null, async () =>
        {
            if (request is null) return Error.Validation("Substitution.Request", "Send the substitution.");
            var reason = request.Reason?.Trim();
            if (string.IsNullOrEmpty(reason) || reason.Length > 1000) return Error.Validation("Substitution.Reason", "Give the reason for the substitution.");
            if (request.Packs <= 0 || request.Packs != decimal.Truncate(request.Packs)) return Error.Validation("Substitution.Packs", "Substitute a whole number of packs.");
            var list = await ListsWithStock.FirstOrDefaultAsync(item => item.Id == request.AllocateProductionOrderId);
            if (Swappable(list) is { } refused) return Error.Validation("Substitution.List", refused);
            if (await UndispatchedPacks(list, request.OriginalNoteId) < request.Packs)
                return Error.Validation("Substitution.Packs", "The packing list does not hold that many undispatched packs of this batch.");
            if (await context.BatchSubstitutions.AnyAsync(item => item.AllocateProductionOrderId == list.Id && item.Status == BatchSubstitutionStatus.Pending))
                return Error.Conflict("Substitution.Pending", "This packing list already has a substitution waiting for approval.");
            var original = await Notes.FirstAsync(note => note.Id == request.OriginalNoteId);
            var replacement = await Notes.FirstOrDefaultAsync(note => note.Id == request.ReplacementNoteId);
            var unitsPerPack = FinishedGoodsUnits.UnitsPerPack(original);
            if (unitsPerPack is not > 0) return Error.Validation("Substitution.Packing", PackConversion.CannotConvert(original.ProductPacking));
            if (Unsuitable(original, replacement, request.Packs * unitsPerPack.Value, await CustomerOf(list)) is { } unsuitable) return Error.Validation("Substitution.Replacement", unsuitable);
            var substitution = new BatchSubstitution
            {
                Id = Guid.NewGuid(), Code = await NextCode("BS", context.BatchSubstitutions.IgnoreQueryFilters().Select(item => item.Code)),
                AllocateProductionOrderId = list.Id, OriginalNoteId = original.Id, ReplacementNoteId = replacement.Id, Packs = request.Packs,
                Reason = reason, Status = BatchSubstitutionStatus.Pending,
            };
            context.BatchSubstitutions.Add(substitution);
            var saved = await Save(PermissionKeys.CanRequestBatchSubstitution);
            if (saved.IsFailure) return saved.Error;
            // The approval document always waits for a person.
            await DirectApprovals.Restart(context, SubstitutionModelType, substitution.Id);
            await DirectApprovals.AnnounceSubmissions(context, SubstitutionModelType, [substitution.Id], context.CurrentActorId);
            return Result.Success(new ShippingCreatedDto { Id = substitution.Id, Code = substitution.Code });
        });

    public Task<Result> ApproveSubstitution(Guid id, DecideBatchSubstitutionRequest request) => DecideSubstitution(id, request, ApprovalStatus.Approved);
    public Task<Result> RejectSubstitution(Guid id, DecideBatchSubstitutionRequest request) => DecideSubstitution(id, request, ApprovalStatus.Rejected);

    private Task<Result> DecideSubstitution(Guid id, DecideBatchSubstitutionRequest request, ApprovalStatus decision)
    {
        var key = decision == ApprovalStatus.Approved ? PermissionKeys.CanApproveBatchSubstitution : PermissionKeys.CanRejectBatchSubstitution;
        return FinishedGoodsStock.Write(context, key, null, async () =>
        {
            var comments = request?.Comments?.Trim();
            if (decision == ApprovalStatus.Rejected && string.IsNullOrEmpty(comments)) return Error.Validation("Substitution.Reason", "Give the reason for rejecting.");
            if (comments?.Length > 1000) return Error.Validation("Substitution.Reason", "Keep the comment within 1,000 characters.");
            var substitution = await context.BatchSubstitutions.FirstOrDefaultAsync(item => item.Id == id);
            if (substitution is null) return Error.NotFound("Substitution.NotFound", "Batch substitution not found.");
            if (substitution.Status != BatchSubstitutionStatus.Pending) return Error.Conflict("Substitution.Decided", "This substitution has already been decided.");
            var decided = await DirectApprovals.Decide(context, SubstitutionModelType, id, context.CurrentActorId ?? Guid.Empty, decision, comments);
            if (decided.IsFailure) return decided.Error;
            if (decided.Value)
            {
                // The last stage approved: the packs move now, against today's stock.
                if (decision == ApprovalStatus.Approved && await Apply(substitution) is { } problem) return problem;
                (substitution.Status, substitution.DecidedAt, substitution.DecidedById, substitution.DecisionComments) =
                    (decision == ApprovalStatus.Approved ? BatchSubstitutionStatus.Approved : BatchSubstitutionStatus.Rejected, Now, context.CurrentActorId, comments);
            }
            return await Save(key);
        });
    }

    /// <summary>
    /// Moves the packs from the original batch to the replacement: the packing list lines, the reservations, and the loading and
    /// waybill lines not yet dispatched.
    /// </summary>
    private async Task<Error> Apply(BatchSubstitution substitution)
    {
        var list = await ListsWithStock.FirstOrDefaultAsync(item => item.Id == substitution.AllocateProductionOrderId);
        if (Swappable(list) is { } refused) return Error.Validation("Substitution.List", refused);
        if (await UndispatchedPacks(list, substitution.OriginalNoteId) < substitution.Packs)
            return Error.Validation("Substitution.Packs", "The packing list no longer holds that many undispatched packs of the original batch.");
        var original = await Notes.FirstAsync(note => note.Id == substitution.OriginalNoteId);
        var replacement = await Notes.FirstAsync(note => note.Id == substitution.ReplacementNoteId);
        var unitsPerPack = FinishedGoodsUnits.UnitsPerPack(original) ?? 0;
        if (unitsPerPack <= 0) return Error.Validation("Substitution.Packing", PackConversion.CannotConvert(original.ProductPacking));
        var yield = substitution.Packs * unitsPerPack;
        if (Unsuitable(original, replacement, yield, await CustomerOf(list)) is { } unsuitable) return Error.Validation("Substitution.Replacement", unsuitable);

        var remaining = substitution.Packs;
        foreach (var product in list.Products)
            foreach (var line in product.FulfilledQuantities.Where(line => line.FinishedGoodsTransferNoteId == original.Id).ToList())
            {
                if (remaining <= 0) break;
                var moved = Math.Min(remaining, line.Quantity);
                remaining -= moved;
                line.Quantity -= moved; line.YieldQuantity = line.Quantity * line.UnitsPerPack;
                if (line.Quantity == 0) product.FulfilledQuantities.Remove(line);
                var target = product.FulfilledQuantities.FirstOrDefault(item => item.FinishedGoodsTransferNoteId == replacement.Id);
                if (target is null)
                    product.FulfilledQuantities.Add(new AllocateProductQuantity { FinishedGoodsTransferNoteId = replacement.Id, Quantity = moved, YieldQuantity = moved * unitsPerPack, UnitsPerPack = unitsPerPack });
                else { target.Quantity += moved; target.YieldQuantity = target.Quantity * target.UnitsPerPack; }
            }
        original.AllocatedQuantity = Math.Max(0, original.AllocatedQuantity - yield);
        replacement.AllocatedQuantity += yield;

        // Loaded but not dispatched: the vehicle now carries the replacement batch.
        var toMove = substitution.Packs;
        var loaded = await context.LoadingRecordLines.Where(line => line.AllocateProductionOrderId == list.Id && line.FinishedGoodsTransferNoteId == original.Id
                && line.LoadingRecord.DeletedAt == null && !context.ShipmentWaybillLines.Any(waybill => waybill.LoadingRecordLineId == line.Id && waybill.ShipmentWaybill.Status != ShipmentWaybillStatus.ReadyForDispatch))
            .ToListAsync();
        foreach (var line in loaded)
        {
            if (toMove <= 0) break;
            var waybillLine = await context.ShipmentWaybillLines.FirstOrDefaultAsync(item => item.LoadingRecordLineId == line.Id);
            if (line.LoadedPacks <= toMove)
            {
                toMove -= line.LoadedPacks;
                line.FinishedGoodsTransferNoteId = replacement.Id;
                continue;
            }
            var split = new LoadingRecordLine
            {
                Id = Guid.NewGuid(), LoadingRecordId = line.LoadingRecordId, AllocateProductionOrderId = line.AllocateProductionOrderId, ProductId = line.ProductId,
                ProductPackingId = line.ProductPackingId, FinishedGoodsTransferNoteId = replacement.Id, PlannedPacks = toMove, LoadedPacks = toMove,
                UnitsPerPack = line.UnitsPerPack,
            };
            line.LoadedPacks -= toMove; line.PlannedPacks = Math.Max(line.LoadedPacks, line.PlannedPacks - toMove);
            context.LoadingRecordLines.Add(split);
            if (waybillLine is not null)
            {
                waybillLine.LoadedPacks -= toMove;
                context.ShipmentWaybillLines.Add(new ShipmentWaybillLine { Id = Guid.NewGuid(), ShipmentWaybillId = waybillLine.ShipmentWaybillId, LoadingRecordLineId = split.Id, LoadedPacks = toMove });
            }
            toMove = 0;
        }
        return null;
    }

    /// <summary>Batch Substitution History, newest first.</summary>
    public async Task<Paginateable<IEnumerable<BatchSubstitutionDto>>> Substitutions(int page, int pageSize, string search)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var query = context.BatchSubstitutions.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(item => item.Code.ToLower().Contains(term) || item.AllocateProductionOrder.Code.ToLower().Contains(term)
                || item.OriginalNote.BatchManufacturingRecord.BatchNumber.ToLower().Contains(term) || item.ReplacementNote.BatchManufacturingRecord.BatchNumber.ToLower().Contains(term));
        }
        return await Page(query.OrderByDescending(item => item.CreatedAt).Select(item => new BatchSubstitutionDto
        {
            Id = item.Id, Code = item.Code, AllocateProductionOrderId = item.AllocateProductionOrderId, PackingListCode = item.AllocateProductionOrder.Code,
            ProductName = item.OriginalNote.BatchManufacturingRecord.ProductionScheduleProduct.Product.Name,
            OriginalBatch = item.OriginalNote.BatchManufacturingRecord.BatchNumber, ReplacementBatch = item.ReplacementNote.BatchManufacturingRecord.BatchNumber,
            Packs = item.Packs, Reason = item.Reason, SupervisorName = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
            Status = item.Status, CreatedAt = item.CreatedAt, DecisionComments = item.DecisionComments,
        }), page, pageSize);
    }

    /// <summary>The packing lists whose batches can still be swapped, with each batch's undispatched packs and eligible replacements.</summary>
    public async Task<List<SubstitutablePackingListDto>> Substitutable(Guid? customerId)
    {
        using var allProducts = context.SeeProductsOfAllDepartments();
        var lists = await ListsWithStock.AsNoTracking().Include(list => list.ProductionOrder).ThenInclude(order => order.Customer)
            .Where(list => list.Approved && list.CancelledAt == null && list.DispatchedAt == null && list.SubmittedAt != null
                && (customerId == null || list.ProductionOrder.CustomerId == customerId))
            .OrderByDescending(list => list.CreatedAt).ToListAsync();
        var candidates = await Notes.AsNoTracking().Where(note => note.Approved && !note.IsOnHold && !note.RequiresStockReconciliation).ToListAsync();
        var result = new List<SubstitutablePackingListDto>();
        foreach (var list in lists)
        {
            var batches = new List<SubstitutableBatchDto>();
            foreach (var product in list.Products)
                foreach (var group in product.FulfilledQuantities.GroupBy(line => line.FinishedGoodsTransferNoteId))
                {
                    var note = group.First().FinishedGoodsTransferNote;
                    var packs = await UndispatchedPacks(list, group.Key);
                    if (packs <= 0 || batches.Any(batch => batch.FinishedGoodsTransferNoteId == group.Key)) continue;
                    batches.Add(new SubstitutableBatchDto
                    {
                        FinishedGoodsTransferNoteId = group.Key, BatchNumber = note?.BatchManufacturingRecord?.BatchNumber, ProductId = product.ProductId,
                        ProductName = product.Product?.Name, PackingStyle = product.ProductPacking?.Name, Packs = packs,
                        Replacements = candidates.Where(candidate => candidate.Id != group.Key && candidate.ProductPackingId == note?.ProductPackingId
                                && candidate.BatchManufacturingRecord?.ProductionScheduleProduct?.ProductId == product.ProductId && FinishedGoodsStock.Eligible(candidate) is null
                                && FinishedGoodsStock.HeldForAnother(candidate, list.ProductionOrder?.CustomerId) is null)
                            .Select(candidate => new ReplacementBatchDto
                            {
                                FinishedGoodsTransferNoteId = candidate.Id, BatchNumber = candidate.BatchManufacturingRecord?.BatchNumber, ExpiryDate = candidate.BatchManufacturingRecord?.ExpiryDate,
                                AvailablePacks = FinishedGoodsUnits.UnitsPerPack(candidate) is > 0 and var units ? decimal.Floor(candidate.AvailableQuantity / units) : 0,
                            })
                            .Where(candidate => candidate.AvailablePacks > 0).OrderBy(candidate => candidate.ExpiryDate).ToList(),
                    });
                }
            if (batches.Count > 0) result.Add(new SubstitutablePackingListDto { Id = list.Id, Code = list.Code, CustomerName = list.ProductionOrder?.Customer?.Name, Batches = batches });
        }
        return result;
    }
}
