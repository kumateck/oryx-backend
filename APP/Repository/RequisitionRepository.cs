using APP.Services.ApprovedVendorLists;
using Microsoft.Extensions.Logging;
using APP.Services.Documents;
using APP.Services.Production;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Background;
using APP.Services.Materials;
using APP.Services.Email;
using APP.Services.Pdf;
using APP.Services.ProductionActivityStepEventPublisher;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.BinCards;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Procurement.Manufacturers;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.PurchaseOrders.Request;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Requisitions.Request;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using SHARED;
using SHARED.Services.Identity;
using APP.Services.Authorization;

namespace APP.Repository;

public class RequisitionRepository(
    ApplicationDbContext context,
    IMapper mapper,
    IProcurementRepository procurementRepository,
    IEmailService emailService,
    IPdfService pdfService,
    IConfigurationRepository configurationRepository,
    IMaterialRepository materialRepository,
    IApprovalRepository approvalRepository,
    IBackgroundWorkerService backgroundWorkerService,
    IProductionActivityStepEventPublisher stepEventPublisher,
    ILogger<RequisitionRepository> logger = null,
    ICurrentUserService identity = null
) : IRequisitionRepository
{
    // ************* CRUD for Requisitions *************

    // Create Stock Requisition
    public async Task<Result> CreateRequisition(CreateRequisitionRequest request, Guid userId)
    {
        if ((request.RequisitionType == RequisitionType.Stock || request.ProductionScheduleProductId.HasValue)
            && context.Database.IsRelational() && context.Database.CurrentTransaction is null)
        {
            try
            {
                return await ProductionMaterialTransaction.Run(context, () => CreateRequisition(request, userId));
            }
            catch (Exception error)
            {
                logger?.LogError(error,
                    "Failed to create {RequisitionType} requisition for production batch {ProductionScheduleProductId} by user {UserId}; trace {TraceId}",
                    request.RequisitionType, request.ProductionScheduleProductId, userId, Activity.Current?.TraceId.ToString() ?? "unavailable");
                return Error.Failure("Requisition.Create", "Failed to create requisition. Check the server error log and contact support.");
            }
        }
        if (request.RequisitionType == RequisitionType.Purchase && await context.Materials.AnyAsync(material =>
            material.IsWhitePlacebo && request.Items.Select(item => item.MaterialId).Contains(material.Id)))
            return Error.Validation("WhitePlacebo.InternalOnly", "White Placebo is prepared internally and cannot be purchased. Request a preparation instead.");
        if (request.RequisitionType == RequisitionType.Purchase && request.ProductionScheduleProductId.HasValue)
        {
            // Nothing is bought for a batch of a deleted product; it can no longer be started.
            var batchProductId = await context.ProductionScheduleProducts.IgnoreQueryFilters()
                .Where(item => item.Id == request.ProductionScheduleProductId.Value)
                .Select(item => (Guid?)item.ProductId).FirstOrDefaultAsync();
            var deletedProduct = await DeletedProductGuard.Refuse(context, batchProductId);
            if (deletedProduct is not null) return deletedProduct;
            var consistent = await ProductionMaterialRequisitionRules.ValidateProcurement(context, request.ProductionScheduleProductId.Value, request.Items);
            if (consistent.IsFailure) return consistent;
        }
        if (request.RequisitionType == RequisitionType.Stock && request.ProductionScheduleProductId.HasValue)
        {
            var consistent = await ProductionMaterialRequisitionRules.Validate(context, request.ProductionScheduleProductId.Value, request.Items);
            if (consistent.IsFailure) return consistent;
        }

        // Stock requisitions follow StockRequisitionRules (one raw and one packaging per batch), checked below.
        if (request.ProductionScheduleProductId.HasValue && request.RequisitionType != RequisitionType.Stock)
        {
            var existingRequisition = await context
                .Requisitions.AsSplitQuery()
                .Include(requisition => requisition.Items)
                .FirstOrDefaultAsync(r =>
                    r.ProductionScheduleProductId == request.ProductionScheduleProductId
                    && r.RequisitionType == request.RequisitionType
                );

            if (
                existingRequisition != null
                && existingRequisition.Items.Any(r =>
                    request.Items.Select(i => i.MaterialId).Contains(r.MaterialId)
                )
            )
            {
                return Error.Validation(
                    "Requisition.Validation",
                    $"A {request.RequisitionType.ToString()} requisition for this"
                        + $" production schedule and product with at least one of the materials has already been created"
                );
            }
        }

        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        if (!user.DepartmentId.HasValue)
            return UserErrors.DepartmentNotFound;

        var department = await context.Departments.FirstOrDefaultAsync(d =>
            d.Id == user.DepartmentId.Value
        );
        if (department is null)
            return UserErrors.DepartmentNotFound;

        if (request.RequisitionType == RequisitionType.Stock)
        {
            if (!request.ProductionScheduleProductId.HasValue)
                return Error.Validation(
                    "Stock.Requisition",
                    "Production schedule product cannot be null when creating stock requisitions"
                );

            if (!request.ProductionActivityStepId.HasValue)
                return Error.Validation(
                    "Stock.Requisition",
                    "Production activity step cannot be null when creating stock requisitions"
                );

            // Fetch materials to determine their kind (Raw or Package)
            var materialIds = request.Items.Select(i => i.MaterialId).ToList();
            var materials = await context
                .Materials.Where(m => materialIds.Contains(m.Id))
                .Select(m => new { m.Id, m.Kind })
                .ToListAsync();

            // Separate items into Raw and Package
            var rawItems = request
                .Items.Where(i =>
                    materials.Any(m => m.Id == i.MaterialId && m.Kind == MaterialKind.Raw)
                )
                .ToList();
            var packageItems = request
                .Items.Where(i =>
                    materials.Any(m => m.Id == i.MaterialId && m.Kind == MaterialKind.Package)
                )
                .ToList();

            var allowed = await StockRequisitionRules.CanRaise(context,
                request.ProductionScheduleProductId.Value, rawItems.Count > 0, packageItems.Count > 0);
            if (allowed.IsFailure) return allowed;

            var packagingReady = await ProductionPackagingFirstRequest.Prepare(context, request.ProductionScheduleProductId.Value,
                request.ProductionActivityStepId.Value, userId, packageItems);
            if (packagingReady.IsFailure) return packagingReady;

            // Create Raw Material Requisition
            var rawCreated = await CreateStockRequisition("RM", rawItems);
            if (rawCreated.IsFailure) return rawCreated.Errors;
            var rawStockRequisitionId = rawCreated.Value;
            if (rawStockRequisitionId.HasValue)
            {
                await approvalRepository.CreateInitialApprovalsAsync(
                    "RawStockRequisition",
                    rawStockRequisitionId.Value
                );
            }

            // Create Package Material Requisition
            var packageCreated = await CreateStockRequisition("PM", packageItems);
            if (packageCreated.IsFailure) return packageCreated.Errors;
            var packageStockRequisitionId = packageCreated.Value;
            if (packageStockRequisitionId.HasValue)
            {
                await approvalRepository.CreateInitialApprovalsAsync(
                    "PackageStockRequisition",
                    packageStockRequisitionId.Value
                );
            }

            async Task<Result<Guid?>> CreateStockRequisition(
                string prefix,
                List<CreateRequisitionItemRequest> items
            )
            {
                if (items == null || items.Count == 0)
                    return Result.Success<Guid?>(null);

                // Use a transaction to prevent two users from generating the same number simultaneously
                await using var transaction = await ProductionMaterialTransaction.Begin(context);
                try
                {
                    var beta = department.Division == Division.BetaLactam ? "B" : "N";
                    var year = DateTime.UtcNow.ToString("yy");
                    var searchPattern = $"{prefix}/{beta}/{year}/";

                    // 1. Find the highest existing sequence number for this specific prefix/beta/year
                    var lastCode = await context
                        .Requisitions.IgnoreQueryFilters()
                        .Where(c => c.Code.StartsWith(searchPattern))
                        .OrderByDescending(c => c.Code)
                        .Select(c => c.Code)
                        .FirstOrDefaultAsync();

                    int nextCount = 1;
                    if (lastCode != null)
                    {
                        // Extract the digits after the last slash
                        var lastPart = lastCode.Split('/').Last();
                        if (int.TryParse(lastPart, out int lastNumber))
                        {
                            nextCount = lastNumber + 1;
                        }
                    }

                    var requisition = mapper.Map<Requisition>(request);

                    // 2. Assign the unique code
                    requisition.Code = $"{prefix}/{beta}/{year}/{nextCount:D3}";
                    requisition.RequestedById = userId;
                    requisition.DepartmentId = department.Id;
                    requisition.Items = mapper.Map<List<RequisitionItem>>(items);

                    if (!(await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanUpdateProductionStep))
                        return Error.Forbidden("StockRequisition.Permission", "Your current permissions do not allow this stock request.");
                    await context.Requisitions.AddAsync(requisition);
                    await context.SaveChangesAsync();

                    // 3. Commit everything at once
                    await transaction.CommitAsync();

                    return requisition.Id;
                }
                catch (Exception)
                {
                    await transaction.RollbackAsync();
                    throw;
                }
            }

            var productionActivityStep = await context.ProductionActivitySteps.FirstOrDefaultAsync(
                p => p.Id == request.ProductionActivityStepId
            );

            // Packaging requested later from an ordinary step leaves that step to its own completion logic.
            if (productionActivityStep is not null
                && productionActivityStep.Status != ProductionStatus.Completed
                && await StockRequisitionRules.DrivesStep(context, productionActivityStep.Id))
            {
                productionActivityStep.StartedAt = DateTime.UtcNow;
                productionActivityStep.Status = ProductionStatus.InProgress;
                context.ProductionActivitySteps.Update(productionActivityStep);
            }

            backgroundWorkerService.EnqueueNotification(
                "Stock requisition created",
                NotificationType.StockRequisitionCreated,
                user.DepartmentId,
                []
            );
        }
        else if (request.RequisitionType == RequisitionType.Trial)
        {
            if (!request.RndTrialBatchId.HasValue)
                return Error.Validation(
                    "Trial.Requisition",
                    "RndTrialBatchId cannot be null when creating trial requisitions"
                );

            var trialBatchExists = await context.RndTrialBatches.AnyAsync(b =>
                b.Id == request.RndTrialBatchId.Value
            );
            if (!trialBatchExists)
                return Error.NotFound("Trial.Requisition", "Trial batch not found");

            var year = DateTime.UtcNow.ToString("yy");
            var searchPattern = $"TRQ/{year}/";
            var lastCode = await context
                .Requisitions.IgnoreQueryFilters()
                .Where(c => c.Code.StartsWith(searchPattern))
                .OrderByDescending(c => c.Code)
                .Select(c => c.Code)
                .FirstOrDefaultAsync();

            var nextCount = 1;
            if (lastCode != null)
            {
                var lastPart = lastCode.Split('/').Last();
                if (int.TryParse(lastPart, out var lastNumber))
                    nextCount = lastNumber + 1;
            }

            var requisition = mapper.Map<Requisition>(request);
            requisition.Code = $"TRQ/{year}/{nextCount:D4}";
            requisition.RequestedById = userId;
            requisition.DepartmentId = department.Id;
            requisition.Items = mapper.Map<List<RequisitionItem>>(request.Items);

            await context.Requisitions.AddAsync(requisition);
            await context.SaveChangesAsync();

            await approvalRepository.CreateInitialApprovalsAsync(
                "TrialRequisition",
                requisition.Id
            );
        }
        else
        {
            var requisition = mapper.Map<Requisition>(request);
            requisition.RequestedById = userId;
            requisition.DepartmentId = user.DepartmentId.Value;
            await context.Requisitions.AddAsync(requisition);

            if (request.ProductionActivityStepId.HasValue)
            {
                var activityStep = await context.ProductionActivitySteps.FirstOrDefaultAsync(p =>
                    p.Id == request.ProductionActivityStepId
                );

                if (activityStep is not null)
                {
                    activityStep.Status = ProductionStatus.InProgress;
                    activityStep.StartedAt = DateTime.UtcNow;
                    context.ProductionActivitySteps.Update(activityStep);
                }
            }
            await context.SaveChangesAsync();
            await approvalRepository.CreateInitialApprovalsAsync(
                "PurchaseRequisition",
                requisition.Id
            );
        }
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> IssueTrialRequisition(Guid requisitionId, Guid userId)
    {
        var requisition = await context
            .Requisitions.AsSplitQuery()
            .Include(r => r.Items)
                .ThenInclude(i => i.Material)
                    .ThenInclude(m => m.Batches)
            .FirstOrDefaultAsync(r => r.Id == requisitionId);

        if (requisition is null)
            return Error.NotFound("Trial.Requisition", "Requisition not found");

        if (requisition.RequisitionType != RequisitionType.Trial)
            return Error.Validation("Trial.Requisition", "This is not a trial requisition");

        var approvalGate = requisition.EnsureApprovedForProgression("Trial requisition");
        if (approvalGate.IsFailure)
            return approvalGate;

        var labWarehouse = await context.Warehouses.FirstOrDefaultAsync(w =>
            w.Name == "R&D Lab Warehouse"
        );
        if (labWarehouse is null)
            return Error.NotFound("Trial.Requisition", "The R&D Lab warehouse has not been seeded");

        foreach (var item in requisition.Items)
        {
            var consumeResult = await materialRepository.ConsumeMaterialAtLocation(
                item.Material,
                labWarehouse.Id,
                item.Quantity,
                userId
            );
            if (consumeResult.IsFailure)
                return consumeResult;

            item.QuantityReceived = item.Quantity;
            item.Status = RequestStatus.Completed;
        }

        requisition.Status = RequestStatus.Completed;
        context.Requisitions.Update(requisition);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    // Get Stock Requisition by ID
    public async Task<Result<RequisitionDto>> GetRequisition(Guid requisitionId, Guid userId)
    {
        var requisition = await context
            .Requisitions.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(r => r.ProductionScheduleProduct)
                .ThenInclude(r => r.ProductionSchedule)
            .Include(r => r.ProductionScheduleProduct)
                .ThenInclude(r => r.Product)
            .Include(r => r.RequestedBy)
            .Include(r => r.Items.Where(item => item.DeletedAt == null))
                .ThenInclude(i => i.Material)
            .Include(r => r.Items.Where(item => item.DeletedAt == null))
                .ThenInclude(i => i.IssueAdjustedBy)
            .FirstOrDefaultAsync(r => r.Id == requisitionId);

        if (requisition is null)
        {
            return RequisitionErrors.NotFound(requisitionId);
        }

        // A White Placebo ingredient request is visible only to staff of its preparation's department with the White Placebo key.
        var preparation = await context.WhitePlaceboPreparations.Where(item => item.RequisitionId == requisitionId)
            .Select(item => new { item.Id, item.DepartmentId }).SingleOrDefaultAsync();
        if (preparation != null)
        {
            var grants = await CurrentPermissionSet.Load(context, userId);
            if (!grants.Contains(PermissionKeys.CanViewWhitePlacebo))
                return Error.Forbidden("WhitePlacebo.Permission", "Viewing this preparation's stock request requires White Placebo access.");
            if (!await context.Users.AnyAsync(actor => actor.Id == userId && actor.DepartmentId == preparation.DepartmentId && !actor.IsDisabled))
                return Error.Forbidden("WhitePlacebo.Department", "This preparation belongs to another department.");
        }

        var result = mapper.Map<RequisitionDto>(requisition);
        if (requisition.RequisitionType == RequisitionType.Stock
            && await context.RequisitionApprovals.IgnoreQueryFilters().AnyAsync(a => a.RequisitionId == requisition.Id && a.ContentRevision == requisition.ContentRevision && a.Status == DOMAIN.Entities.Approvals.ApprovalStatus.Rejected)
            && !await StockRequisitionState.WithOutstandingOrIssuedState(context).IgnoreQueryFilters().AnyAsync(r => r.Id == requisition.Id))
        {
            result.Status = RequestStatus.Rejected; result.Approved = false;
            foreach (var line in result.Items) line.Status = RequestStatus.Rejected;
        }
        await APP.Services.Production.IssuedMaterialRepairRead.Apply(context, result);
        await APP.Services.Production.StockRequisitionMaterialChoiceRead.Apply(context, result);
        if (preparation != null)
        {
            result.WhitePlaceboPreparationId = preparation.Id;
            result.Signatories = await StockIssueSignatories(requisition);
            return result;
        }
        if (requisition.RequisitionType == RequisitionType.Stock)
            result.Signatories = await StockIssueSignatories(requisition);

        // If the requisition type is a purchase, return early
        if (requisition.RequisitionType == RequisitionType.Purchase)
            return result;

        var user = await context
            .Users.AsSplitQuery()
            .Include(u => u.Department)
                .ThenInclude(u => u.Warehouses)
            .FirstOrDefaultAsync(u => u.Id == userId);

        if (user is null || requisition.RequisitionType != RequisitionType.Stock && user.Department is null)
        {
            return Error.Validation(
                "User.Department",
                "This user is not assigned to any department."
            );
        }

        // Approvers review the requesting production department's stock, even when their own department has no store.
        var stockDepartment = requisition.RequisitionType == RequisitionType.Stock ? requisition.DepartmentId : user.DepartmentId.Value;
        var warehouses = await context.Warehouses.Where(w => w.DepartmentId == stockDepartment).ToListAsync();
        // Find user's raw material & packing warehouses
        var rawWarehouse = warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.RawMaterialStorage
        );
        if (rawWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No raw material warehouse is associated with current user"
            );

        var packingWarehouse = warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.PackagedStorage
        );
        if (packingWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No packing material warehouse is associated with current user"
            );

        var productionWarehouse = warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.Production
        );

        foreach (var item in result.Items)
        {
            if (requisition.ProductionScheduleProductId.HasValue && productionWarehouse != null)
            {
                var reservedBatches =
                    await materialRepository.GetReservedBatchesAndQuantityForProductionWarehouse(
                        item.Material.Id,
                        productionWarehouse.Id,
                        requisition.ProductionScheduleProductId.Value
                    );

                if (reservedBatches.Count != 0)
                {
                    item.Batches = reservedBatches
                        .Select(rb => new BatchToSupply
                        {
                            Batch = rb.MaterialBatch,
                            QuantityToTake = rb.Quantity,
                            WarehouseLocationShelfId = rb.WarehouseLocationShelf?.Id,
                            WarehouseLocationShelf = mapper.Map<MaterialWarehouseLocationShelfDto>(rb.WarehouseLocationShelf),
                        })
                        .ToList();
                    continue;
                }
            }

            // Determine appropriate warehouse based on material type
            var appropriateWarehouse =
                item.Material.Kind == MaterialKind.Raw ? rawWarehouse : packingWarehouse;

            // Fetch frozen batches that will fulfill the request
            var batchResult = await materialRepository.BatchesToSupplyForGivenQuantity(
                item.Material.Id,
                appropriateWarehouse.Id,
                item.Quantity
            );

            if (batchResult.IsSuccess)
            {
                item.Batches = batchResult.Value; // Assign batches with quantity to take
            }
        }

        return result;
    }

    public async Task<
        Result<List<MaterialAlternativeBatchesDto>>
    > GetAlternativeBatchesForStockRequisition(Guid requisitionId, Guid userId)
    {
        var requisition = await context
            .Requisitions.AsSplitQuery()
            .Include(r => r.Items)
                .ThenInclude(i => i.Material)
            .Include(r => r.Items)
                .ThenInclude(i => i.UoM)
            .Include(r => r.ProductionScheduleProduct)
            .FirstOrDefaultAsync(r => r.Id == requisitionId);

        if (requisition is null)
            return RequisitionErrors.NotFound(requisitionId);

        if (requisition.RequisitionType != RequisitionType.Stock)
            return Error.Validation(
                "Requisition.Type",
                "Only stock requisitions support alternative batch lookup."
            );

        return await AlternativeBatches(requisition.Items.Select(item => (item.Material, item.Quantity)).ToList(),
            requisition.ProductionScheduleProductId, userId);
    }

    /// <summary>
    /// Earlier-expiring batches in other stores for a started batch whose stock is not requested yet (Upcoming batch
    /// issues): the same comparison as for a requisition, over the lots reserved for the batch.
    /// </summary>
    public async Task<Result<List<MaterialAlternativeBatchesDto>>> GetAlternativeBatchesForProductionBatch(Guid productionScheduleProductId, Guid userId)
    {
        // MaterialBatch auto-includes its ReservedQuantities, which loops back here; a no-tracking read refuses that cycle.
        var reserved = await context.MaterialBatchReservedQuantities.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Include(item => item.MaterialBatch).ThenInclude(item => item.Material)
            .Where(item => item.ProductionScheduleProductId == productionScheduleProductId && item.DeletedAt == null && item.ReleasedAt == null && item.Quantity > 0)
            .ToListAsync();
        var lines = reserved.GroupBy(item => item.MaterialBatch.MaterialId)
            .Select(group => (group.First().MaterialBatch.Material, group.Sum(item => item.Quantity))).ToList();
        return await AlternativeBatches(lines, productionScheduleProductId, userId);
    }

    private async Task<Result<List<MaterialAlternativeBatchesDto>>> AlternativeBatches(
        List<(DOMAIN.Entities.Materials.Material Material, decimal Quantity)> lines, Guid? productionScheduleProductId, Guid userId)
    {
        var user = await context
            .Users.AsSplitQuery()
            .Include(u => u.Department)
                .ThenInclude(u => u.Warehouses)
            .FirstOrDefaultAsync(u => u.Id == userId);

        if (user?.Department is null)
            return Error.Validation(
                "User.Department",
                "This user is not assigned to any department."
            );

        var departmentWarehouseIds = user.Department.Warehouses.Select(w => w.Id).ToList();
        var productionWarehouse = user.Department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.Production
        );

        var result = new List<MaterialAlternativeBatchesDto>();

        // Fetch alternative shelf batches for every requested material in a single
        // round trip instead of once per item - the per-item query joins 4 levels
        // deep (shelf -> rack -> location -> warehouse) and was the dominant cost
        // of this endpoint. minExpiryDate varies per item, so it's applied in-memory
        // below rather than in this shared query.
        var requestedMaterialIds = lines.Select(i => i.Material.Id).Distinct().ToList();

        // A shelf batch already committed to a pending swap shouldn't be offered
        // again as an alternative for another swap - it's not actually free until
        // that swap is approved or rejected.
        var pendingSwapShelfBatchIds = (
            await context
                .SwapRequests.IgnoreQueryFilters()
                .Where(s => s.Status == SwapRequestStatus.Pending)
                .SelectMany(s =>
                    s.FirstSwapShelfMaterialBatches.Select(b => b.ShelfMaterialBatchId)
                        .Concat(s.SecondSwapShelfMaterialBatches.Select(b => b.ShelfMaterialBatchId))
                )
                .ToListAsync()
        ).ToHashSet();

        var candidates =
            await context
                .ShelfMaterialBatches.IgnoreQueryFilters()
                .AsSplitQuery()
                .Include(smb => smb.MaterialBatch)
                    .ThenInclude(b => b.UoM)
                .Include(smb => smb.WarehouseLocationShelf)
                    .ThenInclude(s => s.WarehouseLocationRack)
                        .ThenInclude(r => r.WarehouseLocation)
                            .ThenInclude(l => l.Warehouse)
                .Where(smb =>
                    requestedMaterialIds.Contains(smb.MaterialBatch.MaterialId)
                    && smb.Quantity > 0
                    && !smb.DeletedAt.HasValue
                    && smb.MaterialBatch.DeletedAt == null
                    && smb.UoMId == smb.MaterialBatch.UoMId
                    && smb.MaterialBatch.Status == BatchStatus.Available
                    && !departmentWarehouseIds.Contains(
                        smb.WarehouseLocationShelf
                            .WarehouseLocationRack
                            .WarehouseLocation
                            .WarehouseId
                    )
                    && !pendingSwapShelfBatchIds.Contains(smb.Id)
                )
                .WhereMaterialDate(smb => smb.MaterialBatch, date => date == null || date == DateTime.MinValue || date > DateTime.UtcNow)
                .Include(smb => smb.MaterialBatch.Material)
                .ToListAsync();
        var candidateBatchIds = candidates.Select(smb => smb.MaterialBatchId).Distinct().ToList();
        var holds = (await ProductionMaterialAllocator.UnissuedReservations(context).IgnoreAutoIncludes().AsNoTracking()
                .Where(hold => candidateBatchIds.Contains(hold.MaterialBatchId))
                .Select(hold => new { hold.MaterialBatchId, hold.WarehouseLocationShelfId, hold.UoMId, hold.Quantity })
                .ToListAsync())
            .ToLookup(hold => (hold.MaterialBatchId, hold.WarehouseLocationShelfId));
        var candidateShelfBatchesByMaterial = candidates.Select(shelf =>
            {
                var reserved = holds[(shelf.MaterialBatchId, shelf.WarehouseLocationShelfId)];
                var free = reserved.Any(hold => hold.UoMId != shelf.UoMId)
                    ? 0m : shelf.Quantity - reserved.Sum(hold => hold.Quantity);
                return (Shelf: shelf, Free: free);
            })
            .Where(candidate => candidate.Free > 0)
            .ToLookup(candidate => candidate.Shelf.MaterialBatch.MaterialId);

        foreach (var item in lines)
        {
            var materialAlternative = new MaterialAlternativeBatchesDto
            {
                Material = mapper.Map<MaterialDto>(item.Material),
                RequestedQuantity = item.Quantity,
            };

            // 1. Get current reserved batches (if any)
            if (productionScheduleProductId.HasValue && productionWarehouse != null)
            {
                var reservedBatches =
                    await materialRepository.GetReservedBatchesAndQuantityForProductionWarehouse(
                        item.Material.Id,
                        productionWarehouse.Id,
                        productionScheduleProductId.Value
                    );

                if (reservedBatches.Count != 0)
                {
                    materialAlternative.CurrentReservedBatches = reservedBatches
                        .Where(rb => rb.UoM?.Id == rb.MaterialBatch.UoM?.Id)
                        .Select(rb => new BatchToSupply
                        {
                            Batch = rb.MaterialBatch,
                            QuantityToTake = rb.Quantity,
                            WarehouseLocationShelfId = rb.WarehouseLocationShelf?.Id,
                            WarehouseLocationShelf = mapper.Map<MaterialWarehouseLocationShelfDto>(rb.WarehouseLocationShelf),
                        })
                        .ToList();
                }
            }

            // 2. Find minimum expiry date of current batches. A batch whose
            // ExpiryDate is the DateTime.MinValue sentinel (no real expiry was
            // ever entered -- see the department-stock/forecast fixes) must be
            // excluded here too: treating it as a real date would make it the
            // "earliest" expiry, which then makes the alternative-batch filter
            // below impossible to satisfy (nothing expires before year 1) and
            // silently returns zero alternatives.
            DateTime? minExpiryDate = null;
            if (materialAlternative.CurrentReservedBatches.Count != 0)
            {
                minExpiryDate = materialAlternative
                    .CurrentReservedBatches.Where(b =>
                        b.Batch.EffectiveExpiryDate.HasValue && b.Batch.EffectiveExpiryDate.Value != DateTime.MinValue
                    )
                    .Min(b => b.Batch.EffectiveExpiryDate);
            }

            // 3. Find alternative batches across ALL warehouses EXCEPT our own department.
            // Only ever suggest usable stock: never already-expired batches --
            // the whole point is to surface batches that are *about to* expire
            // (prioritized soonest-first via the OrderBy below) so they get
            // consumed before they're wasted, not batches that already can't
            // be used.
            materialAlternative.AlternativeBatches = candidateShelfBatchesByMaterial[item.Material.Id]
                .Where(candidate => !minExpiryDate.HasValue
                    || MaterialValidity.EffectiveDate(candidate.Shelf.MaterialBatch) < minExpiryDate.Value)
                .OrderBy(candidate => MaterialValidity.EffectiveDate(candidate.Shelf.MaterialBatch))
                .Select(candidate => new AlternativeBatchDto
                {
                    Batch = mapper.Map<MaterialBatchListDto>(candidate.Shelf.MaterialBatch),
                    QuantityAvailable = candidate.Free,
                    Warehouse = mapper.Map<CollectionItemDto>(
                        candidate.Shelf.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse
                    ),
                    WarehouseLocationShelfId = candidate.Shelf.WarehouseLocationShelfId,
                    WarehouseLocationShelf = mapper.Map<MaterialWarehouseLocationShelfDto>(candidate.Shelf.WarehouseLocationShelf),
                })
                .ToList();

            result.Add(materialAlternative);
        }

        return result;
    }

    public async Task<Result> ApproveStockRequisition(Guid stockRequisitionId)
    {
        var stockRequisition = await context.Requisitions.FirstOrDefaultAsync(r =>
            r.Id == stockRequisitionId
        );

        return stockRequisition is null
            ? RequisitionErrors.NotFound(stockRequisitionId)
            : Result.Success();
    }

    public async Task<Result<RequisitionDto>> GetRequisitionByIssue(Guid issueId, Guid userId)
    {
        var requisitionId = await context.StockRequisitionIssues
            .Where(issue => issue.Id == issueId)
            .Select(issue => (Guid?)issue.RequisitionId)
            .FirstOrDefaultAsync();
        return requisitionId is null
            ? Error.NotFound("StockRequisitionIssue.NotFound", "Issued stock requisition not found.")
            : await GetRequisition(requisitionId.Value, userId);
    }

    /// <summary>
    /// The signature lines of a stock requisition voucher, with each person's full name and stored
    /// signature: the store user who issued it, the approver who checked the issue, and the requester.
    /// </summary>
    private async Task<StockIssueSignatoriesDto> StockIssueSignatories(Requisition requisition)
    {
        var issue = await context.StockRequisitionIssues.AsSplitQuery()
            .Include(item => item.IssuedBy)
            .Include(item => item.Approvals).ThenInclude(stage => stage.ApprovedBy)
            .Where(item => item.RequisitionId == requisition.Id)
            .OrderByDescending(item => item.IssuedAt)
            .FirstOrDefaultAsync();
        // The check is the issue's review; issues checked before that keep their approver as the checker.
        var review = issue is null ? null : await context.DocumentReviews.AsNoTracking().Include(item => item.ReviewedBy)
            .Where(item => item.ModelType == APP.Services.Reviews.ReviewDocumentTypes.StockIssue && item.ModelId == issue.Id)
            .OrderByDescending(item => item.Submission).FirstOrDefaultAsync();
        var checker = issue is null || review is not null ? null : StockRequisitionIssueApprovalHandler.Checker(issue);
        var checkedBy = review?.Status == DOMAIN.Entities.Reviews.DocumentReviewStatus.Confirmed ? Signatory(review.ReviewedBy, review.ReviewedAt)
            : checker is null ? null : Signatory(checker.ApprovedBy, checker.ApprovalTime);
        return new StockIssueSignatoriesDto
        {
            IssueId = issue?.Id,
            IssuedBy = issue is null ? null : Signatory(issue.IssuedBy, issue.IssuedAt),
            CheckedBy = checkedBy,
            // The requester receives what was issued, so they sign once it has been issued.
            ReceivedBy = issue is null ? null : Signatory(requisition.RequestedBy, null),
            CheckStatus = issue is null ? null : review?.Status switch
            {
                DOMAIN.Entities.Reviews.DocumentReviewStatus.Confirmed => "Checked",
                DOMAIN.Entities.Reviews.DocumentReviewStatus.Returned => "Returned",
                DOMAIN.Entities.Reviews.DocumentReviewStatus.AwaitingReview => "Pending",
                _ => issue.Approved ? "Checked" : issue.Rejected ? "Rejected" : issue.Approvals.Count == 0 ? "NotAssigned" : "Pending",
            },
        };
    }

    private VoucherSignatoryDto Signatory(User user, DateTime? signedAt)
    {
        if (user is null) return null;
        var mapped = mapper.Map<UserDto>(user);
        return new VoucherSignatoryDto
        {
            UserId = user.Id,
            Name = $"{user.FirstName} {user.LastName}".Trim(),
            Signature = mapped.Signature,
            SignedAt = signedAt,
        };
    }

    /// <summary>
    /// A warehouse supervisor sets how much of a packaging line will be issued when whole packs make it differ from the
    /// requirement. The reason is required; the requirement itself clears the adjustment. Stock moves only at issue.
    /// </summary>
    public async Task<Result> AdjustIssuedQuantity(Guid requisitionId, Guid itemId, AdjustIssuedQuantityRequest request, Guid userId)
    {
        await using var transaction = await ProductionMaterialTransaction.Begin(context);
        var grants = await CurrentPermissionSet.Load(context, userId);
        if (!grants.Contains(PermissionKeys.CanAdjustPackagingMaterialIssueQuantity))
            return Error.Forbidden("Stock.IssuedQuantity", "Changing how much packaging is issued needs the packaging issue-quantity permission.");
        var item = await context.RequisitionItems.Include(line => line.Material).Include(line => line.UoM).Include(line => line.Requisition)
            .FirstOrDefaultAsync(line => line.Id == itemId && line.RequisitionId == requisitionId && line.DeletedAt == null);
        if (item is null) return RequisitionErrors.NotFound(requisitionId);
        if (item.Requisition.RequisitionType != RequisitionType.Stock)
            return Error.Validation("Stock.IssuedQuantity", "Only stock requisitions are issued from the store.");
        if (item.Requisition.Status is RequestStatus.Completed or RequestStatus.Rejected || item.Status == RequestStatus.Completed)
            return Error.Conflict("Stock.AlreadyIssued", "This line has already been issued or the requisition was rejected.");
        var problem = PackagingIssueAdjustment.Problem(item, request.Quantity, request.Reason);
        if (problem is not null) return Error.Validation("Stock.IssuedQuantity", problem);

        if (request.Quantity == item.Quantity)
        {
            item.IssuedQuantity = null;
            item.IssueAdjustmentReason = null;
        }
        else
        {
            var reservations = item.Requisition.ProductionScheduleProductId is { } scheduleProductId
                ? await context.MaterialBatchReservedQuantities.IgnoreQueryFilters().Include(row => row.UoM).Include(row => row.MaterialBatch)
                    .Where(row => row.ProductionScheduleProductId == scheduleProductId && row.MaterialBatch.MaterialId == item.MaterialId
                        && row.DeletedAt == null && row.ReleasedAt == null)
                    .ToListAsync()
                : [];
            // Checked now so the supervisor hears at once; checked again, and applied, when the stock is issued.
            var stock = await PackagingIssueAdjustment.Apply(context, item, request.Quantity, request.Reason, reservations, checkOnly: true);
            if (stock.IsFailure) return stock;
            item.IssuedQuantity = request.Quantity;
            item.IssueAdjustmentReason = request.Reason.Trim();
        }
        item.IssueAdjustedById = userId;
        item.IssueAdjustedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        return Result.Success();
    }

    public async Task<Result> IssueStockRequisition(Guid stockRequisitionId, Guid userId)
    {
        await using var transaction = await ProductionMaterialTransaction.Begin(context);
        var stockRequisition = await context
            .Requisitions.Include(r => r.Items)
                .ThenInclude(requisitionItem => requisitionItem.Material)
            .Include(r => r.Items).ThenInclude(item => item.UoM)
            .Include(requisition => requisition.ProductionActivityStep)
            .AsSplitQuery()
            .FirstOrDefaultAsync(r => r.Id == stockRequisitionId);

        if (stockRequisition is null)
            return RequisitionErrors.NotFound(stockRequisitionId);

        if (stockRequisition.RequisitionType != RequisitionType.Stock)
            return Error.Validation(
                "Stock.RequisitionType",
                "Only stock requisitions can be issued through this operation."
            );

        if (stockRequisition.Status == RequestStatus.Completed
            || await StockRequisitionState.HasIssueEvidence(context, stockRequisitionId))
            return Error.Conflict(
                "Stock.AlreadyIssued",
                "This stock requisition has already been issued."
            );

        if (stockRequisition.Items.Any(item => item.Status == RequestStatus.Completed))
            return Error.Validation(
                "Stock.AlreadyIssued",
                "This stock requisition contains material that has already been issued."
            );

        var approvalGate = stockRequisition.EnsureApprovedForProgression(
            "Stock requisition",
            RequisitionErrors.ApprovalRequired.Code
        );
        if (approvalGate.IsFailure)
            return approvalGate;

        if (stockRequisition.ProductionScheduleProductId is null)
            return Error.Validation(
                "Stock.Requisition",
                "Stock requisition has no production schedule product associated, contact admin."
            );

        var materialUnits = await ProductionMaterialUnitRules.ValidateStock(context, stockRequisition.ProductionScheduleProductId.Value,
            stockRequisition.Items.Select(item => new CreateRequisitionItemRequest
                { MaterialId = item.MaterialId, UomId = item.UoMId, Quantity = item.Quantity }).ToList());
        if (materialUnits.IsFailure) return materialUnits;

        var user = await context
            .Users.Include(u => u.Department)
                .ThenInclude(d => d.Warehouses)
            .AsSplitQuery()
            .FirstOrDefaultAsync(u => u.Id == userId);

        if (user is null)
            return UserErrors.NotFound(userId);

        if (user.Department == null)
            return Error.NotFound("User.Department", "User has no association to any department");

        if (user.Department.Warehouses.Count == 0)
            return Error.NotFound(
                "User.Warehouse",
                "No raw material warehouse is associated with current user"
            );

        var rawWarehouse = user.Department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.RawMaterialStorage
        );
        if (rawWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No raw material warehouse is associated with current user"
            );

        var packingWarehouse = user.Department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.PackagedStorage
        );
        if (packingWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No packing material warehouse is associated with current user"
            );

        var productionWarehouse = await context
            .Warehouses.IgnoreQueryFilters()
            .FirstOrDefaultAsync(w =>
                w.DepartmentId == stockRequisition.DepartmentId
                && w.Type == WarehouseType.Production
            );

        if (productionWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No production warehouse is associated with department who made stock requisition"
            );

        // Pre-fetch all reserved quantities for all requisition items in a single query
        var itemMaterialIds = stockRequisition.Items.Select(i => i.MaterialId).Distinct().ToList();
        var reservedBatches = await context
            .MaterialBatchReservedQuantities.IgnoreQueryFilters().Include(r => r.UoM)
            .Include(r => r.MaterialBatch)
                .ThenInclude(b => b.Material)
            .Where(r =>
                itemMaterialIds.Contains(r.MaterialBatch.MaterialId)
                && r.WarehouseId == productionWarehouse.Id
                && r.ProductionScheduleProductId
                    == stockRequisition.ProductionScheduleProductId.Value
                && r.DeletedAt == null && r.ReleasedAt == null
            )
            .AsSplitQuery()
            .ToListAsync();

        var reservedBatchesByMaterial = reservedBatches
            .GroupBy(r => r.MaterialBatch.MaterialId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var quantityValidation = StockIssueQuantityValidator.Validate(stockRequisition, reservedBatches);
        if (quantityValidation.IsFailure)
            return quantityValidation;

        // Packaging lines a supervisor set to be issued over or under their requirement: the batches set aside follow suit.
        foreach (var item in stockRequisition.Items.Where(line => line.IssuedQuantity.HasValue))
        {
            var adjusted = await PackagingIssueAdjustment.Apply(context, item, item.IssuedQuantity!.Value, item.IssueAdjustmentReason,
                reservedBatchesByMaterial.GetValueOrDefault(item.MaterialId) ?? []);
            if (adjusted.IsFailure)
                return adjusted;
        }

        var allBatchIds = reservedBatches.Select(b => b.MaterialBatchId).Distinct().ToList();
        var validCount = await context.MaterialBatches
            .Where(b => allBatchIds.Contains(b.Id) && b.Status == BatchStatus.Available)
            .WhereMaterialDate(b => b, date => date == null || date == DateTime.MinValue || date > DateTime.UtcNow)
            .CountAsync();
        if (validCount != allBatchIds.Count)
            return Error.Conflict("Stock.InvalidBatch", "A reserved batch has expired or is no longer available. Review the stock requisition before supplying.");


        // Batch pre-fetch MaterialBatches, ShelfMaterialBatches, and latest MaterialSamplings
        var materialBatchesMap = await context
            .MaterialBatches.Include(m => m.Checklist)
                .ThenInclude(c => c.Supplier)
            .Include(m => m.Checklist)
                .ThenInclude(c => c.Manufacturer)
            .Where(m => allBatchIds.Contains(m.Id))
            .AsSplitQuery()
            .ToDictionaryAsync(m => m.Id);
        // A lot's assigned quantity is what lies on its shelves, in every store. Issuing takes only what is issued;
        // the rest of the lot stays assigned (it used to be set to 0, which then refused that lot's next transfer).
        var shelfTotalsBefore = await context.ShelfMaterialBatches.IgnoreQueryFilters()
            .Where(row => allBatchIds.Contains(row.MaterialBatchId) && row.DeletedAt == null)
            .GroupBy(row => row.MaterialBatchId).Select(group => new { group.Key, Total = group.Sum(row => row.Quantity) })
            .ToDictionaryAsync(row => row.Key, row => row.Total);
        var deductedByBatch = new Dictionary<Guid, decimal>();

        var shelfMaterialBatches = await context
            .ShelfMaterialBatches.IgnoreQueryFilters()
            .Include(sb => sb.WarehouseLocationShelf)
                .ThenInclude(wls => wls.WarehouseLocationRack)
                    .ThenInclude(wlr => wlr.WarehouseLocation)
            .Where(sb =>
                allBatchIds.Contains(sb.MaterialBatchId)
                && !sb.DeletedAt.HasValue
                && (
                    sb.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId
                        == rawWarehouse.Id
                    || sb.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId
                        == packingWarehouse.Id
                )
            )
            .AsSplitQuery()
            .OrderBy(s => s.Quantity)
            .ToListAsync();

        foreach (var reservation in reservedBatches)
        {
            var shelf = shelfMaterialBatches.SingleOrDefault(item => item.MaterialBatchId == reservation.MaterialBatchId
                && item.WarehouseLocationShelfId == reservation.WarehouseLocationShelfId);
            if (shelf is null || shelf.UoMId != reservation.UoMId || shelf.Quantity < reservation.Quantity
                || reservation.MaterialBatch.Status != BatchStatus.Available
                || MaterialValidity.IsExpired(reservation.MaterialBatch, DateTime.UtcNow))
                return Error.Conflict("Stock.AllocationChanged", "An allocated shelf, batch status, expiry or quantity changed. Reconcile allocations before issuing.");
        }

        var shelfBatchesByBatchId = shelfMaterialBatches
            .GroupBy(sb => sb.MaterialBatchId)
            .ToDictionary(g => g.Key, g => g.ToList());

        foreach (var reservedBatch in reservedBatches.GroupBy(reservation =>
                     new { reservation.MaterialBatchId, reservation.MaterialBatch.Material.Kind }))
        {
            if (!materialBatchesMap.ContainsKey(reservedBatch.Key.MaterialBatchId))
                return Error.Validation("Stock.BatchMissing", "A reserved material batch was not found.");

            var sourceWarehouseId = reservedBatch.Key.Kind == MaterialKind.Raw
                ? rawWarehouse.Id
                : packingWarehouse.Id;
            var availableOnShelf = shelfBatchesByBatchId
                .GetValueOrDefault(reservedBatch.Key.MaterialBatchId, [])
                .Where(shelf => shelf.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.WarehouseId == sourceWarehouseId)
                .Sum(shelf => shelf.Quantity);
            if (availableOnShelf < reservedBatch.Sum(reservation => reservation.Quantity))
                return Error.Validation(
                    "Stock.InsufficientShelfQuantity",
                    $"The source shelf no longer has the reserved quantity for {reservedBatch.First().MaterialBatch.BatchNumber}."
                );
        }

        var samplings = await context
            .MaterialSamplings.Where(s => allBatchIds.Contains(s.MaterialBatchId))
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => new { s.MaterialBatchId, s.ArNumber })
            .ToListAsync();

        var latestArNumberByBatchId = samplings
            .GroupBy(s => s.MaterialBatchId)
            .ToDictionary(g => g.Key, g => g.First().ArNumber);

        var importedArNumbers = await context.BinCardInformation.IgnoreQueryFilters()
            .Where(card => allBatchIds.Contains(card.MaterialBatchId!.Value)
                && card.QuantityReceived > 0
                && card.ArNumber != null
                && card.ArNumber != ""
                && card.ArNumber != "N/A")
            .Select(card => new { card.MaterialBatchId, card.ArNumber })
            .ToListAsync();
        var uniqueImportedArNumbers = importedArNumbers
            .GroupBy(card => card.MaterialBatchId!.Value)
            .Where(group => group.Select(card => card.ArNumber).Distinct().Count() == 1)
            .ToDictionary(group => group.Key, group => group.First().ArNumber);

        var productionProduct = await context.ProductionScheduleProducts
            .Where(product => product.Id == stockRequisition.ProductionScheduleProductId.Value)
            .Select(product => new { product.ProductId, product.BatchNumber })
            .SingleAsync();

        // Pre-compute initial bin card balances via targeted queries per Material & Warehouse
        var materialWarehousePairs = stockRequisition
            .Items.Select(i =>
                (
                    MaterialId: i.MaterialId,
                    WarehouseId: i.Material.Kind == MaterialKind.Raw
                        ? rawWarehouse.Id
                        : packingWarehouse.Id
                )
            )
            .Distinct()
            .ToList();

        var runningBalances = new Dictionary<(Guid MaterialId, Guid WarehouseId), decimal>();
        foreach (var pair in materialWarehousePairs)
        {
            var history = await context
                .BinCardInformation.IgnoreQueryFilters()
                .Where(b =>
                    b.WarehouseId == pair.WarehouseId
                    && b.MaterialBatch.MaterialId == pair.MaterialId
                )
                .Select(b => new { b.QuantityReceived, b.QuantityIssued })
                .AsSplitQuery()
                .ToListAsync();

            var initialBalance =
                history.Sum(x => x.QuantityReceived) - history.Sum(x => x.QuantityIssued);
            runningBalances[(pair.MaterialId, pair.WarehouseId)] = initialBalance;
        }

        try
        {
            var currentStatus = await context.Requisitions.AsNoTracking()
                .Where(requisition => requisition.Id == stockRequisitionId)
                .Select(requisition => requisition.Status)
                .SingleAsync();
            if (currentStatus == RequestStatus.Completed)
                return Error.Validation(
                    "Stock.AlreadyIssued",
                    "This stock requisition has already been issued."
                );

            var movementsToAdd = new List<MassMaterialBatchMovement>();
            var batchEventsToAdd = new List<MaterialBatchEvent>();
            var binCardsToAdd = new List<BinCardInformation>();
            var shelvesToRemove = new List<ShelfMaterialBatch>();
            var now = DateTime.UtcNow;

            foreach (var item in stockRequisition.Items)
            {
                var appropriateWarehouse =
                    item.Material.Kind == MaterialKind.Raw ? rawWarehouse : packingWarehouse;
                var batchesToConsume = reservedBatchesByMaterial[item.MaterialId];

                foreach (var batch in batchesToConsume)
                {
                    // A batch an under-issue left nothing to take from moves no stock.
                    if (batch.Quantity <= 0)
                        continue;
                    if (
                        !materialBatchesMap.TryGetValue(
                            batch.MaterialBatchId,
                            out var materialBatch
                        )
                    )
                        continue;

                    if (shelfBatchesByBatchId.TryGetValue(batch.MaterialBatchId, out var shelfList))
                    {
                        var quantityToDeduct = batch.Quantity;
                        foreach (
                            var shelfMaterialBatch in shelfList.Where(sb =>
                                sb.WarehouseLocationShelf
                                    ?.WarehouseLocationRack
                                    ?.WarehouseLocation
                                    ?.WarehouseId == appropriateWarehouse.Id
                                && sb.WarehouseLocationShelfId == batch.WarehouseLocationShelfId
                            )
                        )
                        {
                            if (quantityToDeduct <= 0)
                                break;

                            var deductAmount = Math.Min(
                                shelfMaterialBatch.Quantity,
                                quantityToDeduct
                            );
                            shelfMaterialBatch.Quantity -= deductAmount;
                            quantityToDeduct -= deductAmount;
                            deductedByBatch[batch.MaterialBatchId] = deductedByBatch.GetValueOrDefault(batch.MaterialBatchId) + deductAmount;

                            if (shelfMaterialBatch.Quantity <= 0)
                            {
                                shelvesToRemove.Add(shelfMaterialBatch);
                            }
                        }
                    }

                    movementsToAdd.Add(
                        new MassMaterialBatchMovement
                        {
                            BatchId = batch.MaterialBatchId,
                            FromWarehouseId = appropriateWarehouse.Id,
                            ToWarehouseId = productionWarehouse.Id,
                            Quantity = batch.Quantity,
                            MovedAt = now,
                            MovedById = userId,
                        }
                    );

                    batchEventsToAdd.Add(
                        new MaterialBatchEvent
                        {
                            BatchId = batch.MaterialBatchId,
                            Type = EventType.Moved,
                            Quantity = batch.Quantity,
                            UserId = userId,
                        }
                    );

                    var balanceKey = (item.MaterialId, appropriateWarehouse.Id);
                    var previousBalance = runningBalances[balanceKey];
                    var currentBalance = previousBalance - batch.Quantity;
                    runningBalances[balanceKey] = currentBalance;

                    latestArNumberByBatchId.TryGetValue(materialBatch.Id, out var arNumber);
                    if (string.IsNullOrWhiteSpace(arNumber))
                        uniqueImportedArNumbers.TryGetValue(materialBatch.Id, out arNumber);
                    var supplier = materialBatch.Checklist?.Supplier?.Name;
                    var manufacturer = materialBatch.Checklist?.Manufacturer?.Name;

                    binCardsToAdd.Add(
                        new BinCardInformation
                        {
                            MaterialBatchId = materialBatch.Id,
                            MaterialBatch = materialBatch,
                            Description = appropriateWarehouse.Name,
                            WayBill = null,
                            ArNumber = arNumber,
                            Supplier = supplier,
                            Manufacturer = manufacturer,
                            QuantityReceived = 0,
                            QuantityIssued = batch.Quantity,
                            BalanceQuantity = currentBalance,
                            UoMId = materialBatch.UoMId,
                            CreatedAt = now,
                            WarehouseId = appropriateWarehouse.Id,
                            ProductId = productionProduct.ProductId,
                            RequisitionId = stockRequisition.Id,
                            RequisitionCode = stockRequisition.Code,
                            ProductBatchNumber = productionProduct.BatchNumber,
                        }
                    );

                    item.Status = RequestStatus.Completed;
                }
            }

            if (shelvesToRemove.Count > 0)
            {
                context.ShelfMaterialBatches.RemoveRange(shelvesToRemove);
            }

            if (movementsToAdd.Count > 0)
            {
                context.MassMaterialBatchMovements.AddRange(movementsToAdd);
            }

            if (batchEventsToAdd.Count > 0)
            {
                context.MaterialBatchEvents.AddRange(batchEventsToAdd);
            }

            if (binCardsToAdd.Count > 0)
            {
                context.BinCardInformation.AddRange(binCardsToAdd);
            }

            var allItemsCompleted = stockRequisition.Items.All(i =>
                i.Status == RequestStatus.Completed
            );

            StockRequisitionIssue issueRecord = null;
            if (allItemsCompleted)
            {
                stockRequisition.Status = RequestStatus.Completed;
                // Who issued it signs the voucher; the issue is then checked by the warehouse.
                issueRecord = new StockRequisitionIssue
                {
                    RequisitionId = stockRequisition.Id,
                    IssuedById = userId,
                    IssuedAt = now,
                    CreatedById = userId,
                };
                context.StockRequisitionIssues.Add(issueRecord);
            }

            Guid? completedStepId = null;
            // On the stock requisition step every requisition raised there (raw, and packaging when it was
            // requested with it) must be issued first. Packaging requested later from another step never moves it.
            if (stockRequisition.ProductionActivityStepId.HasValue
                && await StockRequisitionRules.DrivesStep(context, stockRequisition.ProductionActivityStepId.Value))
            {
                var anyOtherPendingItems = await context.RequisitionItems.AnyAsync(ri =>
                    ri.Requisition.ProductionActivityStepId
                        == stockRequisition.ProductionActivityStepId
                    && ri.RequisitionId != stockRequisition.Id
                    && ri.Status != RequestStatus.Completed
                );

                if (!anyOtherPendingItems && allItemsCompleted)
                {
                    var productionActivityStep =
                        await context.ProductionActivitySteps.FirstOrDefaultAsync(p =>
                            p.Id == stockRequisition.ProductionActivityStepId
                        );

                    if (productionActivityStep is { Status: not ProductionStatus.Completed })
                    {
                        productionActivityStep.Status = ProductionStatus.Completed;
                        productionActivityStep.CompletedAt = now;
                        completedStepId = productionActivityStep.Id;
                        if (stockRequisition.ProductionActivityStep is not null)
                        {
                            context.ProductionActivityLogs.Add(
                                new ProductionActivityLog
                                {
                                    ProductionActivityId = stockRequisition
                                        .ProductionActivityStep
                                        .ProductionActivityId,
                                    UserId = userId,
                                    Message = "Issued stock requisition.",
                                    Timestamp = now,
                                }
                            );
                        }
                    }
                }
            }

            foreach (var (batchId, deducted) in deductedByBatch)
                if (materialBatchesMap.TryGetValue(batchId, out var issuedLot))
                    issuedLot.QuantityAssigned = Math.Max(0, shelfTotalsBefore.GetValueOrDefault(batchId) - deducted);

            await context.SaveChangesAsync();
            await transaction.CommitAsync();

            if (issueRecord is not null)
            {
                try
                {
                    await approvalRepository.CreateInitialApprovalsAsync(
                        StockRequisitionIssueApprovalHandler.ModelType, issueRecord.Id, userId);
                }
                catch (Exception error)
                {
                    // The stock has left the store; a failed check request must not undo that.
                    logger?.LogError(error, "Could not raise the issue check for requisition {RequisitionId}", stockRequisition.Id);
                }
            }

            if (completedStepId.HasValue)
            {
                await stepEventPublisher.PublishStatusChanged(
                    completedStepId.Value,
                    ProductionStatus.Completed,
                    userId
                );
            }

            return Result.Success();
        }
        catch (DbUpdateException error) when (
            error.InnerException is Npgsql.PostgresException postgres
            && postgres.SqlState == Npgsql.PostgresErrorCodes.SerializationFailure
        )
        {
            await transaction.RollbackAsync();
            return Error.Conflict(
                "Stock.ConcurrentIssue",
                "The stock requisition changed while it was being issued. Refresh and retry."
            );
        }
        catch (Npgsql.PostgresException error) when (
            error.SqlState == Npgsql.PostgresErrorCodes.SerializationFailure
        )
        {
            await transaction.RollbackAsync();
            return Error.Conflict(
                "Stock.ConcurrentIssue",
                "The stock requisition changed while it was being issued. Refresh and retry."
            );
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    private async Task<List<ShelfMaterialBatchDto>> GetShelvesOfBatch(
        Guid batchId,
        Guid warehouseId
    )
    {
        var shelves = await context
            .ShelfMaterialBatches.AsSplitQuery()
            .Include(smb => smb.WarehouseLocationShelf)
            .Where(smb =>
                smb.MaterialBatchId == batchId
                && smb.WarehouseLocationShelf.WarehouseLocationRack.WarehouseLocation.Warehouse.Id
                    == warehouseId
            )
            .ToListAsync();

        return mapper.Map<List<ShelfMaterialBatchDto>>(shelves);
    }

    public async Task<Result> IssueStockRequisitionVoucher(
        List<BatchQuantityDto> batchQuantities,
        Guid productId,
        Guid userId
    )
    {
        var product = await context.Products.FirstOrDefaultAsync(p => p.Id == productId);
        foreach (var batch in batchQuantities)
        {
            var shelfMaterialBatch = await context
                .ShelfMaterialBatches.AsSplitQuery()
                .Include(smb => smb.WarehouseLocationShelf)
                    .ThenInclude(wls => wls.WarehouseLocationRack)
                        .ThenInclude(wlr => wlr.WarehouseLocation)
                            .ThenInclude(wl => wl.Warehouse)
                .Include(shelfMaterialBatch => shelfMaterialBatch.MaterialBatch)
                    .ThenInclude(mb => mb.Checklist)
                        .ThenInclude(c => c.Supplier)
                .Include(shelfMaterialBatch => shelfMaterialBatch.MaterialBatch)
                    .ThenInclude(mb => mb.Checklist)
                        .ThenInclude(c => c.Manufacturer)
                .FirstOrDefaultAsync(smb => smb.Id == batch.ShelfMaterialBatchId);

            if (shelfMaterialBatch == null)
            {
                return Error.Validation(
                    "ShelfMaterialBatch.NotFound",
                    $"ShelfMaterialBatch with ID {batch.ShelfMaterialBatchId} not found."
                );
            }

            if (shelfMaterialBatch.MaterialBatch.Status != BatchStatus.Available
                || MaterialValidity.IsExpired(shelfMaterialBatch.MaterialBatch, DateTime.UtcNow))
                return Error.Conflict("Stock.InvalidBatch", "This batch has expired or is not available for supply.");

            if (shelfMaterialBatch.Quantity < batch.Quantity)
            {
                return Error.Validation(
                    "ShelfMaterialBatch.InsufficientQuantity",
                    $"Insufficient quantity in ShelfMaterialBatch with ID {batch.ShelfMaterialBatchId}."
                );
            }

            var productionWarehouse = await context
                .Warehouses.AsSplitQuery()
                .Where(dw =>
                    dw.Id
                    == shelfMaterialBatch
                        .WarehouseLocationShelf
                        .WarehouseLocationRack
                        .WarehouseLocation
                        .Warehouse
                        .Id
                )
                .Include(warehouse => warehouse.ArrivalLocation)
                .FirstOrDefaultAsync(w => w.Type == WarehouseType.Production);

            if (productionWarehouse == null)
            {
                return Error.Validation(
                    "ProductionWarehouse.NotFound",
                    "Production warehouse not found for the department."
                );
            }

            // Update the quantity in the shelf
            shelfMaterialBatch.Quantity -= batch.Quantity;

            if (shelfMaterialBatch.Quantity == 0)
            {
                context.ShelfMaterialBatches.Remove(shelfMaterialBatch);
            }
            else
            {
                context.ShelfMaterialBatches.Update(shelfMaterialBatch);
            }

            // Log the transfer event
            var materialBatchEvent = new MaterialBatchEvent
            {
                BatchId = shelfMaterialBatch.MaterialBatchId,
                Quantity = batch.Quantity,
                Type = EventType.Moved,
                UserId = userId,
            };

            await context.MaterialBatchEvents.AddAsync(materialBatchEvent);

            var batchMovement = new MassMaterialBatchMovement
            {
                BatchId = shelfMaterialBatch.MaterialBatchId,
                FromWarehouseId = shelfMaterialBatch
                    .WarehouseLocationShelf
                    .WarehouseLocationRack
                    .WarehouseLocation
                    .Warehouse
                    .Id,
                ToWarehouseId = productionWarehouse.Id,
                Quantity = batch.Quantity,
                CreatedById = userId,
            };

            await context.MassMaterialBatchMovements.AddAsync(batchMovement);

            var fromWarehouse = shelfMaterialBatch
                .WarehouseLocationShelf
                .WarehouseLocationRack
                .WarehouseLocation
                .Warehouse;

            var toWarehouse = productionWarehouse;

            var warehouseIds = new List<Guid> { fromWarehouse.Id, toWarehouse.Id };

            var history = await context
                .BinCardInformation.AsSplitQuery()
                .IgnoreQueryFilters()
                .Where(b =>
                    b.MaterialBatch.MaterialId == shelfMaterialBatch.MaterialBatch.MaterialId
                    && warehouseIds.Contains(b.WarehouseId.Value)
                )
                .Select(b => new
                {
                    b.WarehouseId,
                    b.QuantityReceived,
                    b.QuantityIssued,
                })
                .ToListAsync();

            var fromBalance = history
                .Where(h => h.WarehouseId == fromWarehouse.Id)
                .Sum(x => x.QuantityReceived - x.QuantityIssued);

            var toBalance = history
                .Where(h => h.WarehouseId == toWarehouse.Id)
                .Sum(x => x.QuantityReceived - x.QuantityIssued);

            var balanceAfterIssue = fromBalance - batch.Quantity;
            var balanceAfterReceive = toBalance + batch.Quantity;

            var arNumber = await context
                .MaterialSamplings.Where(s =>
                    s.MaterialBatchId == shelfMaterialBatch.MaterialBatch.Id
                )
                .OrderByDescending(s => s.CreatedAt)
                .Select(s => s.ArNumber)
                .FirstOrDefaultAsync();

            var supplier = shelfMaterialBatch.MaterialBatch.Checklist?.Supplier?.Name;
            var manufacturer = shelfMaterialBatch.MaterialBatch.Checklist?.Manufacturer?.Name;

            var toBinCardEvent = new BinCardInformation
            {
                MaterialBatchId = shelfMaterialBatch.MaterialBatch.Id,
                Description = fromWarehouse.Name,
                WayBill = "N/A",
                ArNumber = arNumber ?? "N/A",
                Supplier = supplier,
                Manufacturer = manufacturer,
                QuantityReceived = 0,
                QuantityIssued = batch.Quantity,
                BalanceQuantity = balanceAfterIssue,
                UoMId = shelfMaterialBatch.MaterialBatch.UoMId,
                ProductId = product.Id,
                CreatedAt = DateTime.UtcNow,
                CreatedById = userId,
                WarehouseId = fromWarehouse.Id,
            };

            await context.BinCardInformation.AddAsync(toBinCardEvent);

            var fromBinCardEvent = new BinCardInformation
            {
                MaterialBatchId = shelfMaterialBatch.MaterialBatch.Id,
                Description = productionWarehouse.Name,
                WayBill = "N/A",
                ArNumber = arNumber ?? "N/A",
                Supplier = supplier,
                Manufacturer = manufacturer,
                QuantityReceived = batch.Quantity,
                QuantityIssued = 0,
                BalanceQuantity = balanceAfterReceive,
                UoMId = shelfMaterialBatch.MaterialBatch.UoMId,
                ProductId = product.Id,
                CreatedAt = DateTime.UtcNow,
                CreatedById = userId,
                WarehouseId = productionWarehouse.Id,
            };

            await context.BinCardInformation.AddAsync(fromBinCardEvent);
        }

        await context.SaveChangesAsync();
        return Result.Success();
    }

    // Get paginated list of Stock Requisitions
    public async Task<Result<Paginateable<IEnumerable<RequisitionDto>>>> GetRequisitions(
        int page,
        int pageSize,
        string searchQuery,
        RequestStatus? status,
        RequisitionType? requisitionType,
        Guid? departmentId,
        MaterialKind? materialKind,
        bool? issued = null, Guid? productId = null, bool oldestFirst = false
    )
    {
        var actorId = identity?.UserId;
        var grants = await CurrentPermissionSet.Load(context, actorId);
        var ownDepartment = await context.Users.IgnoreQueryFilters().Where(actor => actor.Id == actorId && !actor.IsDisabled && actor.DeletedAt == null)
            .Select(actor => actor.DepartmentId).SingleOrDefaultAsync();
        var maySeePreparations = grants.Contains(PermissionKeys.CanViewWhitePlacebo);
        var query = context
            .Requisitions.AsSplitQuery()
            .Include(r => r.RequestedBy)
            .Include(r => r.Approvals)
                .ThenInclude(r => r.User)
            .Include(r => r.Approvals)
                .ThenInclude(r => r.Role)
            .Include(r => r.Items)
                .ThenInclude(i => i.Material)
            .Include(r => r.ProductionScheduleProduct)
                .ThenInclude(rp => rp.Product)
            .Include(r => r.ProductionScheduleProduct)
                .ThenInclude(rp => rp.ProductionSchedule)
            .Include(r => r.ProductionScheduleProduct)
                .ThenInclude(rp => rp.ProductionActivity)
            .OrderByDescending(s => s.CreatedAt)
            .AsQueryable();

        query = query.Where(requisition => !context.WhitePlaceboPreparations.Any(preparation => preparation.RequisitionId == requisition.Id)
            || maySeePreparations && context.WhitePlaceboPreparations.Any(preparation => preparation.RequisitionId == requisition.Id && preparation.DepartmentId == ownDepartment));

        if (departmentId.HasValue)
        {
            query = query.Where(q => q.DepartmentId == departmentId);
        }

        // The store's queues: issued (completed) requisitions, or those still awaiting issue (neither completed nor rejected).
        if (issued == true) query = query.Where(r => r.Status == RequestStatus.Completed);
        else if (issued == false) query = query.Where(r => r.Status != RequestStatus.Completed && r.Status != RequestStatus.Rejected);

        if (status.HasValue)
        {
            // Only return requisitions that have at least one item with the requested status
            query = query.Where(r => r.Items.Any(i => i.Status == status));
        }

        if (requisitionType.HasValue)
        {
            query = query.Where(r => r.RequisitionType == requisitionType);

            // Apply filtering based on materialKind when requisitionType is Stock
            if (requisitionType == RequisitionType.Stock && materialKind.HasValue)
            {
                switch (materialKind.Value)
                {
                    case MaterialKind.Raw:
                        query = query.Where(r => r.Code.StartsWith("RM"));
                        break;
                    case MaterialKind.Package:
                        query = query.Where(r => r.Code.StartsWith("PM"));
                        break;
                }
            }
        }

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, r => r.Comments, r => r.Code);
        }

        if (productId.HasValue) query = query.Where(r => r.ProductionScheduleProduct.ProductId == productId);
        query = oldestFirst ? query.OrderBy(r => r.CreatedAt).ThenBy(r => r.Id)
            : query.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id);
        var result = await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            r =>
            {
                var dto = mapper.Map<RequisitionDto>(r);
                if (status.HasValue)
                {
                    // Filter out only items with the given status
                    dto.Items = dto.Items.Where(i => i.Status == status).ToList();
                }
                return dto;
            }
        );
        var rows = result.Data.ToList();
        var ids = rows.Select(item => item.Id).ToArray();
        var preparations = await context.WhitePlaceboPreparations.Where(item => ids.Contains(item.RequisitionId))
            .Select(item => new { item.RequisitionId, item.Id }).ToDictionaryAsync(item => item.RequisitionId, item => item.Id);
        foreach (var row in rows)
            if (preparations.TryGetValue(row.Id, out var id)) row.WhitePlaceboPreparationId = id;
        result.Data = rows;
        return result;
    }

    // Update Stock Requisition
    public async Task<Result> UpdateRequisition(
        CreateRequisitionRequest request,
        Guid requisitionId,
        Guid userId
    )
    {
        if (await context.WhitePlaceboPreparations.AnyAsync(item => item.RequisitionId == requisitionId))
            return Error.Conflict("WhitePlacebo.ImmutableRequest", "A White Placebo ingredient request is fixed to its preparation and cannot be edited separately.");
        if (request.RequisitionType == RequisitionType.Purchase && await context.Materials.AnyAsync(material =>
            material.IsWhitePlacebo && request.Items.Select(item => item.MaterialId).Contains(material.Id)))
            return Error.Validation("WhitePlacebo.InternalOnly", "White Placebo is prepared internally and cannot be purchased.");
        var existingRequisition = await context.Requisitions.FirstOrDefaultAsync(r =>
            r.Id == requisitionId
        );
        if (existingRequisition is null)
        {
            return RequisitionErrors.NotFound(requisitionId);
        }

        if (existingRequisition.RequisitionType == RequisitionType.Stock && existingRequisition.ProductionScheduleProductId.HasValue
            // Only the material kinds the batch has an applied configuration for are locked (packaging may be configured later).
            && await context.ProductionMaterialConfigurations.AnyAsync(item => item.ProductionScheduleProductId == existingRequisition.ProductionScheduleProductId
                && context.RequisitionItems.Any(line => line.RequisitionId == existingRequisition.Id && line.DeletedAt == null && line.Material.Kind == item.Kind)))
            return Error.Conflict("Requisition.AppliedConfiguration", "Correct the product and use the batch Repair action to change this stock requisition.");

        mapper.Map(request, existingRequisition);
        existingRequisition.LastUpdatedById = userId;

        context.Requisitions.Update(existingRequisition);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    // Delete Stock Requisition (soft delete)
    public async Task<Result> DeleteRequisition(Guid requisitionId, Guid userId)
    {
        if (await context.WhitePlaceboPreparations.AnyAsync(item => item.RequisitionId == requisitionId))
            return Error.Conflict("WhitePlacebo.ImmutableRequest", "A White Placebo ingredient request is part of its preparation history and cannot be deleted separately.");
        var requisition = await context.Requisitions.FirstOrDefaultAsync(r =>
            r.Id == requisitionId
        );
        if (requisition is null)
        {
            return RequisitionErrors.NotFound(requisitionId);
        }

        requisition.DeletedAt = DateTime.UtcNow;
        requisition.LastDeletedById = userId;

        context.Requisitions.Update(requisition);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    // ************* Manage Stock Requisition Approvals *************

    // Approve Stock Requisition
    public async Task<Result> ApproveRequisition(
        ApproveRequisitionRequest request,
        Guid requisitionId,
        Guid userId,
        List<Guid> roleIds
    )
    {
        var exists = await context.Requisitions.AsNoTracking().AnyAsync(r => r.Id == requisitionId);
        if (!exists)
            return RequisitionErrors.NotFound(requisitionId);

        return Error.Validation(
            "Requisition.ApprovalWorkflowRequired",
            "Requisitions can only be approved through the configured approval workflow."
        );
    }

    // ************* CRUD for SourceRequisition *************

    // Create Source Requisition
    public async Task<Result> CreateSourceRequisition(
        CreateSourceRequisitionRequest request,
        Guid userId
    )
    {
        var requisition = await context
            .Requisitions.AsSplitQuery()
            .Include(r => r.Items) // Include items since their status will be updated
            .FirstOrDefaultAsync(r => r.Id == request.RequisitionId);

        if (requisition is null)
            return RequisitionErrors.NotFound(request.RequisitionId);

        var approvalGate = requisition.EnsureApprovedForProgression("Purchase requisition");
        if (approvalGate.IsFailure)
            return approvalGate;

        var approvedVendors = await ApprovedVendorRules.CheckSuppliers(context,
            request.Items.SelectMany(item => item.Suppliers.Select(supplier => (item.MaterialId, supplier.SupplierId))),
            DateTime.UtcNow.Date);
        if (approvedVendors.IsFailure)
            return approvedVendors;

        var supplierGroupedItems = request
            .Items.SelectMany(item => item.Suppliers.Select(supplier => new { item, supplier }))
            .GroupBy(x => x.supplier.SupplierId);

        foreach (var supplierGroup in supplierGroupedItems)
        {
            var supplierId = supplierGroup.Key;

            var existingSourceRequisition = await context
                .SourceRequisitions.Include(sr => sr.Items)
                .FirstOrDefaultAsync(sr =>
                    sr.SupplierId == supplierId && !sr.SentQuotationRequestAt.HasValue
                );

            if (existingSourceRequisition is not null)
            {
                foreach (var groupItem in supplierGroup)
                {
                    existingSourceRequisition.Items.Add(
                        new SourceRequisitionItem
                        {
                            MaterialId = groupItem.item.MaterialId,
                            UoMId = groupItem.item.UoMId,
                            Quantity = groupItem.item.Quantity,
                            Source = groupItem.item.Source,
                            RequisitionId = request.RequisitionId,
                        }
                    );

                    // Update the status of the corresponding item in the requisition
                    var requisitionItem = requisition.Items.FirstOrDefault(i =>
                        i.MaterialId == groupItem.item.MaterialId && i.UoMId == groupItem.item.UoMId
                    );
                    if (requisitionItem is not null)
                    {
                        requisitionItem.Status = RequestStatus.Sourced;
                    }
                }
                context.SourceRequisitions.Update(existingSourceRequisition);
            }
            else
            {
                var requisitionForSupplier = new SourceRequisition
                {
                    Code = request.Code,
                    SupplierId = supplierId,
                    SentQuotationRequestAt = null,
                    Items = supplierGroup
                        .Select(x => new SourceRequisitionItem
                        {
                            MaterialId = x.item.MaterialId,
                            UoMId = x.item.UoMId,
                            Quantity = x.item.Quantity,
                            Source = x.item.Source,
                            RequisitionId = request.RequisitionId,
                        })
                        .ToList(),
                };

                await context.SourceRequisitions.AddAsync(requisitionForSupplier);

                // Update the status of all items in this group
                foreach (var x in supplierGroup)
                {
                    var requisitionItem = requisition.Items.FirstOrDefault(i =>
                        i.MaterialId == x.item.MaterialId && i.UoMId == x.item.UoMId
                    );
                    if (requisitionItem is not null)
                    {
                        requisitionItem.Status = RequestStatus.Sourced;
                    }
                }
            }
        }

        // No need to update `requisition.Status`, since status is now tracked at the item level
        requisition.Status = RequestStatus.Sourced;
        context.Requisitions.Update(requisition);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    // Get Source Requisition by ID
    public async Task<Result<SourceRequisitionDto>> GetSourceRequisition(Guid sourceRequisitionId)
    {
        var sourceRequisition = await context
            .SourceRequisitions.AsSplitQuery()
            .Include(sr => sr.Supplier)
            .Include(sr => sr.Items)
                .ThenInclude(item => item.Material)
            .Include(sr => sr.Items)
                .ThenInclude(item => item.UoM)
            .FirstOrDefaultAsync(sr => sr.Id == sourceRequisitionId);

        return sourceRequisition is null
            ? RequisitionErrors.NotFound(sourceRequisitionId)
            : mapper.Map<SourceRequisitionDto>(
                sourceRequisition,
                opt =>
                {
                    opt.Items[AppConstants.ModelType] = nameof(SourceRequisition);
                }
            );
    }

    // Get paginated list of Source Requisitions
    public async Task<
        Result<Paginateable<IEnumerable<SourceRequisitionDto>>>
    > GetSourceRequisitions(int page, int pageSize, string searchQuery)
    {
        var query = context
            .SourceRequisitions.AsSplitQuery()
            .Include(sr => sr.Supplier)
                .ThenInclude(sr => sr.AssociatedManufacturers)
                    .ThenInclude(sr => sr.Manufacturer)
            .Include(sr => sr.Items)
                .ThenInclude(item => item.Material)
            .Include(sr => sr.Items)
                .ThenInclude(item => item.UoM)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, sr => sr.Code);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<SourceRequisitionDto>
        );
    }

    public async Task<
        Result<Paginateable<IEnumerable<SourceRequisitionItemDto>>>
    > GetSourceRequisitionItems(int page, int pageSize, ProcurementSource source)
    {
        var query = context
            .SourceRequisitionItems.AsSplitQuery()
            .Include(sr => sr.SourceRequisition)
            .Include(sr => sr.Material)
            .Include(sr => sr.UoM)
            .Where(sr => sr.Source == source)
            .OrderByDescending(s => s.CreatedAt)
            .AsQueryable();

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<SourceRequisitionItemDto>
        );
    }

    // Update Source Requisition
    public async Task<Result> UpdateSourceRequisition(
        CreateSourceRequisitionRequest request,
        Guid sourceRequisitionId
    )
    {
        var existingSourceRequisition = await context.SourceRequisitions.FirstOrDefaultAsync(sr =>
            sr.Id == sourceRequisitionId
        );
        if (existingSourceRequisition is null)
        {
            return RequisitionErrors.NotFound(sourceRequisitionId);
        }

        var approvedVendors = await ApprovedVendorRules.CheckSuppliers(context,
            request.Items.SelectMany(item => item.Suppliers.Select(supplier => supplier.SupplierId)
                    .Append(existingSourceRequisition.SupplierId).Distinct()
                    .Select(supplierId => (item.MaterialId, supplierId))),
            DateTime.UtcNow.Date);
        if (approvedVendors.IsFailure)
            return approvedVendors;

        mapper.Map(request, existingSourceRequisition);
        context.SourceRequisitions.Update(existingSourceRequisition);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    // Delete Source Requisition (soft delete)
    public async Task<Result> DeleteSourceRequisition(Guid sourceRequisitionId)
    {
        var sourceRequisition = await context.SourceRequisitions.FirstOrDefaultAsync(sr =>
            sr.Id == sourceRequisitionId
        );
        if (sourceRequisition is null)
        {
            return RequisitionErrors.NotFound(sourceRequisitionId);
        }

        sourceRequisition.DeletedAt = DateTime.UtcNow;
        context.SourceRequisitions.Update(sourceRequisition);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<
        Result<Paginateable<IEnumerable<SupplierQuotationRequest>>>
    > GetSuppliersWithSourceRequisitionItems(int page, int pageSize, SupplierType source, bool sent)
    {
        // Base query
        var query = context
            .SourceRequisitions.AsSplitQuery()
            .Include(sr => sr.Supplier)
                .ThenInclude(s => s.AssociatedManufacturers)
                    .ThenInclude(s => s.Manufacturer)
            .Include(sr => sr.Items)
                .ThenInclude(item => item.Material)
            .Include(sr => sr.Items)
                .ThenInclude(item => item.UoM)
            .Where(sr => sr.Supplier.Type == source)
            .AsQueryable();

        query = sent
            ? query.Where(s => s.SentQuotationRequestAt != null)
            : query.Where(s => s.SentQuotationRequestAt == null);

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<SupplierQuotationRequest>
        );
    }

    public async Task<Result<SupplierQuotationRequest>> GetSuppliersWithSourceRequisitionItems(
        Guid supplierId
    )
    {
        // Base query
        var query = await context
            .SourceRequisitions.AsSplitQuery()
            .Include(sr => sr.Supplier)
                .ThenInclude(s => s.AssociatedManufacturers)
                    .ThenInclude(m => m.Manufacturer)
            .Include(sr => sr.Items)
                .ThenInclude(item => item.Material)
            .Include(sr => sr.Items)
                .ThenInclude(item => item.UoM)
            .Where(sr => sr.SupplierId == supplierId)
            .OrderBy(sr => sr.SentQuotationRequestAt.HasValue)
            .ThenByDescending(sr => sr.CreatedAt)
            .FirstOrDefaultAsync();

        if (query is null)
        {
            return Error.NotFound(
                "Supplier.QuotationRequest.NotFound",
                "No quotation request was found for the specified supplier."
            );
        }

        return mapper.Map<SupplierQuotationRequest>(query);
    }

    public async Task<Result> SendQuotationToSupplier(Guid supplierId)
    {
        var sourceRequisition = await context
            .SourceRequisitions.AsSplitQuery()
            .Include(sr => sr.Supplier)
                .ThenInclude(s => s.AssociatedManufacturers)
                    .ThenInclude(m => m.Manufacturer)
            .Include(sr => sr.Supplier).ThenInclude(s => s.Currency)
            .Include(sr => sr.Supplier).ThenInclude(s => s.Country)
            .Include(sr => sr.Items)
                .ThenInclude(item => item.Material)
            .Include(sr => sr.Items)
                .ThenInclude(item => item.UoM)
            .FirstOrDefaultAsync(s =>
                s.SupplierId == supplierId && !s.SentQuotationRequestAt.HasValue
            );

        if (sourceRequisition is null)
        {
            return Error.Validation(
                "Supplier.Quotation",
                "No items found to mark as quotation sent for the specified supplier."
            );
        }

        if (await CheckIfSupplierHasPendingPriceComparison(supplierId))
        {
            return Error.Validation(
                "Supplier.Quotation",
                "This supplier is in a pending price comparison, process that before proceeding"
            );
        }

        var supplierQuotationDto = mapper.Map<SupplierQuotationRequest>(sourceRequisition);

        var sourceRequisitionDto = mapper.Map<SourceRequisitionDto>(sourceRequisition);

        if (supplierQuotationDto.Items.Count == 0)
        {
            return Error.Validation(
                "Supplier.Quotation",
                "No items found to mark as quotation sent for the specified supplier."
            );
        }

        // The same document the desktop app prints for this request, in the body and as a PDF.
        var email = ProcurementDocuments.SupplierQuotationRequest(supplierQuotationDto, DateTime.UtcNow);

        try
        {
            emailService.SendMail(
                supplierQuotationDto.Supplier.Name,
                supplierQuotationDto.Supplier.Email,
                email.Subject,
                email.RenderBody(),
                email.Attachments(pdfService)
            );
        }
        catch (Exception e)
        {
            return Error.Validation("Supplier.Quotation", e.Message);
        }

        sourceRequisition.SentQuotationRequestAt = DateTime.UtcNow;

        var supplierQuotation = new SupplierQuotation
        {
            SupplierId = sourceRequisition.SupplierId,
            SourceRequisitionId = sourceRequisition.Id,
            Items = sourceRequisitionDto
                .Items.Select(i => new SupplierQuotationItem
                {
                    MaterialId = i.Material.Id,
                    UoMId = i.UoM.Id,
                    Quantity = i.Quantity,
                })
                .ToList(),
        };

        context.SourceRequisitions.UpdateRange(sourceRequisition);
        await context.SupplierQuotations.AddAsync(supplierQuotation);
        // Save changes to the database
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<bool> CheckIfSupplierHasPendingPriceComparison(Guid supplierId)
    {
        return await context.SupplierQuotations.AnyAsync(s =>
            s.SupplierId == supplierId
            && s.Items.Any(si => si.Status == SupplierQuotationItemStatus.NotProcessed)
        );
    }

    public async Task<
        Result<Paginateable<IEnumerable<SupplierQuotationDto>>>
    > GetSupplierQuotations(int page, int pageSize, SupplierType supplierType, bool received)
    {
        var query = context
            .SupplierQuotations.AsSplitQuery()
            .Include(s => s.Items)
                .ThenInclude(s => s.Material)
            .Include(s => s.Items)
                .ThenInclude(s => s.UoM)
            .Include(s => s.Supplier)
            .Where(s => s.Supplier.Type == supplierType)
            .AsQueryable();

        var supplierQuotations = received
            ? query.Where(s => s.ReceivedQuotation)
            : query.Where(s => !s.ReceivedQuotation);

        return await PaginationHelper.GetPaginatedResultAsync(
            supplierQuotations,
            page,
            pageSize,
            mapper.Map<SupplierQuotationDto>
        );
    }

    public async Task<Result<SupplierQuotationDto>> GetSupplierQuotation(Guid supplierQuotationId)
    {
        var supplierQuotation = await context
            .SupplierQuotations.AsSplitQuery()
            .Include(s => s.Items)
                .ThenInclude(s => s.Material)
            .Include(s => s.Items)
                .ThenInclude(s => s.UoM)
            .Include(sr => sr.Supplier)
                .ThenInclude(s => s.AssociatedManufacturers)
                    .ThenInclude(m => m.Manufacturer)
            .FirstOrDefaultAsync(s => s.Id == supplierQuotationId);

        if (supplierQuotation is null)
        {
            return Error.NotFound(
                "Supplier.Quotation.NotFound",
                "No supplier quotation was found for the specified quotation."
            );
        }

        return mapper.Map<SupplierQuotationDto>(supplierQuotation);
    }

    public Task<Result> ReceiveQuotationFromSupplier(
        List<SupplierQuotationResponseDto> responses, Guid supplierQuotationId, Guid? userId = null) =>
        new SupplierQuotationPriceRecorder(context, approvalRepository).Record(responses, supplierQuotationId, userId);

    public async Task<Result<List<SupplierPriceComparison>>> GetPriceComparisonOfMaterial(
        SupplierType supplierType
    )
    {
        var sourceRequisitionItemSuppliers = await context
            .SupplierQuotationItems.AsSplitQuery()
            .Include(s => s.Material)
            .Include(s => s.UoM)
            .Include(s => s.SupplierQuotation)
                .ThenInclude(s => s.Supplier)
                    .ThenInclude(s => s.AssociatedManufacturers)
                        .ThenInclude(m => m.Manufacturer)
            .Include(s => s.SupplierQuotation)
                .ThenInclude(s => s.Supplier)
                    .ThenInclude(s => s.Currency)
            .Include(s => s.SupplierQuotation)
                .ThenInclude(s => s.SourceRequisition)
            .Where(s =>
                s.QuotedPrice != null
                && s.Status == SupplierQuotationItemStatus.NotProcessed
                && s.SupplierQuotation.Supplier.Type == supplierType
            )
            .ToListAsync();

        return sourceRequisitionItemSuppliers
            .GroupBy(s => new { s.Material, s.UoM })
            .Select(item => new SupplierPriceComparison
            {
                Material = mapper.Map<CollectionItemDto>(item.Key.Material),
                UoM = mapper.Map<UnitOfMeasureDto>(item.Key.UoM),
                Quantity = item.Select(s => s.Quantity).First(),
                SupplierQuotation = item.GroupBy(s => s.SupplierQuotation.SupplierId)
                    .Select(sg => sg.OrderByDescending(s => s.SupplierQuotation.CreatedAt).First())
                    .Select(s => new SupplierPrice
                    {
                        Supplier = mapper.Map<SupplierDto>(s.SupplierQuotation.Supplier),
                        SourceRequisition = mapper.Map<CollectionItemDto>(
                            s.SupplierQuotation.SourceRequisition
                        ),
                        DefaultManufacturer = mapper.Map<ManufacturerListDto>(
                            s.SupplierQuotation.Supplier.AssociatedManufacturers.First(m =>
                                m.MaterialId == item.Key.Material.Id && m.Default
                            ).Manufacturer
                        ),
                        Status = s.Status,
                        Price = s.QuotedPrice,
                        PriceUoM = s.PriceUoM,
                    })
                    .ToList(),
            })
            .ToList();
    }

    public async Task<
        Result<List<SupplierPriceComparison>>
    > GetPriceComparisonOfMaterialByPurchaseOrderIdAndMaterialId(
        SupplierType supplierType,
        Guid materialId,
        Guid purchaseOrderId,
        SupplierQuotationItemStatus? status
    )
    {
        var sourceRequisitionItemSuppliers = await context
            .SupplierQuotationItems.AsSplitQuery()
            .Include(s => s.Material)
            .Include(s => s.UoM)
            .Include(s => s.SupplierQuotation)
                .ThenInclude(s => s.Supplier)
                    .ThenInclude(s => s.AssociatedManufacturers)
            .Include(s => s.SupplierQuotation)
                .ThenInclude(s => s.Supplier)
                    .ThenInclude(s => s.Currency)
            .Include(s => s.SupplierQuotation)
                .ThenInclude(s => s.SourceRequisition)
            .Where(s =>
                s.QuotedPrice != null
                && s.SupplierQuotation.Supplier.Type == supplierType
                && s.MaterialId == materialId
                && s.PurchaseOrderId == purchaseOrderId
            )
            .ToListAsync();

        if (status.HasValue)
        {
            sourceRequisitionItemSuppliers = sourceRequisitionItemSuppliers
                .Where(s => s.Status == status)
                .ToList();
        }

        return sourceRequisitionItemSuppliers
            .GroupBy(s => new { s.Material, s.UoM })
            .Select(item => new SupplierPriceComparison
            {
                Material = mapper.Map<CollectionItemDto>(item.Key.Material),
                UoM = mapper.Map<UnitOfMeasureDto>(item.Key.UoM),
                Quantity = item.Select(s => s.Quantity).First(),
                SupplierQuotation = item.GroupBy(s => s.SupplierQuotation.SupplierId)
                    .Select(sg => sg.OrderByDescending(s => s.SupplierQuotation.CreatedAt).First())
                    .Select(s => new SupplierPrice
                    {
                        Supplier = mapper.Map<SupplierDto>(s.SupplierQuotation.Supplier),
                        SourceRequisition = mapper.Map<CollectionItemDto>(
                            s.SupplierQuotation.SourceRequisition
                        ),
                        Status = s.Status,
                        Price = s.QuotedPrice,
                        PriceUoM = s.PriceUoM,
                    })
                    .ToList(),
            })
            .ToList();
    }

    public async Task<Result> ProcessQuotationAndCreatePurchaseOrder(
        List<ProcessQuotation> processQuotations,
        SupplierType type,
        Guid userId
    )
    {
        // Checked for every quotation first, so a refused supplier creates no purchase order at all.
        var approvedVendors = await ApprovedVendorRules.CheckSuppliers(context,
            processQuotations.SelectMany(quotation => quotation.Items.Select(item => (item.MaterialId, quotation.SupplierId))),
            DateTime.UtcNow.Date);
        if (approvedVendors.IsFailure)
            return approvedVendors;

        foreach (var quotation in processQuotations)
        {
            var sourceRequisition = await context
                .SourceRequisitions.AsSplitQuery()
                .Include(sourceRequisition => sourceRequisition.Items)
                .FirstOrDefaultAsync(s => s.Id == quotation.SourceRequisitionId);
            if (sourceRequisition == null)
                return Error.NotFound("Source.Requisition", "Source requisition not found");

            if (quotation.Items.Count > sourceRequisition.Items.Count)
            {
                return Error.Validation(
                    "SourceRequisition.Items",
                    "Source requisition items count is greater"
                        + " than what is in the source requisition item count"
                );
            }

            if (
                !quotation
                    .Items.Select(qi => qi.MaterialId)
                    .All(id => sourceRequisition.Items.Select(si => si.MaterialId).Contains(id))
            )
            {
                return Error.Validation(
                    "SourceRequisition.Materials",
                    "Quotation contains materials that are not in the source requisition."
                );
            }

            var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId);
            if (user is null)
                return UserErrors.NotFound(userId);

            // Resolve the awarded quotation line for every requested item BEFORE the
            // purchase order is created. The quotation is the source of truth for both
            // Price and PriceUoM; the client payload is not trusted, because a price
            // stored without the unit it was quoted in cannot be interpreted downstream.
            var awardedItems =
                new List<(
                    CreatePurchaseOrderItemRequest Request,
                    SupplierQuotationItem Quotation
                )>();

            foreach (var processSupplierQuote in quotation.Items)
            {
                var awardedQuotationItem = await context.SupplierQuotationItems
                    .Include(s => s.UoM)
                    .Include(s => s.Material)
                    .FirstOrDefaultAsync(
                    s =>
                        s.SupplierQuotation.SupplierId == quotation.SupplierId
                        && s.MaterialId == processSupplierQuote.MaterialId
                        && s.UoMId == processSupplierQuote.UomId
                        && s.Status == SupplierQuotationItemStatus.NotProcessed
                );

                if (awardedQuotationItem is null)
                {
                    return Error.Validation(
                        "SupplierQuotation.Item",
                        "No open quotation line was found for one of the selected materials."
                    );
                }

                if (!UomConverter.CanPrice(awardedQuotationItem.UoM?.Symbol, awardedQuotationItem.PriceUoM))
                {
                    return PriceUoMErrors.Unusable(
                        awardedQuotationItem.Material?.Name,
                        awardedQuotationItem.UoM?.Symbol,
                        awardedQuotationItem.PriceUoM
                    );
                }

                processSupplierQuote.Price =
                    awardedQuotationItem.QuotedPrice ?? processSupplierQuote.Price;
                processSupplierQuote.PriceUoM = awardedQuotationItem.PriceUoM;

                awardedItems.Add((processSupplierQuote, awardedQuotationItem));
            }

            var created = await procurementRepository.CreatePurchaseOrder(
                    new CreatePurchaseOrderRequest
                    {
                        Code = await GeneratePurchaseOrderCode(),
                        SupplierId = quotation.SupplierId,
                        DepartmentId = user.DepartmentId,
                        SourceRequisitionId = quotation.SourceRequisitionId,
                        RequestDate = DateTime.UtcNow,
                        Items = quotation.Items,
                    },
                    userId
                );
            if (created.IsFailure)
                return created.Error;
            var poId = created.Value;

            foreach (var (processSupplierQuote, supplierQuotationItem) in awardedItems)
            {
                //Process for the supplier
                supplierQuotationItem.Status = SupplierQuotationItemStatus.Processed;
                supplierQuotationItem.PurchaseOrderId = poId;
                context.SupplierQuotationItems.Update(supplierQuotationItem);
                await context.SaveChangesAsync();

                // Process for everyone else. The losing quotes deliberately keep the
                // winner's PurchaseOrderId: GetPriceComparisonOfMaterialByPurchaseOrderIdAndMaterialId
                // (the reassign-supplier picker) looks them up by it. That means a PO id
                // alone does NOT identify the awarded supplier, so every read path that
                // resolves PriceUoM from quotations must also scope by the purchase
                // order's own SupplierId and Status == Processed. See PriceUoMExtensions.
                var supplierQuotationItems = await context
                    .SupplierQuotationItems.AsSplitQuery()
                    .Include(s => s.SupplierQuotation)
                        .ThenInclude(s => s.Supplier)
                    .Where(s =>
                        s.MaterialId == processSupplierQuote.MaterialId
                        && s.SupplierQuotation.Supplier.Type == type
                        && s.Status != SupplierQuotationItemStatus.Processed
                        && !s.PurchaseOrderId.HasValue
                    )
                    .ToListAsync();

                foreach (var supplierQuotation in supplierQuotationItems)
                {
                    supplierQuotation.PurchaseOrderId = poId;
                    context.SupplierQuotationItems.Update(supplierQuotation);
                }
            }

            await context.SaveChangesAsync();
        }

        var supplierQuotations = await context
            .SupplierQuotations.AsSplitQuery()
            .Include(s => s.Items)
                .ThenInclude(s => s.SupplierQuotation)
                    .ThenInclude(s => s.Supplier)
            .Where(s =>
                s.ReceivedQuotation
                && s.Items.Any(i =>
                    i.Status == SupplierQuotationItemStatus.NotProcessed
                    && i.SupplierQuotation.Supplier.Type == type
                )
            )
            .ToListAsync();

        foreach (var supplierQuotation in supplierQuotations)
        {
            foreach (
                var item in supplierQuotation.Items.Where(item =>
                    item.Status == SupplierQuotationItemStatus.NotProcessed
                )
            )
            {
                item.Status = SupplierQuotationItemStatus.NotUsed;
            }
        }

        context.SupplierQuotations.UpdateRange(supplierQuotations);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private async Task<string> GeneratePurchaseOrderCode()
    {
        // Fetch the configuration for PurchaseOrder
        var config = await context.Configurations.FirstOrDefaultAsync(c =>
            c.ModelType == nameof(PurchaseOrder)
        );
        if (config is null)
            throw new Exception("No configuration exists");

        var seriesCount = await configurationRepository.GetCountForCodeConfiguration(
            nameof(PurchaseOrder),
            config.Prefix
        );
        return seriesCount.IsFailure
            ? throw new Exception("No configuration exists")
            : CodeGenerator.GenerateCode(config, seriesCount.Value);
    }
}
