using APP.Services.Reviews;
using DOMAIN.Entities.FinishedGoods;
using APP.Services.Approvals;
using DOMAIN.Entities.Approvals;
using APP.Services.Authorization;
using APP.Services.FinishedGoods;
using APP.Services.Production;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Background;
using APP.Services.ProductionActivityStepEventPublisher;
using APP.Utils;
using System.Diagnostics;
using AutoMapper;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.BinCards;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.ProductionSchedules.StockTransfers;
using DOMAIN.Entities.ProductionSchedules.StockTransfers.Request;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Routes;
using DOMAIN.Entities.StepSigning;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SHARED;

namespace APP.Repository;

public partial class ProductionScheduleRepository(
    ApplicationDbContext context,
    IMapper mapper,
    UserManager<User> userManager,
    IMaterialRepository materialRepository,
    IBackgroundWorkerService backgroundWorkerService,
    IApprovalRepository approvalRepository,
    IProductionActivityStepEventPublisher stepEventPublisher,
    ILogger<ProductionScheduleRepository>? logger = null
) : IProductionScheduleRepository
{
    public Task<Result<ProductionStepRecordsDto>> GetProductionStepRecords(Guid activityId, Guid stepId,
        Guid actorId, CancellationToken cancellationToken = default) =>
        ProductionStepRecordsQuery.Read(context, mapper, activityId, stepId, actorId, cancellationToken);

    public async Task<Result<Guid>> CreateProductionSchedule(
        CreateProductionScheduleRequest request,
        Guid userId
    )
    {
        var packingStyles = await ValidatePackingStyles(request.Products);
        if (packingStyles.IsFailure) return packingStyles.Error;
        if (request.ScheduledEndTime < request.ScheduledStartTime)
        {
            return Error.Validation(
                "ProductionSchedule.Validation",
                "Scheduled end time cannot be before scheduled start time"
            );
        }

        if (request.ScheduledEndTime < DateTime.UtcNow)
        {
            return Error.Validation(
                "ProductionSchedule.Validation",
                "Scheduled end time cannot be before current time"
            );
        }

        if (
            await context.ProductionSchedules.AnyAsync(p =>
                p.Code.ToLower() == request.Code.ToLower()
            )
        )
        {
            return Error.Validation(
                "ProductionSchedule.ProductionSchedule",
                "Code is already in use"
            );
        }

        var productionSchedule = mapper.Map<ProductionSchedule>(request);
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        if (user.DepartmentId is null)
            return UserErrors.DepartmentNotFound;

        productionSchedule.DepartmentId = user.DepartmentId;
        productionSchedule.CreatedById = userId;
        await context.ProductionSchedules.AddAsync(productionSchedule);
        await context.SaveChangesAsync();

        return productionSchedule.Id;
    }

    public async Task<Result<ProductionScheduleDto>> GetProductionSchedule(Guid scheduleId, Guid userId)
    {
        var scoped = await ProductionScheduleQueries.ForActor(context, userId);
        if (scoped.IsFailure) return scoped.Error;
        var schedule = await scoped.Value.Query.FirstOrDefaultAsync(item => item.Id == scheduleId);
        if (schedule is null) return Error.NotFound("ProductionSchedule.NotFound", "Production schedule is not found");
        await ProductionScheduleQueries.AttachLiveActivities(context, [schedule]);
        return mapper.Map<ProductionScheduleDto>(schedule);
    }

    public async Task<Result<List<ProductionScheduleProcurementDto>>> GetProductionScheduleDetail(
        Guid scheduleId,
        Guid userId
    )
    {
        // Fetch the production schedule with related data
        var productionSchedule = await context
            .ProductionSchedules.AsSplitQuery()
            .Include(s => s.Products)
                .ThenInclude(s => s.Product)
            .FirstOrDefaultAsync(s => s.Id == scheduleId);

        if (productionSchedule is null)
            return Error.NotFound(
                "ProductionSchedule.NotFound",
                "Production schedule is not found"
            );

        // Fetch the user with related department data
        var user = await context
            .Users.Include(user => user.Department)
                .ThenInclude(u => u.Warehouses)
            .FirstOrDefaultAsync(u => u.Id == userId);

        if (user is null)
            return Error.NotFound("User.NotFound", $"User with id {userId} not found");

        return new List<ProductionScheduleProcurementDto>();
    }

    public async Task<Result<Paginateable<IEnumerable<ProductionScheduleDto>>>> GetProductionSchedules(
        Guid userId, int page, int pageSize, string searchQuery)
    {
        var scoped = await ProductionScheduleQueries.ForActor(context, userId);
        if (scoped.IsFailure) return scoped.Error;
        var query = scoped.Value.Query;
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var term = searchQuery.Trim().ToLower();
            // Search exactly the same visible products as the filtered include.
            var department = scoped.Value.DepartmentId;
            query = query.Where(schedule => schedule.Code.ToLower().Contains(term)
                || schedule.Products.Any(item => item.Product.DeletedAt == null
                    && (!department.HasValue || item.Product.DepartmentId == department)
                    && item.Product.Name.ToLower().Contains(term)));
        }
        var total = await query.CountAsync();
        var schedules = await query.OrderByDescending(schedule => schedule.CreatedAt)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        await ProductionScheduleQueries.AttachLiveActivities(context, schedules);
        return PaginationHelper.Page(schedules.Select(mapper.Map<ProductionScheduleDto>).ToList(), page, pageSize, total);
    }

    public async Task<Result> UpdateProductionSchedule(
        UpdateProductionScheduleRequest request,
        Guid scheduleId,
        Guid userId
    )
    {
        var existingSchedule = await context.ProductionSchedules.FirstOrDefaultAsync(s =>
            s.Id == scheduleId
        );

        if (existingSchedule is null)
        {
            return Error.NotFound(
                "ProductionSchedule.NotFound",
                "Production schedule is not found"
            );
        }

        if (request.ScheduledStartTime >= request.ScheduledEndTime)
        {
            return Error.Validation(
                "StartTime.Error",
                "Scheduling start time must be before end time"
            );
        }

        if (request.ScheduledStartTime < DateTime.UtcNow)
        {
            return Error.Validation(
                "StartTime.Error",
                "Scheduling start time must not be less than the current date"
            );
        }

        mapper.Map(request, existingSchedule);
        existingSchedule.LastUpdatedById = userId;

        context.ProductionSchedules.Update(existingSchedule);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> AddProductToSchedule(
        Guid scheduleId,
        AddProductsToScheduleRequest request,
        Guid userId
    )
    {
        var existingSchedule = await context
            .ProductionSchedules.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(s => s.Products)
            .FirstOrDefaultAsync(s => s.Id == scheduleId);

        if (existingSchedule is null)
        {
            return Error.NotFound(
                "ProductionSchedule.NotFound",
                "Production schedule is not found"
            );
        }

        var packingStyles = await ValidatePackingStyles(request.Products);
        if (packingStyles.IsFailure) return packingStyles.Error;

        var newProducts = mapper.Map<List<ProductionScheduleProduct>>(request.Products);
        foreach (var product in newProducts)
        {
            product.ProductionScheduleId = scheduleId;
            existingSchedule.Products.Add(product);
        }

        existingSchedule.LastUpdatedById = userId;
        context.ProductionSchedules.Update(existingSchedule);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private async Task<Result> ValidatePackingStyles(IEnumerable<CreateProductionScheduleProduct> products)
    {
        var requestedProducts = products.ToList();
        var deleted = await DeletedProductGuard.Refuse(context, requestedProducts.Select(item => item.ProductId));
        if (deleted is not null) return deleted;
        if (requestedProducts.Any(item => !item.ProductPackingId.HasValue))
            return Error.Validation("ProductionSchedule.PackingStyle", "Choose an active packing style for every scheduled product.");
        var selections = requestedProducts
            .Select(item => (item.ProductId, PackingId: item.ProductPackingId.GetValueOrDefault())).Distinct().ToList();
        if (selections.Count == 0) return Result.Success();
        var productIds = selections.Select(item => item.ProductId).Distinct().ToList();
        var packingIds = selections.Select(item => item.PackingId).Distinct().ToList();
        var valid = await context.ProductPackings.IgnoreQueryFilters().AsNoTracking()
            .Where(item => item.DeletedAt == null && productIds.Contains(item.ProductId) && packingIds.Contains(item.Id))
            .Select(item => new { item.ProductId, item.Id }).ToListAsync();
        var hasInvalid = selections.Any(selection => !valid.Any(style =>
            style.ProductId == selection.ProductId && style.Id == selection.PackingId));
        return hasInvalid
            ? Error.Validation("ProductionSchedule.PackingStyle", "Choose an active packing style that belongs to every selected product.")
            : Result.Success();
    }

    public async Task<Result> RemoveProductFromSchedule(Guid productionScheduleProductId)
    {
        var product = await context.ProductionScheduleProducts.FirstOrDefaultAsync(p =>
            p.Id == productionScheduleProductId
        );

        if (product is null)
        {
            return Error.NotFound(
                "ProductionScheduleProduct.NotFound",
                "Production schedule product is not found"
            );
        }

        if (
            await context.ProductionActivities.AnyAsync(a =>
                a.ProductionScheduleProductId == productionScheduleProductId
            )
        )
        {
            return Error.Validation(
                "ProductionScheduleProduct.Validation",
                "Cannot remove a product that has already started production"
            );
        }

        // Removing a batch deletes its row. Anything recorded against it would either block that (requisitions,
        // configurations, repairs) or be deleted with it (holds, BMR/BPR, test requests, an unstarted run), so a
        // batch is removed only while nothing at all refers to it, deleted records included.
        var attached = await ProductionScheduleProductAttachments.Find(context, productionScheduleProductId);
        if (attached.Count > 0)
            return Error.Conflict("ProductionScheduleProduct.InUse",
                $"This batch cannot be removed from the schedule: it already has {string.Join(", ", attached)}. Those records stay with the batch.");

        try
        {
            await context
                .ProductionScheduleProducts.Where(p => p.Id == productionScheduleProductId)
                .ExecuteDeleteAsync();
        }
        catch (Exception exception) when (exception is DbUpdateException or Npgsql.PostgresException { SqlState: "23503" or "23001" })
        {
            // Something was recorded against the batch after the check above.
            return Error.Conflict("ProductionScheduleProduct.InUse",
                "This batch cannot be removed from the schedule: records were just added to it. Reload the schedule.");
        }

        return Result.Success();
    }

    public async Task<Result> DeleteProductionSchedule(Guid scheduleId, Guid userId)
    {
        var schedule = await context.ProductionSchedules.FirstOrDefaultAsync(s =>
            s.Id == scheduleId
        );
        if (schedule is null)
        {
            return Error.NotFound(
                "ProductionSchedule.NotFound",
                "Production schedule is not found"
            );
        }

        schedule.DeletedAt = DateTime.UtcNow;
        schedule.LastDeletedById = userId;
        context.ProductionSchedules.Update(schedule);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<Guid>> StartProductionActivity(
        Guid productionScheduleProductId,
        Guid userId,
        IReadOnlyDictionary<Guid, Guid> materialChoices = null
    )
    {
        ProductionMaterialTransaction? transaction = null;
        var traceId = Activity.Current?.TraceId.ToString() ?? "unavailable";
        try
        {
            transaction = await ProductionMaterialTransaction.Begin(context, logger);
            if (context.Database.IsRelational())
                await context.Database.ExecuteSqlRawAsync("LOCK TABLE \"ProductionActivities\", \"ProductionScheduleProducts\" IN SHARE ROW EXCLUSIVE MODE");
            if (
                await context.ProductionActivities.AnyAsync(p =>
                    p.ProductionScheduleProductId == productionScheduleProductId
                )
            )
            {
                return Error.NotFound(
                    "ProductionActivity.AlreadyExist",
                    "A production activity already exists for this product and schedule"
                );
            }

            // A batch scheduled before its product was deleted is not started; work already under way may finish.
            // Read through the filters, which hide such batches, so the refusal says why.
            var batchProductId = await context.ProductionScheduleProducts.IgnoreQueryFilters()
                .Where(p => p.Id == productionScheduleProductId).Select(p => (Guid?)p.ProductId).FirstOrDefaultAsync();
            var deletedProduct = await DeletedProductGuard.Refuse(context, batchProductId);
            if (deletedProduct is not null) return deletedProduct;

            var productionScheduleProduct = await context
                .ProductionScheduleProducts.AsSplitQuery()
                .Include(productionSchedule => productionSchedule.ProductionSchedule)
                .FirstOrDefaultAsync(p => p.Id == productionScheduleProductId);

            if (productionScheduleProduct is null)
                return Error.NotFound(
                    "ProductionScheduleProduct.NotFound",
                    "Production schedule product not found"
                );

            var product = await ProcedureAssignments.LoadProductAsync(context, productionScheduleProduct.ProductId);

            if (product is null)
                return Error.NotFound("Product.Validation", "Product was not found");

            if (product.Routes.Count == 0)
                return Error.Validation(
                    "Product.Validation",
                    "This product has no procedures defined hence a production activity cannot commence."
                );

            var assignments = await ProcedureAssignments.BuildAsync(context, userManager, product);

            var quantity = productionScheduleProduct.Quantity;

            if (assignments.Count == 0)
                return Error.Validation(
                    "Product.Validation",
                    "This product has no users associated for procedures defined"
                        + " hence a production activity cannot commence."
                );

            var activity = new ProductionActivity
            {
                ProductionScheduleProductId = productionScheduleProductId,
                Code = Guid.NewGuid().ToString(),
                StartedAt = DateTime.UtcNow,
                Steps = product
                    .Routes.Select(r => new ProductionActivityStep
                    {
                        OperationId = r.OperationId,
                        WorkflowId = r.WorkflowId,
                        Order = r.Order,
                        Resources = r
                            .Resources.Select(re => new ProductionActivityStepResource
                            {
                                ResourceId = re.ResourceId,
                            })
                            .ToList(),
                        WorkCenters = r
                            .WorkCenters.Select(re => new ProductionActivityStepWorkCenter
                            {
                                WorkCenterId = re.WorkCenterId,
                            })
                            .ToList(),
                        ResponsibleUsers = assignments
                            .Where(assignment => assignment.Order == r.Order)
                            .Select(assignment => new ProductionActivityStepUser
                            {
                                UserId = assignment.UserId,
                                ProductAnalyticalRawDataId = assignment.ArdId,
                                Action = assignment.Action,
                            })
                            .ToList(),
                        IsCritical = r.IsCritical,
                    })
                    .ToList(),
                ActivityLogs =
                [
                    new ProductionActivityLog
                    {
                        Message = "Production activity started.",
                        UserId = userId,
                        Timestamp = DateTime.UtcNow,
                    },
                ],
            };

            await context.ProductionActivities.AddAsync(activity);
            await context.SaveChangesAsync();

            await FreezeMaterialInProduction(productionScheduleProduct.Id, materialChoices);

            await CreateBatchManufacturingRecord(
                new CreateBatchManufacturingRecord
                {
                    ProductionScheduleProductId = productionScheduleProductId,
                    ProductionActivityStepId = activity.Steps.OrderBy(s => s.Order).First().Id,
                    BatchNumber = productionScheduleProduct.BatchNumber,
                    BatchQuantity = quantity,
                }
            );

            await CreateBatchPackagingRecord(
                new CreateBatchPackagingRecord
                {
                    ProductionScheduleProductId = productionScheduleProductId,
                    ProductionActivityStepId = activity.Steps.OrderBy(s => s.Order).First().Id,
                    BatchNumber = productionScheduleProduct.BatchNumber,
                    BatchQuantity = quantity,
                }
            );

            var scheduleId = productionScheduleProduct.ProductionScheduleId;

            var totalProducts = await context.ProductionScheduleProducts.CountAsync(p =>
                p.ProductionScheduleId == scheduleId
            );

            var startedProducts = await context.ProductionActivities.CountAsync(a =>
                context
                    .ProductionScheduleProducts.Where(p => p.ProductionScheduleId == scheduleId)
                    .Select(p => p.Id)
                    .Contains(a.ProductionScheduleProductId)
            );

            var allProductsStarted = totalProducts == startedProducts;

            if (allProductsStarted)
            {
                var productionSchedule = productionScheduleProduct.ProductionSchedule;
                if (productionSchedule != null)
                {
                    productionSchedule.Status = ProductionStatus.InProgress;
                    context.ProductionSchedules.Update(productionSchedule);
                    await context.SaveChangesAsync();
                }
            }
            await transaction.CommitAsync();

            return activity.Id;
        }
        catch (ProductionStartRefused refused)
        {
            // A business refusal (a chosen material short, a choice that is not on the BOM): nothing started, and the
            // reason goes back to the user rather than a generic failure.
            if (transaction is not null)
            {
                try { await transaction.RollbackAsync(); }
                catch (Exception rollbackError)
                {
                    logger?.LogError(rollbackError, "Failed to roll back production start for batch {ProductionScheduleProductId}; trace {TraceId}",
                        productionScheduleProductId, traceId);
                }
            }
            context.ChangeTracker.Clear();
            return refused.Error;
        }
        catch (Exception e)
        {
            logger?.LogError(e,
                "Failed to start production activity for batch {ProductionScheduleProductId} by user {UserId}; trace {TraceId}",
                productionScheduleProductId, userId, traceId);
            if (transaction is not null)
            {
                try { await transaction.RollbackAsync(); }
                catch (Exception rollbackError)
                {
                    logger?.LogError(rollbackError,
                        "Failed to roll back production start for batch {ProductionScheduleProductId}; trace {TraceId}",
                        productionScheduleProductId, traceId);
                }
            }
            context.ChangeTracker.Clear();
            return Error.Failure(
                "Production.Start",
                "Failed to start production activity. Check the server error log and contact support."
            );
        }
        finally
        {
            if (transaction is not null)
            {
                try { await transaction.DisposeAsync(); }
                catch (Exception cleanupError)
                {
                    logger?.LogError(cleanupError,
                        "Failed to dispose production start transaction for batch {ProductionScheduleProductId}; trace {TraceId}",
                        productionScheduleProductId, traceId);
                }
            }
        }
    }

    public Task<Result<ProductionProcedureRepairResult>> RepairProductionProcedure(Guid productionActivityId, Guid userId) =>
        ProductionProcedureRepair.RepairAsync(context, userManager, productionActivityId, userId);

    public Task<Result<ProductionMaterialRepairPreview>> PreviewMaterialRepair(Guid activityId, Guid actorId, MaterialKind kind) =>
        ProductionMaterialRepairs.Preview(context, activityId, actorId, kind);

    public Task<Result<ProductionMaterialRepairResult>> ApplyMaterialRepair(Guid activityId, Guid actorId, MaterialKind kind, ApplyProductionMaterialRepair request) =>
        ProductionMaterialRepairs.Apply(context, approvalRepository, activityId, actorId, kind, request);

    public async Task<Result> UpdateStatusOfProductionActivityStep(
        Guid productionStepId,
        ProductionStatus status,
        Guid userId,
        string signingReason = null
    )
    {
        try
        {
            if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
                return await ProductionMaterialTransaction.Run(context, () => UpdateStatusOfProductionActivityStepCore(productionStepId, status, userId, signingReason));
            return await UpdateStatusOfProductionActivityStepCore(productionStepId, status, userId, signingReason);
        }
        catch (DbUpdateConcurrencyException)
        {
            context.ChangeTracker.Clear();
            return Error.Conflict("ProductActivity.StockChanged",
                "The production run or issued stock changed. Reload the batch before starting this step again.");
        }
    }

    private async Task<Result> UpdateStatusOfProductionActivityStepCore(
        Guid productionStepId,
        ProductionStatus status,
        Guid userId,
        string signingReason
    )
    {
        var activityStep = await context
            .ProductionActivitySteps.AsSplitQuery()
            .Include(productionActivityStep => productionActivityStep.ResponsibleUsers)
            .Include(productionActivityStep => productionActivityStep.ProductionActivity)
                .ThenInclude(productionActivity => productionActivity.ProductionScheduleProduct)
            .Include(productionActivityStep => productionActivityStep.Operation)
            .FirstOrDefaultAsync(p => p.Id == productionStepId);
        if (activityStep is null)
            return Error.NotFound("ProductActivity.NotFound", "Activity step was not found");

        if (activityStep.IsCritical)
        {
            if (activityStep.ResponsibleUsers.All(u => u.UserId != userId))
                return Error.Validation(
                    "ProductActivity.Validation",
                    "You are not responsible for changing the status of this activity"
                );
        }

        // A step that is already InProgress triggers material consumption when re-submitted
        // (e.g. double-click or a retried request). Treat re-submission as a no-op so batches
        // aren't consumed twice for the same step.
        if (status == ProductionStatus.InProgress && activityStep.Status == ProductionStatus.InProgress)
            return Result.Success();

        if (status == ProductionStatus.Completed && await HasUnissuedExtraMaterial(activityStep.ProductionActivity.ProductionScheduleProductId))
            return Error.Conflict("ProductActivity.ExtraMaterialOutstanding", "All extra material must be approved and issued before completing this step.");

        if (status == ProductionStatus.Completed)
        {
            if (activityStep.ResponsibleUsers.Any(person => person.Action == OperationAction.FinalPackingAndPartialReturn)
                || activityStep.Operation?.Name?.StartsWith("Final Packing") == true)
                return Error.Conflict("FinalPacking.RecordRequired", "Record final packing to complete this step.");
            var packaging = await StockRequisitionRules.CanCompleteStep(context, activityStep.Id,
                activityStep.ProductionActivityId, activityStep.Order, activityStep.ProductionActivity.ProductionScheduleProductId);
            if (packaging.IsFailure) return packaging;
            if (await ReconciliationOutstanding(activityStep) is { } unreconciled) return unreconciled;
        }

        if (status == ProductionStatus.InProgress && await context.ProductionExtraPackings.AnyAsync(extra =>
                extra.ProductionScheduleProductId == activityStep.ProductionActivity.ProductionScheduleProductId
                && extra.Status == ProductionExtraPackingStatus.Pending))
            return Error.Conflict("ProductActivity.ExtraMaterialPending", "Extra material is waiting for approval. This step cannot be started yet.");

        if (status == ProductionStatus.InProgress && activityStep.Operation.Name is { } operationName
            && (operationName.StartsWith("Product Preparation") || operationName.StartsWith("Final Packing")))
            context.Entry(activityStep.ProductionActivity).Property(item => item.UpdatedAt).IsModified = true;

        var action = status switch
        {
            ProductionStatus.InProgress => StepSigningAction.Start,
            ProductionStatus.Completed => StepSigningAction.Complete,
            _ => StepSigningAction.Other,
        };
        if (await StepSigningCheck.Check(context, activityStep, action, userId, signingReason, DateTime.UtcNow) is { } refused) return refused;

        activityStep.Status = status;

        switch (status)
        {
            case ProductionStatus.InProgress:
                activityStep.StartedAt = DateTime.UtcNow;

                var isFirstStep =
                    await context
                        .ProductionActivitySteps.Where(s =>
                            s.ProductionActivityId == activityStep.ProductionActivityId
                        )
                        .OrderBy(s => s.Order)
                        .Select(s => s.Id)
                        .FirstOrDefaultAsync() == productionStepId;

                if (isFirstStep)
                {
                    activityStep.ProductionActivity.Status = ProductionStatus.InProgress;
                }

                var productionActivity = activityStep.ProductionActivity;
                var product = await context
                    .Products.IgnoreQueryFilters()
                    .AsSplitQuery()
                    .FirstOrDefaultAsync(p =>
                        p.Id == productionActivity.ProductionScheduleProduct.ProductId
                    );

                if (product is null)
                    return ProductErrors.NotFound(
                        productionActivity.ProductionScheduleProduct.ProductId
                    );

                var productionWarehouse = await context
                    .Warehouses.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(w =>
                        w.DepartmentId == product.DepartmentId && w.Type == WarehouseType.Production
                    );

                if (productionWarehouse is null)
                    return Error.Validation(
                        "Production.Consumption",
                        "Unable to consume materials on production floor because"
                            + " production floor for department cant be found"
                    );

                var stockRequisitions = await context
                    .Requisitions.AsSplitQuery()
                    // Only each item's material id and kind are read; the material's auto-included batches,
                    // events, reservations and shelves are not.
                    .IgnoreAutoIncludes()
                    .Include(r => r.Items)
                        .ThenInclude(requisitionItem => requisitionItem.Material)
                    .Where(r =>
                        r.ProductionScheduleProductId
                        == activityStep.ProductionActivity.ProductionScheduleProductId
                    )
                    .ToListAsync();

                if (stockRequisitions.Count == 0)
                    return Error.Validation(
                        "Stock.Requisition",
                        "Stock requisition is empty. Perform a stock requisition first"
                    );

                if (activityStep.Operation.Name.StartsWith("Product Preparation"))
                {
                    foreach (var stockRequisition in stockRequisitions)
                    {
                        foreach (var item in stockRequisition.Items)
                        {
                            if (item.Material.Kind == MaterialKind.Package)
                                continue;

                            var batchesToConsume =
                                await materialRepository.GetReservedBatchesAndQuantityForProductionWarehouse(
                                    item.MaterialId,
                                    productionWarehouse.Id,
                                    stockRequisition.ProductionScheduleProductId.Value
                                );

                            foreach (var batch in batchesToConsume)
                            {
                                var consumed = await materialRepository.ConsumeMaterialAtLocation(
                                    batch.MaterialBatch.Id,
                                    productionWarehouse.Id,
                                    batch.Quantity,
                                    userId,
                                    batch.Id
                                );
                                if (consumed.IsFailure) return consumed;
                            }

                            var batchesToRemove = await context
                                .MaterialBatchReservedQuantities.Where(b =>
                                    batchesToConsume.Select(bc => bc.Id).Contains(b.Id)
                                )
                                .ToListAsync();

                            context.MaterialBatchReservedQuantities.RemoveRange(batchesToRemove);
                        }
                    }
                    await context.SaveChangesAsync();
                }

                if (activityStep.Operation.Name.StartsWith("Final Packing"))
                {
                    foreach (var stockRequisition in stockRequisitions)
                    {
                        foreach (var item in stockRequisition.Items)
                        {
                            if (item.Material.Kind == MaterialKind.Raw)
                                continue;

                            var batchesToConsume =
                                await materialRepository.GetReservedBatchesAndQuantityForProductionWarehouse(
                                    item.MaterialId,
                                    productionWarehouse.Id,
                                    stockRequisition.ProductionScheduleProductId.Value
                                );

                            foreach (var batch in batchesToConsume)
                            {
                                var consumed = await materialRepository.ConsumeMaterialAtLocation(
                                    batch.MaterialBatch.Id,
                                    productionWarehouse.Id,
                                    batch.Quantity,
                                    userId,
                                    batch.Id
                                );
                                if (consumed.IsFailure) return consumed;
                            }

                            var batchesToRemove = await context
                                .MaterialBatchReservedQuantities.Where(b =>
                                    batchesToConsume.Select(bc => bc.Id).Contains(b.Id)
                                )
                                .ToListAsync();

                            context.MaterialBatchReservedQuantities.RemoveRange(batchesToRemove);
                        }
                    }

                    // var packageMaterialIds = stockRequisitions
                    //     .SelectMany(s => s.Items)
                    //     .Select(i => i.Material)
                    //     .Where(m => m.Kind == MaterialKind.Package)
                    //     .Select(m => m.Id)
                    //     .Distinct()
                    //     .ToList();
                    //
                    // var extraPackings =  await context.ProductionExtraPackings
                    //     .Where(p =>
                    //         p.ProductionScheduleProductId == productionActivity.ProductionScheduleProductId &&
                    //         packageMaterialIds.Contains(p.MaterialId) &&
                    //         p.Status == ProductionExtraPackingStatus.Approved)
                    //     .ToListAsync();
                    //
                    // context.ProductionExtraPackings.RemoveRange(extraPackings);
                    await context.SaveChangesAsync();
                }

                break;

            case ProductionStatus.Completed:
                activityStep.CompletedAt = DateTime.UtcNow;

                var isLastStep =
                    await context
                        .ProductionActivitySteps.Where(s =>
                            s.ProductionActivityId == activityStep.ProductionActivityId
                        )
                        .OrderByDescending(s => s.Order)
                        .Select(s => s.Id)
                        .FirstOrDefaultAsync() == productionStepId;

                if (isLastStep)
                {
                    activityStep.ProductionActivity.CompletedAt = DateTime.UtcNow;
                    activityStep.ProductionActivity.Status = ProductionStatus.Completed;
                }
                else
                {
                    var nextStep = await context
                        .ProductionActivitySteps.AsSplitQuery()
                        .Include(productionActivityStep => productionActivityStep.ResponsibleUsers)
                        .FirstOrDefaultAsync(s =>
                            s.ProductionActivityId == activityStep.ProductionActivityId
                            && s.Order == activityStep.Order + 1
                        );
                    if (nextStep is not null)
                    {
                        var nextStepUsers = nextStep.ResponsibleUsers.Select(u => u.User).ToList();
                        backgroundWorkerService.EnqueueNotification(
                            "You have been assigned a production task",
                            NotificationType.ProductionStageChanged,
                            null,
                            nextStepUsers, relatedEntityType: "ProductionActivityStep", relatedEntityId: nextStep.Id, relatedEntityStatus: nextStep.Status.ToString()
                        );
                    }
                }

                await stepEventPublisher.PublishStatusChanged(
                    activityStep.Id,
                    ProductionStatus.Completed,
                    userId
                );

                break;
        }

        // 🔹 Add Activity Log Entry
        var logMessage = $"Step {activityStep.Order} status changed to {status.ToString()}.";
        activityStep.ProductionActivity.ActivityLogs.Add(
            new ProductionActivityLog
            {
                Message = logMessage,
                UserId = userId,
                Timestamp = DateTime.UtcNow,
            }
        );

        context.ProductionActivitySteps.Update(activityStep);
        await context.SaveChangesAsync();

        var allProductsStarted = await context
            .ProductionScheduleProducts.Where(p =>
                p.ProductionScheduleId
                == activityStep.ProductionActivity.ProductionScheduleProduct.ProductionScheduleId
            )
            .AllAsync(p =>
                context.ProductionActivities.Any(a => a.ProductionScheduleProductId == p.Id)
            );

        if (allProductsStarted)
        {
            var allActivitiesCompleted = await context
                .ProductionActivitySteps.Where(p =>
                    p.ProductionActivity.ProductionScheduleProduct.ProductionScheduleId
                    == activityStep
                        .ProductionActivity
                        .ProductionScheduleProduct
                        .ProductionScheduleId
                )
                .AllAsync(p => p.CompletedAt.HasValue);

            if (allActivitiesCompleted)
            {
                var productionSchedule = await context.ProductionSchedules.FirstOrDefaultAsync(p =>
                    p.Id
                    == activityStep
                        .ProductionActivity
                        .ProductionScheduleProduct
                        .ProductionScheduleId
                );

                if (productionSchedule is not null)
                {
                    productionSchedule.Status = ProductionStatus.Completed;
                    context.ProductionSchedules.Update(productionSchedule);
                    await context.SaveChangesAsync();

                    await stepEventPublisher.PublishStatusChanged(
                        activityStep.Id,
                        ProductionStatus.Completed,
                        userId
                    );
                }
            }
        }

        return Result.Success();
    }

    public async Task<
        Result<Paginateable<IEnumerable<ProductionActivityListDto>>>
    > GetProductionActivities(ProductionFilter filter)
    {
        var query = context
            .ProductionActivities.AsSplitQuery()
            .Include(pa => pa.ProductionScheduleProduct)
                .ThenInclude(pa => pa.Product)
            .Include(pa => pa.ProductionScheduleProduct)
                .ThenInclude(pa => pa.ProductionSchedule)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.ResponsibleUsers)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.Resources)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.WorkCenters)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.WorkFlow)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.Operation)
            .AsQueryable();

        if (filter.UserIds.Count != 0)
        {
            query = query.Where(pa =>
                pa.Steps.Any(step =>
                    step.ResponsibleUsers.Any(ru => filter.UserIds.Contains(ru.UserId))
                )
            );
        }

        if (filter.Status.HasValue)
        {
            query = query.Where(pa => pa.Status == filter.Status);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            filter,
            mapper.Map<ProductionActivityListDto>
        );
    }

    public async Task<Result<ProductionActivityDto>> GetProductionActivityById(
        Guid productionActivityId
    )
    {
        var productionActivity = await context
            .ProductionActivities.AsSplitQuery()
            .Include(pa => pa.ProductionScheduleProduct)
                .ThenInclude(pa => pa.Product)
            .Include(pa => pa.ProductionScheduleProduct)
                .ThenInclude(pa => pa.ProductionSchedule)
            .Include(pa => pa.Steps.OrderBy(p => p.Order))
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.ResponsibleUsers)
                    .ThenInclude(ru => ru.ProductAnalyticalRawData)
                        .ThenInclude(ard => ard.ProductSpecification)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.Resources)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.WorkCenters)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.WorkFlow)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.Operation)
            .Include(pa => pa.ActivityLogs)
                .ThenInclude(a => a.User)
            .FirstOrDefaultAsync(pa => pa.Id == productionActivityId);

        if (productionActivity is null)
            return Error.NotFound("ProductionActivity.NotFound", "Production activity not found");

        return Result.Success(mapper.Map<ProductionActivityDto>(productionActivity));
    }

    public async Task<
        Result<ProductionActivityDto>
    > GetProductionActivityByProductionScheduleProduct(Guid productionScheduleProductId)
    {
        var productionActivity = await context
            .ProductionActivities.AsSplitQuery()
            .Include(pa => pa.ProductionScheduleProduct)
                .ThenInclude(pa => pa.Product)
            .Include(pa => pa.ProductionScheduleProduct)
                .ThenInclude(pa => pa.ProductPacking)
                    .ThenInclude(p => p.PackingLists)
                        .ThenInclude(l => l.Uom)
            .Include(pa => pa.ProductionScheduleProduct)
                .ThenInclude(pa => pa.ProductionSchedule)
            .Include(pa => pa.Steps.OrderBy(p => p.Order))
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.ResponsibleUsers)
                    .ThenInclude(pas => pas.ProductAnalyticalRawData)
                        .ThenInclude(ard => ard.ProductSpecification)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.Resources)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.WorkCenters)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.WorkFlow)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.Operation)
            .FirstOrDefaultAsync(pa =>
                pa.ProductionScheduleProductId == productionScheduleProductId
            );

        return Result.Success(mapper.Map<ProductionActivityDto>(productionActivity));
    }

    public async Task<
        Result<Paginateable<IEnumerable<ProductionActivityStepDto>>>
    > GetProductionActivitySteps(ProductionFilter filter)
    {
        var query = context
            .ProductionActivitySteps.AsSplitQuery()
            .Include(pas => pas.ProductionActivity)
            .Include(pas => pas.ResponsibleUsers)
                .ThenInclude(pas => pas.ProductAnalyticalRawData)
                    .ThenInclude(ard => ard.ProductSpecification)
            .Include(pas => pas.Resources)
            .Include(pas => pas.WorkCenters)
            .Include(psa => psa.Operation)
            .AsQueryable();

        if (filter.UserIds.Count != 0)
        {
            query = query.Where(pas =>
                pas.ResponsibleUsers.Any(ru => filter.UserIds.Contains(ru.UserId))
            );
        }

        if (filter.Status.HasValue)
        {
            query = query.Where(pa => pa.Status == filter.Status);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            filter,
            mapper.Map<ProductionActivityStepDto>
        );
    }

    public async Task<Result<ProductionActivityStepDto>> GetProductionActivityStepById(
        Guid productionActivityStepId
    )
    {
        var productionActivityStep = await context
            .ProductionActivitySteps.AsSplitQuery()
            .Include(pas => pas.ProductionActivity)
            .Include(pas => pas.ResponsibleUsers)
                .ThenInclude(pas => pas.ProductAnalyticalRawData)
                    .ThenInclude(ard => ard.ProductSpecification)
            .Include(pas => pas.Resources)
            .Include(pas => pas.WorkCenters)
            .Include(pas => pas.WorkFlow)
            .Include(psa => psa.Operation)
            .FirstOrDefaultAsync(pas => pas.Id == productionActivityStepId);

        if (productionActivityStep is null)
            return Error.NotFound(
                "ProductionActivityStep.NotFound",
                "Production activity step not found"
            );

        return Result.Success(mapper.Map<ProductionActivityStepDto>(productionActivityStep));
    }

    public async Task<
        Result<Dictionary<string, List<ProductionActivityDto>>>
    > GetProductionActivityGroupedByStatus()
    {
        var groupedData = await context
            .ProductionActivities.AsSplitQuery()
            .Include(pa => pa.ProductionScheduleProduct)
                .ThenInclude(pa => pa.Product)
            .Include(pa => pa.ProductionScheduleProduct)
                .ThenInclude(pa => pa.ProductionSchedule)
            .Include(pa => pa.Steps.OrderBy(p => p.Order))
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.ResponsibleUsers)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.Resources)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.WorkCenters)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.WorkFlow)
            .Include(pa => pa.Steps)
                .ThenInclude(step => step.Operation)
            .GroupBy(pas => pas.Status)
            .ToDictionaryAsync(
                g => g.Key.ToString(),
                g => g.Select(mapper.Map<ProductionActivityDto>).ToList()
            );

        return groupedData;
    }

    public async Task<
        Result<List<ProductionActivityGroupResultDto>>
    > GetProductionActivityGroupedByOperation(Guid? departmentId)
    {
        var operationsQuery = context.Operations.AsNoTracking();
        if (departmentId.HasValue)
            operationsQuery = operationsQuery.Where(operation => operation.DepartmentId == departmentId);

        var configuredOperations = await operationsQuery
            .Select(operation => new OperationDto
            {
                Id = operation.Id,
                Name = operation.Name,
                Description = operation.Description,
                Order = operation.Order,
            })
            .ToListAsync();

        // Filter by the product's department before materializing. Existing runs may still
        // reference operations from an older or shared procedure; their history stays intact.
        var rows = await ProductionActivityBoardQuery.ForDepartment(context, departmentId).ToListAsync();
        var activities = rows
            .Where(row => row.CurrentStep?.Operation != null)
            .Select(row => new ProductionActivityGroupDto
            {
                Id = row.Id,
                CreatedAt = row.CreatedAt,
                ProductionScheduleProduct = row.Batch,
                Status = row.Status,
                StartedAt = row.StartedAt,
                BatchNumber = row.Batch.BatchNumber,
                Quantity = row.Batch.Quantity,
                // The small projected graph preserves the existing avatar URL mapper.
                CurrentStep = mapper.Map<ProductionActivityStepDto>(row.CurrentStep),
            })
            .ToList();

        var groupedActivities = activities
            .GroupBy(activity => activity.CurrentStep.Operation.Id)
            .ToDictionary(group => group.Key, group => group.ToList());

        // Include actual active operations as well as configured empty columns, so a
        // running batch cannot disappear when its operation is outside the configured list.
        return configuredOperations
            .Concat(activities.Select(activity => activity.CurrentStep.Operation))
            .DistinctBy(operation => operation.Id)
            .OrderBy(operation => operation.Order)
            .ThenBy(operation => operation.Name)
            .ThenBy(operation => operation.Id)
            .Select(operation => new ProductionActivityGroupResultDto
            {
                Operation = operation,
                Activities = groupedActivities.GetValueOrDefault(operation.Id) ?? [],
            })
            .ToList();
    }

    public async Task<
        Result<Dictionary<string, List<ProductionActivityStepDto>>>
    > GetProductionActivityStepsGroupedByStatus()
    {
        var groupedData = await context
            .ProductionActivitySteps.Include(pas => pas.ProductionActivity)
            .Include(pas => pas.ResponsibleUsers)
            .Include(pas => pas.Resources)
            .Include(pas => pas.WorkCenters)
            .Include(pas => pas.WorkFlow)
            .Include(pas => pas.Operation)
            .GroupBy(pas => pas.Status)
            .ToDictionaryAsync(
                g => g.Key.ToString(),
                g => g.Select(mapper.Map<ProductionActivityStepDto>).ToList()
            );

        return groupedData;
    }

    public async Task<
        Result<Dictionary<string, List<ProductionActivityStepDto>>>
    > GetProductionActivityStepsGroupedByOperation()
    {
        // Retrieve all operations
        var allOperations = await context
            .Operations.Select(o => o.Name)
            .Where(name => name != "Dispatch")
            .ToListAsync();

        // Retrieve existing grouped ProductionActivitySteps
        var groupedData = await context
            .ProductionActivitySteps.Include(pas => pas.ProductionActivity)
            .Include(pas => pas.ResponsibleUsers)
            .Include(pas => pas.Resources)
            .Include(pas => pas.WorkCenters)
            .Include(pas => pas.WorkFlow)
            .Include(pas => pas.Operation)
            .GroupBy(pas => pas.Operation.Name)
            .ToDictionaryAsync(
                g => g.Key,
                g => g.Select(mapper.Map<ProductionActivityStepDto>).ToList()
            );

        // Ensure all operations are included in the dictionary, even if empty
        var result = allOperations.ToDictionary(
            op => op,
            op => groupedData.TryGetValue(op, out var value) ? value : []
        );

        return result;
    }

    public async Task<
        Result<List<ProductionScheduleProcurementDto>>
    > CheckMaterialStockLevelsForProductionSchedule(
        Guid productionScheduleProductId,
        MaterialRequisitionStatus? status
    )
    {
        var applied = await context.ProductionMaterialConfigurations.AsNoTracking().SingleOrDefaultAsync(item =>
            item.ProductionScheduleProductId == productionScheduleProductId && item.Kind == MaterialKind.Raw);
        if (applied is not null) return await ProductionMaterialQueries.Raw(context, mapper, applied, status);

        var productionScheduleProduct = await context
            .ProductionScheduleProducts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == productionScheduleProductId);

        if (productionScheduleProduct == null)
            return ProductErrors.NotFound(productionScheduleProductId);

        var product = await context
            .Products.AsSplitQuery()
            .IgnoreAutoIncludes()
            .IgnoreQueryFilters()
            .Include(product => product.BillOfMaterials)
                .ThenInclude(p => p.BillOfMaterial)
                    .ThenInclude(p => p.Items)
                        .ThenInclude(billOfMaterialItem => billOfMaterialItem.Material)
                            .ThenInclude(m => m.Batches)
            .Include(product => product.BillOfMaterials)
                .ThenInclude(productBillOfMaterial => productBillOfMaterial.BillOfMaterial)
                    .ThenInclude(billOfMaterial => billOfMaterial.Items)
                        .ThenInclude(billOfMaterialItem => billOfMaterialItem.BaseUoM)
            .Include(product => product.BillOfMaterials)
                .ThenInclude(productBillOfMaterial => productBillOfMaterial.BillOfMaterial)
                    .ThenInclude(billOfMaterial => billOfMaterial.Items)
                        .ThenInclude(billOfMaterialItem => billOfMaterialItem.Substitutes)
                            .ThenInclude(s => s.SubstituteMaterial)
            .Include(product => product.BillOfMaterials)
                .ThenInclude(productBillOfMaterial => productBillOfMaterial.BillOfMaterial)
                    .ThenInclude(billOfMaterial => billOfMaterial.Items)
                        .ThenInclude(billOfMaterialItem => billOfMaterialItem.Substitutes)
                            .ThenInclude(substitute => substitute.BaseUoM)
            .FirstOrDefaultAsync(p => p.Id == productionScheduleProduct.ProductId);

        if (product is null)
            return ProductErrors.NotFound(productionScheduleProduct.ProductId);

        var productionSchedule = await context
            .ProductionSchedules.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(productionSchedule => productionSchedule.Products)
            .Include(p => p.Department)
            .Include(baseEntity => baseEntity.CreatedBy)
            .FirstOrDefaultAsync(p => p.Id == productionScheduleProduct.ProductionScheduleId);
        if (productionSchedule is null)
            return ProductErrors.NotFound(productionScheduleProduct.ProductionScheduleId);

        var batchSize = productionScheduleProduct.BatchSize;

        var activeBoM = product
            .BillOfMaterials.OrderByDescending(p => p.EffectiveDate)
            .FirstOrDefault(p => p.IsActive);

        if (activeBoM is null)
            return Error.NotFound("Product.BoM", "No active bom found for this product");

        var user = productionSchedule.CreatedBy;
        var department = productionSchedule.Department ?? user.Department;
        if (department is null)
            return Error.NotFound(
                "Product.Department",
                "No department found for this production scheduled"
            );

        if (department == null)
            return Error.NotFound("User.Department", "User has no association to any department");

        if (department.Warehouses.Count == 0)
            return Error.NotFound(
                "User.Warehouse",
                "No raw material warehouse is associated with current user"
            );

        var warehouse = department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.RawMaterialStorage
        );
        if (warehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No raw material warehouse is associated with current user"
            );

        var productionWarehouse = department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.Production
        );
        if (productionWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No production warehouse is associated with current user"
            );

        var sourceRequisitionItems = new List<SourceRequisitionItem>();

        var stockTransfers = await context
            .StockTransfers.Where(s => s.ProductionScheduleProductId == productionScheduleProductId)
            .ToListAsync();

        var stockRequisition = await APP.Services.Production.StockRequisitionState.Active(context)
            .AsSplitQuery()
            .Include(requisition => requisition.Items)
            .FirstOrDefaultAsync(r =>
                r.ProductionScheduleProductId == productionScheduleProductId
                && r.RequisitionType == RequisitionType.Stock && r.Status != RequestStatus.Rejected && r.Code.StartsWith("RM")
            );

        var purchaseRequisition = await context
            .Requisitions.AsSplitQuery()
            .Include(requisition => requisition.Items)
            .Where(r =>
                r.ProductionScheduleProductId == productionScheduleProductId
                && r.RequisitionType == RequisitionType.Purchase
            )
            .ToListAsync();

        if (purchaseRequisition.Count != 0)
        {
            sourceRequisitionItems = await context
                .SourceRequisitionItems.Where(sr =>
                    purchaseRequisition.Select(pr => pr.Id).Contains(sr.RequisitionId)
                )
                .ToListAsync();
        }

        var materialIds = activeBoM.BillOfMaterial.Items.Select(item => item.MaterialId).ToList();
        materialIds.AddRange(
            activeBoM.BillOfMaterial.Items.SelectMany(i =>
                i.Substitutes.Select(s => s.SubstituteMaterialId)
            )
        );
        materialIds = materialIds.Distinct().ToList();

        // Usable stock and live holds by the store-stock rule, in the department's unit (see StoreStock).
        var lots = await ProductionScheduleStockLots.Read(context, productionScheduleProductId, warehouse.Id,
            productionWarehouse.Id, await StoreStock.UnitsInStore(context, warehouse.Id, materialIds));
        var storeStock = lots.Stock;
        var stockLevels = storeStock.ToDictionary(entry => entry.Key, entry => entry.Value.Usable);

        var materialDepartments = await context
            .MaterialDepartments.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(m => m.UoM)
            .Include(m => m.DensityUoM)
            .Include(m => m.Material)
            .Include(m => m.Department)
            .Where(m =>
                materialIds.Contains(m.MaterialId)
                && m.DepartmentId == department.Id
                && !m.DeletedAt.HasValue
            )
            .ToDictionaryAsync(k => k.MaterialId, v => v);

        var reservedQuantities = await context
            .MaterialBatchReservedQuantities.Where(r =>
                r.ProductionScheduleProductId == productionScheduleProduct.Id
                && r.WarehouseId == productionWarehouse.Id
                && r.DeletedAt == null
            )
            .ToTotalsByAsync(r => r.MaterialBatch.MaterialId, r => r.Quantity, context.Database.IsNpgsql());

        var totalReservedQuantities = storeStock.ToDictionary(entry => entry.Key, entry => entry.Value.Held);

        var consumedQuantities = await context
            .MaterialBatchReservedQuantities.IgnoreQueryFilters().Where(reservation => reservation.ReleasedAt == null).Where(r =>
                r.ProductionScheduleProductId == productionScheduleProduct.Id
                && r.WarehouseId == productionWarehouse.Id
                && r.DeletedAt != null && r.ReleasedAt == null && r.ProductionUnstartRepairId == null
            )
            .ToTotalsByAsync(r => r.MaterialBatch.MaterialId, r => r.Quantity, context.Database.IsNpgsql());

        var extraPackings = await context
            .ProductionExtraPackings.Where(p =>
                p.ProductionScheduleProductId == productionScheduleProductId
                && p.Status == ProductionExtraPackingStatus.Approved
            )
            .ToTotalsByAsync(p => p.MaterialId, p => p.Quantity, context.Database.IsNpgsql());

        var currentActivityStep = await context
            .ProductionActivitySteps.IgnoreQueryFilters()
            .OrderBy(p => p.Order)
            .FirstOrDefaultAsync(p =>
                p.ProductionActivity.ProductionScheduleProductId == productionScheduleProduct.Id
                && p.DeletedAt == null && p.ProductionActivity.DeletedAt == null
                && p.Status == ProductionStatus.InProgress
            );

        var neededByMaterial = new Dictionary<(Guid BomItemId, Guid MaterialId), decimal>();
        foreach (var item in activeBoM.BillOfMaterial.Items)
        {
            // A substitute has its own quantity (it can differ in strength or water content); one without is not usable.
            var candidates = new[] { (MaterialId: item.MaterialId, Prescribed: (decimal?)item.PrescribedQuantity, Unit: item.BaseUoM?.Symbol) }
                .Concat(item.Substitutes.Where(substitute => substitute.DeletedAt == null)
                    .Select(substitute => (MaterialId: substitute.SubstituteMaterialId, Prescribed: substitute.PrescribedQuantity, Unit: (substitute.BaseUoM ?? item.BaseUoM)?.Symbol)));
            foreach (var (materialId, prescribed, unit) in candidates)
            {
                if (!prescribed.HasValue || !materialDepartments.TryGetValue(materialId, out var departmentLink)) continue;
                var sourceQuantity = batchSize == BatchSize.Full ? prescribed.Value : prescribed.Value / 2;
                var quantity = MaterialDensity.ConvertBomQuantity(sourceQuantity, unit, departmentLink, item.UseDensityConversion);
                if (quantity is null or <= 0)
                    return Error.Validation("Production.Materials", $"{departmentLink.Material.Name}: count it by mass, or by volume with a positive density in g/mL, before using this BOM conversion.");
                neededByMaterial[(item.Id, materialId)] = quantity.Value;
            }
        }

        var materialDetails = activeBoM
            .BillOfMaterial.Items.Where(i => materialDepartments.ContainsKey(i.MaterialId))
            .SelectMany(item =>
            {
                var quantityNeeded = neededByMaterial.GetValueOrDefault((item.Id, item.MaterialId));

                ProductionScheduleProcurementDto CreateProcurementDto(
                    Guid materialId,
                    Material material,
                    bool isSubstitute
                )
                {
                    var quantityOnHand = stockLevels.GetValueOrDefault(materialId, 0);
                    var materialDepartment = materialDepartments.GetValueOrDefault(materialId);

                    var reservedQuantity = reservedQuantities.GetValueOrDefault(materialId, 0);

                    var totalReservedQuantity = totalReservedQuantities.GetValueOrDefault(
                        materialId,
                        0
                    );

                    var consumedQuantity = consumedQuantities.GetValueOrDefault(materialId, 0);

                    var extraQuantity = extraPackings.GetValueOrDefault(materialId, 0);
                    var candidateQuantityNeeded = neededByMaterial.GetValueOrDefault((item.Id, materialId), quantityNeeded);

                    return new ProductionScheduleProcurementDto
                    {
                        Material = mapper.Map<MaterialDto>(material),
                        BaseUoM = mapper.Map<UnitOfMeasureDto>(item.BaseUoM),
                        BaseQuantity = item.BaseQuantity,
                        QuantityNeeded = candidateQuantityNeeded,
                        QuantityOnHand = quantityOnHand,
                        Status =
                            currentActivityStep is { Order: > 2 }
                                ? MaterialRequisitionStatus.Supplied
                            : quantityOnHand >= candidateQuantityNeeded || reservedQuantity == candidateQuantityNeeded
                                ? MaterialRequisitionStatus.InHouse
                            : GetStatusOfProductionMaterial(
                                stockTransfers,
                                stockRequisition?.Items ?? [],
                                purchaseRequisition.SelectMany(p => p.Items).ToList(),
                                sourceRequisitionItems,
                                materialId
                            ),
                        StorageWarehouseId = warehouse.Id,
                        ProductionWarehouseId = productionWarehouse.Id,
                        MaterialDepartment = new MaterialDepartmentDetails
                        {
                            Department = mapper.Map<CollectionItemDto>(
                                materialDepartment?.Department
                            ),
                            UoM = mapper.Map<UnitOfMeasureDto>(materialDepartment?.UoM),
                            Density = materialDepartment is null ? 0 : MaterialDensity.Verified(materialDepartment) ?? materialDepartment.Density,
                            ReOrderLevel = materialDepartment?.ReOrderLevel ?? 0,
                            MaximumStockLevel = materialDepartment?.MaximumStockLevel ?? 0,
                            MinimumStockLevel = materialDepartment?.MinimumStockLevel ?? 0,
                        },
                        FrozenQuantity = reservedQuantity,
                        FreeLots = lots.Free[materialId].ToList(),
                        ReservedLots = lots.Reserved[materialId].ToList(),
                        TotalFrozenQuantity = totalReservedQuantity,
                        ConsumedQuantity = consumedQuantity,
                        ExtraQuantity = extraQuantity,
                        IsSubstitute = isSubstitute,
                        ParentMaterial = isSubstitute
                            ? mapper.Map<MaterialDto>(item.Material)
                            : null,
                    };
                }

                var mainProcurement = CreateProcurementDto(item.MaterialId, item.Material, false);
                // Every substitute on the BOM is listed under its main material so production can choose it at the
                // start; one that cannot be used says why instead of being left out.
                var substitutes = item
                    .Substitutes.Where(s => s.DeletedAt == null)
                    .Select(s =>
                    {
                        var row = CreateProcurementDto(s.SubstituteMaterialId, s.SubstituteMaterial, true);
                        row.SubstituteUnavailableReason = !materialDepartments.ContainsKey(s.SubstituteMaterialId)
                            ? "Not linked to this department. Link it in Linked Materials to use it."
                            : !s.PrescribedQuantity.HasValue ? "No quantity of its own on the product BOM. Set it on the BOM to use it." : null;
                        if (row.SubstituteUnavailableReason is not null) row.QuantityNeeded = 0;
                        return row;
                    })
                    .ToList();

                // Once a material of the line has been requested, transferred or issued, the line shows what is in hand.
                // Merely being in stock ("In house") is not that: the line still offers every substitute.
                static bool Requested(MaterialRequisitionStatus status) => status is not (MaterialRequisitionStatus.None or MaterialRequisitionStatus.InHouse);
                var issuedMaterials = new List<ProductionScheduleProcurementDto>();
                if (Requested(mainProcurement.Status))
                    issuedMaterials.Add(mainProcurement);
                issuedMaterials.AddRange(substitutes.Where(s => Requested(s.Status)));

                if (issuedMaterials.Count != 0)
                {
                    return issuedMaterials;
                }

                // Main first, then each substitute, whether or not it is in stock: the main is used unless production
                // chooses a substitute when it starts the batch.
                return new List<ProductionScheduleProcurementDto> { mainProcurement }.Concat(substitutes).ToList();
            })
            .ToList();

        if (status.HasValue)
        {
            materialDetails = materialDetails.Where(m => m.Status == status).ToList();
        }

        return materialDetails;
    }

    private MaterialRequisitionStatus GetStatusOfProductionMaterial(
        List<StockTransfer> stockTransfers,
        List<RequisitionItem> stockRequisitionItems,
        List<RequisitionItem> purchaseRequisitionItems,
        List<SourceRequisitionItem> sourceRequisitionItems,
        Guid materialId
    )
    {
        if (
            stockRequisitionItems.Count != 0
            && stockRequisitionItems.Any(r => r.MaterialId == materialId)
        )
        {
            return stockRequisitionItems.First(r => r.MaterialId == materialId).Requisition.Approved
                ? MaterialRequisitionStatus.Issued
                : MaterialRequisitionStatus.StockRequisition;
        }

        if (stockTransfers.Count != 0 && stockTransfers.Any(r => r.MaterialId == materialId))
            return MaterialRequisitionStatus.StockTransfer;

        if (
            sourceRequisitionItems.Count != 0
            && sourceRequisitionItems.Any(s => s.MaterialId == materialId)
        )
            return
                sourceRequisitionItems.First(s => s.MaterialId == materialId).Source
                == ProcurementSource.Foreign
                ? MaterialRequisitionStatus.Foreign
                : MaterialRequisitionStatus.Local;

        if (
            purchaseRequisitionItems.Count != 0
            && purchaseRequisitionItems.Any(r => r.MaterialId == materialId)
        )
            return MaterialRequisitionStatus.PurchaseRequisition;

        return MaterialRequisitionStatus.None;
    }

    public async Task<
        Result<List<ProductionScheduleProcurementPackageDto>>
    > CheckPackageMaterialStockLevelsForProductionSchedule(
        Guid productionScheduleProductId,
        MaterialRequisitionStatus? status
    )
    {
        var applied = await context.ProductionMaterialConfigurations.AsNoTracking().SingleOrDefaultAsync(item =>
            item.ProductionScheduleProductId == productionScheduleProductId && item.Kind == MaterialKind.Package);
        if (applied is not null) return await ProductionMaterialQueries.Packaging(context, mapper, applied, status);

        // An unadopted BMR reflects late master additions. This is a read projection; adoption/reservation occurs only on the authorized stock request.
        var currentPackaging = await ProductionMaterialSources.Load(context, productionScheduleProductId, MaterialKind.Package);
        if (currentPackaging.IsSuccess && currentPackaging.Value.Blockers.Count == 0)
        {
            var source = currentPackaging.Value;
            return await ProductionMaterialQueries.Packaging(context, mapper, new ProductionMaterialConfiguration {
                ProductionScheduleProductId = productionScheduleProductId, Kind = MaterialKind.Package,
                DepartmentId = source.DepartmentId, StorageWarehouseId = source.StorageId, ProductionWarehouseId = source.ProductionId,
                RequirementsJson = ProductionMaterialSources.Json(source.Requirements) }, status);
        }

        var productionScheduleProduct = await context
            .ProductionScheduleProducts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Id == productionScheduleProductId);
        if (productionScheduleProduct is null)
            return ProductErrors.NotFound(productionScheduleProductId);

        var product = await context
            .Products.IgnoreQueryFilters()
            .AsSplitQuery()
            .AsNoTrackingWithIdentityResolution()
            .Include(product => product.Packages.Where(package => !package.DeletedAt.HasValue))
                .ThenInclude(productPackage => productPackage.Material)
                    .ThenInclude(m => m.Batches)
            .Include(product => product.Packages.Where(package => !package.DeletedAt.HasValue))
                .ThenInclude(productPackage => productPackage.DirectLinkMaterial)
            .Include(product => product.Packages.Where(package => !package.DeletedAt.HasValue))
                .ThenInclude(productPackage => productPackage.Substitutes)
                    .ThenInclude(s => s.SubstituteMaterial)
            .FirstOrDefaultAsync(p => p.Id == productionScheduleProduct.ProductId);
        if (product is null)
            return ProductErrors.NotFound(productionScheduleProduct.ProductId);

        var productionSchedule = await context
            .ProductionSchedules.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(productionSchedule => productionSchedule.Products)
            .Include(p => p.CreatedBy)
                .ThenInclude(u => u.Department)
            .Include(productionSchedule => productionSchedule.Department)
            .FirstOrDefaultAsync(p => p.Id == productionScheduleProduct.ProductionScheduleId);

        if (productionSchedule is null)
            return ProductErrors.NotFound(productionScheduleProduct.ProductionScheduleId);

        var batchSize = productionScheduleProduct.BatchSize;

        var user = productionSchedule.CreatedBy;
        var department = productionSchedule.Department ?? user.Department;

        if (department is null)
            return Error.NotFound(
                "Product.Department",
                "No department found for this production scheduled"
            );

        if (department.Warehouses.Count == 0)
            return Error.NotFound(
                "User.Warehouse",
                "No package material warehouse is associated with current user"
            );

        var warehouse = department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.PackagedStorage
        );
        if (warehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No package material warehouse is associated with current user"
            );

        var productionWarehouse = department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.Production
        );
        if (productionWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No production warehouse is associated with current user"
            );

        var sourceRequisitionItems = new List<SourceRequisitionItem>();

        var stockTransfers = await context
            .StockTransfers.Where(s => s.ProductionScheduleProductId == productionScheduleProductId)
            .ToListAsync();

        var stockRequisition = await APP.Services.Production.StockRequisitionState.Active(context)
            .AsSplitQuery()
            .Include(requisition => requisition.Items)
            .FirstOrDefaultAsync(r =>
                r.ProductionScheduleProductId == productionScheduleProductId
                && r.RequisitionType == RequisitionType.Stock && r.Status != RequestStatus.Rejected && r.Code.StartsWith("PM")
            );

        var purchaseRequisition = await context
            .Requisitions.Include(requisition => requisition.Items)
            .Where(r =>
                r.ProductionScheduleProductId == productionScheduleProductId
                && r.RequisitionType == RequisitionType.Purchase
            )
            .ToListAsync();

        if (purchaseRequisition.Count != 0)
        {
            sourceRequisitionItems = await context
                .SourceRequisitionItems.Where(sr =>
                    purchaseRequisition.Select(pr => pr.Id).Contains(sr.RequisitionId)
                )
                .ToListAsync();
        }

        var packages = ProductPackagingSelection.ForStyle(product.Packages, productionScheduleProduct.ProductPackingId);
        var materialIds = packages.Select(p => p.MaterialId).ToList();
        materialIds.AddRange(
            packages.SelectMany(p => p.Substitutes.Select(s => s.SubstituteMaterialId))
        );
        materialIds = materialIds.Distinct().ToList();

        // Usable stock and live holds by the store-stock rule, in the department's unit (see StoreStock).
        var lots = await ProductionScheduleStockLots.Read(context, productionScheduleProductId, warehouse.Id,
            productionWarehouse.Id, await StoreStock.UnitsInStore(context, warehouse.Id, materialIds));
        var storeStock = lots.Stock;
        var stockLevels = storeStock.ToDictionary(entry => entry.Key, entry => entry.Value.Usable);

        var materialDepartments = await context
            .MaterialDepartments.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(m => m.UoM)
            .Include(m => m.Material)
            .Include(m => m.Department)
            .Where(m =>
                materialIds.Contains(m.MaterialId)
                && m.DepartmentId == department.Id
                && !m.DeletedAt.HasValue
            )
            .ToDictionaryAsync(k => k.MaterialId, v => v);

        var reservedQuantities = await context
            .MaterialBatchReservedQuantities.Where(r =>
                r.ProductionScheduleProductId == productionScheduleProduct.Id
                && r.WarehouseId == productionWarehouse.Id
                && r.DeletedAt == null
            )
            .ToTotalsByAsync(r => r.MaterialBatch.MaterialId, r => r.Quantity, context.Database.IsNpgsql());

        var totalReservedQuantities = storeStock.ToDictionary(entry => entry.Key, entry => entry.Value.Held);

        var consumedQuantities = await context
            .MaterialBatchReservedQuantities.IgnoreQueryFilters().Where(reservation => reservation.ReleasedAt == null).Where(r =>
                r.ProductionScheduleProductId == productionScheduleProduct.Id
                && r.WarehouseId == productionWarehouse.Id
                && r.DeletedAt != null && r.ReleasedAt == null && r.ProductionUnstartRepairId == null
            )
            .ToTotalsByAsync(r => r.MaterialBatch.MaterialId, r => r.Quantity, context.Database.IsNpgsql());

        var extraPackings = await context
            .ProductionExtraPackings.Where(p =>
                p.ProductionScheduleProductId == productionScheduleProductId
                && p.Status == ProductionExtraPackingStatus.Approved
            )
            .ToTotalsByAsync(p => p.MaterialId, p => p.Quantity, context.Database.IsNpgsql());

        var currentActivityStep = await context
            .ProductionActivitySteps.IgnoreQueryFilters()
            .OrderBy(p => p.Order)
            .FirstOrDefaultAsync(p =>
                p.ProductionActivity.ProductionScheduleProductId == productionScheduleProduct.Id
                && p.DeletedAt == null && p.ProductionActivity.DeletedAt == null
                && p.Status == ProductionStatus.InProgress
            );

        var materialDetails = packages.Where(p =>
                p.ProductPackingId == productionScheduleProduct.ProductPackingId
                || !p.ProductPackingId.HasValue && materialDepartments.ContainsKey(p.MaterialId)
            )
            .SelectMany(item =>
            {
                var quantityNeeded =
                    batchSize == BatchSize.Full
                        ? item.PrescribedQuantity + item.Loose
                        : item.PrescribedQuantity / 2 + item.Loose;

                ProductionScheduleProcurementPackageDto CreateProcurementDto(
                    Guid materialId,
                    Material material,
                    bool isSubstitute
                )
                {
                    var quantityOnHand = stockLevels.GetValueOrDefault(materialId, 0);
                    var materialDepartment = materialDepartments.GetValueOrDefault(materialId);

                    var reservedQuantity = reservedQuantities.GetValueOrDefault(materialId, 0);

                    var totalReservedQuantity = totalReservedQuantities.GetValueOrDefault(
                        materialId,
                        0
                    );

                    var consumedQuantity = consumedQuantities.GetValueOrDefault(materialId, 0);

                    var extraQuantity = extraPackings.GetValueOrDefault(materialId, 0);

                    return new ProductionScheduleProcurementPackageDto
                    {
                        Material = mapper.Map<MaterialDto>(material),
                        DirectLinkMaterial = isSubstitute
                            ? null
                            : mapper.Map<MaterialDto>(item.DirectLinkMaterial),
                        BaseQuantity = item.BaseQuantity,
                        UnitCapacity = item.UnitCapacity,
                        Status =
                            currentActivityStep is { Order: > 2 }
                                ? MaterialRequisitionStatus.Supplied
                            : quantityOnHand >= quantityNeeded || reservedQuantity == quantityNeeded
                                ? MaterialRequisitionStatus.InHouse
                            : GetStatusOfProductionMaterial(
                                stockTransfers,
                                stockRequisition?.Items ?? [],
                                purchaseRequisition.SelectMany(p => p.Items).ToList(),
                                sourceRequisitionItems,
                                materialId
                            ),
                        PrescribedQuantity = item.PrescribedQuantity,
                        QuantityNeeded = quantityNeeded,
                        QuantityOnHand = quantityOnHand,
                        PackingExcessMargin = item.PackingExcessMargin,
                        StorageWarehouseId = warehouse.Id,
                        ProductionWarehouseId = productionWarehouse.Id,
                        MaterialDepartment = new MaterialDepartmentDetails
                        {
                            Department = mapper.Map<CollectionItemDto>(
                                materialDepartment?.Department
                            ),
                            UoM = mapper.Map<UnitOfMeasureDto>(materialDepartment?.UoM),
                            Density = materialDepartment is null ? 0 : MaterialDensity.Verified(materialDepartment) ?? materialDepartment.Density,
                            ReOrderLevel = materialDepartment?.ReOrderLevel ?? 0,
                            MaximumStockLevel = materialDepartment?.MaximumStockLevel ?? 0,
                            MinimumStockLevel = materialDepartment?.MinimumStockLevel ?? 0,
                        },
                        FrozenQuantity = reservedQuantity,
                        FreeLots = lots.Free[materialId].ToList(),
                        ReservedLots = lots.Reserved[materialId].ToList(),
                        TotalFrozenQuantity = totalReservedQuantity,
                        ConsumedQuantity = consumedQuantity,
                        ExtraQuantity = extraQuantity,
                        IsSubstitute = isSubstitute,
                        ParentMaterial = isSubstitute
                            ? mapper.Map<MaterialDto>(item.Material)
                            : null,
                    };
                }

                var mainProcurement = CreateProcurementDto(item.MaterialId, item.Material, false);
                var substitutes = item
                    .Substitutes.Where(s => s.DeletedAt == null)
                    .Select(s =>
                    {
                        var row = CreateProcurementDto(s.SubstituteMaterialId, s.SubstituteMaterial, true);
                        if (!materialDepartments.ContainsKey(s.SubstituteMaterialId))
                        {
                            row.SubstituteUnavailableReason = "Not linked to this department. Link it in Linked Materials to use it.";
                            row.QuantityNeeded = 0;
                        }
                        return row;
                    })
                    .ToList();

                // Once a material of the line has been requested, transferred or issued, the line shows what is in hand.
                // Merely being in stock ("In house") is not that: the line still offers every substitute.
                static bool Requested(MaterialRequisitionStatus status) => status is not (MaterialRequisitionStatus.None or MaterialRequisitionStatus.InHouse);
                var issuedMaterials = new List<ProductionScheduleProcurementPackageDto>();
                if (Requested(mainProcurement.Status))
                    issuedMaterials.Add(mainProcurement);
                issuedMaterials.AddRange(substitutes.Where(s => Requested(s.Status)));

                if (issuedMaterials.Count != 0)
                {
                    return issuedMaterials;
                }

                // Main first, then each substitute, whether or not it is in stock (see the raw material list).
                return new List<ProductionScheduleProcurementPackageDto> { mainProcurement }.Concat(substitutes).ToList();
            })
            .ToList();

        if (status.HasValue)
        {
            materialDetails = materialDetails.Where(m => m.Status == status).ToList();
        }

        return materialDetails;
    }

    // private static decimal CalculateRequiredItemQuantity(decimal targetProductQuantity, decimal itemBaseQuantity, decimal productBaseQuantity)
    // {
    //     return Math.Round(targetProductQuantity * itemBaseQuantity / productBaseQuantity, 2);
    // }

    /*private decimal GetQuantityNeeded(ProductPackage item, List<ProductPackage> allPackages, decimal quantityRequired, decimal basePackingQuantity, HashSet<Guid> visitedMaterials = null)
    {
        visitedMaterials ??= [];

        // Check for circular reference
        if (!visitedMaterials.Add(item.MaterialId))
        {
            throw new InvalidOperationException($"Circular reference detected for MaterialId: {item.MaterialId}");
        }

        if (!item.DirectLinkMaterialId.HasValue)
        {
            return CalculateRequiredItemQuantity(quantityRequired, item.BaseQuantity, basePackingQuantity);
        }

        var linkedPackage = allPackages.FirstOrDefault(p => p.MaterialId == item.DirectLinkMaterialId);

        if (linkedPackage is null)
        {
            return CalculateRequiredItemQuantity(quantityRequired, item.BaseQuantity, basePackingQuantity);
        }

        if (!linkedPackage.DirectLinkMaterialId.HasValue)
        {
            return CalculateRequiredItemQuantity(quantityRequired, linkedPackage.BaseQuantity, basePackingQuantity) / item.UnitCapacity;
        }

        // Recursively calculate, now with a visited set to prevent infinite loops
        return GetQuantityNeeded(linkedPackage, allPackages, quantityRequired, basePackingQuantity, visitedMaterials) / item.UnitCapacity;
    }*/

    public async Task<Result<Guid>> CreateBatchManufacturingRecord(
        CreateBatchManufacturingRecord request
    )
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => CreateBatchManufacturingRecord(request));
        // Starting production creates an unnumbered placeholder; uniqueness applies once a number is assigned.
        if (!string.IsNullOrWhiteSpace(request.BatchNumber))
        {
            var number = await BmrBatchNumberRules.Validate(context, request.BatchNumber);
            if (number.IsFailure) return number.Error;
            request.BatchNumber = request.BatchNumber.Trim();
        }
        var batchRecord = mapper.Map<BatchManufacturingRecord>(request);
        await context.BatchManufacturingRecords.AddAsync(batchRecord);
        await context.SaveChangesAsync();

        var productionScheduleProduct =
            await context.ProductionScheduleProducts.FirstOrDefaultAsync(p =>
                p.Id == request.ProductionScheduleProductId
            );

        if (productionScheduleProduct is not null)
        {
            productionScheduleProduct.BatchNumber = request.BatchNumber;
            context.ProductionScheduleProducts.Update(productionScheduleProduct);
            await context.SaveChangesAsync();
        }

        backgroundWorkerService.EnqueueNotification(
            "Batch manufacturing record created",
            NotificationType.BmrBprRequested, relatedEntityType: nameof(BatchManufacturingRecord), relatedEntityId: batchRecord.Id, relatedEntityCode: batchRecord.BatchNumber, relatedEntityStatus: batchRecord.Status.ToString()
        );

        return batchRecord.Id;
    }

    public async Task<
        Result<BatchManufacturingRecordDto>
    > GetBatchManufacturingRecordByProductionAndScheduleId(Guid productionScheduleProductId)
    {
        var batchManufacturingRecord = await context
            .BatchManufacturingRecords.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(b => b.ProductionScheduleProduct)
                .ThenInclude(b => b.Product)
            .Include(b => b.ProductionScheduleProduct)
                .ThenInclude(b => b.ProductionSchedule)
            .Include(b => b.ProductionScheduleProduct)
                .ThenInclude(b => b.ProductPacking)
                    .ThenInclude(p => p.PackingLists)
                        .ThenInclude(p => p.Uom)
            .Include(b => b.ProductionScheduleProduct)
                .ThenInclude(b => b.ProductPacking)
                    .ThenInclude(p => p.BasePackingUoM)
            // The market chosen for the batch is where its transfer note's customer starts.
            .Include(b => b.ProductionScheduleProduct)
                .ThenInclude(b => b.MarketType)
            .FirstOrDefaultAsync(b => b.ProductionScheduleProductId == productionScheduleProductId);

        return mapper.Map<BatchManufacturingRecordDto>(batchManufacturingRecord);
    }

    public Task<Result> CreateFinishedGoodsTransferNoteQuantity(CreateFinishedGoodsTransferNoteQuantityRequest request, Guid userId) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanCreateFgtn, userId, () => Task.FromResult<Result>(
            Error.Validation("TransferNote.CompleteDocument", "Generate a complete transfer note with its final packing, warehouses and batch. Legacy quantity-only transfers cannot change stock.")), ownDepartmentOnly: true);

    public async Task<decimal> GetRemainderOfFinishedGoodsQuantityFromBmr(
        Guid batchManufacturingRecordId
    )
    {
        var bmr = await context.BatchManufacturingRecords.FirstOrDefaultAsync(b =>
            b.Id == batchManufacturingRecordId
        );

        if (bmr is null)
            throw new Exception("Bmr not found");

        var packed = await context.FinalPackings.Where(p => p.ProductionScheduleProductId == bmr.ProductionScheduleProductId)
            .Select(p => (decimal?)p.TotalQuantityPacked).FirstOrDefaultAsync();
        if (!packed.HasValue) return 0;
        var transferred = await context.FinishedGoodsTransferNotes.Where(n => n.BatchManufacturingRecordId == bmr.Id && n.ReturnedAt == null && n.RepackagingId == null).SumAsync(n => n.TotalQuantity);
        return Math.Max(0, packed.Value - transferred);
    }

    public Task<Result> CreateFinishedGoodsTransferNote(CreateFinishedGoodsTransferNoteRequest request, Guid userId) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanCreateFgtn, userId, () => CreateFinishedGoodsTransferNoteCore(request, userId), ownDepartmentOnly: true);

    private async Task<Result> CreateFinishedGoodsTransferNoteCore(
        CreateFinishedGoodsTransferNoteRequest request,
        Guid userId
    )
    {
        var bmr = await context
            .BatchManufacturingRecords.AsSplitQuery()
            .Include(batchManufacturingRecord => batchManufacturingRecord.ProductionScheduleProduct)
                .ThenInclude(p => p.Product)
            .FirstOrDefaultAsync(r => r.Id == request.BatchManufacturingRecordId);

        if (bmr is null)
            return RequisitionErrors.NotFound(request.BatchManufacturingRecordId);

        var finalPacking = await context.FinalPackings.FirstOrDefaultAsync(f =>
            f.ProductionScheduleProductId == bmr.ProductionScheduleProductId
        );
        if (finalPacking is null)
            return Error.NotFound(
                "FinalPacking.NotFound",
                "Final packing for this bmr was not found"
            );

        var product = bmr.ProductionScheduleProduct.Product;
        if (product is null)
            return ProductErrors.NotFound(request.BatchManufacturingRecordId);

        var user = await context
            .Users.AsSplitQuery()
            .Include(user => user.Department)
                .ThenInclude(department => department.Warehouses)
                    .ThenInclude(warehouse => warehouse.ArrivalLocation)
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

        var productionWarehouse = user.Department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.Production
        );
        if (productionWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No production warehouse is associated with current user"
            );

        var finishedGoodsWarehouse = await context
            .Warehouses.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(warehouse => warehouse.ArrivalLocation)
            .FirstOrDefaultAsync(w =>
                w.Type == WarehouseType.FinishedGoodsStorage && w.Division == product.Division
            );
        if (finishedGoodsWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No finished goods warehouses found in the system"
            );

        if (product.DepartmentId != user.DepartmentId)
            return Error.Forbidden("TransferNote.Department", "The batch must belong to your production department.");
        if (await context.FinishedGoodsTransferNotes.AnyAsync(n => n.TransferNoteNumber == request.TransferNoteNumber))
            return Error.Conflict("TransferNote.Number", "This transfer note number is already in use.");
        if (string.IsNullOrWhiteSpace(request.TransferNoteNumber) || request.TransferNoteNumber.Length > 100)
            return Error.Validation("TransferNote.Number", "Enter a transfer note number of at most 100 characters.");
        if (await context.FinishedGoodsRecalls.AnyAsync(r => r.BatchManufacturingRecordId == bmr.Id && r.Closed))
            return Error.Validation("TransferNote.Recalled", "This batch has a closed recall and cannot generate new transfers. QA must reopen the case to account for newly found goods.");
        var transferNotes = await context
            .FinishedGoodsTransferNotes.Where(f => f.BatchManufacturingRecordId == bmr.Id && f.ReturnedAt == null && f.RepackagingId == null)
            .ToListAsync();

        FinishedGoodsRepackaging repackaging = null;
        if (request.RepackagingId is { } repackagingId)
        {
            // Sending repackaged shippers again: only that record's packs, already counted in the batch's transferred total.
            var resend = await FinishedGoodsRepackagings.ForResend(context, repackagingId, bmr.Id, request.TotalQuantity);
            if (resend.IsFailure) return resend.Error;
            repackaging = resend.Value;
        }
        else if (request.IsPartial)
        {
            if (request.TotalQuantity > finalPacking.TotalQuantityPacked)
                return Error.Validation(
                    "TransferNote.Partial",
                    $"Request quantity {request.TotalQuantity}"
                        + $"exceeds total quantity packed {finalPacking.TotalQuantityPacked}"
                );
            if (transferNotes.Count > 0)
            {
                if (
                    transferNotes.Sum(t => t.TotalQuantity) + request.TotalQuantity
                    > finalPacking.TotalQuantityPacked
                )
                    return Error.Validation(
                        "TransferNote.Partial",
                        $"The already exists a transfer note and adding "
                            + $"quantity of {transferNotes.Sum(t => t.TotalQuantity)}"
                            + $" exceeds the amount of quantity of bmr which is {finalPacking.TotalQuantityPacked}"
                    );
            }
        }
        else
        {
            if (transferNotes.Count > 0)
                return Error.Validation(
                    "TransferNote.Partial",
                    "This needs to be a partial request given that there already exists finished goods"
                        + " transfer note for this bmr. Set `isPartial` to true"
                );

            if (request.TotalQuantity != finalPacking.TotalQuantityPacked)
                return Error.Validation(
                    "TransferNote.Partial",
                    $"This is not a partial request so the requested quantity must be equal"
                        + $" to the bmr quantity: {finalPacking.TotalQuantityPacked}"
                );
        }

        // Finished goods are stored as yield. The note keeps the units in one pack as they are now, so
        // later edits to the packing style cannot change what this transfer meant.
        if (request.TotalQuantity <= 0)
            return Error.Validation("TransferNote.Quantity", "The quantity to transfer must be above zero.");
        var packing = await context.ProductPackings.AsSplitQuery()
            .Include(p => p.PackingLists).ThenInclude(l => l.Uom)
            .FirstOrDefaultAsync(p => p.Id == request.ProductPackingId);
        if (packing is null || packing.ProductId != product.Id || finalPacking.ProductPackingId != packing.Id)
            return Error.Validation("TransferNote.Packing", "Choose this product’s packing style recorded in final packing.");
        var unitsPerPack = PackConversion.UnitsPerPack(packing);
        if (unitsPerPack is null)
            return Error.Validation("TransferNote.Packing", PackConversion.CannotConvert(packing));

        if (request.CustomerId is not null && request.ForGeneralStock)
            return Error.Validation("TransferNote.Customer", "Choose either a customer or general stock, not both.");
        if (request.CustomerId is { } customerId && !await context.Customers.AnyAsync(customer => customer.Id == customerId))
            return Error.NotFound("TransferNote.Customer", "The customer these goods are for was not found.");

        var transferNote = mapper.Map<FinishedGoodsTransferNote>(request);
        // Repackaged goods sent again stay with the customer they were held for, unless they are now meant for general stock.
        if (repackaging is not null && transferNote.CustomerId is null && !request.ForGeneralStock)
            transferNote.CustomerId = repackaging.FinishedGoodsTransferNote?.HeldForCustomerId;
        transferNote.QuantityPerPack = unitsPerPack.Value;
        transferNote.ToWarehouseId = finishedGoodsWarehouse.Id;
        transferNote.FromWarehouseId = productionWarehouse.Id;
        context.FinishedGoodsTransferNotes.Add(transferNote);

        if (await context.FinishedGoodsRecalls.AnyAsync(r => r.BatchManufacturingRecordId == bmr.Id)
            || await context.FinishedGoodsTransferNotes.AnyAsync(n => n.BatchManufacturingRecordId == bmr.Id && n.IsOnHold))
        {
            transferNote.IsOnHold = true;
            transferNote.HoldReason = "This batch is under a finished goods quality hold or recall.";
        }
        transferNote.PacksPerShipperSnapshot = packing.PackPerShipper;
        transferNote.PackingStyleSnapshot = packing.Name;
        transferNote.UoMId = packing.BasePackingUomId;
        // A resend belongs to the step that sent the goods the first time.
        var stepId = repackaging?.FinishedGoodsTransferNote?.ProductionActivityStepId ?? request.ProductionActivityStepId;
        transferNote.ProductionActivityStepId = stepId;

        var productionActivityStep = await context.ProductionActivitySteps.FirstOrDefaultAsync(p =>
            p.Id == stepId
        );

        if (productionActivityStep is null || !await context.ProductionActivities.AnyAsync(a => a.Id == productionActivityStep.ProductionActivityId && a.ProductionScheduleProductId == bmr.ProductionScheduleProductId))
            return Error.NotFound(
                "ProductionActivityStep",
                $"Production activity step" + $" {stepId} not found"
            );
        if (await StepSigningCheck.Check(context, productionActivityStep, StepSigningAction.TransferNote, userId, request.SigningReason, DateTime.UtcNow) is { } refused)
            return refused;

        if (repackaging is not null)
        {
            transferNote.IsPartial = false;
            transferNote.IsFulfilled = true;
            transferNote.Approved = true;
            if (await FinishedGoodsStock.Require(context, PermissionKeys.CanCreateFgtn, userId) is { } notAllowed) return notAllowed;
            await context.SaveChangesAsync();
            return Result.Success();
        }

        productionActivityStep.StartedAt =
            (request.IsPartial && transferNotes.Count == 0) || !request.IsPartial
                ? DateTime.UtcNow
                : productionActivityStep.StartedAt;

        bool isFulfilled =
            transferNotes.Sum(t => t.TotalQuantity) + request.TotalQuantity == finalPacking.TotalQuantityPacked;

        if (isFulfilled)
        {
            foreach (var previous in transferNotes) previous.IsFulfilled = true;
            transferNote.IsFulfilled = true;
        }

        var stepJustCompleted = !request.IsPartial || isFulfilled;
        if (stepJustCompleted)
        {
            productionActivityStep.CompletedAt = DateTime.UtcNow;
            productionActivityStep.Status = ProductionStatus.Completed;
            context.ProductionActivitySteps.Update(productionActivityStep);
        }

        // The process document has no approval round for a transfer: the warehouse's Confirm Receipt is its approval.
        transferNote.Approved = true;
        var denied = await FinishedGoodsStock.Require(context, PermissionKeys.CanCreateFgtn, userId);
        if (denied is not null) return denied;
        await context.SaveChangesAsync();

        if (stepJustCompleted)
        {
            await stepEventPublisher.PublishStatusChanged(
                productionActivityStep.Id,
                ProductionStatus.Completed,
                userId
            );
        }


        return Result.Success();
    }

    public async Task<
        Result<Paginateable<IEnumerable<FinishedGoodsTransferNoteDto>>>
    > GetFinishedGoodsTransferNote(
        Guid roleId,
        Guid departmentId,
        int page,
        int pageSize,
        string searchQuery = null,
        Division? division = null,
        bool? onlyApproved = null,
        bool? partial = null,
        bool? fulfilled = null,
        Guid? productDepartmentId = null,
        bool? returned = null
    )
    {
        var role = await context.Roles.FirstOrDefaultAsync(r => r.Id == roleId);
        if (role is null)
            return Error.NotFound("Role.NotFound", "Role not found");

        var department = await context.Departments.FirstOrDefaultAsync(d => d.Id == departmentId);
        if (department is null)
            return Error.NotFound("Department.NotFound", "Department not found");

        var query = context
            .FinishedGoodsTransferNotes.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(b => b.BatchManufacturingRecord)
                .ThenInclude(b => b.ProductionScheduleProduct)
                    .ThenInclude(b => b.Product)
            .Include(b => b.FromWarehouse)
            .Include(b => b.ToWarehouse)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.PackingLists)
                    .ThenInclude(l => l.Uom)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.BasePackingUoM)
            .AsQueryable();

        // The FG store lists both divisions; the page's Beta / Non-Beta tab chooses one with `division`,
        // whatever department the person signed in with.
        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, b => b.QarNumber);
        }

        if (division.HasValue)
        {
            query = query.Where(q =>
                q.BatchManufacturingRecord.ProductionScheduleProduct.Product.Division
                == division.Value
            );
        }

        if (onlyApproved.HasValue)
        {
            query = onlyApproved.Value
                ? query.Where(q => q.IsApproved)
                : query.Where(q => !q.IsApproved && (returned == true || q.ReturnedAt == null));
        }

        if (returned.HasValue)
            query = returned.Value ? query.Where(q => q.ReturnedAt != null) : query.Where(q => q.ReturnedAt == null);

        if (productDepartmentId.HasValue)
            query = query.Where(q => q.BatchManufacturingRecord.ProductionScheduleProduct.Product.DepartmentId == productDepartmentId.Value);

        if (partial.HasValue)
        {
            query = partial.Value ? query.Where(q => q.IsPartial) : query.Where(q => !q.IsPartial);
        }

        if (fulfilled.HasValue)
        {
            query = fulfilled.Value
                ? query.Where(q => q.IsFulfilled)
                : query.Where(q => !q.IsFulfilled);
        }

        var notes = await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<FinishedGoodsTransferNoteDto>
        );
        var rows = notes.Data.ToList(); notes.Data = rows;
        await DescribeReceipts(rows, withAdjustments: false);
        return notes;
    }

    public async Task<
        Result<Paginateable<IEnumerable<ProductBinCardInformationDto>>>
    > GetProductBinCardInformation(int page, int pageSize, string searchQuery, Guid productId)
    {
        var query = context
            .ProductBinCardInformation.AsSplitQuery()
            .Include(bci => bci.Batch)
                .ThenInclude(mb => mb.ProductionScheduleProduct)
            .Include(bci => bci.UoM)
            .Where(bci => bci.Batch.ProductionScheduleProduct.ProductId == productId)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, b => b.Description);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<ProductBinCardInformationDto>
        );
    }

    public async Task<
        Result<List<FinishedGoodsTransferNoteDto>>
    > GetFinishedGoodsTransferNotesByBmr(Guid batchManufacturingRecordId)
    {
        var transferNote = await context
            .FinishedGoodsTransferNotes.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(b => b.BatchManufacturingRecord)
                .ThenInclude(b => b.ProductionScheduleProduct)
                    .ThenInclude(b => b.Product)
            .Include(b => b.FromWarehouse)
            .Include(u => u.UoM)
            .Include(b => b.ToWarehouse)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.PackingLists)
                    .ThenInclude(l => l.Uom)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.BasePackingUoM)
            .Include(b => b.CreatedBy)
            .Where(f => f.BatchManufacturingRecordId == batchManufacturingRecordId)
            .ToListAsync();

        return mapper.Map<List<FinishedGoodsTransferNoteDto>>(transferNote);
    }

    public async Task<Result<FinishedGoodsTransferNoteDto>> GetFinishedGoodsTransferNote(Guid id)
    {
        var transferNote = await context
            .FinishedGoodsTransferNotes.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(b => b.BatchManufacturingRecord)
                .ThenInclude(b => b.ProductionScheduleProduct)
                    .ThenInclude(b => b.Product)
            .Include(b => b.FromWarehouse)
            .Include(u => u.UoM)
            .Include(b => b.ToWarehouse)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.PackingLists)
                    .ThenInclude(l => l.Uom)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.BasePackingUoM)
            .Include(b => b.CreatedBy)
            .FirstOrDefaultAsync(f => f.Id == id);

        if (transferNote is null) return Error.NotFound("TransferNote.NotFound", "Transfer note not found");
        var dto = mapper.Map<FinishedGoodsTransferNoteDto>(transferNote);
        await DescribeReceipts([dto], withAdjustments: true);
        dto.Signers = await DocumentSigners.Of(context, transferNote);
        return dto;
    }

    public async Task<
        Result<Paginateable<IEnumerable<FinishedGoodsTransferNoteDto>>>
    > GetFinishedGoodsTransferNoteByProduct(
        Guid departmentId,
        int page,
        int pageSize,
        string searchQuery,
        Guid productId
    )
    {
        var query = context
            .FinishedGoodsTransferNotes.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(b => b.BatchManufacturingRecord)
                .ThenInclude(b => b.ProductionScheduleProduct)
                    .ThenInclude(b => b.Product)
            .Include(b => b.FromWarehouse)
            .Include(u => u.UoM)
            .Include(b => b.ToWarehouse)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.PackingLists)
                    .ThenInclude(l => l.Uom)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.BasePackingUoM)
            .Where(f =>
                f.BatchManufacturingRecord.ProductionScheduleProduct.ProductId == productId
                && (
                    f.ToWarehouse.DepartmentId == departmentId
                    || f.FromWarehouse.DepartmentId == departmentId
                )
            )
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, b => b.QarNumber, b => b.TransferNoteNumber);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<FinishedGoodsTransferNoteDto>
        );
    }

    public Task<Result> ApproveTransferNote(Guid id, ApproveTransferNoteRequest request) =>
        FinishedGoodsStock.Write(context, PermissionKeys.CanApproveFgtn, null, () => ReceiveFinishedGoods(id, request));

    public async Task<Result> UpdateTransferNote(
        Guid id,
        CreateFinishedGoodsTransferNoteRequest request
    )
    {
        var transferNote = await context.FinishedGoodsTransferNotes.FirstOrDefaultAsync(f =>
            f.Id == id
        );
        if (transferNote == null)
            return Error.NotFound("TransferNote.NotFound", "Transfer note not found");

        return Error.Validation("TransferNote.Immutable", "Transfer notes are immutable. Record discrepancies at receipt and use an approved stock adjustment after receipt.");
    }

    public async Task<Result<IEnumerable<ApprovedProductDto>>> GetApprovedProducts(
        Guid roleId,
        Guid departmentId
    )
    {
        var role = await context.Roles.FirstOrDefaultAsync(r => r.Id == roleId);
        if (role is null)
            return Error.NotFound("Role.NotFound", "Role not found");

        var department = await context.Departments.FirstOrDefaultAsync(d => d.Id == departmentId);
        if (department is null)
            return Error.NotFound("Department.NotFound", "Department not found");

        var productsQuery = context
            .FinishedGoodsTransferNotes.IgnoreQueryFilters().IgnoreAutoIncludes()
            .AsSplitQuery()
            .Include(tn => tn.BatchManufacturingRecord)
                .ThenInclude(b => b.ProductionScheduleProduct)
                    .ThenInclude(b => b.Product)
                        .ThenInclude(product => product.Department)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.PackingLists)
                    .ThenInclude(l => l.Uom)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.BasePackingUoM)
            .Where(p => p.IsApproved && p.DeletedAt == null && p.BatchManufacturingRecord.DeletedAt == null && p.BatchManufacturingRecord.ProductionScheduleProduct.Product.DeletedAt == null)
            .AsQueryable();

        // Every approved product of both divisions; the page's Beta / Non-Beta tab narrows them by the product's
        // division, not by the department the person signed in with.
        var products = await productsQuery.ToListAsync();

        return products
            .GroupBy(p => p.BatchManufacturingRecord.ProductionScheduleProduct.Product)
            .Select(item => new ApprovedProductDto
            {
                Product = mapper.Map<ProductListDto>(item.Key),
                Stocks = item.Select(n => new ApprovedProductStockDto {
                    TransferNoteId = n.Id, ProductPackingId = n.ProductPackingId,
                    PackingStyle = n.ProductPacking?.Name ?? n.PackingStyleSnapshot,
                    BaseUnit = n.ProductPacking?.BasePackingUoM?.Name, QuantityPerPack = FinishedGoodsUnits.UnitsPerPack(n) ?? 0,
                    PacksPerShipper = FinishedGoodsUnits.PacksPerShipper(n),
                    Sent = n.TotalQuantity, Received = n.QuantityReceived, Physical = n.PhysicalQuantity,
                    Reserved = n.ReservedQuantity, Available = n.AvailableQuantity, Dispatched = n.DispatchedQuantity,
                    QuarantinedReturns = n.QuarantinedReturnQuantity, QuarantinedAtReceipt = n.QuarantinedAtReceipt,
                }).ToList(),
                TotalQuantity = item.Sum(p => p.QuantityReceived),
                TotalRemainingQuantity = item.Sum(p => p.AvailableQuantity),
                QuantityPerPack = item.Select(FinishedGoodsUnits.UnitsPerPack).Distinct().Count() == 1 ? FinishedGoodsUnits.UnitsPerPack(item.First()) ?? 0 : 0,
                TotalLoose = item.Sum(p => p.Loose),
            })
            .ToList();
    }

    public async Task<Result<ApprovedProductDetailDto>> GetApprovedProduct(Guid productId)
    {
        var products = await context
            .FinishedGoodsTransferNotes.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(tn => tn.BatchManufacturingRecord)
                .ThenInclude(b => b.ProductionScheduleProduct)
                    .ThenInclude(b => b.Product)
                        .ThenInclude(p => p.Packings)
                            .ThenInclude(p => p.PackingLists)
                                .ThenInclude(l => l.Uom)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.PackingLists)
                    .ThenInclude(l => l.Uom)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.BasePackingUoM)
            .Where(p =>
                p.IsApproved && p.DeletedAt == null && p.BatchManufacturingRecord.DeletedAt == null
                && p.BatchManufacturingRecord.ProductionScheduleProduct.ProductId == productId
            )
            .ToListAsync();

        if (products.Count == 0)
            return Error.NotFound(
                "Product",
                "No `approved` finished good transfer notes for this product found"
            );

        // get details
        var finishedGoodsTransferNoteResult = await GetApprovedProductDetails(productId);
        if (finishedGoodsTransferNoteResult.IsFailure)
            return finishedGoodsTransferNoteResult.Errors;

        var grouped = products;

        var dto = new ApprovedProductDetailDto
        {
            Product = mapper.Map<ProductListDto>(products[0].BatchManufacturingRecord.ProductionScheduleProduct.Product),
            TotalQuantity = grouped.Sum(p => p.QuantityReceived),
            TotalRemainingQuantity = grouped.Sum(p => p.AvailableQuantity),
            QuantityPerPack = grouped.Select(FinishedGoodsUnits.UnitsPerPack).Distinct().Count() == 1 ? FinishedGoodsUnits.UnitsPerPack(grouped[0]) ?? 0 : 0,
            TotalLoose = grouped.Sum(p => p.Loose),
            FinishedGoodsTransferNotes = finishedGoodsTransferNoteResult.Value.ToList(),
        };

        return dto;
    }

    public async Task<Result<IEnumerable<FinishedGoodsTransferNoteDto>>> GetApprovedProductDetails(
        Guid productId
    )
    {
        var finishedGoods = await context
            .FinishedGoodsTransferNotes.IgnoreQueryFilters().IgnoreAutoIncludes()
            .AsSplitQuery()
            .Include(tn => tn.BatchManufacturingRecord)
                .ThenInclude(b => b.ProductionScheduleProduct)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.PackingLists)
                    .ThenInclude(l => l.Uom)
            .Include(tn => tn.ProductPacking)
                .ThenInclude(p => p.BasePackingUoM)
            .Where(p =>
                p.BatchManufacturingRecord.ProductionScheduleProduct.ProductId == productId
                && p.IsApproved && p.DeletedAt == null && p.BatchManufacturingRecord.DeletedAt == null
            )
            .ToListAsync();

        return mapper.Map<List<FinishedGoodsTransferNoteDto>>(finishedGoods);
    }

    /*public async Task<Result> AllocateProduct(AllocateProductionOrder request)
    {
        var productionOrder =  await context.ProductionOrders
            .AsSplitQuery()
            .Include(p => p.Products)
            .FirstOrDefaultAsync(f => f.Id == request.ProductionOrderId);
        if (productionOrder == null) return Error.NotFound("ProductionOrder.NotFound", "Production order not found");

        foreach (var product in request.Products)
        {
            var allocationProduct = productionOrder.Products.FirstOrDefault(p  => p.ProductId == product.ProductId);
            if (allocationProduct == null) return
                Error.NotFound("ProductionOrder.ProductNotFound",
                    $"Product {product.ProductId} not found in this production order");

            if (allocationProduct.RemainingQuantity == 0)
                return
                    Error.Validation("ProductionOrder.Product",
                        $"Product {product.ProductId} has already been allocated completely.");

            if (allocationProduct.Fulfilled)
                return Error.Validation("ProductionOrder.Product",
                    "Product has already been marked as fulfilled.");

            if (product.FulfilledQuantites.Sum(q => q.Quantity) > allocationProduct.RemainingQuantity)
            {
                return Error.Validation("ProductionOrder.Product",
                    $"Allocation quantity {product.FulfilledQuantites.Sum(q => q.Quantity)} is more than what is left to be fulfilled {allocationProduct.RemainingQuantity}");
            }

            foreach (var quantityToFulfill in product.FulfilledQuantites)
            {
                var finishedGoodsTransferNote = await context.FinishedGoodsTransferNotes
                    .FirstOrDefaultAsync(f => f.Id == quantityToFulfill.FinishedGoodsTransferNoteId);
                if(finishedGoodsTransferNote is null)
                    return Error.NotFound("ProductionOrder.FinishedGoodsTransferNoteNotFound",
                        "Finished goods transfer note not found.");
                if(finishedGoodsTransferNote.RemainingQuantity == 0)
                    return Error.Validation("ProductionOrder.FinishedGoodsTransferNoteValidation",
                        $"The finished good transfer note {quantityToFulfill.FinishedGoodsTransferNoteId} does not have any remaining quantity.");
                
                var existingAllocationProductForNote = allocationProduct
                    .FulfilledQuantities
                    .FirstOrDefault(p => p.FinishedGoodsTransferNoteId == quantityToFulfill.FinishedGoodsTransferNoteId);

                if (existingAllocationProductForNote is not null)
                {
                    productionOrder.Products.First(p => p.ProductId == product.ProductId)
                            .FulfilledQuantities
                            .First(q => q.FinishedGoodsTransferNoteId ==
                                        quantityToFulfill.FinishedGoodsTransferNoteId).Quantity +=
                        quantityToFulfill.Quantity;
                    context.ProductionOrders.Update(productionOrder);
                    continue;
                }

                productionOrder.Products.First(p => p.ProductId == product.ProductId)
                    .FulfilledQuantities.Add(new ProductionOrderProductQuantity
                    {
                        Quantity = quantityToFulfill.Quantity,
                        FinishedGoodsTransferNoteId = quantityToFulfill.FinishedGoodsTransferNoteId
                    });
                context.ProductionOrders.Update(productionOrder);
                
                finishedGoodsTransferNote.AllocatedQuantity += quantityToFulfill.Quantity;
                context.FinishedGoodsTransferNotes.Update(finishedGoodsTransferNote);
            }
        }
        await context.SaveChangesAsync();
        
        var updatedProductionOrder = await context.ProductionOrders
            .AsSplitQuery()
            .Include(p => p.Products)
            .FirstAsync(f => f.Id == request.ProductionOrderId);

        foreach (var product in request.Products)
        {
            var updatedAllocationProduct = updatedProductionOrder.Products.First(p  => p.ProductId == product.ProductId);
            if (updatedAllocationProduct.RemainingQuantity == 0)
            {
                updatedProductionOrder.Products.First(p => p.ProductId == product.ProductId).Fulfilled = true;
                context.ProductionOrders.Update(updatedProductionOrder);
            }
        }
        await context.SaveChangesAsync();
        return Result.Success();
    }*/

    public async Task<
        Result<Paginateable<IEnumerable<BatchManufacturingRecordDto>>>
    > GetBatchManufacturingRecords(
        int page,
        int pageSize,
        string searchQuery = null,
        ProductionStatus? status = null
    )
    {
        var query = context
            .BatchManufacturingRecords.AsSplitQuery()
            .Include(b => b.CreatedBy)
            .Include(p => p.ProductionActivityStep)
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(p => p.Product)
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(p => p.ProductionSchedule)
            .Where(p => !p.ProductionActivityStep.CompletedAt.HasValue)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(
                searchQuery,
                p => p.BatchNumber,
                p => p.ProductionScheduleProduct.Product.Name
            );
        }

        if (status.HasValue)
        {
            query = query.Where(b => b.ProductionActivityStep.Status == status);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<BatchManufacturingRecordDto>
        );
    }

    public async Task<Result<BatchManufacturingRecordDto>> GetBatchManufacturingRecord(Guid id)
    {
        return mapper.Map<BatchManufacturingRecordDto>(
            await context
                .BatchManufacturingRecords.AsSplitQuery()
                .IgnoreQueryFilters()
                .Include(b => b.CreatedBy)
                .Include(p => p.ProductionActivityStep)
                .Include(p => p.ProductionScheduleProduct)
                    .ThenInclude(p => p.Product)
                .Include(p => p.ProductionScheduleProduct)
                    .ThenInclude(p => p.ProductPacking)
                        .ThenInclude(p => p.BasePackingUoM)
                .Include(p => p.ProductionScheduleProduct)
                    .ThenInclude(p => p.ProductPacking)
                        .ThenInclude(p => p.PackingLists)
                            .ThenInclude(l => l.Uom)
                .FirstOrDefaultAsync(b => b.Id == id)
        );
    }

    public async Task<Result> UpdateBatchManufacturingRecord(
        UpdateBatchManufacturingRecord request,
        Guid id
    )
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => UpdateBatchManufacturingRecord(request, id));
        var batchRecord = await context
            .BatchManufacturingRecords.Include(batchManufacturingRecord =>
                batchManufacturingRecord.ProductionActivityStep
            )
            .FirstOrDefaultAsync(p => p.Id == id);
        if (batchRecord is null)
        {
            return ProductErrors.NotFound(id);
        }

        var number = await BmrBatchNumberRules.ValidateForIssue(context, request.BatchNumber, batchRecord.ProductionScheduleProductId, id);
        if (batchRecord.IssuedDate.HasValue)
            return Error.Conflict("Bmr.AlreadyIssued", "Use Issued BMR records for batch-number corrections or an approved date revision.");
        if (number.IsFailure) return number;
        request.BatchNumber = request.BatchNumber.Trim();
        mapper.Map(request, batchRecord);
        batchRecord.ProductionActivityStep.Status = ProductionStatus.InProgress;
        batchRecord.ProductionActivityStep.StartedAt = DateTime.UtcNow;
        context.BatchManufacturingRecords.Update(batchRecord);

        var batchPackingRecord = await context
            .BatchPackagingRecords.AsSplitQuery()
            .Include(batchPackagingRecord => batchPackagingRecord.ProductionActivityStep)
            .FirstOrDefaultAsync(p =>
                p.ProductionActivityStepId == batchRecord.ProductionActivityStepId
            );
        if (batchPackingRecord is not null)
        {
            mapper.Map(request, batchPackingRecord);
            batchPackingRecord.ProductionActivityStep.Status = ProductionStatus.InProgress;
            batchPackingRecord.ProductionActivityStep.StartedAt = DateTime.UtcNow;
            context.BatchPackagingRecords.Update(batchPackingRecord);
        }

        var scheduleBatch = await context.ProductionScheduleProducts.FirstOrDefaultAsync(batch => batch.Id == batchRecord.ProductionScheduleProductId);
        if (scheduleBatch is not null) scheduleBatch.BatchNumber = request.BatchNumber;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> IssueBatchManufacturingRecord(Guid id, Guid userId)
        => await GuardDraftWrite(() => IssueBatchManufacturingRecordCore(id, userId));

    private static Error BmrRetired() =>
        Error.Conflict("Bmr.Retired", "This BMR has been retired and cannot be issued.");

    private async Task<Result> IssueBatchManufacturingRecordCore(Guid id, Guid userId)
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => IssueBatchManufacturingRecord(id, userId));
        var batchRecord = await context
            .BatchManufacturingRecords
            .Include(batchManufacturingRecord => batchManufacturingRecord.ProductionActivityStep)
            .FirstOrDefaultAsync(p => p.Id == id);
        if (batchRecord is null)
        {
            // The soft-delete filter hides retired BMRs; report them as retired, not missing.
            var retired = await context.BatchManufacturingRecords.IgnoreQueryFilters()
                .AnyAsync(p => p.Id == id && p.DeletedAt.HasValue);
            return retired ? BmrRetired() : ProductErrors.NotFound(id);
        }

        if (batchRecord.DeletedAt.HasValue)
            return BmrRetired();
        if (batchRecord.IssuedDate.HasValue)
            return Error.Conflict("Bmr.AlreadyIssued", "This BMR has already been issued.");
        var number = await BmrBatchNumberRules.ValidateForIssue(context, batchRecord.BatchNumber, batchRecord.ProductionScheduleProductId, id);
        if (number.IsFailure) return number;
        batchRecord.ProductionActivityStep.Status = ProductionStatus.Completed;
        batchRecord.ProductionActivityStep.CompletedAt = DateTime.UtcNow;
        batchRecord.IssuedById = userId;
        batchRecord.IssuedDate = DateTime.UtcNow;
        context.BatchManufacturingRecords.Update(batchRecord);
        await context.ProductionActivityLogs.AddAsync(
            new ProductionActivityLog
            {
                ProductionActivityId = batchRecord.ProductionActivityStep.ProductionActivityId,
                UserId = userId,
                Message = "Issued batch manufacturing record",
                Timestamp = DateTime.UtcNow,
            }
        );

        var batchPackingRecord = await context
            .BatchPackagingRecords.AsSplitQuery()
            .Include(batchPackagingRecord => batchPackagingRecord.ProductionActivityStep)
            .FirstOrDefaultAsync(p =>
                p.ProductionActivityStepId == batchRecord.ProductionActivityStepId
            );
        if (batchPackingRecord is not null)
        {
            batchPackingRecord.IssuedDate = DateTime.UtcNow;
            context.BatchPackagingRecords.Update(batchPackingRecord);

            await context.ProductionActivityLogs.AddAsync(
                new ProductionActivityLog
                {
                    ProductionActivityId = batchRecord.ProductionActivityStep.ProductionActivityId,
                    UserId = userId,
                    Message = "Issued batch packing record",
                    Timestamp = DateTime.UtcNow,
                }
            );
        }

        await context.SaveChangesAsync();
        backgroundWorkerService.EnqueueNotification(
            "Batch manufacturing issued",
            NotificationType.BmrBprApproved, relatedEntityType: nameof(BatchManufacturingRecord), relatedEntityId: batchRecord.Id, relatedEntityCode: batchRecord.BatchNumber, relatedEntityStatus: batchRecord.Status.ToString()
        );
        await stepEventPublisher.PublishStatusChanged(
            batchRecord.ProductionActivityStepId,
            ProductionStatus.Completed,
            userId
        );

        return Result.Success();
    }

    public async Task<Result<Guid>> CreateBatchPackagingRecord(CreateBatchPackagingRecord request)
    {
        var batchRecord = mapper.Map<BatchPackagingRecord>(request);
        await context.BatchPackagingRecords.AddAsync(batchRecord);
        await context.SaveChangesAsync();
        return batchRecord.Id;
    }

    public async Task<
        Result<Paginateable<IEnumerable<BatchPackagingRecordDto>>>
    > GetBatchPackagingRecords(
        int page,
        int pageSize,
        string searchQuery = null,
        ProductionStatus? status = null
    )
    {
        var query = context
            .BatchPackagingRecords.AsSplitQuery()
            .Include(b => b.CreatedBy)
            .Include(p => p.ProductionActivityStep)
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(p => p.Product)
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(p => p.ProductionSchedule)
            .Include(p => p.ProductPacking)
                .ThenInclude(pp => pp.PackingLists)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(
                searchQuery,
                p => p.BatchNumber,
                p => p.ProductionScheduleProduct.Product.Name
            );
        }

        if (status.HasValue)
        {
            query = query.Where(b => b.ProductionActivityStep.Status == status);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<BatchPackagingRecordDto>
        );
    }

    public async Task<Result<BatchPackagingRecordDto>> GetBatchPackagingRecord(Guid id)
    {
        return mapper.Map<BatchPackagingRecordDto>(
            await context
                .BatchPackagingRecords.AsSplitQuery()
                .Include(b => b.CreatedBy)
                .Include(p => p.ProductionActivityStep)
                .Include(p => p.ProductionScheduleProduct)
                    .ThenInclude(p => p.Product)
                .Include(p => p.ProductionScheduleProduct)
                    .ThenInclude(p => p.ProductionSchedule)
                .Include(p => p.ProductPacking)
                    .ThenInclude(p => p.PackingLists.OrderBy(pp => pp.Order))
                .FirstOrDefaultAsync(b => b.Id == id)
        );
    }

    public async Task<Result> UpdateBatchPackagingRecord(
        UpdateBatchPackagingRecord request,
        Guid id
    )
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => UpdateBatchPackagingRecord(request, id));
        var batchRecord = await context
            .BatchPackagingRecords.Include(batchPackagingRecord =>
                batchPackagingRecord.ProductionActivityStep
            )
            .FirstOrDefaultAsync(p => p.Id == id);
        if (batchRecord is null)
        {
            return ProductErrors.NotFound(id);
        }

        if (batchRecord.IssuedDate.HasValue || await context.BatchManufacturingRecords.IgnoreQueryFilters().IgnoreAutoIncludes()
            .AnyAsync(record => record.ProductionScheduleProductId == batchRecord.ProductionScheduleProductId && record.IssuedDate.HasValue))
            return Error.Conflict("Bmr.AlreadyIssued", "Use Issued BMR records for batch-number corrections or an approved date revision.");
        mapper.Map(request, batchRecord);
        batchRecord.ProductionActivityStep.Status = ProductionStatus.InProgress;
        context.BatchPackagingRecords.Update(batchRecord);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> IssueBatchPackagingRecord(Guid id, Guid userId)
        => await GuardDraftWrite(() => IssueBatchPackagingRecordCore(id, userId));

    private async Task<Result> IssueBatchPackagingRecordCore(Guid id, Guid userId)
    {
        var batchRecord = await context
            .BatchPackagingRecords.AsSplitQuery()
            .Include(batchManufacturingRecord => batchManufacturingRecord.ProductionActivityStep)
            .FirstOrDefaultAsync(p => p.Id == id);
        if (batchRecord is null)
        {
            return ProductErrors.NotFound(id);
        }

        batchRecord.ProductionActivityStep.Status = ProductionStatus.Completed;
        batchRecord.IssuedById = userId;
        context.BatchPackagingRecords.Update(batchRecord);
        await context.ProductionActivityLogs.AddAsync(
            new ProductionActivityLog
            {
                ProductionActivityId = batchRecord.ProductionActivityStep.ProductionActivityId,
                UserId = userId,
                Message = "Issued batch packaging record",
                Timestamp = DateTime.UtcNow,
            }
        );
        await context.SaveChangesAsync();

        backgroundWorkerService.EnqueueNotification(
            "Batch packaging issued",
            NotificationType.BmrBprApproved, relatedEntityType: nameof(BatchPackagingRecord), relatedEntityId: batchRecord.Id, relatedEntityCode: batchRecord.BatchNumber
        );
        await stepEventPublisher.PublishStatusChanged(
            batchRecord.ProductionActivityStepId,
            ProductionStatus.Completed,
            userId
        );

        return Result.Success();
    }

    public async Task FreezeMaterialInProduction(Guid productionScheduleProductId, IReadOnlyDictionary<Guid, Guid> materialChoices = null)
    {
        await using var transaction = await ProductionMaterialTransaction.Begin(context);
        var initialized = await ProductionMaterialRepairs.Initialize(context, productionScheduleProductId, materialChoices);
        if (initialized.IsFailure) throw new ProductionStartRefused(initialized.Error);
        await transaction.CommitAsync();
    }

    private async Task<Result> GuardDraftWrite(Func<Task<Result>> write)
    {
        try { return await write(); }
        catch (DbUpdateConcurrencyException)
        {
            context.ChangeTracker.Clear();
            return Error.Conflict("ProductionActivity.DraftChanged", "The production run or draft changed. Reload the batch before continuing.");
        }
        catch (DbUpdateException error) when (error.InnerException is Npgsql.PostgresException { SqlState: "23514" })
        {
            context.ChangeTracker.Clear();
            return Error.Conflict("ProductionActivity.DraftChanged", "The production run was unstarted. Reload the batch before continuing.");
        }
    }

    public async Task<Result<Guid>> CreateStockTransfer(
        CreateStockTransferRequest request,
        Guid userId
    )
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => CreateStockTransfer(request, userId));
        if (request.UoMId is not Guid unitId || !await context.UnitOfMeasures.AnyAsync(unit => unit.Id == unitId))
            return Error.Validation("StockTransfer.Unit", "Choose an active unit of measure for the transfer.");
        var batch = request.ProductionActivityStepId.HasValue
            ? await context.ProductionActivitySteps.IgnoreQueryFilters().AsNoTracking().Where(item => item.Id == request.ProductionActivityStepId)
                .Select(item => new { BatchId = item.ProductionActivity.ProductionScheduleProductId,
                    DepartmentId = item.ProductionActivity.ProductionScheduleProduct.Product.DepartmentId }).SingleOrDefaultAsync()
            : null;
        if (request.ProductionActivityStepId.HasValue && batch is null)
            return Error.Validation("StockTransfer.Step", "The production step was not found.");
        if (batch is not null)
        {
            var consistent = await ProductionMaterialRequisitionRules.ValidateProcurement(context, batch.BatchId,
                [new DOMAIN.Entities.Requisitions.Request.CreateRequisitionItemRequest
                    { MaterialId = request.MaterialId, UomId = request.UoMId, Quantity = request.RequiredQuantity }]);
            if (consistent.IsFailure) return consistent.Error;
        }
        var stockTransfer = mapper.Map<StockTransfer>(request);
        if (batch is not null) stockTransfer.ProductionScheduleProductId = batch.BatchId;
        if (stockTransfer.Sources.Count == 0)
            return Error.Validation(
                "StockTransfer.Validation",
                "Stock transfer sources cannot be empty"
            );

        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        if (!user.DepartmentId.HasValue)
            return Error.NotFound("User.Department", "User is not associated with any department");

        if (batch is not null && batch.DepartmentId != user.DepartmentId)
            return Error.Forbidden("StockTransfer.Department", "The selected production step must belong to the receiving department.");

        foreach (var source in stockTransfer.Sources)
        {
            source.ToDepartmentId = user.DepartmentId.Value;
        }

        // Each supplier must hold the quantity in its own unit: the request is converted with the material's
        // verified density and checked against the supplier's free stock, the same stock an issue will pick.
        var kind = await context.Materials.IgnoreQueryFilters().Where(m => m.Id == request.MaterialId && m.DeletedAt == null)
            .Select(m => (MaterialKind?)m.Kind).SingleOrDefaultAsync();
        if (kind is null) return Error.Validation("StockTransfer.Material", "The material was not found.");
        foreach (var source in stockTransfer.Sources)
        {
            if (source.FromDepartmentId == user.DepartmentId.Value)
                return Error.Validation("StockTransfer.Supplier", "A department cannot ask its own store for a transfer.");
            if (source.Quantity <= 0)
                return Error.Validation("StockTransfer.Quantity", "Each supplying department needs a quantity above zero.");
            var covered = await StockTransferSupplyUnits.Covers(context, request.MaterialId, kind.Value, source.FromDepartmentId, source.Quantity, unitId);
            if (covered.IsFailure) return covered.Error;
        }

        await context.StockTransfers.AddAsync(stockTransfer);
        foreach (var source in stockTransfer.Sources)
            if (await DirectApprovals.Automatic(context, DirectApprovalTypes.Transfer, source.Id, userId))
                (source.Status, source.ApprovedAt) = (StockTransferStatus.Approved, DateTime.UtcNow);
        await context.SaveChangesAsync();
        return Result.Success(stockTransfer.Id);
    }

    // Get Stock Transfers
    public async Task<Result<IEnumerable<StockTransferDto>>> GetStockTransfers(
        Guid? fromDepartmentId = null,
        Guid? toDepartmentId = null,
        Guid? materialId = null
    )
    {
        var query = context
            .StockTransfers.AsSplitQuery()
            .Include(s => s.UoM)
            .Include(st => st.Sources)
                .ThenInclude(s => s.FromDepartment)
            .Include(st => st.Material)
            .AsQueryable();

        if (fromDepartmentId.HasValue)
        {
            query = query.Where(st =>
                st.Sources.Any(s => s.FromDepartmentId == fromDepartmentId.Value)
            );
        }

        if (toDepartmentId.HasValue)
        {
            query = query.Where(st =>
                st.Sources.Any(s => s.FromDepartmentId == toDepartmentId.Value)
            );
        }

        if (materialId.HasValue)
        {
            query = query.Where(st => st.MaterialId == materialId.Value);
        }

        var transfers = await query.ToListAsync();
        return mapper.Map<List<StockTransferDto>>(transfers);
    }

    public async Task<
        Result<Paginateable<IEnumerable<StockTransferDto>>>
    > GetStockTransfersForUserDepartment(
        Guid userId,
        int page,
        int pageSize,
        string searchQuery = null,
        StockTransferStatus? status = null
    )
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        var query = context
            .StockTransfers.IgnoreQueryFilters()
            .Include(st => st.Sources)
                .ThenInclude(s => s.FromDepartment)
            .Include(st => st.Sources)
                .ThenInclude(s => s.ToDepartment)
            .Include(st => st.Material)
            .Where(st => st.Sources.Any(s => s.ToDepartmentId == user.DepartmentId))
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(q => q.Sources.Any(so => so.Status == status));
        }

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, q => q.Code);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<StockTransferDto>
        );
    }

    public async Task<Result<DepartmentStockTransferDto>> GetStockTransferSource(
        Guid stockTransferId
    )
    {
        // Split, as the list reads are: both departments auto-include their warehouses, locations, racks and shelves,
        // and the material its lots with their events and holds. Joined in one query those multiply into a result
        // the client's database could not return before the command timed out (500 on opening a transfer).
        var transfer = mapper.Map<DepartmentStockTransferDto>(
            await context
                .StockTransferSources.AsSplitQuery().Include(s => s.FromDepartment)
                .Include(s => s.ToDepartment)
                .Include(st => st.StockTransfer)
                    .ThenInclude(st => st.Material)
                .Include(st => st.StockTransfer)
                    .ThenInclude(st => st.UoM)
                .Include(st => st.RejectedBy)
                .FirstOrDefaultAsync(s => s.Id == stockTransferId)
        );
        await StockTransferSupplyUnits.Apply(context, [transfer]);
        return transfer;
    }

    public async Task<
        Result<Paginateable<IEnumerable<DepartmentStockTransferDto>>>
    > GetIncomingStockTransferRequestForUserDepartment(
        Guid userId,
        int page,
        int pageSize,
        string searchQuery = null,
        StockTransferStatus? status = null,
        Guid? toDepartmentId = null
    )
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        var query = context
            .StockTransferSources.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(s => s.FromDepartment)
            .Include(s => s.ToDepartment)
            .Include(st => st.StockTransfer)
                .ThenInclude(st => st.Material)
            .Include(st => st.StockTransfer)
                .ThenInclude(st => st.UoM)
            .Include(st => st.RejectedBy)
            .Where(st => st.FromDepartmentId == user.DepartmentId)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(q => q.Status == status);
        }

        if (toDepartmentId.HasValue)
        {
            query = query.Where(q => q.ToDepartmentId == toDepartmentId);
        }

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, q => q.StockTransfer.Code);
        }

        var result = await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<DepartmentStockTransferDto>
        );
        result.Data = (result.Data ?? []).ToList();
        await StockTransferSupplyUnits.Apply(context, result.Data);
        return result;
    }

    public async Task<
        Result<Paginateable<IEnumerable<DepartmentStockTransferDto>>>
    > GetOutgoingStockTransferRequestForUserDepartment(
        Guid userId,
        int page,
        int pageSize,
        string searchQuery = null,
        StockTransferStatus? status = null,
        Guid? fromDepartmentId = null
    )
    {
        var user = await context.Users.FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        var query = context
            .StockTransferSources.IgnoreQueryFilters()
            .AsSplitQuery()
            .Include(s => s.FromDepartment)
            .Include(s => s.ToDepartment)
            .Include(st => st.StockTransfer)
                .ThenInclude(st => st.Material)
            .Include(st => st.StockTransfer)
                .ThenInclude(st => st.UoM)
            .Include(st => st.RejectedBy)
            .Where(st => st.ToDepartmentId == user.DepartmentId)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(q => q.Status == status);
        }

        if (fromDepartmentId.HasValue)
        {
            query = query.Where(q => q.FromDepartmentId == fromDepartmentId);
        }

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, q => q.StockTransfer.Code);
        }

        var result = await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<DepartmentStockTransferDto>
        );
        result.Data = (result.Data ?? []).ToList();
        await StockTransferSupplyUnits.Apply(context, result.Data);
        return result;
    }

    public Task<Result> ApproveStockTransfer(Guid id, Guid userId) =>
        DecideStockTransfer(id, userId, StockTransferStatus.Approved);

    public Task<Result> RejectStockTransfer(Guid id, Guid userId, string reason) =>
        DecideStockTransfer(id, userId, StockTransferStatus.Rejected, reason);

    private async Task<Result> DecideStockTransfer(Guid id, Guid userId, StockTransferStatus decision, string reason = null)
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => DecideStockTransfer(id, userId, decision, reason));

        var rejecting = decision == StockTransferStatus.Rejected;
        reason = reason?.Trim();
        if (rejecting && (string.IsNullOrEmpty(reason) || reason.Length > 1000))
            return Error.Validation("StockTransfer.Reason", "Say why the transfer cannot be supplied (1–1000 characters).");
        var source = await context.StockTransferSources.FirstOrDefaultAsync(row => row.Id == id);
        if (source is null) return Error.NotFound("StockTransfer.NotFound", "Stock transfer not found");
        if (!await IsStockTransferSupplier(source, userId)
            && !(source.Status == StockTransferStatus.InProgress
                && await DirectApprovals.SharedStage(context, DirectApprovalTypes.Transfer, id, userId)))
            return Error.Forbidden("StockTransfer.Department", "Only the supplying department can decide this transfer.");
        // The supplying store may still refuse an approved transfer it cannot fill, up to the moment stock is issued.
        var open = source.Status == StockTransferStatus.InProgress || rejecting && source.Status == StockTransferStatus.Approved;
        if (!open || source.IssuedAt.HasValue)
            return Error.Conflict("StockTransfer.Status", rejecting ? "This transfer has already been issued or decided." : "This transfer is no longer awaiting a decision.");

        var key = decision == StockTransferStatus.Approved
            ? PermissionKeys.CanApproveIncomingStockTransferRequest : PermissionKeys.CanRejectIncomingStockTransferRequest;
        var grants = await CurrentPermissionSet.Load(context, userId);
        if (!grants.Contains(key))
            return Error.Forbidden("StockTransfer.Permission", "You do not have permission to make this transfer decision.");
        if (await TransferIssueRecords(source).AnyAsync())
            return StockTransferIssueRecorded();

        // Refusing a transfer that was already approved is the store saying it cannot fill it, not a decision in the workflow.
        if (source.Status == StockTransferStatus.InProgress)
        {
            var decided = await DirectApprovals.Decide(context, DirectApprovalTypes.Transfer, id, userId,
                rejecting ? ApprovalStatus.Rejected : ApprovalStatus.Approved, reason);
            if (decided.IsFailure) return decided.Error;
            if (!decided.Value)
            {
                await context.SaveChangesAsync();
                return Result.Success();
            }
        }
        else
        {
            var transfer = await context.StockTransfers.Where(row => row.Id == source.StockTransferId)
                .Select(row => new { row.Code, row.CreatedById }).FirstAsync();
            ApprovalDecision.TellRequester(context, DirectApprovalTypes.Transfer, id, $"Stock transfer {transfer.Code}", [transfer.CreatedById], userId, reason);
        }

        if (decision == StockTransferStatus.Approved)
        {
            source.ApprovedAt = DateTime.UtcNow;
            source.ApprovedById = userId;
        }
        if (rejecting)
        {
            source.RejectionReason = reason;
            source.RejectedAt = DateTime.UtcNow;
            source.RejectedById = userId;
        }
        source.Status = decision;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<List<BatchToSupply>>> BatchesToSupplyForStockTransfer(Guid stockTransferId)
    {
        var source = await context.StockTransferSources.AsNoTracking().AsSplitQuery()
            .Include(row => row.StockTransfer).ThenInclude(transfer => transfer.Material)
            .FirstOrDefaultAsync(row => row.Id == stockTransferId);
        if (source is null) return Error.NotFound("StockTransfer.NotFound", "Stock transfer not found");
        if (source.Status == StockTransferStatus.Issued || source.IssuedAt.HasValue)
            return await IssuedStockTransferBatches(source);
        if (source.Status == StockTransferStatus.Rejected) return new List<BatchToSupply>();
        if (await TransferIssueRecords(source).AnyAsync())
            return StockTransferIssueRecorded();

        var transfer = source.StockTransfer;
        if (transfer.UoMId is not Guid unitId)
            return Error.Validation("StockTransfer.Unit", "This transfer has no saved unit. Raise a replacement request with the intended unit.");
        var warehouse = await FindTransferWarehouse(source.FromDepartmentId, transfer.Material.Kind);
        if (warehouse is null) return UserErrors.WarehouseNotFound(transfer.Material.Kind);

        var available = await StockTransferPicking.Load(context, transfer.MaterialId, warehouse.Id, unitId);
        var picks = StockTransferPicking.Pick(available, source.Quantity);
        if (source.Quantity - picks.Sum(pick => pick.Quantity) > 0)
        {
            var requestUnit = await context.UnitOfMeasures.AsNoTracking().Where(unit => unit.Id == unitId).Select(unit => unit.Symbol).SingleOrDefaultAsync();
            var supplierUnit = await StockTransferSupplyUnits.SupplierUnit(context, transfer.MaterialId, source.FromDepartmentId);
            return Error.Failure("StockTransfer.InsufficientStock", StockTransferSupplyUnits.Shortfall(source.Quantity, requestUnit,
                available.Sum(entry => entry.Quantity), supplierUnit, await MaterialDensity.Load(context, transfer.MaterialId)));
        }

        return picks.Select(pick => new BatchToSupply
        {
            Batch = mapper.Map<MaterialBatchListDto>(pick.Shelf.MaterialBatch),
            QuantityToTake = pick.Quantity,
            SourceQuantityToTake = pick.PhysicalQuantity,
            WarehouseLocationShelfId = pick.Shelf.WarehouseLocationShelfId,
            WarehouseLocationShelf = mapper.Map<MaterialWarehouseLocationShelfDto>(pick.Shelf.WarehouseLocationShelf)
        }).ToList();
    }

    private async Task<List<BatchToSupply>> IssuedStockTransferBatches(StockTransferSource source)
    {
        var holdings = TransferIssueRecords(source);
        var holdingId = await holdings.Where(row => row.StockTransferSourceId == source.Id)
            .Select(row => (Guid?)row.Id).SingleOrDefaultAsync();
        if (!holdingId.HasValue)
        {
            // Older issue records only identify the parent transfer and warehouse pair.
            var matchingSources = await context.StockTransferSources.IgnoreQueryFilters().CountAsync(row =>
                row.StockTransferId == source.StockTransferId && row.FromDepartmentId == source.FromDepartmentId
                && row.ToDepartmentId == source.ToDepartmentId);
            if (matchingSources != 1) return [];

            var candidates = await holdings.Where(row => row.StockTransferSourceId == null)
                .Select(row => row.Id).Take(2).ToListAsync();
            if (candidates.Count != 1) return [];
            holdingId = candidates[0];
        }

        var batches = await context.HoldingMaterialTransferBatches.IgnoreQueryFilters().IgnoreAutoIncludes().AsNoTracking()
            .Where(row => row.HoldingMaterialTransferId == holdingId)
            .Include(row => row.MaterialBatch).ThenInclude(batch => batch.UoM)
            .OrderBy(row => row.MaterialBatch.BatchNumber).ThenBy(row => row.Id).ToListAsync();
        return batches.Select(row => new BatchToSupply
        {
            Batch = mapper.Map<MaterialBatchListDto>(row.MaterialBatch),
            QuantityToTake = row.TransferQuantity ?? row.Quantity,
            SourceQuantityToTake = row.Quantity
        }).ToList();
    }

    public async Task<Result> IssueStockTransfer(Guid id, List<BatchTransferRequest> batches, Guid userId)
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => IssueStockTransfer(id, batches, userId));

        var source = await context.StockTransferSources.AsSplitQuery()
            .Include(row => row.StockTransfer).ThenInclude(transfer => transfer.Material)
            .FirstOrDefaultAsync(row => row.Id == id);
        if (source is null) return Error.NotFound("StockTransfer.NotFound", "Stock transfer not found");

        if (!await IsStockTransferSupplier(source, userId))
            return Error.Forbidden("StockTransfer.Department", "Only the supplying department can issue this transfer.");
        if (source.Status != StockTransferStatus.Approved || source.IssuedAt.HasValue)
            return Error.Conflict("StockTransfer.Status", "This transfer must be approved and awaiting issue.");

        var transfer = source.StockTransfer;
        var kind = transfer.Material.Kind;
        var issueKey = kind == MaterialKind.Raw
            ? PermissionKeys.CanIssueRawMaterialStockTransfers : PermissionKeys.CanIssuePackagingMaterialStockTransfers;
        var grants = await CurrentPermissionSet.Load(context, userId);
        if (!grants.Contains(issueKey))
            return Error.Forbidden("StockTransfer.Permission", "You do not have permission to issue this material transfer.");

        if (await TransferIssueRecords(source).AnyAsync())
            return StockTransferIssueRecorded();
        if (transfer.UoMId is not Guid unitId)
            return Error.Validation("StockTransfer.Unit", "This transfer has no saved unit. Raise a replacement request with the intended unit.");
        if (source.Quantity <= 0 || batches.Count == 0 || batches.Any(row => row.BatchId == Guid.Empty || row.Quantity <= 0)
            || batches.Sum(row => row.Quantity) != source.Quantity)
            return Error.Validation("StockTransfer.Quantity", "The selected batches must cover exactly the approved transfer quantity.");

        var fromWarehouse = await FindTransferWarehouse(source.FromDepartmentId, kind);
        var toWarehouse = await FindTransferWarehouse(source.ToDepartmentId, kind);
        if (fromWarehouse is null || toWarehouse is null) return UserErrors.WarehouseNotFound(kind);

        var available = await StockTransferPicking.Load(context, transfer.MaterialId, fromWarehouse.Id, unitId);
        var availableByBatch = available.ToLookup(entry => entry.Shelf.MaterialBatchId);
        var picks = new List<StockTransferPicking.AvailableShelf>();
        foreach (var batch in batches.GroupBy(row => row.BatchId))
        {
            var quantity = batch.Sum(row => row.Quantity);
            var selected = StockTransferPicking.Pick(availableByBatch[batch.Key], quantity);
            if (selected.Sum(pick => pick.Quantity) != quantity)
                return Error.Conflict("StockTransfer.StockChanged",
                    "The selected batches no longer cover the transfer with available stock. Reload the transfer to pick current batches.");
            picks.AddRange(selected);
        }

        var destinationLink = await context.MaterialDepartments.IgnoreQueryFilters().Include(link => link.UoM)
            .Where(link => link.MaterialId == transfer.MaterialId && link.DepartmentId == source.ToDepartmentId && link.DeletedAt == null)
            .ToListAsync();
        var destinationUnit = destinationLink.Count == 1 ? destinationLink[0].UoM : null;
        var requestUnit = await context.UnitOfMeasures.SingleOrDefaultAsync(unit => unit.Id == unitId && unit.DeletedAt == null);
        // Older same-unit transfers may predate a department link. Cross-unit receipts require one.
        destinationUnit ??= requestUnit;
        if (destinationUnit is null || destinationUnit.DeletedAt.HasValue || requestUnit is null || destinationLink.Count > 1)
            return Error.Validation("StockTransfer.DestinationUnit", "Choose one active receiving unit on the material's department link.");
        if (picks.GroupBy(pick => pick.Shelf.MaterialBatch).Any(group => group.Key.QuantityAssigned < group.Sum(pick => pick.PhysicalQuantity)))
            return Error.Conflict("StockTransfer.Balance", "The recorded batch balance does not cover this issue. Reconcile stock first.");
        var density = await MaterialDensity.Load(context, transfer.MaterialId);
        if (MaterialDensity.Convert(1, requestUnit.Symbol, destinationUnit.Symbol, density) is null)
            return Error.Validation("StockTransfer.Density", "Set a verified material density before transferring between mass and volume units.");
        var issuedAt = DateTime.UtcNow;
        var ledger = await StockTransferLedger.Prepare(context, picks.GroupBy(pick => pick.Shelf.MaterialBatch)
            .Select(group => new StockTransferLedger.Posting(group.Key, fromWarehouse.Id, 0,
                group.Sum(pick => pick.PhysicalQuantity), $"Stock transfer {transfer.Code}: issued to {toWarehouse.Name}", userId, issuedAt, density)));
        if (ledger.IsFailure) return ledger.Error;
        grants = await CurrentPermissionSet.Load(context, userId);
        if (!grants.Contains(issueKey)) return Error.Forbidden("StockTransfer.Permission", "Your permission to issue this transfer was removed.");
        foreach (var pick in picks)
        {
            pick.Shelf.Quantity -= pick.PhysicalQuantity;
            if (pick.Shelf.Quantity == 0) context.ShelfMaterialBatches.Remove(pick.Shelf);
        }

        var holding = new HoldingMaterialTransfer
        {
            ModelType = nameof(StockTransfer),
            StockTransferId = source.StockTransferId,
            StockTransferSourceId = source.Id
        };
        foreach (var group in picks.GroupBy(pick => pick.Shelf.MaterialBatch))
        {
            var quantity = group.Sum(pick => pick.PhysicalQuantity);
            group.Key.QuantityAssigned -= quantity;
            holding.Batches.Add(new HoldingMaterialTransferBatch
            {
                MaterialBatchId = group.Key.Id, UoMId = group.Key.UoMId, Quantity = quantity,
                TransferQuantity = group.Sum(pick => pick.Quantity), DestinationUoMId = destinationUnit.Id,
                DestinationQuantity = MaterialDensity.Convert(group.Sum(pick => pick.Quantity), requestUnit.Symbol, destinationUnit.Symbol, density),
                DensityGramsPerMilliliter = density,
                SourceWarehouseId = fromWarehouse.Id, DestinationWarehouseId = toWarehouse.Id
            });
        }
        await context.HoldingMaterialTransfers.AddAsync(holding);
        context.BinCardInformation.AddRange(ledger.Value);
        source.IssuedAt = issuedAt;
        source.IssuedById = userId;
        source.Status = StockTransferStatus.Issued;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private Task<bool> IsStockTransferSupplier(StockTransferSource source, Guid userId) =>
        context.Users.AnyAsync(user => user.Id == userId && user.DepartmentId == source.FromDepartmentId);

    private IQueryable<HoldingMaterialTransfer> TransferIssueRecords(StockTransferSource source) =>
        context.HoldingMaterialTransfers.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.ModelType == nameof(StockTransfer) && row.StockTransferId == source.StockTransferId
                && (row.StockTransferSourceId == source.Id || (row.StockTransferSourceId == null
                    && row.Batches.Any() && row.Batches.All(batch =>
                        batch.SourceWarehouse.DepartmentId == source.FromDepartmentId
                        && batch.DestinationWarehouse.DepartmentId == source.ToDepartmentId))));

    private static Error StockTransferIssueRecorded() => Error.Conflict("StockTransfer.IssueRecorded",
        "An issue record already exists for this transfer and warehouse pair. Review the recorded issue before trying again.");

    private Task<Warehouse> FindTransferWarehouse(Guid departmentId, MaterialKind kind)
    {
        var type = kind == MaterialKind.Raw ? WarehouseType.RawMaterialStorage : WarehouseType.PackagedStorage;
        return context.Warehouses.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(row => row.DepartmentId == departmentId && row.Type == type && row.DeletedAt == null);
    }

    public async Task<
        Result<List<ProductionScheduleProcurementDto>>
    > GetMaterialsWithInsufficientStock(Guid productionScheduleProductId)
    {
        var materialStockDetails = await CheckMaterialStockLevelsForProductionSchedule(
            productionScheduleProductId,
            MaterialRequisitionStatus.None
        );

        if (!materialStockDetails.IsSuccess)
        {
            return materialStockDetails.Error;
        }

        return materialStockDetails.Value;
    }

    public async Task<
        Result<List<ProductionScheduleProcurementPackageDto>>
    > GetPackageMaterialsWithInsufficientStock(Guid productionScheduleProductId)
    {
        var materialStockDetails = await CheckPackageMaterialStockLevelsForProductionSchedule(
            productionScheduleProductId,
            null
        );

        if (!materialStockDetails.IsSuccess)
        {
            return materialStockDetails.Error;
        }

        var insufficientMaterials = materialStockDetails
            .Value.Where(m => m.Status == MaterialRequisitionStatus.None)
            .ToList();

        return insufficientMaterials;
    }

    public async Task<Result<Guid>> CreateFinalPacking(CreateFinalPacking request, Guid? signedBy = null)
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => CreateFinalPacking(request, signedBy));

        var activityStep = request.ProductionActivityStepId.HasValue
            ? await context.ProductionActivitySteps.Include(step => step.ProductionActivity)
                .FirstOrDefaultAsync(step => step.Id == request.ProductionActivityStepId)
            : null;
        if (request.ProductionActivityStepId.HasValue && activityStep is null)
            return Error.NotFound("ProductActivity.NotFound", "Activity step was not found");
        if (activityStep is not null && activityStep.ProductionActivity.ProductionScheduleProductId != request.ProductionScheduleProductId)
            return Error.Validation("ProductActivity.BatchMismatch", "The packing step does not belong to this batch.");

        // Final packing also completes a step, so it must respect the same issue gate.
        if (await HasUnissuedExtraMaterial(request.ProductionScheduleProductId))
            return Error.Conflict("ProductActivity.ExtraMaterialOutstanding", "All extra material must be approved and issued before recording final packing.");
        // Steps finished by their own record (an approved test, an issued requisition) skip the completion check, so check here too.
        if (!await StockRequisitionRules.PackagingIssued(context, request.ProductionScheduleProductId))
            return Error.Conflict("FinalPacking.PackagingNotIssued",
                "The batch's packaging material has not been requested and issued. It must be issued before final packing is recorded.");

        var expected = await CalculateFinalPackingExpectedYield(request);
        if (expected.IsFailure) return expected.Error;
        if (CheckYield(request, expected.Value.Expected) is { } invalid) return invalid;
        if (await context.FinalPackings.AnyAsync(item => item.ProductionScheduleProductId == request.ProductionScheduleProductId))
            return Error.Conflict("FinalPacking.Recorded", "Final packing has already been recorded for this batch.");
        signedBy ??= context.CurrentActorId;
        if (activityStep is null || signedBy is not { } actor || !await PackingDepartment(request.ProductionScheduleProductId, actor)
            || !await CurrentPackingStep(request, actor)) return PackingDenied;
        if (await StepSigningCheck.Check(context, activityStep, StepSigningAction.FinalPacking, actor, request.SigningReason, DateTime.UtcNow) is { } refused)
            return refused;
        var finalPacking = mapper.Map<FinalPacking>(request);
        ApplyFinalPackingYield(finalPacking, expected.Value);

        if (!(await CurrentPermissionSet.Load(context, actor)).Contains(PermissionKeys.CanRecordFinalPacking)) return PackingDenied;
        await context.FinalPackings.AddAsync(finalPacking);
        await ReportYieldDeviation(request, finalPacking, actor);

        activityStep.Status = ProductionStatus.Completed;
        activityStep.StartedAt ??= DateTime.UtcNow;
        activityStep.CompletedAt = DateTime.UtcNow;
        if (!(await CurrentPermissionSet.Load(context, actor)).Contains(PermissionKeys.CanRecordFinalPacking)) return PackingDenied;
        await context.SaveChangesAsync();
        Task Publish() => stepEventPublisher.PublishStatusChanged(activityStep.Id, ProductionStatus.Completed, null);
        if (!ProductionMaterialTransaction.DeferUntilCommit(context, Publish)) await Publish();
        return finalPacking.Id;
    }

    // The legacy Approved enum value means warehouse issue is recorded; QA approval alone sets InProgress.
    private Task<bool> HasUnissuedExtraMaterial(Guid batchId) => context.ProductionExtraPackings.AnyAsync(extra =>
        extra.ProductionScheduleProductId == batchId && extra.Status != ProductionExtraPackingStatus.Approved);

    private sealed record FinalPackingYield(decimal Expected, decimal? FullBatchLitres = null, decimal? CompositionVolume = null);

    private static void ApplyFinalPackingYield(FinalPacking packing, FinalPackingYield basis)
    {
        packing.ExpectedYield = basis.Expected;
        packing.TotalGainOrLoss = packing.YieldTotalQuantityPacked - basis.Expected;
        if (basis.CompositionVolume is not { } composition) return;
        packing.BatchSize = basis.FullBatchLitres.GetValueOrDefault();
        packing.AverageVolumeFilledPerBottle = composition;
        packing.TotalWeightReceived = 0;
    }

    // Syrup's three reference values come from the product/style, never manual measurements.
    // The other five categories retain received-weight / average-weight calculations.
    private async Task<Result<FinalPackingYield>> CalculateFinalPackingExpectedYield(CreateFinalPacking request)
    {
        var batch = await context.ProductionScheduleProducts
            .Include(product => product.Product).ThenInclude(product => product.BaseUoM)
            .Include(product => product.Product).ThenInclude(product => product.Category)
            .Include(product => product.ProductPacking).ThenInclude(packing => packing.BasePackingUoM)
            .FirstOrDefaultAsync(product => product.Id == request.ProductionScheduleProductId);
        if (batch == null || batch.Cancelled || batch.ProductPackingId == null || batch.ProductPackingId != request.ProductPackingId)
            return Error.Validation("FinalPacking.Batch", "Select the active batch and its current packing style.");
        var recognized = new[] { "syrup", "tube", "capsules", "tablet", "dry powder", "sachet" };
        var category = new[] { batch?.Product?.Category?.Name, batch?.ProductPacking?.BasePackingUoM?.Name }
            .Select(name => name?.Trim().ToLowerInvariant()).FirstOrDefault(name => recognized.Contains(name));
        var unit = batch?.Product?.BaseUoM?.Symbol?.Trim().ToLowerInvariant();
        if (category is null && unit is "ml" or "l") category = "syrup";
        if (category is null) return Error.Validation("FinalPacking.Category", "Configure a supported packing category to verify the yield.");
        var measured = request.ReceivedWeight != null || request.AverageFillWeight != null;
        if (category == "syrup")
        {
            if (measured) return Error.Validation("FinalPacking.SyrupWeight", "Syrup uses the configured volume and yield.");
            var product = batch.Product;
            var expected = batch.ProductPacking?.ExpectedYield ?? 0;
            if (unit is not ("ml" or "l") || product.FullBatchSize <= 0 || product.BaseQuantity <= 0 || expected <= 0)
                return Error.Validation("FinalPacking.SyrupSetup", "Configure the syrup product's full batch size, composition volume, and packing-style expected yield.");
            request.TotalWeightReceived = 0;
            request.AverageVolumeFilledPerBottle = product.BaseQuantity;
            request.BatchSize = product.FullBatchSize / 1_000m;
            return new FinalPackingYield(expected, request.BatchSize, product.BaseQuantity);
        }
        if (measured && (request.ReceivedWeight == null || request.AverageFillWeight == null))
            return Error.Validation("FinalPacking.Measurements", "Provide both weights with their units.");
        var received = request.ReceivedWeight ?? new MeasuredQuantity(request.TotalWeightReceived, "kg");
        var average = request.AverageFillWeight ?? new MeasuredQuantity(request.AverageVolumeFilledPerBottle, "mg");
        if (average.Value <= 0)
            return Error.Validation("FinalPacking.AverageFill", "The average fill must be greater than zero.");
        if (received.Value <= 0)
            return Error.Validation("FinalPacking.ReceivedWeight", "The received weight must be greater than zero.");
        try
        {
            // Legacy requests may predate the product's base unit. Explicit entries require a configured mass unit.
            var baseUnit = measured ? unit : "mg";
            if (baseUnit is not ("mg" or "g" or "kg"))
                return Error.Validation("FinalPacking.BaseUnit", "Configure a mass unit on the product before recording weights.");
            var bulk = UomConverter.Convert(received.Value, received.Unit, baseUnit);
            var fill = UomConverter.Convert(average.Value, average.Unit, baseUnit);
            if (bulk is not > 0 || fill is not > 0)
                return Error.Validation("FinalPacking.WeightUnit", "Choose mg, g or kg for both weights.");
            var expected = decimal.Truncate(bulk.Value / fill.Value);
            // Records, reports and previous deviation comparisons always use kg received and mg per unit.
            request.TotalWeightReceived = UomConverter.Convert(bulk.Value, baseUnit, "kg").Value;
            request.AverageVolumeFilledPerBottle = UomConverter.Convert(fill.Value, baseUnit, "mg").Value;
            if (request.TotalWeightReceived <= 0 || request.AverageVolumeFilledPerBottle <= 0)
                return Error.Validation("FinalPacking.Precision", "The weights are too small to record.");
            return expected > 0 ? new FinalPackingYield(expected) : Error.Validation("FinalPacking.ExpectedYield", "The measurements must produce a positive expected yield.");
        }
        catch (OverflowException)
        {
            return Error.Validation("FinalPacking.ExpectedYield", "The yield measurements exceed the supported range.");
        }
    }

    public async Task<Result<FinalPackingDto>> GetFinalPacking(Guid finalPackingId)
    {
        var finalPacking = await context
            .FinalPackings.AsSplitQuery()
            .Include(fp => fp.ProductionScheduleProduct)
                .ThenInclude(fp => fp.ProductionSchedule)
            .Include(fp => fp.ProductionScheduleProduct)
                .ThenInclude(fp => fp.Product)
            .Include(fp => fp.Materials)
                .ThenInclude(m => m.Material)
            .Include(fp => fp.ProductPacking)
            .FirstOrDefaultAsync(fp => fp.Id == finalPackingId);

        if (finalPacking is null)
            return Error.NotFound("FinalPacking.NotFound", "Final packing has not been recorded for this batch.");

        return mapper.Map<FinalPackingDto>(finalPacking);
    }

    /// ✅ **Extra Method: Get Final Packing by ProductionScheduleId & ProductId**
    public async Task<Result<FinalPackingDto>> GetFinalPackingByScheduleProduct(
        Guid productionScheduleProductId
    )
    {
        var finalPacking = await context
            .FinalPackings.AsSplitQuery()
            .Include(fp => fp.ProductionScheduleProduct)
                .ThenInclude(fp => fp.ProductionSchedule)
            .Include(fp => fp.ProductionScheduleProduct)
                .ThenInclude(fp => fp.Product)
            .Include(fp => fp.Materials)
                .ThenInclude(m => m.Material)
            .Include(fp => fp.ProductPacking)
            .FirstOrDefaultAsync(fp =>
                fp.ProductionScheduleProductId == productionScheduleProductId
            );

        if (finalPacking is null)
            return Error.NotFound("FinalPacking.NotFound", "Final packing has not been recorded for this batch.");

        return mapper.Map<FinalPackingDto>(finalPacking);
    }

    /// ✅ **Paginated List of Final Packings**
    public async Task<Result<Paginateable<IEnumerable<FinalPackingDto>>>> GetFinalPackings(
        int page,
        int pageSize,
        string searchQuery
    )
    {
        var query = context
            .FinalPackings.AsSplitQuery()
            .Include(fp => fp.ProductionScheduleProduct)
                .ThenInclude(fp => fp.ProductionSchedule)
            .Include(fp => fp.ProductionScheduleProduct)
                .ThenInclude(fp => fp.Product)
            .Include(fp => fp.ProductPacking)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.Where(fp =>
                fp.ProductionScheduleProduct.Product.Name.Contains(searchQuery)
                || fp.ProductionScheduleProduct.Product.Code.Contains(searchQuery)
            );
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<FinalPackingDto>
        );
    }

    public async Task<Result> UpdateFinalPacking(CreateFinalPacking request, Guid finalPackingId)
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => UpdateFinalPacking(request, finalPackingId));
        var existingFinalPacking = await context
            .FinalPackings.Include(f => f.Materials)
            .FirstOrDefaultAsync(fp => fp.Id == finalPackingId);

        if (existingFinalPacking is null)
        {
            return Error.NotFound("FinalPacking.NotFound", "Final Packing record not found");
        }

        var expected = await CalculateFinalPackingExpectedYield(request);
        if (expected.IsFailure) return expected.Error;
        if (existingFinalPacking.ProductionScheduleProductId != request.ProductionScheduleProductId ||
            existingFinalPacking.ProductionActivityStepId != request.ProductionActivityStepId)
            return Error.Validation("FinalPacking.BatchMismatch", "The batch and packing step cannot be changed.");
        if (CheckYield(request, expected.Value.Expected) is { } invalid) return invalid;
        if (request.ProductionActivityStepId is null && OutsideTolerance(expected.Value.Expected, request.YieldTotalQuantityPacked))
            return Error.Validation("FinalPacking.Step", "The packing step is required to report a deviation.");
        if (context.CurrentActorId is not { } actor || !await PackingDepartment(request.ProductionScheduleProductId, actor)
            || !(await CurrentPermissionSet.Load(context, actor)).Contains(PermissionKeys.CanRecordFinalPacking)) return PackingDenied;
        context.FinalPackingMaterials.RemoveRange(existingFinalPacking.Materials);

        mapper.Map(request, existingFinalPacking);
        ApplyFinalPackingYield(existingFinalPacking, expected.Value);

        await ReportYieldDeviation(request, existingFinalPacking, actor);
        if (!(await CurrentPermissionSet.Load(context, actor)).Contains(PermissionKeys.CanRecordFinalPacking)) return PackingDenied;
        context.FinalPackings.Update(existingFinalPacking);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    /// ✅ **Delete Final Packing**
    public async Task<Result> DeleteFinalPacking(Guid finalPackingId, Guid userId)
    {
        var finalPacking = await context.FinalPackings.FirstOrDefaultAsync(fp =>
            fp.Id == finalPackingId
        );

        if (finalPacking is null)
        {
            return Error.NotFound("FinalPacking.NotFound", "Final Packing record not found");
        }

        finalPacking.DeletedAt = DateTime.UtcNow;
        finalPacking.LastDeletedById = userId;
        context.FinalPackings.Update(finalPacking);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<RequisitionDto>> GetStockRequisitionForRaw(
        Guid productionScheduleProductId
    )
    {
        var requisition = await APP.Services.Production.StockRequisitionState.Active(context)
            .AsSplitQuery()
            .Include(r => r.Items)
                .ThenInclude(i => i.Material)
            .Include(r => r.RequestedBy)
            .Include(r => r.Approvals)
                .ThenInclude(a => a.User)
            .Include(r => r.Approvals)
                .ThenInclude(a => a.Role)
            .Where(r =>
                r.ProductionScheduleProductId == productionScheduleProductId
                && r.Code.StartsWith("RM") // Ensure the code starts with "RM"
                && r.RequisitionType == RequisitionType.Stock && r.Status != RequestStatus.Rejected
            ) // Ensure it's a stock requisition
            .FirstOrDefaultAsync();

        // Not raised yet is a normal state before stock is requested: answer 404, which clients read as "none yet".
        if (requisition is null)
            return StockRequisitionNotRaised("raw material");

        var result = mapper.Map<RequisitionDto>(requisition);
        await APP.Services.Production.IssuedMaterialRepairRead.Apply(context, result);
        await APP.Services.Production.StockRequisitionMaterialChoiceRead.Apply(context, result);
        return result;
    }

    private static Error StockRequisitionNotRaised(string kind) =>
        Error.NotFound(
            "StockRequisition.NotRaised",
            $"No {kind} stock requisition has been raised for this product yet."
        );

    public async Task<Result<RequisitionDto>> GetStockRequisitionForPackaging(
        Guid productionScheduleProductId
    )
    {
        var requisition = await APP.Services.Production.StockRequisitionState.Active(context)
            .AsSplitQuery()
            .Include(r => r.Items)
                .ThenInclude(i => i.Material)
            .Include(r => r.RequestedBy)
            .Include(r => r.Approvals)
                .ThenInclude(a => a.User)
            .Include(r => r.Approvals)
                .ThenInclude(a => a.Role)
            .Where(r =>
                r.ProductionScheduleProductId == productionScheduleProductId
                && r.Code.StartsWith("PM") // Ensure the code starts with "package"
                && r.RequisitionType == RequisitionType.Stock && r.Status != RequestStatus.Rejected
            ) // Ensure it's a stock requisition
            .FirstOrDefaultAsync();

        if (requisition is null)
            return StockRequisitionNotRaised("packaging material");

        var result = mapper.Map<RequisitionDto>(requisition);
        await APP.Services.Production.IssuedMaterialRepairRead.Apply(context, result);
        await APP.Services.Production.StockRequisitionMaterialChoiceRead.Apply(context, result);
        return result;
    }

    public async Task<Result<ProductionScheduleProductDto>> GetProductDetailsInProductionSchedule(
        Guid productionScheduleProductId
    )
    {
        var product = await context
            .ProductionScheduleProducts.AsSplitQuery()
            .Include(p => p.Product)
            .Where(p => p.Id == productionScheduleProductId)
            .Select(p => mapper.Map<ProductionScheduleProductDto>(p))
            .FirstOrDefaultAsync();

        return product;
    }

    public Task<Result> ReturnStockBeforeProductionBegins(Guid productionScheduleProductId, string reason) =>
        ProductionFullReturn.Run(context, productionScheduleProductId, reason);

    public async Task<Result> ReturnLeftOverStockAfterProductionEnds(
        Guid productionScheduleProductId,
        List<PartialMaterialToReturn> returns
    )
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => ReturnLeftOverStockAfterProductionEnds(productionScheduleProductId, returns));

        var productionScheduleProduct =
            await context.ProductionScheduleProducts.FirstOrDefaultAsync(p =>
                p.Id == productionScheduleProductId
            );

        if (productionScheduleProduct is null)
            return ProductErrors.NotFound(productionScheduleProductId);

        var product = await context
            .Products.IgnoreQueryFilters()
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == productionScheduleProduct.ProductId);

        if (product is null)
            return ProductErrors.NotFound(productionScheduleProduct.ProductId);

        var productionWarehouse = await context
            .Warehouses.IgnoreQueryFilters()
            .FirstOrDefaultAsync(w =>
                w.DepartmentId == product.DepartmentId && w.Type == WarehouseType.Production
            );
        if (productionWarehouse is null)
            return Error.NotFound("Warehouse.Production", "Warehouse production record not found");

        var rawStorageWarehouse = await context
            .Warehouses.IgnoreQueryFilters()
            .FirstOrDefaultAsync(w =>
                w.DepartmentId == product.DepartmentId && w.Type == WarehouseType.RawMaterialStorage
            );
        if (rawStorageWarehouse is null)
            return Error.NotFound("Warehouse.RawStorage", "Warehouse raw storage record not found");

        var packedStorageWarehouse = await context
            .Warehouses.IgnoreQueryFilters()
            .FirstOrDefaultAsync(w =>
                w.DepartmentId == product.DepartmentId && w.Type == WarehouseType.PackagedStorage
            );
        if (packedStorageWarehouse is null)
            return Error.NotFound(
                "Warehouse.PackedStorage",
                "Warehouse package storage record not found"
            );

        var materialReturnNote = new MaterialReturnNote
        {
            ProductionScheduleProductId = productionScheduleProduct.Id,
            ReturnDate = DateTime.UtcNow,
            BatchNumber =
                productionScheduleProduct.BatchNumber
                ?? (
                    await context.BatchManufacturingRecords.FirstOrDefaultAsync(b =>
                        b.ProductionScheduleProductId == productionScheduleProduct.Id
                    )
                )?.BatchNumber,
        };
        await context.MaterialReturnNotes.AddAsync(materialReturnNote);
        await context.SaveChangesAsync();
        var partialReturns = returns
            .Select(r => new MaterialReturnNotePartialReturn
            {
                MaterialId = r.MaterialId,

                UoMId = r.UoMId,
                Quantity = r.Quantity,
                // The leftover is from the last batch in picking order: the one whose pack production opened.
                MaterialBatchId = context
                    .MaterialBatchReservedQuantities.IgnoreQueryFilters().Where(reservation => reservation.ReleasedAt == null
                        && reservation.MaterialBatch.MaterialId == r.MaterialId
                        && reservation.WarehouseId == productionWarehouse.Id
                        && reservation.ProductionScheduleProductId == productionScheduleProductId
                        && reservation.Quantity > 0)
                    .OrderBy(reservation => reservation.MaterialBatch.ReturnDate != null)
                    .ThenByDescending(reservation => reservation.MaterialBatch.ExpiryDate)
                    .ThenByDescending(reservation => reservation.Id)
                    .FirstOrDefault()
                    ?.MaterialBatchId,
                DestinationWarehouseId =
                    context.Materials.FirstOrDefault(m => m.Id == r.MaterialId)?.Kind
                    == MaterialKind.Raw
                        ? rawStorageWarehouse.Id
                        : packedStorageWarehouse.Id,
                SourceWarehouseLocationShelfId = r.SourceWarehouseLocationShelfId,
            })
            .ToList();
        foreach (var partial in partialReturns)
        {
            partial.MaterialReturnNoteId = materialReturnNote.Id;
        }
        await context.MaterialReturnNotePartialReturns.AddRangeAsync(partialReturns);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<
        Result<Paginateable<IEnumerable<MaterialReturnNoteDto>>>
    > GetMaterialReturnNotes(int page, int pageSize, string searchQuery)
    {
        var query = context
            .MaterialReturnNotes.AsSplitQuery()
            .Include(m => m.ProductionScheduleProduct)
                .ThenInclude(m => m.Product)
            .Include(m => m.ProductionScheduleProduct)
                .ThenInclude(m => m.ProductionSchedule)
            .Include(m => m.FullReturns)
            .Include(m => m.PartialReturns)
                .ThenInclude(m => m.Material)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, q => q.BatchNumber);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<MaterialReturnNoteDto>
        );
    }

    public async Task<Result<MaterialReturnNoteDto>> GetMaterialReturnNoteById(
        Guid materialReturnNoteId
    )
    {
        var materialReturnNote = await context
            .MaterialReturnNotes.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(m => m.ProductionScheduleProduct)
                .ThenInclude(m => m.Product)
            .Include(m => m.ProductionScheduleProduct)
                .ThenInclude(m => m.ProductionSchedule)
            .Include(m => m.FullReturns)
                .ThenInclude(mf => mf.MaterialBatchReservedQuantity)
                    .ThenInclude(mf => mf.MaterialBatch)
                        .ThenInclude(m => m.Material)
            .Include(m => m.FullReturns)
                .ThenInclude(mf => mf.SourceWarehouseLocationShelf)
                    .ThenInclude(s => s.WarehouseLocationRack)
            .Include(m => m.FullReturns)
                .ThenInclude(mf => mf.MaterialBatchReservedQuantity)
                    .ThenInclude(mf => mf.UoM)
            .Include(m => m.FullReturns)
                .ThenInclude(mf => mf.MaterialBatchReservedQuantity)
                    .ThenInclude(mf => mf.Warehouse)
            .Include(m => m.FullReturns)
                .ThenInclude(mf => mf.DestinationWarehouse)
            .Include(m => m.PartialReturns)
                .ThenInclude(mp => mp.Material)
            .Include(m => m.PartialReturns)
                .ThenInclude(mp => mp.MaterialBatch)
            .Include(m => m.PartialReturns)
                .ThenInclude(mp => mp.DestinationWarehouse)
            .Include(m => m.PartialReturns)
                .ThenInclude(mp => mp.MaterialBatch)
            .Include(m => m.PartialReturns)
                .ThenInclude(mf => mf.SourceWarehouseLocationShelf)
                    .ThenInclude(s => s.WarehouseLocationRack)
            .FirstOrDefaultAsync(m => m.Id == materialReturnNoteId);

        var dto = mapper.Map<MaterialReturnNoteDto>(materialReturnNote);
        if (dto is not null) dto.Signers = await DocumentSigners.Of(context, materialReturnNote);
        return dto;
    }

    public Task<Result> CompleteMaterialReturn(Guid materialReturnNoteId) => ProductionMaterialTransaction.Run(context, async () =>
    {
        var actor = context.CurrentActorId;
        async Task<bool> Allowed() => (await CurrentPermissionSet.Load(context, actor)).Contains(PermissionKeys.CanCompleteMaterialReturnNote);
        if (!await Allowed()) return Error.Forbidden("MaterialReturn.Permission", "You cannot complete this return note.");
        var note = await context.MaterialReturnNotes.Include(row => row.FullReturns).Include(row => row.PartialReturns)
            .Include(row => row.ProductionScheduleProduct).ThenInclude(row => row.Product).SingleOrDefaultAsync(row => row.Id == materialReturnNoteId);
        if (note is null) return Error.NotFound("MaterialReturnNote", "Material return note not found.");
        if (!await context.Users.AnyAsync(row => row.Id == actor && !row.IsDisabled && row.DepartmentId == note.ProductionScheduleProduct.Product.DepartmentId))
            return Error.Forbidden("MaterialReturn.Department", "Complete return notes in your own department.");
        if (note.FullReturns.Count + note.PartialReturns.Count == 0 || note.FullReturns.Any(row => !row.Returned) || note.PartialReturns.Any(row => !row.Returned))
            return Error.Conflict("MaterialReturn.AwaitingReceipt", "Receive and shelve every returned material before completing this note.");
        if (!await Allowed()) return Error.Forbidden("MaterialReturn.Permission", "Your current permissions do not allow completion.");
        note.Status = MaterialReturnStatus.Completed;
        await context.SaveChangesAsync();
        return Result.Success();
    });

    public async Task<Result> CreateExtraPacking(
        Guid productionScheduleProductId,
        List<CreateProductionExtraPacking> extraPackings, Guid userId
    )
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => CreateExtraPacking(productionScheduleProductId, extraPackings, userId));

        if (extraPackings.Count == 0)
            return Error.Validation("Extra.Packing", "Empty list in extra packings");

        var materialIds = extraPackings.Select(p => p.MaterialId).Distinct().ToList();
        var kinds = await context.Materials.Where(m => materialIds.Contains(m.Id)).Select(m => m.Kind).ToListAsync();
        var allowed = await StockRequisitionRules.CanRequestExtra(context, productionScheduleProductId, kinds);
        if (allowed.IsFailure) return allowed;

        var actorDepartment = await context.Users.Where(user => user.Id == userId && !user.IsDisabled).Select(user => user.DepartmentId).SingleOrDefaultAsync();
        var batchDepartment = await context.ProductionScheduleProducts.IgnoreQueryFilters()
            .Where(batch => batch.Id == productionScheduleProductId && batch.ProductionSchedule.DeletedAt == null && !batch.Cancelled && batch.Product.DeletedAt == null)
            .Select(batch => batch.Product.DepartmentId).SingleOrDefaultAsync();
        if (!actorDepartment.HasValue || actorDepartment != batchDepartment)
            return Error.Forbidden("ExtraMaterial.Department", "Request extra material only for your department's production batches.");
        if (extraPackings.Any(row => row.Quantity <= 0) || materialIds.Count != extraPackings.Count)
            return Error.Validation("ExtraMaterial.Quantity", "Choose each material once and enter a quantity greater than zero.");
        var materials = await context.Materials.Where(material => materialIds.Contains(material.Id)).ToDictionaryAsync(material => material.Id);
        if (materials.Count != materialIds.Count) return Error.Validation("ExtraMaterial.Material", "A material no longer exists.");
        foreach (var request in extraPackings)
        {
            var warehouse = await FindTransferWarehouse(batchDepartment.Value, materials[request.MaterialId].Kind);
            if (warehouse is null) return UserErrors.WarehouseNotFound(materials[request.MaterialId].Kind);
            var available = await StockTransferPicking.Load(context, request.MaterialId, warehouse.Id, request.UoMId);
            if (available.Sum(row => row.Quantity) < request.Quantity)
                return Error.Conflict("ExtraMaterial.InsufficientStock", $"{materials[request.MaterialId].Name}: not enough unreserved, approved stock within its expiry/retest validity in this department's store.");
        }
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanRequestExtraPacking))
            return Error.Forbidden("ExtraMaterial.Permission", "You do not have permission to request extra material.");
        foreach (var id in extraPackings.Select(row => row.RepackagingId).OfType<Guid>().Distinct())
            if (!await context.FinishedGoodsRepackagings.AnyAsync(item => item.Id == id && item.BatchManufacturingRecord.ProductionScheduleProductId == productionScheduleProductId))
                return Error.Validation("ExtraMaterial.Repackaging", "The returned shippers are not of this batch.");
        var extras = extraPackings
            .Select(p => new ProductionExtraPacking
            {
                ProductionScheduleProductId = productionScheduleProductId,
                MaterialId = p.MaterialId,
                Quantity = p.Quantity,
                UoMId = p.UoMId, CreatedById = userId, RepackagingId = p.RepackagingId,
            })
            .ToList();

        await context.ProductionExtraPackings.AddRangeAsync(extras);
        await context.SaveChangesAsync();

        foreach (var extra in extras)
        {
            if (!(await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanRequestExtraPacking))
                return Error.Forbidden("ExtraMaterial.Permission", "Your permission to request extra material was removed.");
            await approvalRepository.CreateInitialApprovalsAsync(
                nameof(ProductionExtraPacking),
                extra.Id
            );
        }
        return Result.Success();
    }

    public async Task<
        Result<Paginateable<IEnumerable<ProductionExtraPackingWithBatchesDto>>>
    > GetProductionExtraPackings(int page, int pageSize, string searchQuery, MaterialKind? kind)
    {
        var query = context
            .ProductionExtraPackings.AsSplitQuery()
            .Where(q => q.Status == ProductionExtraPackingStatus.InProgress)
            .Include(p => p.Material)
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(p => p.Product)
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(p => p.ProductionSchedule)
            .Include(p => p.UoM)
            .Include(p => p.CreatedBy)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, q => q.Material.Name, q => q.Material.Code);
        }

        if (kind.HasValue)
        {
            query = query.Where(q => q.Material.Kind == kind.Value);
        }

        var results = await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<ProductionExtraPackingWithBatchesDto>
        );

        results.Data = results.Data.ToList();
        foreach (var result in results.Data)
        {
            var batchesResult = await BatchesToSupplyForExtraPackingMaterial(result.Id);
            result.Batches = batchesResult.IsSuccess ? batchesResult.Value : [];
        }

        return results;
    }

    public async Task<Result<ProductionExtraPackingWithBatchesDto>> GetProductionExtraPackingById(
        Guid productionExtraPackingId
    )
    {
        var productionExtraPacking = mapper.Map<ProductionExtraPackingWithBatchesDto>(
            await context
                .ProductionExtraPackings.AsSplitQuery()
                .Include(p => p.Material)
                .Include(p => p.ProductionScheduleProduct)
                    .ThenInclude(p => p.Product)
                .Include(p => p.ProductionScheduleProduct)
                    .ThenInclude(p => p.ProductionSchedule)
                .Include(p => p.UoM)
                .Include(p => p.IssuedBy)
                .Include(p => p.CreatedBy)
                .FirstOrDefaultAsync(p => p.Id == productionExtraPackingId)
        );

        var batchesResult = await BatchesToSupplyForExtraPackingMaterial(productionExtraPacking.Id);
        productionExtraPacking.Batches = batchesResult.IsSuccess ? batchesResult.Value : [];
        return productionExtraPacking;
    }

    public async Task<
        Result<List<ProductionExtraPackingWithBatchesDto>>
    > GetProductionExtraPackingByProduct(Guid productionScheduleProductId)
    {
        var productionExtraPackings = mapper.Map<List<ProductionExtraPackingWithBatchesDto>>(
            await context
                .ProductionExtraPackings.AsSplitQuery()
                .Include(p => p.Material)
                .Include(p => p.ProductionScheduleProduct)
                    .ThenInclude(p => p.Product)
                .Include(p => p.ProductionScheduleProduct)
                    .ThenInclude(p => p.ProductionSchedule)
                .Include(p => p.UoM)
                .Include(p => p.IssuedBy)
                .Include(p => p.CreatedBy)
                .Where(p => p.ProductionScheduleProductId == productionScheduleProductId)
                .ToListAsync()
        );

        foreach (var productionExtraPacking in productionExtraPackings)
        {
            var batchesResult = await BatchesToSupplyForExtraPackingMaterial(
                productionExtraPacking.Id
            );
            productionExtraPacking.Batches = batchesResult.IsSuccess ? batchesResult.Value : [];
        }

        return productionExtraPackings;
    }

    public async Task<Result<List<BatchToSupply>>> BatchesToSupplyForExtraPackingMaterial(
        Guid extraPackingMaterialId
    )
    {
        var extraPacking = await context
            .ProductionExtraPackings.IgnoreQueryFilters().AsSplitQuery()
            .Include(s => s.Material)
            .Include(productionExtraPacking => productionExtraPacking.ProductionScheduleProduct)
                .ThenInclude(p => p.Product)
            .FirstOrDefaultAsync(st => st.Id == extraPackingMaterialId && st.DeletedAt == null && st.Material.DeletedAt == null);

        if (extraPacking == null)
        {
            return Error.NotFound("ExtraPacking.NotFound", "Extra packing not found");
        }

        if (extraPacking.Status == ProductionExtraPackingStatus.Approved || extraPacking.IssuedAt.HasValue)
            return new List<BatchToSupply>();
        var warehouse = await FindTransferWarehouse(extraPacking.ProductionScheduleProduct.Product.DepartmentId.GetValueOrDefault(), extraPacking.Material.Kind);
        if (warehouse is null) return UserErrors.WarehouseNotFound(extraPacking.Material.Kind);
        var available = await StockTransferPicking.Load(context, extraPacking.MaterialId, warehouse.Id, extraPacking.UoMId);
        var picks = StockTransferPicking.Pick(available, extraPacking.Quantity);
        if (picks.Sum(pick => pick.Quantity) != extraPacking.Quantity)
            return Error.Conflict("ExtraMaterial.InsufficientStock", "There is not enough unreserved, approved stock in this department's store. Review reservations and reload the request.");
        return picks.Select(pick => new BatchToSupply {
            Batch = mapper.Map<MaterialBatchListDto>(pick.Shelf.MaterialBatch), QuantityToTake = pick.Quantity,
            SourceQuantityToTake = pick.PhysicalQuantity,
            WarehouseLocationShelfId = pick.Shelf.WarehouseLocationShelfId,
            WarehouseLocationShelf = mapper.Map<MaterialWarehouseLocationShelfDto>(pick.Shelf.WarehouseLocationShelf)
        }).ToList();
    }

    public async Task<Result> ApproveProductionExtraPacking(
        Guid productionExtraPackingId,
        List<BatchTransferRequest> batches,
        Guid userId
    )
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => ApproveProductionExtraPacking(productionExtraPackingId, batches, userId));

        var productionExtraPacking = await context
            .ProductionExtraPackings.IgnoreQueryFilters().AsSplitQuery()
            .Include(p => p.ProductionScheduleProduct)
                .ThenInclude(p => p.Product)
                    .ThenInclude(pp => pp.Department)
                        .ThenInclude(p => p.Warehouses)
                            .ThenInclude(warehouse => warehouse.ArrivalLocation)
            .Include(productionExtraPacking => productionExtraPacking.Material)
            .FirstOrDefaultAsync(p => p.Id == productionExtraPackingId && p.DeletedAt == null && p.Material.DeletedAt == null);

        if (productionExtraPacking is null)
            return Error.NotFound("ProductionExtraPacking", "ProductionExtraPacking not found");

        var approvalGate = productionExtraPacking.EnsureApprovedForProgression(
            "Production extra material requisition"
        );
        if (approvalGate.IsFailure)
            return approvalGate;

        if (productionExtraPacking.IssuedAt.HasValue || productionExtraPacking.Status == ProductionExtraPackingStatus.Approved)
            return Error.Conflict("ExtraMaterial.AlreadyIssued", "This extra-material request has already been issued.");
        var department = productionExtraPacking.ProductionScheduleProduct.Product.Department;
        if (!await context.Users.AnyAsync(user => user.Id == userId && !user.IsDisabled && user.DepartmentId == department.Id))
            return Error.Forbidden("ExtraMaterial.Department", "Only this production department's store can issue the request.");
        var permission = productionExtraPacking.Material.Kind == MaterialKind.Raw
            ? PermissionKeys.CanIssueRawMaterialRequisitions : PermissionKeys.CanIssuePackagingMaterialRequisitions;
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(permission))
            return Error.Forbidden("ExtraMaterial.Permission", "You do not have permission to issue this material kind.");

        Warehouse fromWarehouse;

        if (productionExtraPacking.Material.Kind == MaterialKind.Raw)
        {
            fromWarehouse = department.Warehouses.FirstOrDefault(q =>
                q.Type == WarehouseType.RawMaterialStorage
            );
        }
        else
        {
            fromWarehouse = department.Warehouses.FirstOrDefault(q =>
                q.Type == WarehouseType.PackagedStorage
            );
        }
        if (fromWarehouse is null)
            return UserErrors.WarehouseNotFound(MaterialKind.Package);

        var toWarehouse = department.Warehouses.FirstOrDefault(w =>
            w.Type == WarehouseType.Production
        );
        if (toWarehouse is null)
            return Error.NotFound("Production.Warehouse", "Production.Warehouse not found");

        if (batches is null || batches.Count == 0 || productionExtraPacking.Quantity <= 0
            || batches.Any(row => row.BatchId == Guid.Empty || row.Quantity <= 0)
            || batches.Sum(row => row.Quantity) != productionExtraPacking.Quantity)
            return Error.Validation("ExtraMaterial.Quantity", "Select batches covering exactly the approved extra-material quantity.");
        var available = await StockTransferPicking.Load(context, productionExtraPacking.MaterialId, fromWarehouse.Id, productionExtraPacking.UoMId);
        var picks = new List<StockTransferPicking.AvailableShelf>();
        foreach (var selection in batches.GroupBy(row => row.BatchId))
        {
            var selected = StockTransferPicking.Pick(available.Where(row => row.Shelf.MaterialBatchId == selection.Key), selection.Sum(row => row.Quantity));
            if (selected.Sum(row => row.Quantity) != selection.Sum(row => row.Quantity))
                return Error.Conflict("ExtraMaterial.StockChanged", $"Batch {selection.Key} no longer has enough unreserved, approved stock in this store. Reload the request.");
            picks.AddRange(selected);
        }
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(permission))
            return Error.Forbidden("ExtraMaterial.Permission", "Your permission to issue this material was removed.");
        var distributedBatches = new List<MaterialBatch>();
        foreach (var selection in batches.GroupBy(row => row.BatchId))
        {
            var batchRequest = new BatchTransferRequest { BatchId = selection.Key, Quantity = picks.Where(row => row.Shelf.MaterialBatchId == selection.Key).Sum(row => row.PhysicalQuantity) };
            var batch = await context.MaterialBatches.Include(row => row.Checklist).ThenInclude(row => row.Supplier)
                .Include(row => row.Checklist).ThenInclude(row => row.Manufacturer).SingleAsync(row => row.Id == selection.Key);
            var assignedBefore = await context.ShelfMaterialBatches.IgnoreQueryFilters()
                .Where(row => row.MaterialBatchId == batch.Id && row.DeletedAt == null).SumAsync(row => row.Quantity);
            foreach (var pick in picks.Where(row => row.Shelf.MaterialBatchId == selection.Key))
            {
                pick.Shelf.Quantity -= pick.PhysicalQuantity;
                if (pick.Shelf.Quantity == 0) context.ShelfMaterialBatches.Remove(pick.Shelf);
            }
            // Transfer to production arrival is not consumption. Preserve quantities assigned elsewhere.
            batch.QuantityAssigned = assignedBefore - batchRequest.Quantity;
            var movement = new MassMaterialBatchMovement
            {
                BatchId = batch.Id,
                FromWarehouseId = fromWarehouse.Id,
                ToWarehouseId = toWarehouse.Id,
                Quantity = batchRequest.Quantity,
                MovedAt = DateTime.UtcNow,
                MovedById = userId,
            };
            await context.MassMaterialBatchMovements.AddAsync(movement);

            var batchEvent = new MaterialBatchEvent
            {
                BatchId = batch.Id,
                Type = EventType.Moved,
                Quantity = batchRequest.Quantity,
                UserId = userId,
            };
            await context.MaterialBatchEvents.AddAsync(batchEvent);

            var warehouseIds = new List<Guid> { fromWarehouse.Id, toWarehouse.Id };

            var history = await context
                .BinCardInformation.IgnoreQueryFilters()
                .Where(b =>
                    b.MaterialBatch.MaterialId == batch.MaterialId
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

            var balanceAfterIssue = fromBalance - batchRequest.Quantity;
            var balanceAfterReceive = toBalance + batchRequest.Quantity;

            var arNumber = await context
                .MaterialSamplings.Where(s => s.MaterialBatchId == batch.Id)
                .OrderByDescending(s => s.CreatedAt)
                .Select(s => s.ArNumber)
                .FirstOrDefaultAsync();

            var supplier = batch.Checklist?.Supplier?.Name;
            var manufacturer = batch.Checklist?.Manufacturer?.Name;

            var toBinCardEvent = new BinCardInformation
            {
                MaterialBatchId = batch.Id,
                Description = fromWarehouse.Name,
                WayBill = "N/A",
                ArNumber = arNumber ?? "N/A",
                Supplier = supplier,
                Manufacturer = manufacturer,
                QuantityReceived = 0,
                QuantityIssued = batchRequest.Quantity,
                BalanceQuantity = balanceAfterIssue,
                UoMId = batch.UoMId,
                ProductId = productionExtraPacking.ProductionScheduleProduct.ProductId,
                CreatedAt = DateTime.UtcNow,
                CreatedById = userId,
                WarehouseId = fromWarehouse.Id,
            };
            await context.BinCardInformation.AddAsync(toBinCardEvent);

            var fromBinCardEvent = new BinCardInformation
            {
                MaterialBatchId = batch.Id,
                Description = toWarehouse.Name,
                WayBill = "N/A",
                ArNumber = arNumber ?? "N/A",
                Supplier = supplier,
                Manufacturer = manufacturer,
                QuantityReceived = batchRequest.Quantity,
                QuantityIssued = 0,
                BalanceQuantity = balanceAfterReceive,
                UoMId = batch.UoMId,
                ProductId = productionExtraPacking.ProductionScheduleProduct.ProductId,
                CreatedAt = DateTime.UtcNow,
                CreatedById = userId,
                WarehouseId = toWarehouse.Id,
            };
            await context.BinCardInformation.AddAsync(fromBinCardEvent);

            distributedBatches.Add(batch);

        }
        if (toWarehouse.ArrivalLocation == null)
        {
            toWarehouse.ArrivalLocation = new WarehouseArrivalLocation
            {
                WarehouseId = toWarehouse.Id,
                Name = "Default Arrival Location",
                FloorName = "Ground Floor",
                Description = "Automatically created arrival location",
            };
            await context.WarehouseArrivalLocations.AddAsync(toWarehouse.ArrivalLocation);
        }

        toWarehouse.ArrivalLocation.DistributedStockTransferBatches.AddRange(distributedBatches);

        productionExtraPacking.IssuedAt = DateTime.UtcNow;
        productionExtraPacking.IssuedById = userId;
        productionExtraPacking.Status = ProductionExtraPackingStatus.Approved;
        context.ProductionExtraPackings.Update(productionExtraPacking);
        if (!(await CurrentPermissionSet.Load(context, userId)).Contains(permission))
            return Error.Forbidden("ExtraMaterial.Permission", "Your permission to issue this material was removed.");
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<
        Result<IEnumerable<ProductionScheduleReportDto>>
    > GetProductionScheduleSummaryReport(ProductionScheduleReportFilter filter)
    {
        var query = context
            .ProductionScheduleProducts.AsSplitQuery()
            .Include(p => p.Product)
            .Include(p => p.ProductionSchedule)
            .Where(p => !p.Cancelled)
            .AsQueryable();

        if (filter.StartDate.HasValue)
        {
            query = query.Where(p =>
                p.ProductionSchedule.ScheduledStartTime.Date >= filter.StartDate.Value.Date
            );
        }

        if (filter.EndDate.HasValue)
        {
            query = query.Where(p =>
                p.ProductionSchedule.ScheduledEndTime.Date <= filter.EndDate.Value.Date
            );
        }

        if (filter.ProductId != Guid.Empty)
        {
            query = query.Where(p => p.ProductId == filter.ProductId);
        }

        if (filter.MarketTypeId.HasValue)
        {
            query = query.Where(p => p.MarketTypeId == filter.MarketTypeId);
        }

        var productionSchedules = await query.ToListAsync();
        var pricingAgreements = await LoadPricingAgreements(productionSchedules);
        var packPrices = await APP.Services.Costing.EffectiveCostingPrice.Load(context, productionSchedules.Select(item => item.ProductId),
            productionSchedules.Select(item => item.ProductionSchedule.ScheduledStartTime).DefaultIfEmpty(DateTime.UtcNow).Max());
        var baseCurrencyId = await CustomerPricingResolver.BaseCurrencyIdAsync(context);
        var currencyLabels = await CustomerPricingResolver.CurrencyLabelsAsync(context);

        var groupedData = productionSchedules
            .Select(p =>
            {
                var price = ResolveSchedulePrice(p, pricingAgreements, baseCurrencyId, packPrices);
                return new ProductionScheduleReportDto
            {
                Product = mapper.Map<ProductListDto>(p.Product),
                UnitPrice = price.UnitPrice,
                PriceUoM = p.Product.PriceUoM,
                Currency = CustomerPricingResolver.Label(currencyLabels, price.CurrencyId),
                BatchSize = productionSchedules.Sum(productScheduleProduct =>
                    productScheduleProduct.BatchSize == BatchSize.Full
                        ? productScheduleProduct.Product.FullBatchSize
                        : productScheduleProduct.Product.FullBatchSize / 2
                ),
                Batches = productionSchedules.Sum(productScheduleProduct =>
                    productScheduleProduct.BatchSize == BatchSize.Full ? 1m : 0.5m
                ),
                MarketType = mapper.Map<CollectionItemDto>(p.MarketType),
                ActualQuantity =
                    context
                        .FinalPackings.FirstOrDefault(f => f.ProductionScheduleProductId == p.Id)
                        ?.TotalNumberOfBottles
                    ?? 0m,
            };
            })
            .ToList();

        return groupedData;
    }

    public async Task<
        Result<IEnumerable<ProductionScheduleDetailedReportDto>>
    > GetProductionScheduleDetailedReport(ProductionScheduleReportFilter filter)
    {
        var query = context
            .ProductionScheduleProducts.AsSplitQuery()
            .Include(p => p.Product)
            .Include(p => p.ProductionSchedule)
            .Include(p => p.MarketType)
            .Where(p => !p.Cancelled)
            .AsQueryable();

        if (filter.StartDate.HasValue)
        {
            query = query.Where(p =>
                p.ProductionSchedule.ScheduledStartTime.Date >= filter.StartDate.Value.Date
            );
        }

        if (filter.EndDate.HasValue)
        {
            query = query.Where(p =>
                p.ProductionSchedule.ScheduledEndTime.Date <= filter.EndDate.Value.Date
            );
        }

        if (filter.ProductId != Guid.Empty)
        {
            query = query.Where(p => p.ProductId == filter.ProductId);
        }

        var productionSchedules = await query.ToListAsync();
        var pricingAgreements = await LoadPricingAgreements(productionSchedules);
        var packPrices = await APP.Services.Costing.EffectiveCostingPrice.Load(context, productionSchedules.Select(item => item.ProductId),
            productionSchedules.Select(item => item.ProductionSchedule.ScheduledStartTime).DefaultIfEmpty(DateTime.UtcNow).Max());
        var baseCurrencyId = await CustomerPricingResolver.BaseCurrencyIdAsync(context);
        var currencyLabels = await CustomerPricingResolver.CurrencyLabelsAsync(context);

        var report = productionSchedules
            .Select(p =>
            {
                var price = ResolveSchedulePrice(p, pricingAgreements, baseCurrencyId, packPrices);
                var unitPrice = price.UnitPrice;
                var expectedQty =
                    p.BatchSize == BatchSize.Full
                        ? p.Product.FullBatchSize
                        : p.Product.FullBatchSize / 2;
                var actualQty =
                    context
                        .FinalPackings.FirstOrDefault(f => f.ProductionScheduleProductId == p.Id)
                        ?.TotalNumberOfBottles
                    ?? 0m;

                return new ProductionScheduleDetailedReportDto
                {
                    BatchNumber = p.BatchNumber,
                    UnitPrice = unitPrice,
                    PriceUoM = p.Product.PriceUoM,
                    Currency = CustomerPricingResolver.Label(currencyLabels, price.CurrencyId),
                    PackageStyle = p.Product.PackageStyle,
                    ExpectedQuantity = expectedQty,
                    ActualQuantity = actualQty,
                };
            })
            .ToList();

        return report;
    }

    /// <summary>
    /// Bulk-fetches the pricing agreements that could apply to this batch of schedule rows, so
    /// <see cref="ResolveSchedulePrice"/> can price every row without a query each.
    /// </summary>
    private async Task<List<DOMAIN.Entities.Customers.CustomerPricingAgreement>> LoadPricingAgreements(
        List<ProductionScheduleProduct> items
    )
    {
        var withMarket = items
            .Where(item => item.MarketTypeId.HasValue && item.ProductPackingId.HasValue)
            .ToList();
        if (withMarket.Count == 0) return [];

        var customerIds = withMarket.Select(item => item.MarketTypeId!.Value).Distinct().ToList();
        var productIds = withMarket.Select(item => item.ProductId).Distinct().ToList();
        var packingIds = withMarket
            .Select(item => item.ProductPackingId!.Value)
            .Distinct()
            .ToList();

        return await context
            .CustomerPricingAgreements.AsNoTracking()
            .Where(item =>
                customerIds.Contains(item.CustomerId)
                && productIds.Contains(item.ProductId)
                && packingIds.Contains(item.ProductPackingId)
            )
            .ToListAsync();
    }

    /// <summary>
    /// Prices a schedule row with the market/customer's active pricing agreement as of the
    /// scheduled production date, else the product's list price -- via
    /// <see cref="CustomerPricingResolver"/> so this can never disagree with quotation or
    /// production order pricing. The result carries the currency of the price it chose.
    /// </summary>
    private static CustomerPricingResolution ResolveSchedulePrice(
        ProductionScheduleProduct item,
        List<DOMAIN.Entities.Customers.CustomerPricingAgreement> pricingAgreements,
        Guid? baseCurrencyId,
        Func<Guid, Guid?, DateTime, APP.Services.Costing.EffectiveCostingPrice.Selection> packPrices
    )
    {
        var effective = packPrices(item.ProductId, item.ProductPackingId, item.ProductionSchedule.ScheduledStartTime);
        var defaultPrice = effective.HasRevision ? effective.Price : item.Product.Price;
        var listCurrencyId = effective.HasRevision ? effective.CurrencyId : CustomerPricingResolver.ListPriceCurrency(item.Product, baseCurrencyId);
        if (!item.MarketTypeId.HasValue || !item.ProductPackingId.HasValue)
            return new CustomerPricingResolution(defaultPrice, listCurrencyId, false, false, effective.RevisionId);

        var matches = CustomerPricingResolver.ActiveMatches(
            pricingAgreements,
            item.MarketTypeId.Value,
            item.ProductId,
            item.ProductPackingId.Value,
            item.ProductionSchedule.ScheduledStartTime
        );
        return CustomerPricingResolver.Resolve(matches, defaultPrice, listCurrencyId);
    }

    public async Task<Result<List<ForecastMaterialDto>>> ForecastProductionScheduleProduct(
        Guid productId,
        int numberOfBatches,
        Guid productPackingId,
        BatchSize batchSize,
        Guid userId
    )
    {
        var product = await context
            .Products.AsSplitQuery()
            .IgnoreAutoIncludes()
            .Include(product => product.BillOfMaterials)
                .ThenInclude(p => p.BillOfMaterial)
                    .ThenInclude(p => p.Items)
                        .ThenInclude(billOfMaterialItem => billOfMaterialItem.Material)
                            .ThenInclude(m => m.Batches)
            .Include(product => product.BillOfMaterials)
                .ThenInclude(productBillOfMaterial => productBillOfMaterial.BillOfMaterial)
                    .ThenInclude(billOfMaterial => billOfMaterial.Items)
                        .ThenInclude(billOfMaterialItem => billOfMaterialItem.BaseUoM)
            .Include(product => product.BillOfMaterials)
                .ThenInclude(productBillOfMaterial => productBillOfMaterial.BillOfMaterial)
                    .ThenInclude(billOfMaterial => billOfMaterial.Items)
                        .ThenInclude(billOfMaterialItem => billOfMaterialItem.Substitutes.Where(sub => sub.DeletedAt == null))
                            .ThenInclude(sub => sub.SubstituteMaterial)
            .Include(product => product.BillOfMaterials)
                .ThenInclude(productBillOfMaterial => productBillOfMaterial.BillOfMaterial)
                    .ThenInclude(billOfMaterial => billOfMaterial.Items)
                        .ThenInclude(billOfMaterialItem => billOfMaterialItem.Substitutes.Where(sub => sub.DeletedAt == null))
                            .ThenInclude(sub => sub.BaseUoM)
            .Include(product => product.Packages)
                .ThenInclude(productPackage => productPackage.Material)
            .Include(product => product.Packages)
                .ThenInclude(productPackage => productPackage.DirectLinkMaterial)
            .Include(product => product.Packages)
                .ThenInclude(productPackage => productPackage.Substitutes.Where(sub => sub.DeletedAt == null))
                    .ThenInclude(sub => sub.SubstituteMaterial)
            .FirstOrDefaultAsync(p => p.Id == productId);

        if (product is null)
            return ProductErrors.NotFound(productId);

        var activeBoM = product
            .BillOfMaterials.OrderByDescending(p => p.EffectiveDate)
            .FirstOrDefault(p => p.IsActive);

        if (activeBoM is null)
            return Error.NotFound("Product.BoM", "No active bom found for this product");

        var user = await context
            .Users.AsSplitQuery()
            .Include(u => u.Department)
            .FirstOrDefaultAsync(u => u.Id == userId);
        if (user is null)
            return UserErrors.NotFound(userId);

        var department = user.Department;
        if (department is null)
            return Error.NotFound(
                "Product.Department",
                "No department found for this production scheduled"
            );

        if (department == null)
            return Error.NotFound("User.Department", "User has no association to any department");

        if (department.Warehouses.Count == 0)
            return Error.NotFound(
                "User.Warehouse",
                "No raw material warehouse is associated with current user"
            );

        var rawWarehouse = department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.RawMaterialStorage
        );
        if (rawWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No raw material warehouse is associated with current user"
            );

        var productionWarehouse = department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.Production
        );
        if (productionWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No production warehouse is associated with current user"
            );

        var materialIds = activeBoM
            .BillOfMaterial.Items.Select(item => item.MaterialId)
            .Distinct()
            .Concat(product.Packages.Select(p => p.MaterialId))
            .ToList();

        // Each BOM line's main material and its substitutes, which production may choose when the batch starts.
        var rawIds = activeBoM.BillOfMaterial.Items.SelectMany(item => item.Substitutes.Where(sub => sub.DeletedAt == null)
            .Select(sub => sub.SubstituteMaterialId).Prepend(item.MaterialId)).Distinct().ToList();
        var rawMaterialDepartments = await context
            .MaterialDepartments.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(m => m.UoM)
            .Include(m => m.DensityUoM)
            .Include(m => m.Material)
            .Where(m => rawIds.Contains(m.MaterialId) && m.DepartmentId == department.Id && !m.DeletedAt.HasValue)
            .ToDictionaryAsync(k => k.MaterialId, v => v);

        // Free stock by the allocator's rule, in the department's unit: see StoreStock.
        var rawStock = await StoreStock.Measure(context, rawWarehouse.Id, rawMaterialDepartments.ToDictionary(
            entry => entry.Key, entry => ((string?)entry.Value.UoM?.Symbol, MaterialDensity.Verified(entry.Value))));

        var forecastQuantityByMaterial = new Dictionary<Guid, decimal>();
        foreach (var item in activeBoM.BillOfMaterial.Items.Where(item => rawMaterialDepartments.ContainsKey(item.MaterialId)))
        {
            var sourceQuantity = batchSize == BatchSize.Full ? item.PrescribedQuantity : item.PrescribedQuantity / 2;
            var link = rawMaterialDepartments[item.MaterialId];
            var quantity = MaterialDensity.ConvertBomQuantity(sourceQuantity, item.BaseUoM?.Symbol, link, item.UseDensityConversion);
            if (quantity is null or <= 0)
                return Error.Validation("Production.Materials", $"{item.Material.Name}: count it by mass, or by volume with a positive density in g/mL, before forecasting this BOM.");
            forecastQuantityByMaterial[item.MaterialId] = quantity.Value;
        }

        ForecastMaterialDto RawRow(DOMAIN.Entities.Materials.Material material, decimal quantityNeeded, DOMAIN.Entities.Materials.Material mainOf = null)
        {
            var stock = rawStock.GetValueOrDefault(material.Id, StoreStockLevel.None);
            return new ForecastMaterialDto
            {
                Material = mapper.Map<MaterialDto>(material),
                QuantityNeeded = quantityNeeded * numberOfBatches,
                QuantityOnHand = stock.OnHand,
                ExpiredQuantity = stock.Expired,
                UnavailableQuantity = stock.Unavailable,
                UsableQuantity = stock.Usable,
                ReservedQuantity = stock.Held,
                FreeQuantity = stock.Free,
                UoM = mapper.Map<UnitOfMeasureDto>(rawMaterialDepartments[material.Id].UoM),
                IsSubstitute = mainOf is not null,
                SubstituteFor = mainOf is null ? null : mapper.Map<MaterialDto>(mainOf),
            };
        }

        var materialDetails = new List<ForecastMaterialDto>();
        foreach (var item in activeBoM.BillOfMaterial.Items.Where(i => rawMaterialDepartments.ContainsKey(i.MaterialId)))
        {
            materialDetails.Add(RawRow(item.Material, forecastQuantityByMaterial.GetValueOrDefault(item.MaterialId)));
            // A substitute uses its own BOM quantity when it has one (it may differ in strength), else the main line's.
            foreach (var sub in item.Substitutes.Where(sub => sub.DeletedAt == null && rawMaterialDepartments.ContainsKey(sub.SubstituteMaterialId)))
            {
                var link = rawMaterialDepartments[sub.SubstituteMaterialId];
                // A substitute without a quantity of its own cannot be used: it may differ in strength or water content,
                // so the main line's quantity is never borrowed. It is still listed, with the reason.
                if (sub.PrescribedQuantity is not > 0)
                {
                    var unusable = RawRow(sub.SubstituteMaterial ?? link.Material, 0, item.Material);
                    unusable.SubstituteUnavailableReason = "No quantity of its own on the product BOM. Set it on the BOM to use it.";
                    materialDetails.Add(unusable);
                    continue;
                }
                var own = batchSize == BatchSize.Full ? sub.PrescribedQuantity.Value : sub.PrescribedQuantity.Value / 2;
                var need = MaterialDensity.ConvertBomQuantity(own, (sub.BaseUoM ?? item.BaseUoM)?.Symbol, link, item.UseDensityConversion);
                if (need is null or <= 0) continue;
                materialDetails.Add(RawRow(sub.SubstituteMaterial ?? link.Material, need.Value, item.Material));
            }
        }

        var packingWarehouse = department.Warehouses.FirstOrDefault(i =>
            i.Type == WarehouseType.PackagedStorage
        );
        if (packingWarehouse is null)
            return Error.NotFound(
                "User.Warehouse",
                "No packing material warehouse is associated with current user"
            );

        var packageIds = product.Packages.SelectMany(package => package.Substitutes.Where(sub => sub.DeletedAt == null)
            .Select(sub => sub.SubstituteMaterialId).Prepend(package.MaterialId)).Distinct().ToList();
        var packageMaterialDepartments = await context
            .MaterialDepartments.AsSplitQuery()
            .IgnoreQueryFilters()
            .Include(m => m.UoM)
            .Include(m => m.Material)
            .Where(m => packageIds.Contains(m.MaterialId) && m.DepartmentId == department.Id && !m.DeletedAt.HasValue)
            .ToDictionaryAsync(k => k.MaterialId, v => v);

        var packingStock = await StoreStock.Measure(context, packingWarehouse.Id, packageMaterialDepartments.ToDictionary(
            entry => entry.Key, entry => ((string?)entry.Value.UoM?.Symbol, (decimal?)null)));

        var packageMaterialDetails = ProductPackagingSelection.ForStyle(product.Packages, productPackingId)
            .Where(p =>
                p.ProductPackingId == productPackingId
                || !p.ProductPackingId.HasValue
                    && packageMaterialDepartments.ContainsKey(p.MaterialId)
            )
            .SelectMany(item =>
            {
                ForecastMaterialDto Row(DOMAIN.Entities.Materials.Material material, decimal prescribed, DOMAIN.Entities.Materials.Material mainOf = null)
                {
                    var stock = packingStock.GetValueOrDefault(material.Id, StoreStockLevel.None);
                    var quantityNeeded = batchSize == BatchSize.Full ? prescribed + item.Loose : prescribed / 2 + item.Loose;
                    return new ForecastMaterialDto
                    {
                        Material = mapper.Map<MaterialDto>(material),
                        QuantityNeeded = quantityNeeded * numberOfBatches,
                        QuantityOnHand = stock.OnHand,
                        ExpiredQuantity = stock.Expired,
                        UnavailableQuantity = stock.Unavailable,
                        UsableQuantity = stock.Usable,
                        ReservedQuantity = stock.Held,
                        FreeQuantity = stock.Free,
                        UoM = mapper.Map<UnitOfMeasureDto>(packageMaterialDepartments[material.Id].UoM),
                        IsSubstitute = mainOf is not null,
                        SubstituteFor = mainOf is null ? null : mapper.Map<MaterialDto>(mainOf),
                    };
                }
                // The main packaging material, then each substitute right below it.
                return item.Substitutes.Where(sub => sub.DeletedAt == null && packageMaterialDepartments.ContainsKey(sub.SubstituteMaterialId))
                    .Select(sub => Row(sub.SubstituteMaterial ?? packageMaterialDepartments[sub.SubstituteMaterialId].Material, sub.PrescribedQuantity ?? item.PrescribedQuantity, item.Material))
                    .Prepend(Row(item.Material, item.PrescribedQuantity));
            })
            .ToList();

        return materialDetails.Concat(packageMaterialDetails).ToList();
    }
}

/// <summary>Raised inside the production start when the materials cannot be reserved as asked; carries the reason.</summary>
internal sealed class ProductionStartRefused(Error error) : InvalidOperationException(error.Description)
{
    public Error Error { get; } = error;
}

/// <summary>What is recorded against a scheduled batch, by kind, counting deleted records too (they still hold the row).</summary>
internal static class ProductionScheduleProductAttachments
{
    internal static async Task<List<string>> Find(ApplicationDbContext context, Guid batchId)
    {
        var found = new List<string>();
        async Task Check<T>(string label, System.Linq.Expressions.Expression<Func<T, bool>> refersToBatch) where T : class
        {
            if (await context.Set<T>().IgnoreQueryFilters().AsNoTracking().AnyAsync(refersToBatch)) found.Add(label);
        }
        await Check<ProductionActivity>("a production run (started earlier)", item => item.ProductionScheduleProductId == batchId);
        await Check<DOMAIN.Entities.Requisitions.Requisition>("requisitions", item => item.ProductionScheduleProductId == batchId);
        await Check<MaterialBatchReservedQuantity>("reserved stock", item => item.ProductionScheduleProductId == batchId);
        await Check<ProductionMaterialConfiguration>("an applied material configuration", item => item.ProductionScheduleProductId == batchId);
        await Check<DOMAIN.Entities.ProductionSchedules.StockTransfers.StockTransfer>("stock transfers", item => item.ProductionScheduleProductId == batchId);
        await Check<SwapRequest>("swap requests", item => item.ProductionScheduleProductId == batchId);
        await Check<BatchManufacturingRecord>("a batch manufacturing record", item => item.ProductionScheduleProductId == batchId);
        await Check<BatchPackagingRecord>("a batch packaging record", item => item.ProductionScheduleProductId == batchId);
        await Check<DOMAIN.Entities.AnalyticalTestRequests.AnalyticalTestRequest>("analytical test requests", item => item.ProductionScheduleProductId == batchId);
        await Check<ProductionExtraPacking>("extra packing requests", item => item.ProductionScheduleProductId == batchId);
        await Check<FinalPacking>("final packing", item => item.ProductionScheduleProductId == batchId);
        await Check<MaterialReturnNote>("material return notes", item => item.ProductionScheduleProductId == batchId);
        await Check<ProductionMaterialRepair>("material repairs", item => item.ProductionScheduleProductId == batchId);
        await Check<IssuedMaterialRepair>("issued material repairs", item => item.ProductionScheduleProductId == batchId);
        await Check<ProductionUnstartRepair>("an unstart repair", item => item.BatchId == batchId);
        await Check<ReservationRepair>("a reservation repair", item => item.BatchId == batchId);
        return found;
    }
}
