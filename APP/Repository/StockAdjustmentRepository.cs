using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using APP.Services.Authorization;
using APP.Services.Materials;
using APP.Services.Production;
using AutoMapper;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.BinCards;
using DOMAIN.Entities.InventoryLedgers;
using DOMAIN.Entities.ItemTransactionLogs;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.StockAdjustments;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class StockAdjustmentRepository(
    ApplicationDbContext context,
    IApprovalRepository approvalRepository,
    IMapper mapper
) : IStockAdjustmentRepository
{
    public async Task<Result<Paginateable<IEnumerable<CollectionItemDto>>>> GetMaterialOptions(
        Guid userId, MaterialKind kind, int page, int pageSize, string searchQuery)
    {
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanCreateMaterialStockAdjustment))
            return Error.Forbidden("StockAdjustment.Permission", "You do not have permission to create stock adjustments.");
        if (await ActorDepartment(userId) is not { } departmentId) return DepartmentRequired;
        var materials = context.Materials.AsNoTracking().Where(material => material.DeletedAt == null && material.Kind == kind
            && material.Departments.Any(link => link.DeletedAt == null && link.DepartmentId == departmentId));
        if (!string.IsNullOrWhiteSpace(searchQuery))
            materials = materials.WhereSearch(searchQuery, material => material.Code, material => material.Name);
        return await PaginationHelper.GetPaginatedResultAsync(materials.OrderBy(material => material.Code).ThenBy(material => material.Id),
            Math.Clamp(page, 1, int.MaxValue / 100), Math.Clamp(pageSize, 1, 100),
            material => new CollectionItemDto { Id = material.Id, Code = material.Code, Name = material.Name });
    }

    private Task<Guid?> ActorDepartment(Guid? userId) => userId is { } id
        ? context.Users.Where(user => user.Id == id).Select(user => user.DepartmentId).SingleOrDefaultAsync()
        : Task.FromResult<Guid?>(null);

    private static Error DepartmentRequired =>
        Error.Forbidden("StockAdjustment.Department", "Stock adjustments require an assigned department.");

    public Task<Result<StockAdjustmentSummaryDto>> CreateStockAdjustment(
        CreateStockAdjustmentRequest request,
        Guid userId
    ) => ProductionMaterialTransaction.Run<StockAdjustmentSummaryDto>(context, async () =>
    {
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanCreateMaterialStockAdjustment))
            return Error.Forbidden("StockAdjustment.Permission", "You do not have permission to create stock adjustments.");
        if (await ActorDepartment(userId) is not { } departmentId) return DepartmentRequired;

        foreach (var line in request.Lines)
        {
            if (line.PhysicalCount < 0)
                return Error.Validation(
                    "PhysicalCount.Invalid",
                    $"Physical count cannot be negative for ModelId: {line.ModelId}"
                );
        }

        var adjustment = new StockAdjustment
        {
            AdjustmentNumber = request.AdjustmentNumber,
            AdjustmentDate = request.AdjustmentDate,
            TargetType = request.TargetType,
            DepartmentId = departmentId,
            CreatedById = userId,
            CreatedAt = DateTime.UtcNow,
            Approved = false,
        };

        await context.StockAdjustments.AddAsync(adjustment);

        foreach (var lineRequest in request.Lines)
        {
            var adjustmentLine = new StockAdjustmentLine
            {
                StockAdjustment = adjustment,
                PhysicalCount = lineRequest.PhysicalCount,
                ReasonCode = lineRequest.ReasonCode.ToString(),
                Notes = lineRequest.Notes,
                CreatedById = userId,
                CreatedAt = DateTime.UtcNow,
            };

            if (request.TargetType == StockAdjustmentTarget.Item)
            {
                var item = await context.Items.FirstOrDefaultAsync(i =>
                    i.Id == lineRequest.ModelId
                );
                if (item == null)
                    return Error.NotFound(
                        "Item.NotFound",
                        $"Item not found: {lineRequest.ModelId}"
                    );

                adjustmentLine.ItemId = item.Id;
                adjustmentLine.SystemQuantitySnapshot = item.AvailableQuantity;
                adjustmentLine.Variance = lineRequest.PhysicalCount - item.AvailableQuantity;
            }
            else if (request.TargetType == StockAdjustmentTarget.Material)
            {
                var shelfBatch = await context.ShelfMaterialBatches.FirstOrDefaultAsync(s =>
                    s.Id == lineRequest.ModelId && s.DeletedAt == null && s.MaterialBatch.DeletedAt == null
                    && s.MaterialBatch.Material.DeletedAt == null
                    && s.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.DepartmentId == departmentId
                    && s.MaterialBatch.Material.Departments.Any(link => link.DeletedAt == null && link.DepartmentId == departmentId)
                );
                if (shelfBatch == null)
                    return Error.NotFound(
                        "ShelfMaterialBatch.NotFound",
                        "The batch must be on a shelf in your department and its material must be linked to your department."
                    );

                adjustmentLine.ShelfMaterialBatchId = shelfBatch.Id;
                adjustmentLine.SystemQuantitySnapshot = shelfBatch.Quantity;
                adjustmentLine.Variance = lineRequest.PhysicalCount - shelfBatch.Quantity;
            }
            else // Product
            {
                var transferNote = await context.FinishedGoodsTransferNotes.FirstOrDefaultAsync(t =>
                    t.Id == lineRequest.ModelId && t.ToWarehouse.DepartmentId == departmentId
                );
                if (transferNote == null)
                    return Error.NotFound(
                        "FinishedGoodsTransferNote.NotFound",
                        $"Finished goods transfer note not found: {lineRequest.ModelId}"
                    );

                adjustmentLine.FinishedGoodsTransferNoteId = transferNote.Id;
                adjustmentLine.SystemQuantitySnapshot = transferNote.PhysicalQuantity;
                adjustmentLine.Variance = lineRequest.PhysicalCount - transferNote.PhysicalQuantity;
            }

            await context.StockAdjustmentLines.AddAsync(adjustmentLine);
        }

        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanCreateMaterialStockAdjustment))
            return Error.Forbidden("StockAdjustment.Permission", "You do not have permission to create stock adjustments.");
        await context.SaveChangesAsync();

        await approvalRepository.CreateInitialApprovalsAsync(
            nameof(StockAdjustment),
            adjustment.Id
        );

        // Check if it was auto-approved (no stages)
        var updatedAdjustment = await context
            .StockAdjustments.AsSplitQuery()
            .Include(a => a.Lines)
            .FirstOrDefaultAsync(a => a.Id == adjustment.Id);

        if (updatedAdjustment is { Approved: true })
        {
            var applyResult = await ApplyStockAdjustment(updatedAdjustment.Id, userId);
            if (!applyResult.IsSuccess)
                return applyResult.Error;
        }

        return new StockAdjustmentSummaryDto
        {
            Id = adjustment.Id,
            AdjustmentNumber = adjustment.AdjustmentNumber,
            AdjustmentDate = adjustment.AdjustmentDate,
            LinesProcessed = adjustment.Lines.Count,
            TotalVariance = adjustment.Lines.Sum(l => Math.Abs(l.Variance)),
            Approved = updatedAdjustment?.Approved ?? false,
            TargetType = adjustment.TargetType,
        };
    });

    public async Task<
        Result<Paginateable<IEnumerable<StockAdjustmentSummaryDto>>>
    > GetStockAdjustments(
        int page,
        int pageSize,
        string searchQuery,
        bool? approved = null,
        StockAdjustmentTarget? targetType = null
    )
    {
        if (await ActorDepartment(context.CurrentActorId) is not { } departmentId) return DepartmentRequired;
        var query = context
            .StockAdjustments.AsSplitQuery()
            .Where(adjustment => adjustment.DeletedAt == null && adjustment.DepartmentId == departmentId)
            .Include(a => a.Lines)
                .ThenInclude(l => l.Item)
                    .ThenInclude(i => i.UnitOfMeasure)
            .Include(a => a.Lines)
                .ThenInclude(l => l.ShelfMaterialBatch)
                    .ThenInclude(s => s.MaterialBatch)
                        .ThenInclude(mb => mb.Material)
            .Include(a => a.Lines)
                .ThenInclude(l => l.ShelfMaterialBatch)
                    .ThenInclude(s => s.UoM)
            .Include(a => a.Lines)
                .ThenInclude(l => l.FinishedGoodsTransferNote)
                    .ThenInclude(t => t.UoM)
            .Include(a => a.Lines)
                .ThenInclude(l => l.FinishedGoodsTransferNote)
                    .ThenInclude(t => t.BatchManufacturingRecord)
                        .ThenInclude(b => b.ProductionScheduleProduct)
                            .ThenInclude(p => p.Product)
            .OrderByDescending(a => a.AdjustmentDate)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, a => a.AdjustmentNumber);
        }

        if (approved.HasValue)
        {
            query = query.Where(a => a.Approved == approved.Value);
        }

        if (targetType.HasValue)
        {
            query = query.Where(a => a.TargetType == targetType.Value);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            a => new StockAdjustmentSummaryDto
            {
                Id = a.Id,
                AdjustmentNumber = a.AdjustmentNumber,
                AdjustmentDate = a.AdjustmentDate,
                LinesProcessed = a.Lines.Count,
                TotalVariance = a.Lines.Sum(l => Math.Abs(l.Variance)),
                Approved = a.Approved,
                TargetType = a.TargetType,
                Lines = a
                    .Lines.Select(l => new StockAdjustmentLineSummaryDto
                    {
                        Id = l.Id,
                        Name = a.TargetType switch
                        {
                            StockAdjustmentTarget.Item => l.Item?.Name,
                            StockAdjustmentTarget.Material => l.ShelfMaterialBatch
                                ?.MaterialBatch
                                ?.Material
                                ?.Name,
                            StockAdjustmentTarget.Product => l.FinishedGoodsTransferNote
                                ?.BatchManufacturingRecord
                                ?.ProductionScheduleProduct
                                ?.Product
                                ?.Name,
                            _ => null,
                        },
                        CodeOrBatch = a.TargetType switch
                        {
                            StockAdjustmentTarget.Item => l.Item?.Code,
                            StockAdjustmentTarget.Material => l.ShelfMaterialBatch
                                ?.MaterialBatch
                                ?.BatchNumber,
                            StockAdjustmentTarget.Product =>
                                l.FinishedGoodsTransferNote?.TransferNoteNumber,
                            _ => null,
                        },
                        PhysicalCount = l.PhysicalCount,
                        SystemQuantitySnapshot = l.SystemQuantitySnapshot,
                        Variance = l.Variance,
                        UoM = a.TargetType switch
                        {
                            StockAdjustmentTarget.Item => mapper.Map<UnitOfMeasureDto>(
                                l.Item?.UnitOfMeasure
                            ),
                            StockAdjustmentTarget.Material => mapper.Map<UnitOfMeasureDto>(
                                l.ShelfMaterialBatch?.UoM
                            ),
                            StockAdjustmentTarget.Product => mapper.Map<UnitOfMeasureDto>(
                                l.FinishedGoodsTransferNote?.UoM
                            ),
                            _ => null,
                        },
                    })
                    .ToList(),
            }
        );
    }

    public async Task<Result<StockAdjustmentDetailDto>> GetStockAdjustment(Guid id)
    {
        if (context.CurrentActorId is not { } actorId) return DepartmentRequired;
        var departmentId = await ActorDepartment(actorId);
        var adjustments = context.StockAdjustments.Where(adjustment => adjustment.DeletedAt == null);
        var visible = adjustments.Where(adjustment => departmentId.HasValue && adjustment.DepartmentId == departmentId);
        var grants = await CurrentPermissionSet.Load(context, actorId);
        if (grants.Contains(PermissionKeys.CanViewPendingApprovals))
        {
            var roles = await context.UserRoles.Where(link => link.UserId == actorId).Select(link => link.RoleId).ToListAsync();
            var pending = (await PendingApprovalQueries.For(context, actorId, roles)).StockAdjustments.Select(item => item.Id);
            visible = adjustments.Where(adjustment => (departmentId.HasValue && adjustment.DepartmentId == departmentId)
                || pending.Contains(adjustment.Id));
        }
        var adjustment = await visible.AsSplitQuery()
            .Include(a => a.Lines)
                .ThenInclude(l => l.Item)
                    .ThenInclude(i => i.UnitOfMeasure)
            .Include(a => a.Lines)
                .ThenInclude(l => l.ShelfMaterialBatch)
                    .ThenInclude(s => s.MaterialBatch)
                        .ThenInclude(mb => mb.Material)
            .Include(a => a.Lines)
                .ThenInclude(l => l.ShelfMaterialBatch)
                    .ThenInclude(s => s.WarehouseLocationShelf)
            .Include(a => a.Lines)
                .ThenInclude(l => l.ShelfMaterialBatch)
                    .ThenInclude(s => s.UoM)
            .Include(a => a.Lines)
                .ThenInclude(l => l.FinishedGoodsTransferNote)
                    .ThenInclude(t => t.UoM)
            .Include(a => a.Lines)
                .ThenInclude(l => l.FinishedGoodsTransferNote)
                    .ThenInclude(t => t.BatchManufacturingRecord)
                        .ThenInclude(b => b.ProductionScheduleProduct)
                            .ThenInclude(p => p.Product)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (adjustment == null)
            return Error.NotFound("StockAdjustment.NotFound", "Stock adjustment not found.");

        var arNumbers = await MigrationBatchReferences.CurrentByBatch(context,
            adjustment.Lines.Where(line => line.ShelfMaterialBatch != null).Select(line => line.ShelfMaterialBatch.MaterialBatchId));

        return new StockAdjustmentDetailDto
        {
            Id = adjustment.Id,
            AdjustmentNumber = adjustment.AdjustmentNumber,
            AdjustmentDate = adjustment.AdjustmentDate,
            Approved = adjustment.Approved,
            TargetType = adjustment.TargetType,
            CreatedAt = adjustment.CreatedAt,
            Lines = adjustment
                .Lines.Select(l => new StockAdjustmentLineDetailDto
                {
                    Id = l.Id,
                    ItemId = l.ItemId,
                    ItemName = l.Item?.Name,
                    ItemCode = l.Item?.Code,
                    ShelfMaterialBatchId = l.ShelfMaterialBatchId,
                    BatchNumber = l.ShelfMaterialBatch?.MaterialBatch?.BatchNumber,
                    ArNumber = l.ShelfMaterialBatch is { } shelf ? arNumbers.GetValueOrDefault(shelf.MaterialBatchId) : null,
                    MaterialName = l.ShelfMaterialBatch?.MaterialBatch?.Material?.Name,
                    ShelfName = l.ShelfMaterialBatch?.WarehouseLocationShelf?.Name,
                    FinishedGoodsTransferNoteId = l.FinishedGoodsTransferNoteId,
                    TransferNoteNumber = l.FinishedGoodsTransferNote?.TransferNoteNumber,
                    ProductName = l.FinishedGoodsTransferNote
                        ?.BatchManufacturingRecord
                        ?.ProductionScheduleProduct
                        ?.Product
                        ?.Name,
                    PhysicalCount = l.PhysicalCount,
                    SystemQuantitySnapshot = l.SystemQuantitySnapshot,
                    Variance = l.Variance,
                    Uom = adjustment.TargetType switch
                    {
                        StockAdjustmentTarget.Item => mapper.Map<UnitOfMeasureDto>(
                            l.Item?.UnitOfMeasure
                        ),
                        StockAdjustmentTarget.Material => mapper.Map<UnitOfMeasureDto>(
                            l.ShelfMaterialBatch?.UoM
                        ),
                        StockAdjustmentTarget.Product => mapper.Map<UnitOfMeasureDto>(
                            l.FinishedGoodsTransferNote?.UoM
                        ),
                        _ => null,
                    },
                    ReasonCode = l.ReasonCode,
                    Notes = l.Notes,
                })
                .ToList(),
        };
    }

    public async Task<Result> ApplyStockAdjustment(Guid adjustmentId, Guid userId)
    {
        var isProduct = await context.StockAdjustments.AnyAsync(a => a.Id == adjustmentId && a.TargetType == StockAdjustmentTarget.Product);
        return isProduct
            ? await FinishedGoodsStock.Write(context, PermissionKeys.CanApplyFinishedGoodsStockAdjustment, userId, () => ApplyStockAdjustmentCore(adjustmentId, userId))
            : await ApplyStockAdjustmentCore(adjustmentId, userId);
    }

    private async Task<Result> ApplyStockAdjustmentCore(Guid adjustmentId, Guid userId)
    {
        var adjustment = await context
            .StockAdjustments.Include(a => a.Lines)
            .FirstOrDefaultAsync(a => a.Id == adjustmentId);

        if (adjustment == null)
            return Error.NotFound("StockAdjustment.NotFound", "Stock adjustment not found.");

        var approvalGate = adjustment.EnsureApprovedForProgression("Stock adjustment");
        if (approvalGate.IsFailure)
            return approvalGate;

        if (await context.InventoryLedgers.AnyAsync(l => l.ReferenceId == adjustment.Id.ToString()
            && l.TransactionType == "FgAdjustment"))
            return Error.Conflict("StockAdjustment.Applied", "This finished-goods adjustment was already posted.");

        await using var transaction = context.Database.IsRelational() && context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;

        try
        {
            foreach (var line in adjustment.Lines)
            {
                if (line.Variance == 0)
                    continue;

                decimal postBalance;

                if (adjustment.TargetType == StockAdjustmentTarget.Item)
                {
                    var item = await context.Items.FirstOrDefaultAsync(i => i.Id == line.ItemId);
                    if (item == null)
                        continue;

                    item.AvailableQuantity += (int)line.Variance;
                    postBalance = item.AvailableQuantity;
                    context.Items.Update(item);

                    // Backward compatibility: ItemTransactionLog
                    var itemTransactionLog = new ItemTransactionLog
                    {
                        ItemCode = item.Code,
                        TransactionType = TransactionType.Adjustment,
                        Credit = line.Variance > 0 ? line.Variance : 0,
                        Debit = line.Variance < 0 ? Math.Abs(line.Variance) : 0,
                        TotalBalance = postBalance,
                        CreatedAt = DateTime.UtcNow,
                    };
                    await context.ItemTransactionLogs.AddAsync(itemTransactionLog);
                }
                else if (adjustment.TargetType == StockAdjustmentTarget.Material)
                {
                    var shelfBatch = await context
                        .ShelfMaterialBatches.Include(s => s.MaterialBatch)
                        .Include(s => s.WarehouseLocationShelf)
                            .ThenInclude(w => w.WarehouseLocationRack)
                                .ThenInclude(r => r.WarehouseLocation)
                        .FirstOrDefaultAsync(s => s.Id == line.ShelfMaterialBatchId);

                    if (shelfBatch == null)
                        return Error.Conflict("StockAdjustment.ShelfUnavailable",
                            "A counted shelf is unavailable. Reconcile the count before approving this adjustment.");

                    shelfBatch.Quantity += line.Variance;
                    postBalance = shelfBatch.Quantity;
                    shelfBatch.MaterialBatch.TotalQuantity += line.Variance;

                    context.ShelfMaterialBatches.Update(shelfBatch);
                    context.MaterialBatches.Update(shelfBatch.MaterialBatch);

                    // Backward compatibility/Consistency: Log to BinCardInformation
                    var binCard = new BinCardInformation
                    {
                        MaterialBatchId = shelfBatch.MaterialBatchId,
                        WarehouseId = shelfBatch
                            .WarehouseLocationShelf
                            .WarehouseLocationRack
                            .WarehouseLocation
                            .WarehouseId,
                        QuantityReceived = line.Variance > 0 ? line.Variance : 0,
                        QuantityIssued = line.Variance < 0 ? Math.Abs(line.Variance) : 0,
                        BalanceQuantity = postBalance,
                        Description = $"Stock Adjustment: {adjustment.AdjustmentNumber}",
                        CreatedAt = DateTime.UtcNow,
                        UoMId = shelfBatch.UoMId,
                    };
                    await context.BinCardInformation.AddAsync(binCard);
                }
                else // Product
                {
                    var transferNote = await context
                        .FinishedGoodsTransferNotes.Include(t => t.BatchManufacturingRecord)
                        .FirstOrDefaultAsync(t => t.Id == line.FinishedGoodsTransferNoteId);

                    if (transferNote == null)
                        continue;

                    if (await context.FinishedGoodsRecalls.AnyAsync(r => r.BatchManufacturingRecordId == transferNote.BatchManufacturingRecordId && r.Closed))
                        return Error.Validation("StockAdjustment.RecallClosed", "QA must reopen the recall before newly found or discrepant recalled stock is counted.");
                    if (transferNote.RequiresStockReconciliation || transferNote.QuarantinedReturnQuantity > 0)
                        return Error.Validation("StockAdjustment.Reconciliation", "Reconcile historical stock first; quarantined returns require their own QA disposition.");
                    if (!transferNote.IsApproved || transferNote.PhysicalQuantity != line.SystemQuantitySnapshot)
                        return Error.Conflict("StockAdjustment.Stale", "Received stock changed after counting; recount and submit a new adjustment.");
                    if (transferNote.StockQuantity + line.Variance < transferNote.AllocatedQuantity)
                        return Error.Validation("StockAdjustment.Reserved", "This adjustment would consume reserved or dispatched stock. Resolve the allocation first.");
                    transferNote.AdjustmentQuantity += line.Variance;
                    postBalance = transferNote.PhysicalQuantity;
                    await FinishedGoodsStock.Post(context, transferNote, line.Variance, "FgAdjustment", adjustment.Id.ToString(),
                        userId, $"Stock adjustment {adjustment.AdjustmentNumber}: {line.Notes}");
                    // FinishedGoodsStock also writes the audit ledger for this product line.
                    continue;
                }

                // Immutable Audit Ledger
                var ledgerEntry = new InventoryLedger
                {
                    TransactionType = "Adjustment",
                    ReferenceId = adjustment.AdjustmentNumber,
                    ItemId = line.ItemId,
                    ShelfMaterialBatchId = line.ShelfMaterialBatchId,
                    FinishedGoodsTransferNoteId = line.FinishedGoodsTransferNoteId,
                    ChangeAmount = line.Variance,
                    PostTransactionBalance = postBalance,
                    Notes = line.Notes,
                    CreatedById = userId,
                    CreatedAt = DateTime.UtcNow,
                };
                await context.InventoryLedgers.AddAsync(ledgerEntry);
            }

            if (adjustment.TargetType == StockAdjustmentTarget.Product) {
                var denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanApplyFinishedGoodsStockAdjustment, userId);
                if (denied is not null) return denied;
            }
            await context.SaveChangesAsync();
            if (transaction is not null) await transaction.CommitAsync();
            return Result.Success();
        }
        catch (Exception ex)
        {
            if (transaction is not null) await transaction.RollbackAsync();
            return Error.Failure("StockAdjustment.ApplyFailed", ex.Message);
        }
    }
}
