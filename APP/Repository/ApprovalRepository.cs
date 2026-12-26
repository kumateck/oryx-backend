using System.Data;
using System.Linq.Expressions;
using APP.Extensions;
using APP.IRepository;
using APP.Repository.QcWorksheets;
using APP.Services.Leave;
using APP.Services.Approvals;
using APP.Services.Authorization;
using APP.Services.Production;
using APP.Services.ProductionActivityStepEventPublisher;
using APP.Services.QcWorksheets;
using APP.Utils;
using APP.Services.Forms;
using APP.Services.Formulas;
using Microsoft.AspNetCore.Http;
using APP.Services;
using AutoMapper;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Customers;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.JobRequests;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payments;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.Performance;
using DOMAIN.Entities.ProductionOrders;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProformaInvoices;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Procurement.Suppliers;
using DOMAIN.Entities.QcWorksheets;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.Shipments;
using DOMAIN.Entities.StaffRequisitions;
using DOMAIN.Entities.StockAdjustments;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using SHARED;

namespace APP.Repository;

public class ApprovalRepository(
    ApplicationDbContext context,
    IMapper mapper,
    UserManager<User> userManager,
    IMemoryCache cache,
    ILogger<ApprovalRepository> logger,
    IServiceProvider serviceProvider,
    IProductionActivityStepEventPublisher stepEventPublisher,
    IFormulaCalculationClient calculationClient = null,
    IHttpContextAccessor httpContextAccessor = null
) : IApprovalRepository
{
    public async Task<Result<Guid>> CreateApproval(CreateApprovalRequest request, Guid userId)
    {
        var validation = ApprovalConfigurationValidator.Validate(request);
        if (!validation.IsSuccess)
            return Result.Failure<Guid>(validation.Errors);
        var assignees = await ApprovalConfigurationValidator.ValidateAssignees(context, request);
        if (assignees.IsFailure) return Result.Failure<Guid>(assignees.Errors);

        if (
            await context.Approvals.FirstOrDefaultAsync(a => a.ItemType == request.ItemType)
            is not null
        )
        {
            return Error.Validation("Approval", "Approval for this type already exists");
        }

        var approval = mapper.Map<Approval>(request);
        approval.CreatedById = userId;
        await context.Approvals.AddAsync(approval);
        await context.SaveChangesAsync();

        return approval.Id;
    }

    public async Task<Result<ApprovalDto>> GetApproval(Guid approvalId)
    {
        var approval = await context
            .Approvals.AsSplitQuery()
            .Include(a => a.ApprovalStages)
                .ThenInclude(a => a.User)
            .Include(a => a.ApprovalStages)
                .ThenInclude(s => s.Role)
            .FirstOrDefaultAsync(a => a.Id == approvalId);

        return approval is null
            ? Error.NotFound("Approval.NotFound", "Approval was not found")
            : mapper.Map<ApprovalDto>(approval);
    }

    public async Task<Result<Paginateable<IEnumerable<ApprovalDto>>>> GetApprovals(
        int page,
        int pageSize,
        string searchQuery
    )
    {
        var query = context
            .Approvals.AsSplitQuery()
            .Include(a => a.ApprovalStages)
                .ThenInclude(s => s.User)
            .Include(a => a.ApprovalStages)
                .ThenInclude(s => s.Role)
            .AsQueryable();

        if (!string.IsNullOrEmpty(searchQuery))
        {
            query = query.WhereSearch(searchQuery, a => a.ItemType.ToString());
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<ApprovalDto>
        );
    }

    public async Task<Result> UpdateApproval(
        CreateApprovalRequest request,
        Guid approvalId,
        Guid userId
    )
    {
        var validation = ApprovalConfigurationValidator.Validate(request);
        if (!validation.IsSuccess)
            return validation;
        var assignees = await ApprovalConfigurationValidator.ValidateAssignees(context, request);
        if (assignees.IsFailure) return assignees;

        try
        {
            // A signature made while this runs stops the save, so a signed stage never shows an approver who did not hold it.
            await using var transaction = context.Database.IsRelational() && context.Database.CurrentTransaction is null
                ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
            if (!(await CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanEditApprovalWorkflow))
                return Error.Forbidden("Approval.Permission", "You do not have permission to edit approval workflows.");
            var existingApproval = await context.Approvals.FirstOrDefaultAsync(a => a.Id == approvalId);
            if (existingApproval is null)
            {
                return Error.NotFound("Approval.NotFound", "Approval was not found");
            }

            if (await context.Approvals.AnyAsync(item => item.Id != approvalId && item.ItemType == request.ItemType))
                return Error.Validation("Approval", "Approval for this type already exists");

            var sameDocuments = existingApproval.ItemType == request.ItemType;
            mapper.Map(request, existingApproval);
            existingApproval.LastUpdatedById = userId;

            context.Approvals.Update(existingApproval);
            var reassigned = sameDocuments
                ? await PendingApprovalAssignees.Update(context, approvalId, request.ApprovalStages) : 0;
            await context.SaveChangesAsync();
            if (transaction is not null) await transaction.CommitAsync();
            logger.LogInformation("Approval workflow {ItemType} was updated by {UserId}; {Count} waiting documents have new approvers.",
                request.ItemType, userId, reassigned);
            return Result.Success();
        }
        catch (Exception error) when (ApprovalDecision.IsConflict(error))
        {
            context.ChangeTracker.Clear();
            return Error.Conflict("Approval.Changed", "Someone decided a waiting document while you were saving. Save the approval again.");
        }
    }

    public Task<List<RequiredApprovalDto>> GetRequiredDocuments() => APP.Services.Approvals.RequiredApprovals.Status(context);

    public async Task<Result> DeleteApproval(Guid approvalId, Guid userId)
    {
        var approval = await context.Approvals.FirstOrDefaultAsync(a => a.Id == approvalId);
        if (approval is null)
        {
            return Error.NotFound("Approval.NotFound", "Approval was not found");
        }

        approval.DeletedAt = DateTime.UtcNow;
        approval.LastDeletedById = userId;
        context.Approvals.Update(approval);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> ApproveItem(
        string modelType,
        Guid modelId,
        Guid userId,
        List<Guid> roleIds,
        string comments = null,
        int? contentRevision = null
    )
    {
        if (modelType == "StockRequisition" && context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => ApproveItem(modelType, modelId, userId, roleIds, comments, contentRevision));
        if (modelType == "StockRequisition")
        {
            var revision = await context.Requisitions.Where(item => item.Id == modelId).Select(item => item.ContentRevision).SingleOrDefaultAsync();
            if ((revision > 0 || contentRevision.HasValue) && contentRevision != revision)
                return Error.Conflict("Approval.StaleRevision", "This stock requisition was repaired. Reload and review its current quantities before deciding.");
        }

        if (modelType == StockRequisitionIssueApprovalHandler.ModelType)
            return Error.Conflict("StockRequisitionIssue.Review", "Issued stock is checked on its review: confirm or return it from Pending reviews.");

        // Rebuilt QC module. The handler refuses unless the caller re-authenticated during
        // this request, so reaching this through the generic approval endpoint cannot sign
        // a QC document — see IQcReauthContext.
        if (QcWorksheetModelTypes.IsQcWorksheetModelType(modelType))
            return await QcApprovalHandler.ApproveAsync(
                context,
                serviceProvider.GetService<IQcReauthContext>(),
                modelType, modelId, userId, roleIds, comments);

        switch (modelType)
        {
            case nameof(Response):
            try
            {
                await using var responseApprovalTransaction = context.Database.IsRelational()
                    && context.Database.CurrentTransaction is null
                    ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
                var response = await context
                    .Responses.IgnoreQueryFilters()
                    .AsSplitQuery()
                    .Include(lr => lr.Approvals)
                    .Include(response => response.MaterialBatch)
                    .Include(response => response.BatchManufacturingRecord)
                        .ThenInclude(b => b.ProductionScheduleProduct)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (response is null)
                    return Error.Validation("Response.NotFound", $"Response {modelId} not found.");

                if (response.Approved || response.Rejected)
                    return Error.Conflict("Response.ApprovalClosed", "This response approval is closed.");
                if (APP.Services.Forms.PendingCertificateService.DecisionError(response, contentRevision) is { } changeError)
                    return changeError;

                var currentResponseApprovals = ResponseApprovalRoundManager.Current(
                    response.Approvals
                );
                if (!currentResponseApprovals.Any(stage => stage.Required))
                    return Error.Conflict("Response.RequiredApproval",
                        "This response round has no required approver. Configure the Response workflow and use the audited revision process.");

                if (ApprovalDecision.DelegatedOwnWork([response.CreatedById], userId, CallerId) is { } own) return own;
                var stageToApproveRe = await PendingApprovalQueries.CurrentStage(context, response, currentResponseApprovals,
                    userId, roleIds, CallerId);
                if (stageToApproveRe is null)
                    return Error.Validation("Approval.Unauthorized", "You are not authorized to decide this response at this time.");

                var reportingReview = await ProductAssayReportingRuntime.PrepareApproval(context, response, userId,
                    calculationClient, httpContextAccessor?.HttpContext?.Request.Headers.IfMatch.ToString());
                if (reportingReview.IsFailure) return reportingReview;
                if (!(await APP.Services.Authorization.CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanApproveResponse))
                    return Error.Forbidden("Response.Permission", "Your certificate approval permission changed. Reload before approving.");

                var now = DateTime.UtcNow;
                var allRequiredReApproved = ApprovalSteps.Decide(currentResponseApprovals, stageToApproveRe, ApprovalStatus.Approved,
                    userId, comments, now);

                if (allRequiredReApproved)
                {
                    var finalApproval = await ResponseFinalApproval.ApplyAsync(
                        context, response, userId);
                    if (!finalApproval.IsSuccess)
                        return finalApproval;
                }
                else
                    await ApprovalRoutingNotice.Stage(context, nameof(Response), response.Id, "Test result",
                        [response.CheckedById, response.CreatedById], currentResponseApprovals, now);
                if (!(await APP.Services.Authorization.CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanApproveResponse))
                    return Error.Forbidden("Response.Permission", "Your certificate approval permission changed. Reload before approving.");
                await context.SaveChangesAsync();

                if (!(await APP.Services.Authorization.CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanApproveResponse))
                    return Error.Forbidden("Response.Permission", "Your certificate approval permission changed. Reload before approving.");
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = response.Id,
                    }
                );
                if (responseApprovalTransaction is not null) await responseApprovalTransaction.CommitAsync();

                if (allRequiredReApproved && response.ProductionActivityStepId.HasValue)
                {
                    await stepEventPublisher.PublishStatusChanged(
                        response.ProductionActivityStepId.Value,
                        ProductionStatus.Completed,
                        userId
                    );
                }

                return Result.Success();
            }
            catch (Exception error) when (ApprovalDecision.IsConflict(error))
            {
                context.ChangeTracker.Clear();
                return Error.Conflict("Response.ApprovalChanged", "Another decision changed this approval. Reload the response before trying again.");
            }

            case nameof(StockAdjustment):
                return await DecideStockAdjustment(modelId, userId, roleIds, comments, ApprovalStatus.Approved);

            default:
                return await ApprovalDecision.Make(context, modelType, modelId, userId, roleIds, comments, ApprovalStatus.Approved, CallerId);
        }
    }

    /// <summary>Who is signed in. It differs from the approver when they decide for someone who delegated to them.</summary>
    private Guid? CallerId => Guid.TryParse(httpContextAccessor?.HttpContext?.Items["Sub"] as string, out var caller) ? caller : null;

    public async Task<Result> RejectItem(
        string modelType,
        Guid modelId,
        Guid userId,
        List<Guid> roleIds,
        string comments = null,
        ResponseRejectionOutcome? responseOutcome = null,
        int? contentRevision = null
    )
    {
        if (modelType == "StockRequisition" && context.Database.IsRelational() && context.Database.CurrentTransaction is null)
            return await ProductionMaterialTransaction.Run(context, () => RejectItem(modelType, modelId, userId, roleIds, comments, responseOutcome, contentRevision));
        if (modelType == "StockRequisition")
        {
            var revision = await context.Requisitions.Where(item => item.Id == modelId).Select(item => item.ContentRevision).SingleOrDefaultAsync();
            if ((revision > 0 || contentRevision.HasValue) && contentRevision != revision)
                return Error.Conflict("Approval.StaleRevision", "This stock requisition was repaired. Reload and review its current quantities before deciding.");
        }

        if (modelType == StockRequisitionIssueApprovalHandler.ModelType)
            return Error.Conflict("StockRequisitionIssue.Review", "Issued stock is checked on its review: confirm or return it from Pending reviews.");

        // Rebuilt QC module — same re-authentication gate as ApproveItem above.
        if (QcWorksheetModelTypes.IsQcWorksheetModelType(modelType))
            return await QcApprovalHandler.RejectAsync(
                context,
                serviceProvider.GetService<IQcReauthContext>(),
                modelType, modelId, userId, roleIds, comments);

        switch (modelType)
        {
            case nameof(Response):
            try
            {
                if (string.IsNullOrWhiteSpace(comments) || comments.Length > 2000)
                    return Error.Validation("Response.RejectionReason", "QA must record a reason of at most 2000 characters.");
                if (responseOutcome.HasValue && !Enum.IsDefined(responseOutcome.Value))
                    return Error.Validation("Response.RejectionOutcome", "Select rework or disposal.");
                await using var responseDecision = context.Database.IsRelational()
                    ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable) : null;
                var response = await context
                    .Responses.AsSplitQuery()
                    .Include(lr => lr.Approvals)
                    .Include(response => response.MaterialBatch)
                    .Include(response => response.BatchManufacturingRecord)
                        .ThenInclude(b => b.ProductionScheduleProduct)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (response is null)
                    return Error.Validation("Response.NotFound", $"Response {modelId} not found.");
                if (response.Approved || response.Rejected)
                    return Error.Conflict("Response.ApprovalClosed", "This response approval is closed.");
                if (APP.Services.Forms.PendingCertificateService.DecisionError(response, contentRevision) is { } changeError)
                    return changeError;
                if ((response.MaterialBatchId.HasValue || response.BatchManufacturingRecordId.HasValue)
                    && !responseOutcome.HasValue)
                    return Error.Validation("Response.RejectionOutcome", "Select rework or disposal.");
                if (responseOutcome == ResponseRejectionOutcome.Rework
                    && !response.MaterialBatchId.HasValue && !response.BatchManufacturingRecordId.HasValue)
                    return Error.Validation("Response.ReworkSubject", "Rework requires a material or product batch.");

                var currentResponseApprovals = ResponseApprovalRoundManager.Current(
                    response.Approvals
                );
                if (ApprovalDecision.DelegatedOwnWork([response.CreatedById], userId, CallerId) is { } own) return own;
                var stageToApproveRe = await PendingApprovalQueries.CurrentStage(context, response, currentResponseApprovals,
                    userId, roleIds, CallerId);
                if (stageToApproveRe is null)
                    return Error.Validation("Approval.Unauthorized", "You are not authorized to decide this response at this time.");

                ApprovalSteps.Decide(currentResponseApprovals, stageToApproveRe, ApprovalStatus.Rejected, userId, comments, DateTime.UtcNow);
                response.Approved = false;
                response.Rejected = true;
                response.RejectionOutcome = responseOutcome ?? ResponseRejectionOutcome.Disposed;

                if (response.MaterialBatchId.HasValue)
                {
                    var batch = response.MaterialBatch;
                    if (batch is null)
                        return Error.NotFound(
                            "Response.BatchNotFound",
                            $"Response batch in {response.MaterialBatchId} not found."
                        );
                    batch.Status = response.RejectionOutcome == ResponseRejectionOutcome.Rework
                        ? BatchStatus.Frozen : BatchStatus.Rejected;
                    context.MaterialBatches.Update(batch);

                    if (response.RejectionOutcome == ResponseRejectionOutcome.Disposed)
                        await context.MaterialRejects.AddAsync(new MaterialReject
                        {
                            MaterialBatchId = response.MaterialBatch.Id,
                            ResponseId = response.Id,
                            Reason = comments,
                        });
                }

                if (response.BatchManufacturingRecordId.HasValue)
                {
                    var bmr = response.BatchManufacturingRecord;
                    if (bmr is null)
                        return Error.NotFound(
                            "Response.BmrNotFound",
                            $"Response bmr in {response.MaterialBatchId} not found."
                        );
                    bmr.Status = response.RejectionOutcome == ResponseRejectionOutcome.Rework
                        ? BatchManufacturingStatus.Quarantine : BatchManufacturingStatus.Rejected;
                    context.BatchManufacturingRecords.Update(bmr);
                }

                if (response.RejectionOutcome == ResponseRejectionOutcome.Rework)
                {
                    var parent = await context.ResponseReworkTasks.AsNoTracking()
                        .SingleOrDefaultAsync(item => item.NewResponseId == response.Id);
                    context.ResponseReworkTasks.Add(new ResponseReworkTask
                    {
                        Id = Guid.NewGuid(), SourceResponseId = response.Id,
                        RootResponseId = parent?.RootResponseId ?? response.Id,
                        MaterialBatchId = response.MaterialBatchId,
                        BatchManufacturingRecordId = response.BatchManufacturingRecordId,
                        Reason = comments.Trim(), RequestedById = userId,
                        RequestedAt = DateTime.UtcNow, CreatedAt = DateTime.UtcNow,
                        CreatedById = userId
                    });
                    if (parent is not null)
                    {
                        var trackedParent = await context.ResponseReworkTasks.SingleAsync(item => item.Id == parent.Id);
                        trackedParent.Status = ResponseReworkStatus.Rejected;
                        trackedParent.CompletedAt = DateTime.UtcNow;
                    }
                }
                else
                {
                    var parent = await context.ResponseReworkTasks
                        .SingleOrDefaultAsync(item => item.NewResponseId == response.Id);
                    if (parent is not null)
                    {
                        parent.Status = ResponseReworkStatus.Rejected;
                        parent.CompletedAt = DateTime.UtcNow;
                    }
                }

                context.ApprovalActionLogs.Add(new ApprovalActionLog
                {
                    UserId = userId,
                    ModelId = response.Id,
                    Status = ApprovalStatus.Rejected,
                    CreatedAt = DateTime.UtcNow,
                    Comments = comments,
                });
                ApprovalDecision.TellRequester(context, nameof(Response), response.Id, "Test result", [response.CreatedById], CallerId ?? userId, comments);
                await context.SaveChangesAsync();
                if (responseDecision is not null) await responseDecision.CommitAsync();
                break;
            }
            catch (Exception error) when (ApprovalDecision.IsConflict(error))
            {
                context.ChangeTracker.Clear();
                return Error.Conflict("Response.ApprovalChanged", "Another decision changed this approval. Reload the response before trying again.");
            }

            case nameof(StockAdjustment):
                return await DecideStockAdjustment(modelId, userId, roleIds, comments, ApprovalStatus.Rejected);

            default:
                return await ApprovalDecision.Make(context, modelType, modelId, userId, roleIds, comments, ApprovalStatus.Rejected, CallerId);
        }

        return Result.Success();
    }

    private Task<Result> DecideStockAdjustment(
        Guid modelId, Guid assigneeId, List<Guid> roleIds, string comments, ApprovalStatus decision
    ) => ProductionMaterialTransaction.Run(context, async () =>
    {
        var stockAdjustment = await context.StockAdjustments.Include(item => item.Approvals)
            .SingleOrDefaultAsync(item => item.Id == modelId);
        if (stockAdjustment is null)
            return Error.NotFound("StockAdjustment.NotFound", "Stock adjustment not found.");
        if (stockAdjustment.Approved || stockAdjustment.Approvals.Any(stage => stage.Status == ApprovalStatus.Rejected))
            return Error.Conflict("StockAdjustment.Decided", "This stock adjustment has already been decided.");

        // For delegated decisions, the caller needs the permission and the principal needs the assignment.
        var actorId = CallerId ?? assigneeId;
        var pending = await PendingApprovalQueries.For(context, assigneeId, roleIds, actorId);
        if (!await pending.StockAdjustments.AnyAsync(item => item.Id == modelId))
            return Error.Forbidden("Approval.Unauthorized", "You are not assigned to approve this stock adjustment.");

        if (ApprovalDecision.DelegatedOwnWork([stockAdjustment.CreatedById], assigneeId, actorId) is { } own) return own;
        var stage = await PendingApprovalQueries.CurrentStage(context, stockAdjustment, stockAdjustment.Approvals,
            assigneeId, roleIds, actorId);
        if (stage is null)
            return Error.Forbidden("Approval.Unauthorized", "You are not assigned to this approval level.");

        var key = decision == ApprovalStatus.Approved
            ? PermissionKeys.CanApprovePendingApproval : PermissionKeys.CanRejectPendingApproval;
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(key))
            return Error.Forbidden("Approval.Permission", "You do not have permission to make this stock adjustment decision.");

        var now = DateTime.UtcNow;
        // Several roles may share a level here, and one of them is enough.
        stockAdjustment.Approved = ApprovalSteps.Decide(stockAdjustment.Approvals, stage, decision, assigneeId, comments, now, alternatives: true);

        context.ApprovalActionLogs.Add(new ApprovalActionLog
        {
            UserId = assigneeId, Comments = comments, Status = decision, ModelId = modelId, CreatedAt = now,
        });
        if (stockAdjustment.Approved)
            return await serviceProvider.GetRequiredService<IStockAdjustmentRepository>()
                .ApplyStockAdjustment(modelId, assigneeId);
        if (decision == ApprovalStatus.Rejected)
            ApprovalDecision.TellRequester(context, nameof(StockAdjustment), modelId, $"Stock adjustment {stockAdjustment.AdjustmentNumber}",
                [stockAdjustment.CreatedById], actorId, comments);
        else
            await ApprovalRoutingNotice.Stage(context, nameof(StockAdjustment), modelId, $"Stock adjustment {stockAdjustment.AdjustmentNumber}",
                [stockAdjustment.CreatedById], stockAdjustment.Approvals, now);

        await context.SaveChangesAsync();
        return Result.Success();
    });

    public async Task<List<ApprovalEntity>> GetEntitiesRequiringApproval(
        Guid userId,
        List<Guid> roleIds,
        string modelType,
        Guid? viewerId = null
    )
    {
        if (string.IsNullOrWhiteSpace(modelType)) modelType = null;
        var entitiesRequiringApproval = new List<ApprovalEntity>();
        var pending = await PendingApprovalQueries.For(context, userId, roleIds ?? [], viewerId);

        if (modelType is null or nameof(StockDiscrepancy))
        {
            var reports = await pending.StockDiscrepancies.AsSplitQuery()
                .Include(item => item.ShelfMaterialBatch).ThenInclude(shelf => shelf.MaterialBatch)
                .Include(item => item.Approvals)
                .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                .ToListAsync();
            entitiesRequiringApproval.AddRange(reports.Select(item => new ApprovalEntity
            {
                ModelType = nameof(StockDiscrepancy),
                Id = item.Id,
                Code = item.ShelfMaterialBatch?.MaterialBatch?.BatchNumber ?? "Unnumbered batch",
                CreatedAt = item.CreatedAt,
                Department = mapper.Map<DepartmentDto>(item.CreatedBy?.Department),
                RequestedBy = mapper.Map<UserDto>(item.CreatedBy),
                ApprovalLogs = GetApprovalLogs(item.Id),
            }));
        }

        if (modelType is null or nameof(ShipmentDiscrepancy))
        {
            var discrepancies = await pending.ShipmentDiscrepancies.AsSplitQuery()
                .Include(item => item.Approvals)
                .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                .Include(item => item.ShipmentDocument)
                .ToListAsync();
            entitiesRequiringApproval.AddRange(discrepancies.Select(item => new ApprovalEntity
            {
                ModelType = nameof(ShipmentDiscrepancy),
                Id = item.Id,
                Code = item.ShipmentDocument?.Code ?? "Unnumbered shipment",
                CreatedAt = item.CreatedAt,
                Department = mapper.Map<DepartmentDto>(item.CreatedBy?.Department),
                RequestedBy = mapper.Map<UserDto>(item.CreatedBy),
                ApprovalLogs = GetApprovalLogs(item.Id),
            }));
        }

        // Issued stock is checked on its document review (Pending reviews), not in the approval queue.

        // 1. Get Purchase Orders requiring approval
        if (modelType is null or "PurchaseOrder")
        {
            var purchaseOrders = await pending.PurchaseOrders.AsSplitQuery()
                .Include(po => po.Approvals)
                    .ThenInclude(responsibleApprovalStage => responsibleApprovalStage.ApprovedBy)
                .Include(po => po.CreatedBy)
                    .ThenInclude(po => po.Department)
                .ToListAsync();

            foreach (var po in purchaseOrders)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(PurchaseOrder),
                        Id = po.Id,
                        CreatedAt = po.CreatedAt,
                        Department = mapper.Map<DepartmentDto>(po.CreatedBy?.Department),
                        Code = po.Code,
                        RequestedBy = mapper.Map<UserDto>(po.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(po.Id),
                    }
                );
            }

        }

        // 2. Get Requisitions requiring approval
        if (modelType is null or "StockRequisition" or "TrialRequisition" or "PurchaseRequisition")
        {
            var requisitions = await pending.Requisitions.AsSplitQuery()
                .Include(p => p.Department)
                .Include(p => p.CreatedBy)
                .Include(po => po.Approvals)
                    .ThenInclude(responsibleApprovalStage => responsibleApprovalStage.ApprovedBy)
                .Include(po => po.CreatedBy)
                    .ThenInclude(po => po.Department)
                .Include(r => r.ProductionScheduleProduct)
                    .ThenInclude(batch => batch.Product)
                .Include(r => r.RndTrialBatch)
                    .ThenInclude(trial => trial.RndProject)
                .ToListAsync();

            foreach (var r in requisitions)
            {
                if (r.RequisitionType == RequisitionType.Stock)
                {
                    entitiesRequiringApproval.Add(
                        new ApprovalEntity
                        {
                            ModelType = "StockRequisition",
                            ContentRevision = r.ContentRevision,
                            Id = r.Id,
                            CreatedAt = r.CreatedAt,
                            Department = mapper.Map<DepartmentDto>(r.CreatedBy?.Department),
                            Code = r.Code,
                            BatchNumber = r.ProductionScheduleProduct?.BatchNumber ?? r.RndTrialBatch?.BatchCode,
                            ProductName = r.ProductionScheduleProduct?.Product?.Name ?? r.RndTrialBatch?.RndProject?.Title,
                            RequestedBy = mapper.Map<UserDto>(r.CreatedBy),
                            ApprovalLogs = GetApprovalLogs(r.Id),
                        }
                    );
                }
                else if (r.RequisitionType == RequisitionType.Trial)
                {
                    entitiesRequiringApproval.Add(
                        new ApprovalEntity
                        {
                            ModelType = "TrialRequisition",
                            Id = r.Id,
                            CreatedAt = r.CreatedAt,
                            Department = mapper.Map<DepartmentDto>(r.CreatedBy?.Department),
                            Code = r.Code,
                            RequestedBy = mapper.Map<UserDto>(r.CreatedBy),
                            ApprovalLogs = GetApprovalLogs(r.Id),
                        }
                    );
                }
                else
                {
                    entitiesRequiringApproval.Add(
                        new ApprovalEntity
                        {
                            ModelType = "PurchaseRequisition",
                            Id = r.Id,
                            CreatedAt = r.CreatedAt,
                            Department = mapper.Map<DepartmentDto>(r.CreatedBy?.Department),
                            Code = r.Code,
                            RequestedBy = mapper.Map<UserDto>(r.CreatedBy),
                        }
                    );
                }
            }

        }

        // 3. Get Billing Sheets requiring approval
        if (modelType is null or "BillingSheet")
        {
            var billingSheets = await pending.BillingSheets.AsSplitQuery()
                .Include(bs => bs.Approvals)
                .Include(po => po.CreatedBy)
                    .ThenInclude(po => po.Department)
                .ToListAsync();

            foreach (var bs in billingSheets)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(BillingSheet),
                        Id = bs.Id,
                        Code = bs.Code,
                        Department = mapper.Map<DepartmentDto>(bs.CreatedBy?.Department),
                        CreatedAt = bs.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(bs.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(bs.Id),
                    }
                );
            }
        }

        if (modelType is null or "OvertimeRequest")
        {
            var overtimeRequests = await pending.OvertimeRequests.AsSplitQuery()
                .Include(bs => bs.Approvals)
                .Include(po => po.CreatedBy)
                    .ThenInclude(po => po.Department)
                .ToListAsync();

            foreach (var bs in overtimeRequests)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(OvertimeRequest),
                        Id = bs.Id,
                        Code = "",
                        Department = mapper.Map<DepartmentDto>(bs.CreatedBy?.Department),
                        CreatedAt = bs.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(bs.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(bs.Id),
                    }
                );
            }
        }

        if (modelType is null or "LeaveRequest")
        {
            var leaveRequests = await pending.LeaveRequests.AsSplitQuery()
                .Include(bs => bs.Approvals)
                .Include(po => po.CreatedBy)
                    .ThenInclude(po => po.Department)
                .Include(a => a.Employee)
                    .ThenInclude(a => a.Department)
                .ToListAsync();

            foreach (var bs in leaveRequests)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(LeaveRequest),
                        Id = bs.Id,
                        Code = "",
                        Department = mapper.Map<DepartmentDto>(bs.CreatedBy?.Department),
                        CreatedAt = bs.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(bs.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(bs.Id),
                    }
                );
            }
        }

        if (modelType is null or "PayrollRun")
        {
            var payrollRuns = await pending.PayrollRuns.AsSplitQuery()
                .Include(bs => bs.Approvals)
                .Include(po => po.CreatedBy)
                    .ThenInclude(po => po.Department)
                .ToListAsync();

            foreach (var bs in payrollRuns)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(PayrollRun),
                        Id = bs.Id,
                        Code = "",
                        Department = mapper.Map<DepartmentDto>(bs.CreatedBy?.Department),
                        CreatedAt = bs.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(bs.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(bs.Id),
                    }
                );
            }
        }

        if (modelType is null or "PerformanceReview")
        {
            var performanceReviews = await pending.PerformanceReviews.AsSplitQuery()
                .Include(bs => bs.Approvals)
                .Include(po => po.CreatedBy)
                    .ThenInclude(po => po.Department)
                .Include(a => a.Employee)
                    .ThenInclude(a => a.Department)
                .ToListAsync();

            foreach (var bs in performanceReviews)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(PerformanceReview),
                        Id = bs.Id,
                        Code = "",
                        Department = mapper.Map<DepartmentDto>(bs.Employee?.Department),
                        CreatedAt = bs.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(bs.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(bs.Id),
                    }
                );
            }
        }

        if (modelType is null or "Response")
        {
            var responses = await pending.Responses.AsSplitQuery()
                .Include(bs => bs.Approvals)
                .Include(po => po.CreatedBy)
                    .ThenInclude(po => po.Department)
                .ToListAsync();

            foreach (var bs in responses)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(Response),
                        Id = bs.Id,
                        Code = "",
                        ContentRevision = bs.CoaVersion,
                        Department = mapper.Map<DepartmentDto>(bs.CreatedBy?.Department),
                        CreatedAt = bs.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(bs.CreatedBy),
                        MaterialBatchId = bs.MaterialBatchId,
                        BatchManufacturingRecordId = bs.BatchManufacturingRecordId,
                        ProductionActivityStepId = bs.ProductionActivityStepId,
                        ApprovalLogs = GetApprovalLogs(bs.Id),
                    }
                );
            }
        }

        if (modelType is null or "ProformaInvoice")
        {
            var proformaInvoices = await pending.ProformaInvoices.AsSplitQuery()
                .Include(a => a.Approvals)
                .Include(a => a.CreatedBy)
                    .ThenInclude(a => a.Department)
                .ToListAsync();

            foreach (var proformaInvoice in proformaInvoices)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(ProformaInvoice),
                        Id = proformaInvoice.Id,
                        Code = proformaInvoice.Code,
                        Department = mapper.Map<DepartmentDto>(proformaInvoice.CreatedBy?.Department),
                        CreatedAt = proformaInvoice.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(proformaInvoice.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(proformaInvoice.Id),
                    }
                );
            }
        }

        if (modelType is null or "ShipmentDocument")
        {
            var shipmentDocuments = await pending.ShipmentDocuments.AsSplitQuery()
                .Include(a => a.Approvals)
                .Include(a => a.CreatedBy)
                    .ThenInclude(a => a.Department)
                .ToListAsync();

            foreach (var shipmentDocument in shipmentDocuments)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(ShipmentDocument),
                        Id = shipmentDocument.Id,
                        Code = shipmentDocument.Code,
                        Department = mapper.Map<DepartmentDto>(shipmentDocument.CreatedBy?.Department),
                        CreatedAt = shipmentDocument.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(shipmentDocument.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(shipmentDocument.Id),
                    }
                );
            }
        }

        if (modelType is null or "JobRequest")
        {
            var jobRequests = await pending.JobRequests.AsSplitQuery()
                .Include(a => a.Approvals)
                .Include(a => a.CreatedBy)
                    .ThenInclude(a => a.Department)
                .ToListAsync();

            foreach (var jobRequest in jobRequests)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(JobRequest),
                        Id = jobRequest.Id,
                        Code = jobRequest.Code,
                        Department = mapper.Map<DepartmentDto>(jobRequest.CreatedBy?.Department),
                        CreatedAt = jobRequest.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(jobRequest.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(jobRequest.Id),
                    }
                );
            }
        }

        if (modelType is null or "ProductionExtraPacking")
        {
            var productExtraPackings = await pending.ProductionExtraPackings.AsSplitQuery()
                .Include(a => a.Approvals)
                .Include(a => a.CreatedBy)
                    .ThenInclude(a => a.Department)
                .Include(productionExtraPacking => productionExtraPacking.ProductionScheduleProduct)
                    .ThenInclude(productionScheduleProduct =>
                        productionScheduleProduct.ProductionSchedule
                    )
                .ToListAsync();

            foreach (var productExtraPacking in productExtraPackings)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(ProductionExtraPacking),
                        Id = productExtraPacking.Id,
                        Code = productExtraPacking.ProductionScheduleProduct.ProductionSchedule.Code,
                        Department = mapper.Map<DepartmentDto>(
                            productExtraPacking.CreatedBy?.Department
                        ),
                        CreatedAt = productExtraPacking.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(productExtraPacking.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(productExtraPacking.Id),
                    }
                );
            }
        }

        if (modelType is null or "FinishedGoodsTransferNote")
        {
            var fgtns = await pending.FinishedGoodsTransferNotes.AsSplitQuery()
                .Include(a => a.Approvals)
                .Include(a => a.CreatedBy)
                    .ThenInclude(a => a.Department)
                .ToListAsync();

            foreach (var fgtn in fgtns)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(FinishedGoodsTransferNote),
                        Id = fgtn.Id,
                        Code = fgtn.TransferNoteNumber,
                        Department = mapper.Map<DepartmentDto>(fgtn.CreatedBy?.Department),
                        CreatedAt = fgtn.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(fgtn.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(fgtn.Id),
                    }
                );
            }
        }

        if (modelType is null or "StockAdjustment")
        {
            var stockAdjustments = await pending.StockAdjustments.AsSplitQuery()
                .Include(a => a.Approvals)
                .Include(a => a.Department)
                .Include(a => a.CreatedBy)
                    .ThenInclude(a => a.Department)
                .ToListAsync();

            foreach (var sa in stockAdjustments)
            {
                entitiesRequiringApproval.Add(
                    new ApprovalEntity
                    {
                        ModelType = nameof(StockAdjustment),
                        Id = sa.Id,
                        Code = sa.AdjustmentNumber,
                        Department = mapper.Map<DepartmentDto>(sa.Department ?? sa.CreatedBy?.Department),
                        CreatedAt = sa.CreatedAt,
                        RequestedBy = mapper.Map<UserDto>(sa.CreatedBy),
                        ApprovalLogs = GetApprovalLogs(sa.Id),
                    }
                );
            }
        }

        if (modelType is null or "AllocateProductionOrder")
        {
            var allocations = await pending.AllocateProductionOrders.AsSplitQuery()
                .Include(item => item.Approvals)
                .Include(item => item.CreatedBy)
                    .ThenInclude(user => user.Department)
                .Include(item => item.ProductionOrder)
                .ToListAsync();

            foreach (var allocation in allocations)
            {
                entitiesRequiringApproval.Add(new ApprovalEntity
                {
                    ModelType = nameof(AllocateProductionOrder),
                    Id = allocation.Id,
                    Code = allocation.ProductionOrder?.Code ?? string.Empty,
                    Department = mapper.Map<DepartmentDto>(allocation.CreatedBy?.Department),
                    CreatedAt = allocation.CreatedAt,
                    RequestedBy = mapper.Map<UserDto>(allocation.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(allocation.Id),
                });
            }
        }

        if (modelType is null or "CustomerQuotation")
        {
            var customerQuotations = await pending.CustomerQuotations.AsSplitQuery()
                .Include(item => item.Approvals)
                .Include(item => item.CreatedBy)
                    .ThenInclude(user => user.Department)
                .ToListAsync();

            foreach (var quotation in customerQuotations)
            {
                entitiesRequiringApproval.Add(new ApprovalEntity
                {
                    ModelType = nameof(CustomerQuotation),
                    Id = quotation.Id,
                    Code = quotation.Code,
                    Department = mapper.Map<DepartmentDto>(quotation.CreatedBy?.Department),
                    CreatedAt = quotation.CreatedAt,
                    RequestedBy = mapper.Map<UserDto>(quotation.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(quotation.Id),
                });
            }
        }

        if (modelType is null or "SupplierPricingAgreement")
        {
            var supplierAgreements = await pending.SupplierPricingAgreements.AsSplitQuery()
                .Include(item => item.Approvals)
                .Include(item => item.Supplier).Include(item => item.Material)
                .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                .ToListAsync();
            foreach (var agreement in supplierAgreements)
                entitiesRequiringApproval.Add(new ApprovalEntity {
                    ModelType = nameof(SupplierPricingAgreement), Id = agreement.Id,
                    SupplierId = agreement.SupplierId,
                    Code = $"{agreement.Supplier?.Name} · {agreement.Material?.Name}",
                    Department = mapper.Map<DepartmentDto>(agreement.CreatedBy?.Department),
                    CreatedAt = agreement.CreatedAt,
                    RequestedBy = mapper.Map<UserDto>(agreement.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(agreement.Id),
                });
        }

        if (modelType is null or CostingPriceListApprovalHandler.ModelType)
        {
            var priceLists = await pending.CostingPriceLists.AsNoTracking().Select(list => new ApprovalEntity {
                ModelType = CostingPriceListApprovalHandler.ModelType, Id = list.Id,
                Code = "Price list " + list.DocumentNumber + " · revision " + list.RevisionNumber,
                CreatedAt = list.CreatedAt,
                RequestedBy = list.CreatedBy == null ? null : new UserDto { Id = list.CreatedBy.Id, FirstName = list.CreatedBy.FirstName, LastName = list.CreatedBy.LastName },
            }).ToListAsync();
            entitiesRequiringApproval.AddRange(priceLists);
        }

        if (modelType is null or ApprovedVendorListApprovalHandler.ModelType)
        {
            var vendorLists = await pending.ApprovedVendorLists.AsSplitQuery()
                .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                .ToListAsync();
            foreach (var list in vendorLists)
                entitiesRequiringApproval.Add(new ApprovalEntity {
                    ModelType = ApprovedVendorListApprovalHandler.ModelType, Id = list.Id,
                    Code = $"Approved vendor list · revision {list.RevisionNumber}",
                    Department = mapper.Map<DepartmentDto>(list.CreatedBy?.Department),
                    CreatedAt = list.CreatedAt,
                    RequestedBy = mapper.Map<UserDto>(list.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(list.Id),
                });
        }

        if (modelType is null or StpRevisionApprovalHandler.ModelType)
        {
            var stpRevisions = await pending.StpRevisions.AsSplitQuery()
                .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                .ToListAsync();
            foreach (var revision in stpRevisions)
                entitiesRequiringApproval.Add(new ApprovalEntity {
                    ModelType = StpRevisionApprovalHandler.ModelType, Id = revision.Id,
                    Code = $"STP {revision.StpNumber} · revision {revision.RevisionNumber}",
                    Department = mapper.Map<DepartmentDto>(revision.CreatedBy?.Department),
                    CreatedAt = revision.CreatedAt,
                    RequestedBy = mapper.Map<UserDto>(revision.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(revision.Id),
                });
        }

        if (modelType is null or "Payment")
        {
            var payments = await PaymentApprovalQueue.Include(pending.Payments).ToListAsync();

            foreach (var payment in payments)
            {
                entitiesRequiringApproval.Add(new ApprovalEntity
                {
                    ModelType = nameof(Payment),
                    Id = payment.Id,
                    Code = string.IsNullOrWhiteSpace(payment.Reference) ? payment.Title() : payment.Reference,
                    Department = mapper.Map<DepartmentDto>(payment.RecordedBy?.Department),
                    CreatedAt = payment.CreatedAt,
                    RequestedBy = mapper.Map<UserDto>(payment.RecordedBy),
                    ApprovalLogs = GetApprovalLogs(payment.Id),
                });
            }
        }

        if (modelType is null or "RndProject")
        {
            var rndProjects = await pending.RndProjects.AsSplitQuery()
                .Include(item => item.Approvals)
                    .ThenInclude(stage => stage.ApprovedBy)
                .Include(item => item.RequestedBy)
                    .ThenInclude(user => user.Department)
                .Include(item => item.Department)
                .ToListAsync();

            foreach (var rndProject in rndProjects)
            {
                entitiesRequiringApproval.Add(new ApprovalEntity
                {
                    ModelType = nameof(RndProject),
                    Id = rndProject.Id,
                    CreatedAt = rndProject.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(rndProject.Department),
                    Code = rndProject.Code,
                    RequestedBy = mapper.Map<UserDto>(rndProject.RequestedBy),
                    ApprovalLogs = GetApprovalLogs(rndProject.Id),
                });
            }
        }

        if (modelType is null or "RndFormulation")
        {
            var rndFormulations = await pending.RndFormulations.AsSplitQuery()
                .Include(item => item.Approvals).ThenInclude(stage => stage.ApprovedBy)
                .Include(item => item.RndProject).ThenInclude(project => project.Department)
                .Include(item => item.RndProject).ThenInclude(project => project.RequestedBy)
                .ToListAsync();
            entitiesRequiringApproval.AddRange(rndFormulations.Select(item => new ApprovalEntity
            {
                ModelType = nameof(RndFormulation), Id = item.Id,
                Code = $"{item.RndProject.Code} · V{item.Version}", CreatedAt = item.CreatedAt,
                Department = mapper.Map<DepartmentDto>(item.RndProject.Department),
                RequestedBy = mapper.Map<UserDto>(item.RndProject.RequestedBy),
                ApprovalLogs = GetApprovalLogs(item.Id),
            }));
        }

        if (modelType is null or "StaffRequisition")
        {
            var staffRequisitions = await pending.StaffRequisitions
                .Include(item => item.Designation)
                .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                .Include(item => item.Approvals)
                .ToListAsync();
            entitiesRequiringApproval.AddRange(staffRequisitions.Select(item => new ApprovalEntity
            {
                ModelType = nameof(StaffRequisition), Id = item.Id,
                Code = item.Designation?.Name ?? "Staff requisition", CreatedAt = item.CreatedAt,
                Department = mapper.Map<DepartmentDto>(item.CreatedBy?.Department),
                RequestedBy = mapper.Map<UserDto>(item.CreatedBy),
                ApprovalLogs = GetApprovalLogs(item.Id),
            }));
        }

        if (modelType is null or "ProductionOrder")
        {
            var productionOrders = await pending.ProductionOrders
                .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                .Include(item => item.Approvals)
                .ToListAsync();
            entitiesRequiringApproval.AddRange(productionOrders.Select(item => new ApprovalEntity
            {
                ModelType = nameof(ProductionOrder), Id = item.Id,
                Code = item.Code, CreatedAt = item.CreatedAt,
                Department = mapper.Map<DepartmentDto>(item.CreatedBy?.Department),
                RequestedBy = mapper.Map<UserDto>(item.CreatedBy),
                ApprovalLogs = GetApprovalLogs(item.Id),
            }));
        }

        if (modelType is null || DirectApprovals.Handles(modelType))
            entitiesRequiringApproval.AddRange(await DirectEntities(
                await DirectApprovals.Waiting(context, userId, roleIds ?? [], viewerId, modelType)));

        if (!string.IsNullOrEmpty(modelType))
        {
            entitiesRequiringApproval = entitiesRequiringApproval
                .Where(a => a.ModelType == modelType)
                .ToList();
        }

        await ResponseApprovalIdentity.Apply(context, entitiesRequiringApproval);
        return entitiesRequiringApproval.OrderByDescending(a => a.CreatedAt).ToList();
    }

    private async Task<List<ApprovalEntity>> DirectEntities(List<(DirectType Type, DirectDocument Document)> waiting)
    {
        if (waiting.Count == 0) return [];
        var departmentIds = waiting.Select(item => item.Document.DepartmentId).Distinct().ToList();
        var userIds = waiting.Select(item => item.Document.RequestedById).Distinct().ToList();
        var departments = await context.Departments.IgnoreQueryFilters().AsNoTracking().Where(item => departmentIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        var users = await context.Users.IgnoreQueryFilters().AsNoTracking().Where(item => userIds.Contains(item.Id)).ToDictionaryAsync(item => item.Id);
        return waiting.Select(item => new ApprovalEntity
        {
            ModelType = item.Type.Name, Id = item.Document.Id, ParentId = item.Document.ParentId,
            Code = item.Document.Code, CreatedAt = item.Document.RaisedAt,
            Department = mapper.Map<DepartmentDto>(departments.GetValueOrDefault(item.Document.DepartmentId ?? Guid.Empty)),
            RequestedBy = mapper.Map<UserDto>(users.GetValueOrDefault(item.Document.RequestedById ?? Guid.Empty)),
            ApprovalLogs = GetApprovalLogs(item.Document.Id),
        }).ToList();
    }

    public async Task<List<UserDto>> GetUsersWithPendingApprovals()
    {
        var userIdsFromStages = new HashSet<Guid>();
        var roleIdsFromStages = new HashSet<Guid>();

        // Helper to collect IDs from approval tables
        async Task Collect(IQueryable<ResponsibleApprovalStage> query)
        {
            var results = await query
                .Where(a => a.Status == ApprovalStatus.Pending && a.ActivatedAt.HasValue)
                .Select(a => new { a.UserId, a.RoleId })
                .ToListAsync();

            foreach (var r in results)
            {
                if (r.UserId.HasValue)
                    userIdsFromStages.Add(r.UserId.Value);
                if (r.RoleId.HasValue)
                    roleIdsFromStages.Add(r.RoleId.Value);
            }
        }

        await Collect(context.RequisitionApprovals);
        await Collect(context.PurchaseOrderApprovals);
        await Collect(context.BillingSheetApprovals);
        await Collect(context.ShipmentDocumentApprovals);
        await Collect(context.ShipmentDiscrepancyApprovals);
        await Collect(context.StockDiscrepancyApprovals);
        await Collect(context.StaffRequisitionApprovals);
        await Collect(context.LeaveRequestApprovals);
        await Collect(context.OvertimeRequestApprovals);
        await Collect(context.JobRequestApprovals);
        await Collect(context.StockAdjustmentApprovals);
        await Collect(context.ServiceMemoApprovals);
        await Collect(context.ProformaInvoiceApprovals);
        await Collect(context.ProductionOrderApprovals);
        await Collect(context.CustomerQuotationApprovals.Where(stage => stage.ActivatedAt.HasValue));
        await Collect(context.SupplierPricingAgreementApprovals.Where(stage => stage.ActivatedAt.HasValue));
        await Collect(context.ApprovedVendorListApprovals.Where(stage => stage.ActivatedAt.HasValue));
        await Collect(context.StpRevisionApprovals.Where(stage => stage.ActivatedAt.HasValue));
        await Collect(context.CostingPriceListApprovals.Where(stage =>
            stage.CostingPriceList.DeletedAt == null && stage.CostingPriceList.Status == DOMAIN.Entities.Costing.CostingPriceListStatus.Pending));
        await Collect(context.AllocateProductionOrderApprovals);
        await Collect(context.RndProjectApprovals);
        await Collect(context.RndFormulationApprovals.Where(stage => stage.ActivatedAt.HasValue));
        await Collect(context.FinishedGoodsTransferNoteApprovals);
        await Collect(context.ProductionExtraPackingApprovals);
        await Collect(context.PaymentApprovals.Where(stage => stage.ActivatedAt.HasValue));
        await Collect(
            context.ResponseApprovals.Where(a =>
                a.ActivatedAt.HasValue
                && a.ApprovalRound
                    == context.ResponseApprovals
                        .Where(item => item.ResponseId == a.ResponseId)
                        .Max(item => item.ApprovalRound)
            )
        );

        foreach (var stage in await DirectApprovals.OpenStages(context))
        {
            if (stage.UserId is { } person) userIdsFromStages.Add(person);
            if (stage.RoleId is { } role) roleIdsFromStages.Add(role);
        }

        var finalUserIds = new HashSet<Guid>(userIdsFromStages);

        if (roleIdsFromStages.Count != 0)
        {
            var usersInRoles = await context
                .UserRoles.Where(ur => roleIdsFromStages.Contains(ur.RoleId))
                .Select(ur => ur.UserId)
                .ToListAsync();

            foreach (var uid in usersInRoles)
                finalUserIds.Add(uid);
        }

        var users = await context
            .Users.Include(u => u.Department)
            .Where(u => finalUserIds.Contains(u.Id))
            .ToListAsync();

        return mapper.Map<List<UserDto>>(users);
    }

    public async Task<List<PendingApprovalKey>> GetPendingApprovalKeys(Guid userId, List<Guid> roleIds, Guid? viewerId = null)
    {
        var keys = new List<PendingApprovalKey>();
        foreach (var query in (await PendingApprovalQueries.For(context, userId, roleIds ?? [], viewerId)).Keys())
            keys.AddRange(await query.ToListAsync());
        keys.AddRange((await DirectApprovals.Waiting(context, userId, roleIds ?? [], viewerId))
            .Select(item => new PendingApprovalKey(item.Type.Name, item.Document.Id)));
        return keys;
    }

    public async Task<Dictionary<string, int>> GetStatisticsOfEntitiesRequiringApproval(
        Guid userId,
        List<Guid> roleIds
    )
    {
        var keys = await GetPendingApprovalKeys(userId, roleIds);
        return keys.GroupBy(key => key.ModelType).ToDictionary(group => group.Key, group => group.Count());
    }

    public async Task<Result<ApprovalEntity>> GetEntityRequiringApproval(
        string modelType,
        Guid modelId
    )
    {
        if (modelType == DirectApprovalTypes.PackingYield)
        {
            var grants = await CurrentPermissionSet.Load(context, context.CurrentActorId);
            if (context.CurrentActorId is not { } viewer || !grants.Contains(PermissionKeys.CanViewPendingApprovals)
                || !grants.Contains(PermissionKeys.CanViewQaPackingDeviations))
                return Error.Forbidden("PackingDeviation.Access", "QA packing review access is required.");
            var type = DirectApprovalTypes.All.Single(item => item.Name == modelType);
            var report = await type.Waiting(context, modelId).AsNoTracking().SingleOrDefaultAsync();
            if (report is null) return Error.NotFound("PackingDeviation.Closed", "This deviation is no longer pending.");
            if (report.RequestedById == viewer && !await DirectApprovals.Named(context, modelType, modelId, viewer)
                || !(await ApprovalDepartmentScope.For(context, viewer)).Covers(report.DepartmentId)
                    && !await DirectApprovals.SharedStage(context, modelType, modelId, viewer))
                return Error.Forbidden("PackingDeviation.Access", "You cannot review this packing report.");
            return (await DirectEntities([(type, report)])).Single();
        }
        if (modelType == nameof(StockDiscrepancy))
        {
            var report = await context.StockDiscrepancies
                .Include(item => item.ShelfMaterialBatch).ThenInclude(shelf => shelf.MaterialBatch)
                .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                .SingleOrDefaultAsync(item => item.Id == modelId);
            if (report is null)
                return Error.NotFound("StockDiscrepancy.NotFound", "Report not found.");
            return new ApprovalEntity
            {
                ModelType = modelType,
                Id = report.Id,
                Code = report.ShelfMaterialBatch?.MaterialBatch?.BatchNumber ?? "Unnumbered batch",
                CreatedAt = report.CreatedAt,
                Department = mapper.Map<DepartmentDto>(report.CreatedBy?.Department),
                RequestedBy = mapper.Map<UserDto>(report.CreatedBy),
                ApprovalLogs = GetApprovalLogs(report.Id),
            };
        }
        if (modelType == StockRequisitionIssueApprovalHandler.ModelType)
        {
            var issue = await context.StockRequisitionIssues
                .Include(item => item.Requisition)
                .Include(item => item.IssuedBy).ThenInclude(user => user.Department)
                .SingleOrDefaultAsync(item => item.Id == modelId);
            if (issue is null)
                return Error.NotFound("StockRequisitionIssue.NotFound", "Issued stock requisition not found.");
            return StockRequisitionIssueEntity(issue);
        }
        if (modelType == nameof(ShipmentDiscrepancy))
        {
            var discrepancy = await context.ShipmentDiscrepancies
                .Include(item => item.ShipmentDocument)
                .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                .SingleOrDefaultAsync(item => item.Id == modelId);
            if (discrepancy is null)
                return Error.NotFound("ShipmentDiscrepancy.NotFound", "Shipment discrepancy not found.");
            return new ApprovalEntity
            {
                ModelType = modelType,
                Id = discrepancy.Id,
                Code = discrepancy.ShipmentDocument?.Code ?? "Unnumbered shipment",
                CreatedAt = discrepancy.CreatedAt,
                Department = mapper.Map<DepartmentDto>(discrepancy.CreatedBy?.Department),
                RequestedBy = mapper.Map<UserDto>(discrepancy.CreatedBy),
                ApprovalLogs = GetApprovalLogs(discrepancy.Id),
            };
        }
        switch (modelType)
        {
            case nameof(StaffRequisition):
                var staff = await context.StaffRequisitions
                    .Include(item => item.Designation)
                    .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                    .FirstOrDefaultAsync(item => item.Id == modelId);
                if (staff is null)
                    return Error.NotFound("StaffRequisition.NotFound", "Staff requisition not found.");
                return new ApprovalEntity
                {
                    ModelType = modelType, Id = staff.Id, Code = staff.Designation?.Name ?? "Staff requisition",
                    CreatedAt = staff.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(staff.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(staff.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(staff.Id),
                };

            case nameof(ProductionOrder):
                var order = await context.ProductionOrders
                    .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                    .FirstOrDefaultAsync(item => item.Id == modelId);
                if (order is null)
                    return Error.NotFound("ProductionOrder.NotFound", "Production order not found.");
                return new ApprovalEntity
                {
                    ModelType = modelType, Id = order.Id, Code = order.Code,
                    CreatedAt = order.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(order.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(order.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(order.Id),
                };

            case "PurchaseRequisition" or "StockRequisition" or "TrialRequisition":
                var requisition = await context
                    .Requisitions.AsSplitQuery()
                    .Include(r => r.CreatedBy)
                        .ThenInclude(r => r.Department)
                    .Include(r => r.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(r => r.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    ContentRevision = requisition.ContentRevision,
                    Id = modelId,
                    Code = requisition.Code,
                    CreatedAt = requisition.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(requisition.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(requisition.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(BillingSheet):
                var billingSheet = await context
                    .BillingSheets.AsSplitQuery()
                    .Include(b => b.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(b => b.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(b => b.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = billingSheet.Code,
                    CreatedAt = billingSheet.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(billingSheet.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(billingSheet.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(PurchaseOrder):
                var purchaseOrder = await context
                    .PurchaseOrders.AsSplitQuery()
                    .Include(p => p.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(p => p.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(p => p.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = purchaseOrder.Code,
                    CreatedAt = purchaseOrder.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(purchaseOrder.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(purchaseOrder.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(LeaveRequest):
                var leaveRequest = await context
                    .LeaveRequests.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = "",
                    CreatedAt = leaveRequest.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(leaveRequest.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(leaveRequest.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(OvertimeRequest):
                var overtimeRequest = await context
                    .OvertimeRequests.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = overtimeRequest.Code,
                    CreatedAt = overtimeRequest.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(overtimeRequest.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(overtimeRequest.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(PayrollRun):
                var payrollRun = await context
                    .PayrollRuns.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = "",
                    CreatedAt = payrollRun.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(payrollRun.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(payrollRun.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(PerformanceReview):
                var performanceReview = await context
                    .PerformanceReviews.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Employee)
                        .ThenInclude(e => e.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = "",
                    CreatedAt = performanceReview.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(performanceReview.Employee?.Department),
                    RequestedBy = mapper.Map<UserDto>(performanceReview.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(Response):
                var response = await context
                    .Responses.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                var responseEntity = new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = "",
                    CreatedAt = response.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(response.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(response.CreatedBy),
                    MaterialBatchId = response.MaterialBatchId,
                    ContentRevision = response.CoaVersion,
                    BatchManufacturingRecordId = response.BatchManufacturingRecordId,
                    ProductionActivityStepId = response.ProductionActivityStepId,
                    ApprovalLogs = GetApprovalLogs(modelId),
                };
                await ResponseApprovalIdentity.Apply(context, [responseEntity]);
                return responseEntity;

            case nameof(ProformaInvoice):
                var proformaInvoice = await context
                    .ProformaInvoices.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = proformaInvoice.Code,
                    CreatedAt = proformaInvoice.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(proformaInvoice.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(proformaInvoice.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(ShipmentDocument):
                var shipmentDoc = await context
                    .ShipmentDocuments.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = shipmentDoc.Code,
                    CreatedAt = shipmentDoc.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(shipmentDoc.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(shipmentDoc.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(JobRequest):
                var jobRequest = await context
                    .JobRequests.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = jobRequest.Code,
                    CreatedAt = jobRequest.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(jobRequest.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(jobRequest.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(ProductionExtraPacking):
                var productionExtraPacking = await context
                    .ProductionExtraPackings.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .Include(productionExtraPacking =>
                        productionExtraPacking.ProductionScheduleProduct
                    )
                        .ThenInclude(productionScheduleProduct =>
                            productionScheduleProduct.ProductionSchedule
                        )
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = productionExtraPacking.ProductionScheduleProduct.ProductionSchedule.Code,
                    CreatedAt = productionExtraPacking.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(
                        productionExtraPacking.CreatedBy?.Department
                    ),
                    RequestedBy = mapper.Map<UserDto>(productionExtraPacking.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(FinishedGoodsTransferNote):
                var finishedGoodsTransferNote = await context
                    .FinishedGoodsTransferNotes.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = finishedGoodsTransferNote.TransferNoteNumber,
                    CreatedAt = finishedGoodsTransferNote.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(
                        finishedGoodsTransferNote.CreatedBy?.Department
                    ),
                    RequestedBy = mapper.Map<UserDto>(finishedGoodsTransferNote.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(StockAdjustment):
                var stockAdjustment = await context
                    .StockAdjustments.AsSplitQuery()
                    .Include(l => l.CreatedBy)
                        .ThenInclude(u => u.Department)
                    .Include(l => l.Approvals)
                        .ThenInclude(a => a.ApprovedBy)
                    .FirstOrDefaultAsync(l => l.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = stockAdjustment.AdjustmentNumber,
                    CreatedAt = stockAdjustment.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(stockAdjustment.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(stockAdjustment.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(AllocateProductionOrder):
                var allocation = await context.AllocateProductionOrders
                    .AsSplitQuery()
                    .Include(item => item.CreatedBy)
                        .ThenInclude(user => user.Department)
                    .Include(item => item.Approvals)
                        .ThenInclude(stage => stage.ApprovedBy)
                    .Include(item => item.ProductionOrder)
                    .FirstOrDefaultAsync(item => item.Id == modelId);
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = allocation.ProductionOrder?.Code ?? string.Empty,
                    CreatedAt = allocation.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(allocation.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(allocation.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(RndProject):
                var rndProject = await context.RndProjects
                    .AsSplitQuery()
                    .Include(item => item.Department)
                    .Include(item => item.RequestedBy)
                        .ThenInclude(user => user.Department)
                    .Include(item => item.Approvals)
                        .ThenInclude(stage => stage.ApprovedBy)
                    .FirstOrDefaultAsync(item => item.Id == modelId);
                if (rndProject is null)
                    return Error.NotFound("RndProject.NotFound", "R&D project not found.");
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = modelId,
                    Code = rndProject.Code,
                    CreatedAt = rndProject.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(rndProject.Department),
                    RequestedBy = mapper.Map<UserDto>(rndProject.RequestedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(RndFormulation):
                var rndFormulation = await context.RndFormulations
                    .Include(item => item.RndProject).ThenInclude(project => project.Department)
                    .Include(item => item.RndProject).ThenInclude(project => project.RequestedBy)
                    .FirstOrDefaultAsync(item => item.Id == modelId);
                if (rndFormulation is null)
                    return Error.NotFound("RndFormulation.NotFound", "Formulation not found.");
                return new ApprovalEntity
                {
                    ModelType = modelType, Id = modelId,
                    Code = $"{rndFormulation.RndProject.Code} · V{rndFormulation.Version}",
                    CreatedAt = rndFormulation.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(rndFormulation.RndProject.Department),
                    RequestedBy = mapper.Map<UserDto>(rndFormulation.RndProject.RequestedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(CustomerQuotation):
                var quotation = await context.CustomerQuotations
                    .AsSplitQuery()
                    .Include(item => item.CreatedBy)
                        .ThenInclude(user => user.Department)
                    .Include(item => item.Approvals)
                        .ThenInclude(stage => stage.ApprovedBy)
                    .FirstOrDefaultAsync(item => item.Id == modelId);
                if (quotation is null)
                    return Error.NotFound("CustomerQuotation.NotFound", "Quotation not found.");
                return new ApprovalEntity
                {
                    ModelType = modelType,
                    Id = quotation.Id,
                    Code = quotation.Code,
                    CreatedAt = quotation.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(quotation.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(quotation.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case nameof(SupplierPricingAgreement):
                var supplierAgreement = await context.SupplierPricingAgreements
                    .Include(item => item.Supplier).Include(item => item.Material)
                    .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                    .FirstOrDefaultAsync(item => item.Id == modelId);
                if (supplierAgreement is null)
                    return Error.NotFound("SupplierPricingAgreement.NotFound", "Agreement proposal not found.");
                return new ApprovalEntity {
                    ModelType = modelType, Id = modelId,
                    SupplierId = supplierAgreement.SupplierId,
                    Code = $"{supplierAgreement.Supplier?.Name} · {supplierAgreement.Material?.Name}",
                    CreatedAt = supplierAgreement.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(supplierAgreement.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(supplierAgreement.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            case CostingPriceListApprovalHandler.ModelType:
                var priceList = await context.CostingPriceLists.AsNoTracking().Where(item => item.Id == modelId)
                    .Select(item => new ApprovalEntity { ModelType = modelType, Id = item.Id,
                        Code = "Price list " + item.DocumentNumber + " · revision " + item.RevisionNumber, CreatedAt = item.CreatedAt,
                        RequestedBy = item.CreatedBy == null ? null : new UserDto { Id = item.CreatedBy.Id, FirstName = item.CreatedBy.FirstName, LastName = item.CreatedBy.LastName } }).FirstOrDefaultAsync();
                if (priceList is null) return Error.NotFound("CostingPriceList.NotFound", "Price-list revision not found.");
                priceList.ApprovalLogs = GetApprovalLogs(modelId);
                return priceList;
            case ApprovedVendorListApprovalHandler.ModelType:
                var vendorList = await context.ApprovedVendorLists
                    .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                    .FirstOrDefaultAsync(item => item.Id == modelId);
                if (vendorList is null)
                    return Error.NotFound("ApprovedVendorList.NotFound", "Approved vendor list not found.");
                return new ApprovalEntity {
                    ModelType = modelType, Id = modelId,
                    Code = $"Approved vendor list · revision {vendorList.RevisionNumber}",
                    CreatedAt = vendorList.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(vendorList.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(vendorList.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };
            case StpRevisionApprovalHandler.ModelType:
                var stpRevision = await context.StpRevisions
                    .Include(item => item.CreatedBy).ThenInclude(user => user.Department)
                    .FirstOrDefaultAsync(item => item.Id == modelId);
                if (stpRevision is null)
                    return Error.NotFound("StpRevision.NotFound", "STP revision not found.");
                return new ApprovalEntity {
                    ModelType = modelType, Id = modelId,
                    Code = $"STP {stpRevision.StpNumber} · revision {stpRevision.RevisionNumber}",
                    CreatedAt = stpRevision.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(stpRevision.CreatedBy?.Department),
                    RequestedBy = mapper.Map<UserDto>(stpRevision.CreatedBy),
                    ApprovalLogs = GetApprovalLogs(modelId),
                };

            default:
                throw new NotImplementedException(
                    $"Approval handling not implemented for model type: {modelType}"
                );
        }
    }

    public List<ResponsibleApprovalStage> GetCurrentApprovalStage(
        List<ResponsibleApprovalStage> stages,
        Guid userId,
        Guid roleId
    )
        => GetCurrentApprovalStage(stages, userId, new List<Guid> { roleId });

    public List<ResponsibleApprovalStage> GetCurrentApprovalStage(
        List<ResponsibleApprovalStage> stages,
        Guid userId,
        IReadOnlyCollection<Guid> roleIds
    ) => ApprovalSteps.Open(stages, userId, roleIds);

    public Task<Result<ApprovalRejectionDto>> GetRejection(string modelType, Guid modelId, Guid userId) =>
        ApprovalResubmission.Read(context, modelType, modelId, userId);

    public Task<Result> Resubmit(string modelType, Guid modelId, Guid userId, string comments) =>
        ApprovalResubmission.Send(context, this, modelType, modelId, userId, comments);

    public async Task CreateInitialApprovalsAsync(string modelType, Guid modelId, Guid? triggeringActorId = null)
    {
        if (modelType == nameof(StockAdjustment) && await context.StockAdjustments.AnyAsync(item =>
                item.Id == modelId && (item.Approved || item.Approvals.Any()))) return;

        await ApprovalResubmission.Clear(context, modelType, modelId);

        // A document type with a review step goes to review first; its approvals start when the review is confirmed.
        if (!await APP.Services.Reviews.DocumentReviewGate.MayStartApprovalsAsync(context, modelType, modelId, triggeringActorId))
            return;
        // A test result goes through the workflow QA set for what was tested (material, finished, Beta or non-Beta bulk).
        string[] configurationTypes = modelType == nameof(Response)
            ? [await ResponseApprovalRoute.ConfigurationTypeAsync(context, modelId)]
            : await ApprovalDocumentPolicy.ConfigurationTypesFor(context, modelType, modelId);
        var configurations = await context.Approvals.Where(item => configurationTypes.Contains(item.ItemType)).ToListAsync();
        var approval = configurationTypes.Select(type => configurations.FirstOrDefault(item => item.ItemType == type))
            .FirstOrDefault(item => item is not null);
        var configurationType = approval?.ItemType ?? configurationTypes[0];
        var stages = approval is null
            ? []
            : await context.ApprovalStages
                .Where(stage => stage.ApprovalId == approval.Id)
                .OrderBy(stage => stage.Order)
                .ToListAsync();
        if ((modelType is nameof(ShipmentDiscrepancy) or nameof(StockDiscrepancy)) &&
            (approval is null || stages.Count == 0 || !stages.Any(stage => stage.Required)))
            throw new InvalidOperationException(
                "Shipment discrepancy requires a configured approval with required stages.");
        if (modelType == nameof(Response) && stages.Count == 0)
        {
            var requiresQa = await context.Responses.AnyAsync(item => item.Id == modelId
                && (item.MaterialBatchId.HasValue || item.BatchManufacturingRecordId.HasValue));
            if (requiresQa)
                throw new InvalidOperationException("Material and product Responses require assigned QA approval stages.");
        }

        // QC documents require configured review except material retest, whose missing
        // document follows the central autoapproval policy for sampling authorization.
        if (QcWorksheetModelTypes.IsQcWorksheetModelType(modelType)
            && modelType != QcWorksheetModelTypes.MaterialRetest &&
            (approval is null || stages.Count == 0))
            throw new InvalidOperationException(
                $"Automatic approval for '{modelType}' requires its resource-specific action.");

        // An issue check is a person's signature on the voucher, so it is never approved automatically.
        // Without a configured workflow the issue stays unchecked until one is set up.
        if (modelType == StockRequisitionIssueApprovalHandler.ModelType && (approval is null || stages.Count == 0))
        {
            logger.LogWarning("No {ModelType} approval workflow is configured; issue {ModelId} stays unchecked.", modelType, modelId);
            return;
        }

        // Payroll is money leaving the company, so a person always approves it.
        if (modelType == nameof(PayrollRun) && (approval is null || !stages.Any(stage => stage.Required)))
            throw new InvalidOperationException("Payroll requires a configured approval with at least one required stage.");

        // A price-list signature requires a configured human approval; it is never automatic.
        if (modelType == CostingPriceListApprovalHandler.ModelType && (approval is null || stages.Count == 0)) return;

        if (approval is null || stages.Count == 0)
        {
            var explanation = approval is null
                ? $"No {configurationType} workflow configured"
                : $"{configurationType} workflow has no stages";
            var reason = $"SystemAutoApproved: {explanation}; ModelType={modelType}; " +
                $"WorkflowId={approval?.Id.ToString() ?? "none"}; StageCount={stages.Count}; " +
                $"TriggeredBy={triggeringActorId?.ToString() ?? "unknown"}; " +
                $"EventCorrelationId={Guid.NewGuid()}.";
            logger.LogInformation(
                "Applying automatic approval for {ModelType} {ModelId}: {Reason}",
                modelType,
                modelId,
                reason
            );
            await AutomaticApprovalProcessor.ApplyAsync(
                context,
                modelType,
                modelId,
                reason,
                stepEventPublisher
            );
            return;
        }

        switch (modelType)
        {
            case nameof(StockDiscrepancy):
                await StartRound(modelType, modelId, triggeringActorId, row => row.StockDiscrepancyId == modelId, stages,
                    () => new StockDiscrepancyApproval { StockDiscrepancyId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(ShipmentDiscrepancy):
                await StartRound(modelType, modelId, triggeringActorId, row => row.ShipmentDiscrepancyId == modelId, stages,
                    () => new ShipmentDiscrepancyApproval { ShipmentDiscrepancyId = modelId, ApprovalId = approval.Id });
                break;
            case StockRequisitionIssueApprovalHandler.ModelType:
                await StockRequisitionIssueApprovalHandler.CreateAsync(context, modelId, stages, approval!);
                break;
            case "RawStockRequisition":
            case "PackageStockRequisition":
            case "PurchaseRequisition":
            case "TrialRequisition":
            case "Requisition":
                await StartRequisitionRound(modelId, stages, approval, triggeringActorId);
                break;
            case nameof(BillingSheet):
                await StartRound(modelType, modelId, triggeringActorId, row => row.BillingSheetId == modelId, stages,
                    () => new BillingSheetApproval { BillingSheetId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(PurchaseOrder):
                await StartPurchaseOrderRound(modelId, stages, approval, triggeringActorId);
                break;
            case nameof(LeaveRequest):
                await StartRound(modelType, modelId, triggeringActorId, row => row.LeaveRequestId == modelId, stages,
                    () => new LeaveRequestApproval { LeaveRequestId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(OvertimeRequest):
                await StartRound(modelType, modelId, triggeringActorId, row => row.OvertimeRequestId == modelId, stages,
                    () => new OvertimeRequestApproval { OvertimeRequestId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(PayrollRun):
                await StartRound(modelType, modelId, triggeringActorId, row => row.PayrollRunId == modelId, stages,
                    () => new PayrollRunApproval { PayrollRunId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(PerformanceReview):
                await StartRound(modelType, modelId, triggeringActorId, row => row.PerformanceReviewId == modelId, stages,
                    () => new PerformanceReviewApproval { PerformanceReviewId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(Response):
                await ResponseApprovalRoundManager.StartAsync(context, modelId, stages, approval);
                break;
            case nameof(ProformaInvoice):
                await StartRound(modelType, modelId, triggeringActorId, row => row.ProformaInvoiceId == modelId, stages,
                    () => new ProformaInvoiceApproval { ProformaInvoiceId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(ShipmentDocument):
                await StartRound(modelType, modelId, triggeringActorId, row => row.ShipmentDocumentId == modelId, stages,
                    () => new ShipmentDocumentApproval { ShipmentDocumentId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(JobRequest):
                await StartRound(modelType, modelId, triggeringActorId, row => row.JobRequestId == modelId, stages,
                    () => new JobRequestApproval { JobRequestId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(ProductionExtraPacking):
                await StartRound(modelType, modelId, triggeringActorId, row => row.ProductionExtraPackingId == modelId, stages,
                    () => new ProductionExtraPackingApproval { ProductionExtraPackingId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(FinishedGoodsTransferNote):
                await StartRound(modelType, modelId, triggeringActorId, row => row.FinishedGoodsTransferNoteId == modelId, stages,
                    () => new FinishedGoodsTransferNoteApproval { FinishedGoodsTransferNoteId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(StockAdjustment):
                await StartRound(modelType, modelId, triggeringActorId, row => row.StockAdjustmentId == modelId, stages,
                    () => new StockAdjustmentApproval { StockAdjustmentId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(AllocateProductionOrder):
                await StartRound(modelType, modelId, triggeringActorId, row => row.AllocateProductionOrderId == modelId, stages,
                    () => new AllocateProductionOrderApprovals { AllocateProductionOrderId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(StaffRequisition):
                await StartRound(modelType, modelId, triggeringActorId, row => row.StaffRequisitionId == modelId, stages,
                    () => new StaffRequisitionApproval { StaffRequisitionId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(ProductionOrder):
                await StartRound(modelType, modelId, triggeringActorId, row => row.ProductionOrderId == modelId, stages,
                    () => new ProductionOrderApprovals { ProductionOrderId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(CustomerQuotation):
                await StartRound(modelType, modelId, triggeringActorId, row => row.CustomerQuotationId == modelId, stages,
                    () => new CustomerQuotationApproval { CustomerQuotationId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(SupplierPricingAgreement):
                await StartRound(modelType, modelId, triggeringActorId, row => row.SupplierPricingAgreementId == modelId, stages,
                    () => new SupplierPricingAgreementApproval { SupplierPricingAgreementId = modelId, ApprovalId = approval.Id });
                break;
            case CostingPriceListApprovalHandler.ModelType:
                await CostingPriceListApprovalHandler.CreateAsync(context, modelId, stages, approval, triggeringActorId);
                break;
            case ApprovedVendorListApprovalHandler.ModelType:
                await ApprovedVendorListApprovalHandler.CreateAsync(context, modelId, stages, approval);
                break;
            case StpRevisionApprovalHandler.ModelType:
                await StpRevisionApprovalHandler.CreateAsync(context, modelId, stages, approval);
                break;
            case nameof(RndProject):
                await StartRound(modelType, modelId, triggeringActorId, row => row.RndProjectId == modelId, stages,
                    () => new RndProjectApprovals { RndProjectId = modelId, ApprovalId = approval.Id });
                break;
            case nameof(RndFormulation):
                await StartRound(modelType, modelId, triggeringActorId, row => row.RndFormulationId == modelId, stages,
                    () => new RndFormulationApprovals { RndFormulationId = modelId, ApprovalId = approval.Id });
                break;
            case QcWorksheetModelTypes.StandardTestProcedure:
            case QcWorksheetModelTypes.WorksheetTemplate:
            case QcWorksheetModelTypes.Specification:
            case QcWorksheetModelTypes.WorksheetInstance:
            case QcWorksheetModelTypes.OosCase:
            case QcWorksheetModelTypes.MaterialRetest:
                await QcApprovalHandler.CreateAsync(context, modelType, modelId, stages, approval);
                break;
            default:
                throw new NotSupportedException(
                    $"Approval creation is not supported for model type '{modelType}'.");
        }
    }


    /// <summary>
    /// Opens the document's approval from the workflow. Nothing happens while a round is waiting, so starting twice is safe.
    /// A rejected round is replaced, so a document submitted again waits for its approvers again; its decisions stay in
    /// <see cref="ApprovalActionLog"/>.
    /// </summary>
    private async Task StartRound<T>(string modelType, Guid modelId, Guid? actor, Expression<Func<T, bool>> ofDocument,
        List<ApprovalStage> workflow, Func<T> row, Func<List<T>, bool> replaces = null)
        where T : ResponsibleApprovalStage
    {
        var previous = await context.Set<T>().Where(ofDocument).ToListAsync();
        if (previous.Count != 0)
        {
            if (ApprovalSteps.Waiting(previous)) return;
            if (!(replaces?.Invoke(previous) ?? previous.Any(stage => stage.Status == ApprovalStatus.Rejected))) return;
            context.Set<T>().RemoveRange(previous);
        }
        var stages = ApprovalSteps.Start(workflow, row, DateTime.UtcNow);
        context.Set<T>().AddRange(stages);
        await StageInitialRoutingNotice(modelType, modelId, actor ?? context.CurrentActorId, stages);
        await context.SaveChangesAsync();
    }

    private async Task StageInitialRoutingNotice(string modelType, Guid modelId, Guid? actor,
        IReadOnlyCollection<ResponsibleApprovalStage> stages)
    {
        if (modelType == nameof(StockAdjustment))
        {
            var stock = await context.StockAdjustments.Where(item => item.Id == modelId)
                .Select(item => new { item.AdjustmentNumber, item.CreatedById }).SingleOrDefaultAsync();
            if (stock is not null)
                await ApprovalRoutingNotice.Stage(context, modelType, modelId, $"Stock adjustment {stock.AdjustmentNumber}", [stock.CreatedById, actor], stages);
            return;
        }

        var document = await ApprovalDocument.Load(context, modelType, modelId, actor ?? Guid.Empty, null, ApprovalStatus.Pending);
        if (document.IsSuccess)
            await ApprovalRoutingNotice.Stage(context, modelType, modelId, document.Value.Name,
                [document.Value.Entity.CreatedById, .. document.Value.RaisedBy, actor], stages);
    }

    /// <summary>
    /// A repaired requisition gets a new content revision, and the rows of earlier revisions stay as history. A rejected stock
    /// requisition is final, because its stock was released; the others may be sent again.
    /// </summary>
    private async Task StartRequisitionRound(Guid id, List<ApprovalStage> workflow, Approval approval, Guid? actor)
    {
        var requisition = await context.Requisitions.Where(item => item.Id == id).Select(item => new { item.ContentRevision, item.RequisitionType }).SingleAsync();
        await StartRound($"{requisition.RequisitionType}Requisition", id, actor, row => row.RequisitionId == id, workflow,
            () => new RequisitionApproval { RequisitionId = id, ApprovalId = approval.Id, ContentRevision = requisition.ContentRevision },
            previous => requisition.RequisitionType != RequisitionType.Stock && previous.Any(stage => stage.Status == ApprovalStatus.Rejected));
    }

    /// <summary>A revised order is checked and approved again, so any decided round is replaced, approved or not.</summary>
    private async Task StartPurchaseOrderRound(Guid id, List<ApprovalStage> workflow, Approval approval, Guid? actor)
    {
        var order = await context.PurchaseOrders.FirstOrDefaultAsync(item => item.Id == id);
        await StartRound(nameof(PurchaseOrder), id, actor, row => row.PurchaseOrderId == id, workflow, () => new PurchaseOrderApproval { PurchaseOrderId = id, ApprovalId = approval.Id }, _ =>
        {
            if (order is not null) order.Approved = false;
            return true;
        });
    }

    private async Task AddApprovalLogs(CreateApprovalLog log)
    {
        await context.ApprovalActionLogs.AddAsync(
            new ApprovalActionLog
            {
                UserId = log.UserId,
                ModelId = log.ModelId,
                Status = log.Status,
                CreatedAt = DateTime.UtcNow,
                Comments = log.Comments,
            }
        );
        await context.SaveChangesAsync();
    }

    /// <summary>An issued stock requisition as it appears in the approval queue: the voucher code, issued by the store user.</summary>
    private ApprovalEntity StockRequisitionIssueEntity(StockRequisitionIssue issue) => new()
    {
        ModelType = StockRequisitionIssueApprovalHandler.ModelType,
        Id = issue.Id,
        Code = issue.Requisition?.Code ?? "Unnumbered requisition",
        CreatedAt = issue.IssuedAt,
        Department = mapper.Map<DepartmentDto>(issue.IssuedBy?.Department),
        RequestedBy = mapper.Map<UserDto>(issue.IssuedBy),
        ApprovalLogs = GetApprovalLogs(issue.Id),
    };

    public List<ApprovalLog> GetApprovalLogs(Guid modelId)
    {
        return context
            .ApprovalActionLogs.AsSplitQuery()
            .Include(log => log.User)
            .Where(log => log.ModelId == modelId)
            .OrderBy(log => log.CreatedAt)
            .Select(log => new ApprovalLog
            {
                User = mapper.Map<CollectionItemDto>(log.User),
                ApprovedAt = log.CreatedAt,
                Comments = log.Comments,
                Status = log.Status,
            })
            .ToList();
    }

    /*private async Task<Result> AllocateProduct(ProductionOrder request)
    {
        var productionOrder = await context.ProductionOrders
            .AsSplitQuery()
            .Include(p => p.Products)
                .ThenInclude(p => p.FulfilledQuantities)
            .FirstOrDefaultAsync(f => f.Id == request.ProductionOrderId);

        if (productionOrder == null)
            return Error.NotFound("ProductionOrder.NotFound", "Production order not found");

        foreach (var product in request.Products)
        {
            var allocationProduct = productionOrder.Products.FirstOrDefault(p => p.ProductId == product.ProductId);
            if (allocationProduct == null)
                return Error.NotFound("ProductionOrder.ProductNotFound",
                    $"Product {product.ProductId} not found in this production order");

            if (allocationProduct.RemainingQuantity == 0)
                return Error.Validation("ProductionOrder.Product",
                    $"Product {product.ProductId} has already been allocated completely.");

            if (allocationProduct.Fulfilled)
                return Error.Validation("ProductionOrder.Product",
                    "Product has already been marked as fulfilled.");

            var totalToAllocate = product.FulfilledQuantities.Sum(q => q.Quantity);
            if (totalToAllocate > allocationProduct.RemainingQuantity)
            {
                return Error.Validation("ProductionOrder.Product",
                    $"Allocation quantity {totalToAllocate} is more than what is left to be fulfilled {allocationProduct.RemainingQuantity}");
            }

            foreach (var quantityToFulfill in product.FulfilledQuantities)
            {
                var finishedGoodsTransferNote = await context.FinishedGoodsTransferNotes
                    .FirstOrDefaultAsync(f => f.Id == quantityToFulfill.FinishedGoodsTransferNoteId);

                if (finishedGoodsTransferNote is null)
                    return Error.NotFound("ProductionOrder.FinishedGoodsTransferNoteNotFound",
                        $"Finished goods transfer note {quantityToFulfill.FinishedGoodsTransferNoteId} not found.");

                if (finishedGoodsTransferNote.RemainingQuantity == 0)
                    return Error.Validation("ProductionOrder.FinishedGoodsTransferNoteValidation",
                        $"The finished good transfer note {quantityToFulfill.FinishedGoodsTransferNoteId} does not have any remaining quantity.");

                if (quantityToFulfill.Quantity > finishedGoodsTransferNote.RemainingQuantity)
                    return Error.Validation("ProductionOrder.FinishedGoodsTransferNoteValidation",
                        $"Trying to allocate {quantityToFulfill.Quantity}, " +
                        $"but only {finishedGoodsTransferNote.RemainingQuantity} is left in transfer note {quantityToFulfill.FinishedGoodsTransferNoteId}.");

                // Check if an allocation for this note already exists
                var existingAllocationProductForNote = allocationProduct
                    .FulfilledQuantities
                    .FirstOrDefault(p => p.FinishedGoodsTransferNoteId == quantityToFulfill.FinishedGoodsTransferNoteId);

                if (existingAllocationProductForNote is not null)
                {
                    existingAllocationProductForNote.Quantity += quantityToFulfill.Quantity;
                }
                else
                {
                    allocationProduct.FulfilledQuantities.Add(new ProductionOrderProductQuantity
                    {
                        Quantity = quantityToFulfill.Quantity,
                        FinishedGoodsTransferNoteId = quantityToFulfill.FinishedGoodsTransferNoteId
                    });
                }

                finishedGoodsTransferNote.AllocatedQuantity += quantityToFulfill.Quantity;
            }
        }

        // Save all changes once
        await context.SaveChangesAsync();

        // Mark products as fulfilled if no remaining quantity
        foreach (var product in productionOrder.Products)
        {
            if (product.RemainingQuantity == 0 && !product.Fulfilled)
            {
                product.Fulfilled = true;
            }
        }
        request.Approved = true;
        context.ProductionOrders.Update(productionOrder);
        context.ProductionOrders.Update(request);
        await context.SaveChangesAsync();
        return Result.Success();
    }*/
    /// <summary>
    /// Everyone named on an approval document: a workflow stage, or a stage of any request in any state. IT hands over the
    /// approvals of people who left, who usually have nothing waiting but still sit in workflows and history.
    /// </summary>
    public async Task<List<UserDto>> GetUsersOnApprovalRecord()
    {
        var ids = (await context.ApprovalStages.IgnoreQueryFilters().Where(stage => stage.UserId != null)
            .Select(stage => stage.UserId.Value).Distinct().ToListAsync()).ToHashSet();
        foreach (var table in StageTables())
            ids.UnionWith(await table.Where(stage => stage.UserId != null).Select(stage => stage.UserId.Value).Distinct().ToListAsync());
        return await context.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(user => ids.Contains(user.Id) && user.DeletedAt == null)
            .OrderBy(user => user.FirstName).ThenBy(user => user.LastName)
            .Select(user => new UserDto { Id = user.Id, FirstName = user.FirstName, LastName = user.LastName, Email = user.Email, IsDisabled = user.IsDisabled })
            .ToListAsync();
    }

    private IEnumerable<IQueryable<ResponsibleApprovalStage>> StageTables() =>
    [
        context.RequisitionApprovals.IgnoreQueryFilters(), context.PurchaseOrderApprovals.IgnoreQueryFilters(), context.BillingSheetApprovals.IgnoreQueryFilters(),
        context.ShipmentDocumentApprovals.IgnoreQueryFilters(), context.ShipmentDiscrepancyApprovals.IgnoreQueryFilters(), context.StockDiscrepancyApprovals.IgnoreQueryFilters(),
        context.StaffRequisitionApprovals.IgnoreQueryFilters(), context.LeaveRequestApprovals.IgnoreQueryFilters(), context.OvertimeRequestApprovals.IgnoreQueryFilters(),
        context.JobRequestApprovals.IgnoreQueryFilters(), context.StockAdjustmentApprovals.IgnoreQueryFilters(), context.ServiceMemoApprovals.IgnoreQueryFilters(),
        context.ProformaInvoiceApprovals.IgnoreQueryFilters(), context.ProductionOrderApprovals.IgnoreQueryFilters(), context.CustomerQuotationApprovals.IgnoreQueryFilters(),
        context.SupplierPricingAgreementApprovals.IgnoreQueryFilters(), context.AllocateProductionOrderApprovals.IgnoreQueryFilters(), context.RndProjectApprovals.IgnoreQueryFilters(),
        context.RndFormulationApprovals.IgnoreQueryFilters(), context.FinishedGoodsTransferNoteApprovals.IgnoreQueryFilters(),
        context.ProductionExtraPackingApprovals.IgnoreQueryFilters(), context.PaymentApprovals.IgnoreQueryFilters(), context.ResponseApprovals.IgnoreQueryFilters(),
        context.ApprovedVendorListApprovals, context.CostingPriceListApprovals, context.StpRevisionApprovals, context.DocumentApprovals,
    ];

    /// <summary>
    /// Hands approvals over. With <c>CanTransferApprovalRights</c> a person hands over only their own approvals, to whoever takes
    /// charge; with <c>CanTransferAnyApprovalRights</c> (IT) anyone's approvals can be handed over.
    /// </summary>
    public async Task<Result> TransferApprovalRights(TransferApprovalRequest request, Guid actor)
    {
        var grants = await APP.Services.Authorization.CurrentPermissionSet.Load(context, actor);
        var allowed = request.FromUserId == actor
            ? grants.Contains(PermissionKeys.CanTransferApprovalRights) || grants.Contains(PermissionKeys.CanTransferAnyApprovalRights)
            : grants.Contains(PermissionKeys.CanTransferAnyApprovalRights);
        if (!allowed)
            return Error.Forbidden("ApprovalTransfer.OwnOnly", "You can hand over only your own approvals. IT hands over someone else's.");
        return await TransferApprovalRights(request);
    }

    private async Task<Result> TransferApprovalRights(TransferApprovalRequest request)
    {
        if (request.FromUserId == request.ToUserId)
            return Error.Validation("ApprovalTransfer.Self", "Choose a different person to give the approvals to.");
        var receiver = await context.Users.Where(user => user.Id == request.ToUserId).Select(user => new { user.IsDisabled }).FirstOrDefaultAsync();
        if (receiver is null) return Error.NotFound("ApprovalTransfer.ReceiverNotFound", "The person to give the approvals to was not found.");
        if (receiver.IsDisabled) return Error.Validation("ApprovalTransfer.ReceiverDisabled", "The person to give the approvals to has a disabled account.");
        // The receiver decides from the pending approvals page, so they must be able to open it.
        if (!(await APP.Services.Authorization.CurrentPermissionSet.Load(context, request.ToUserId)).Contains(PermissionKeys.CanViewPendingApprovals))
            return Error.Validation("ApprovalTransfer.ReceiverCannotApprove", "The person to give the approvals to cannot see pending approvals. Choose someone who can.");
        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            // 1. Update Approval Templates
            var templateStages = await context
                .ApprovalStages.Where(s => s.UserId == request.FromUserId)
                .ToListAsync();

            foreach (var stage in templateStages)
            {
                stage.UserId = request.ToUserId;
            }

            // 2. Update Pending Approval Instances
            // Requisitions
            var requisitionApprovals = await context
                .RequisitionApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in requisitionApprovals)
                a.UserId = request.ToUserId;

            // Purchase Orders
            var poApprovals = await context
                .PurchaseOrderApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in poApprovals)
                a.UserId = request.ToUserId;

            // Billing Sheets
            var bsApprovals = await context
                .BillingSheetApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in bsApprovals)
                a.UserId = request.ToUserId;

            // Shipment Documents
            var sdApprovals = await context
                .ShipmentDocumentApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in sdApprovals)
                a.UserId = request.ToUserId;

            var discrepancyApprovals = await context.ShipmentDiscrepancyApprovals
                .Where(a => a.UserId == request.FromUserId &&
                    a.Status == ApprovalStatus.Pending).ToListAsync();
            foreach (var a in discrepancyApprovals)
                a.UserId = request.ToUserId;

            var stockDiscrepancyApprovals = await context.StockDiscrepancyApprovals
                .Where(a => a.UserId == request.FromUserId &&
                    a.Status == ApprovalStatus.Pending).ToListAsync();
            foreach (var a in stockDiscrepancyApprovals)
                a.UserId = request.ToUserId;

            // Staff Requisitions
            var srApprovals = await context
                .StaffRequisitionApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in srApprovals)
                a.UserId = request.ToUserId;

            // Leave Requests
            var lrApprovals = await context
                .LeaveRequestApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in lrApprovals)
                a.UserId = request.ToUserId;

            // Overtime Requests
            var orApprovals = await context
                .OvertimeRequestApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in orApprovals)
                a.UserId = request.ToUserId;

            // Job Requests
            var jrApprovals = await context
                .JobRequestApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in jrApprovals)
                a.UserId = request.ToUserId;

            // Stock Adjustments
            var saApprovals = await context
                .StockAdjustmentApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in saApprovals)
                a.UserId = request.ToUserId;

            // Approved vendor lists
            var avlApprovals = await context
                .ApprovedVendorListApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in avlApprovals)
                a.UserId = request.ToUserId;

            // STP revisions
            var stpApprovals = await context
                .StpRevisionApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in stpApprovals)
                a.UserId = request.ToUserId;

            // Documents decided on their own page
            var documentApprovals = await context
                .DocumentApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in documentApprovals)
                a.UserId = request.ToUserId;

            // Service Memos
            var smApprovals = await context
                .ServiceMemoApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in smApprovals)
                a.UserId = request.ToUserId;

            // Proforma Invoices
            var piApprovals = await context
                .ProformaInvoiceApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in piApprovals)
                a.UserId = request.ToUserId;

            // Production Orders
            var productionOrderApprovals = await context
                .ProductionOrderApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in productionOrderApprovals)
                a.UserId = request.ToUserId;

            // Customer Quotations
            var customerQuotationApprovals = await context
                .CustomerQuotationApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in customerQuotationApprovals)
                a.UserId = request.ToUserId;

            // Allocate Production Orders
            var apoApprovals = await context
                .AllocateProductionOrderApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in apoApprovals)
                a.UserId = request.ToUserId;

            // Finished Goods Transfer Notes
            var fgtnApprovals = await context
                .FinishedGoodsTransferNoteApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in fgtnApprovals)
                a.UserId = request.ToUserId;

            // Production Extra Packing
            var pepApprovals = await context
                .ProductionExtraPackingApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                )
                .ToListAsync();
            foreach (var a in pepApprovals)
                a.UserId = request.ToUserId;

            // Response Approvals
            var responseApprovals = await context
                .ResponseApprovals.Where(a =>
                    a.UserId == request.FromUserId && a.Status == ApprovalStatus.Pending
                    && a.ActivatedAt.HasValue
                    && a.ApprovalRound
                        == context.ResponseApprovals
                            .Where(item => item.ResponseId == a.ResponseId)
                            .Max(item => item.ApprovalRound)
                )
                .ToListAsync();
            foreach (var a in responseApprovals)
                a.UserId = request.ToUserId;

            await context.SaveChangesAsync();
            await transaction.CommitAsync();

            return Result.Success();
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            logger.LogError(
                ex,
                "Error transferring approval rights from {FromUserId} to {ToUserId}",
                request.FromUserId,
                request.ToUserId
            );
            return Error.Failure(
                "Approval.TransferError",
                "An error occurred while transferring approval rights."
            );
        }
    }
}
