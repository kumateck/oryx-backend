using System.Data;
using APP.Extensions;
using APP.IRepository;
using APP.Repository.QcWorksheets;
using APP.Services.Production;
using APP.Services.ProductionActivityStepEventPublisher;
using APP.Services.QcWorksheets;
using APP.Utils;
using APP.Services.Forms;
using APP.Services.Formulas;
using Microsoft.AspNetCore.Http;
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
using DOMAIN.Entities.RndTechnologyTransfers;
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

        var existingApproval = await context.Approvals.FirstOrDefaultAsync(a => a.Id == approvalId);
        if (existingApproval is null)
        {
            return Error.NotFound("Approval.NotFound", "Approval was not found");
        }

        if (await context.Approvals.AnyAsync(item => item.Id != approvalId && item.ItemType == request.ItemType))
            return Error.Validation("Approval", "Approval for this type already exists");

        mapper.Map(request, existingApproval);
        existingApproval.LastUpdatedById = userId;

        context.Approvals.Update(existingApproval);
        await context.SaveChangesAsync();
        return Result.Success();
    }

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

        if (modelType == nameof(StockDiscrepancy))
            return await StockDiscrepancyApprovalHandler.ReviewAsync(
                context, modelId, userId, roleIds, comments, ApprovalStatus.Approved);
        if (modelType == nameof(ShipmentDiscrepancy))
            return await ShipmentDiscrepancyApprovalHandler.ReviewAsync(
                context, modelId, userId, roleIds, comments, ApprovalStatus.Approved);
        if (modelType == StockRequisitionIssueApprovalHandler.ModelType)
            return Error.Conflict("StockRequisitionIssue.Review", "Issued stock is checked on its review: confirm or return it from Pending reviews.");
        if (modelType == nameof(StaffRequisition))
            return await StaffAndProductionApprovalHandler.ReviewStaffAsync(
                context, modelId, userId, roleIds, comments, ApprovalStatus.Approved);
        if (modelType == nameof(ProductionOrder))
            return await StaffAndProductionApprovalHandler.ReviewProductionAsync(
                context, modelId, userId, roleIds, comments, ApprovalStatus.Approved);

        if (modelType == nameof(AllocateProductionOrder))
            return await AllocateProductionOrderApprovalHandler.ApproveAsync(
                context, modelId, userId, roleIds, comments);

        if (modelType == nameof(CustomerQuotation))
            return await CustomerQuotationApprovalHandler.ApproveAsync(
                context, modelId, userId, roleIds, comments);

        if (modelType == nameof(SupplierPricingAgreement))
            return await SupplierPricingAgreementApprovalHandler.ApproveAsync(
                context, modelId, userId, roleIds, comments);

        if (modelType == CostingPriceListApprovalHandler.ModelType)
            return await CostingPriceListApprovalHandler.Decide(context, modelId, userId, comments, true);

        if (modelType == ApprovedVendorListApprovalHandler.ModelType)
            return await ApprovedVendorListApprovalHandler.ApproveAsync(
                context, modelId, userId, roleIds, comments);

        if (modelType == StpRevisionApprovalHandler.ModelType)
            return await StpRevisionApprovalHandler.ApproveAsync(
                context, modelId, userId, roleIds, comments);

        if (modelType == nameof(RndProject))
            return await RndProjectApprovalHandler.ApproveAsync(
                context, modelId, userId, roleIds, comments);
        if (modelType == nameof(RndFormulation))
            return await RndFormulationApprovalHandler.ApproveAsync(
                context, modelId, userId, roleIds, comments);
        if (modelType == nameof(RndTechnologyTransfer))
            return await RndTechnologyTransferApprovalHandler.ApproveAsync(
                context, modelId, userId, roleIds, comments);

        // Rebuilt QC module. The handler refuses unless the caller re-authenticated during
        // this request, so reaching this through the generic approval endpoint cannot sign
        // a QC document — see IQcReauthContext.
        if (QcWorksheetModelTypes.IsQcWorksheetModelType(modelType))
            return await QcApprovalHandler.ApproveAsync(
                context,
                serviceProvider.GetService<IQcReauthContext>(),
                modelType, modelId, userId, roleIds, comments);

        if (modelType is "PurchaseRequisition" or "StockRequisition" or "TrialRequisition")
        {
            var requisition = await context
                .Requisitions.AsSplitQuery()
                .Include(r => r.Approvals)
                .Include(requisition => requisition.Items)
                .FirstOrDefaultAsync(r => r.Id == modelId);

            if (requisition is null)
                return RequisitionErrors.NotFound(modelId);

            var expectedType = modelType switch
            {
                "PurchaseRequisition" => RequisitionType.Purchase,
                "StockRequisition" => RequisitionType.Stock,
                "TrialRequisition" => RequisitionType.Trial,
                _ => throw new NotSupportedException($"Unsupported requisition modelType '{modelType}'."),
            };

            if (requisition.RequisitionType != expectedType)
            {
                return Error.Validation(
                    "Approval.TypeMismatch",
                    $"Requisition type mismatch. Expected {expectedType} but got {requisition.RequisitionType}."
                );
            }

            if (requisition.RequisitionType == RequisitionType.Stock && requisition.Status == RequestStatus.Rejected)
                return Error.Conflict("StockRequisition.Rejected", "This request was rejected. Raise and approve a new stock requisition.");
            if (requisition.RequisitionType == RequisitionType.Stock
                && (requisition.Status == RequestStatus.Completed
                    || requisition.Items.Any(item => item.Status == RequestStatus.Completed || item.QuantityReceived > 0)
                    || await StockRequisitionState.HasIssueEvidence(context, modelId)))
                return Error.Conflict("StockRequisition.AlreadyIssued", "This stock requisition has already been issued. Use the existing issue for its warehouse check.");

            var approvalStages = requisition
                .Approvals.Select(item => new ResponsibleApprovalStage
                {
                    RoleId = item.RoleId,
                    UserId = item.UserId,
                    Order = item.Order,
                    Status = item.Status,
                    Required = item.Required,
                    ApprovalTime = item.ApprovalTime,
                    ActivatedAt = item.ActivatedAt,
                    Comments = item.Comments,
                })
                .ToList();

            var currentApprovals = GetCurrentApprovalStage(approvalStages, userId, roleIds);

            var approvableStage = currentApprovals.FirstOrDefault();

            if (approvableStage == null)
            {
                return Error.Validation(
                    "Approval.Unauthorized",
                    "You are not authorized to approve this resource at this time."
                );
            }

            // Approve the stage in the actual tracked list (not the mapped one)
            var stageToApprove = requisition.Approvals.First(stage =>
                stage.Status != ApprovalStatus.Approved && stage.Order == approvableStage.Order
            );

            stageToApprove.Status = ApprovalStatus.Approved;
            stageToApprove.ApprovalTime = DateTime.UtcNow;
            stageToApprove.Comments = comments;
            stageToApprove.ApprovedById = userId;
            context.RequisitionApprovals.Update(stageToApprove);

            // Optionally mark requisition as fully approved if all required stages are approved
            var allRequiredApproved = requisition
                .Approvals.Where(s => s.Required)
                .All(s => s.Status == ApprovalStatus.Approved);

            if (allRequiredApproved)
            {
                requisition.Approved = true;
                requisition.Status = RequestStatus.Pending;
                foreach (var item in requisition.Items)
                {
                    item.Status = RequestStatus.Pending;
                }
                context.Requisitions.Update(requisition);
            }
            context.Requisitions.Update(requisition);
            await context.SaveChangesAsync();

            //activate next pending stages
            var nextPendingStages = requisition
                .Approvals.Where(s => s.Status == ApprovalStatus.Pending && s.ActivatedAt == null)
                .OrderBy(s => s.Order)
                .ToList();

            if (nextPendingStages.Count != 0)
            {
                // Get the current approval stages after the approval
                var updatedApprovalStages = requisition
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var newlyActiveStages = GetNextApprovalStages(
                        updatedApprovalStages,
                        userId,
                        roleIds
                    )
                    .Where(s => !s.ActivatedAt.HasValue)
                    .ToList();

                foreach (var stageToActivate in newlyActiveStages)
                {
                    var actualStage = requisition.Approvals.First(ra =>
                        ra.Status == ApprovalStatus.Pending
                        && !ra.ActivatedAt.HasValue
                        && ra.Order == stageToActivate.Order
                        && (
                            ra.UserId == stageToActivate.UserId && stageToActivate.UserId.HasValue
                            || (
                                ra.RoleId == stageToActivate.RoleId
                                && stageToActivate.RoleId.HasValue
                            )
                        )
                    );
                    actualStage.ActivatedAt = DateTime.UtcNow;
                    context.RequisitionApprovals.Update(actualStage);
                }
            }
            await context.SaveChangesAsync();
            await AddApprovalLogs(
                new CreateApprovalLog
                {
                    UserId = userId,
                    Comments = comments,
                    Status = ApprovalStatus.Approved,
                    ModelId = requisition.Id,
                }
            );
            return Result.Success();
        }

        // Handle other models
        switch (modelType)
        {
            case nameof(PurchaseOrder):
                var purchaseOrder = await context
                    .PurchaseOrders.Include(po => po.Approvals)
                    .FirstOrDefaultAsync(po => po.Id == modelId);

                if (purchaseOrder is null)
                    return Error.Validation(
                        "PurchaseOrder.NotFound",
                        $"Purchase Order {modelId} not found."
                    );

                var purchaseOrderApprovalStages = purchaseOrder
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var purchaseOrderCurrentApprovals = GetCurrentApprovalStage(
                    purchaseOrderApprovalStages,
                    userId,
                    roleIds
                );

                var purchaseOrderApprovingStage = purchaseOrderCurrentApprovals.FirstOrDefault();

                if (purchaseOrderApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the purchase order stage in the actual tracked list
                var stageToApprovePo = purchaseOrder.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == purchaseOrderApprovingStage.Order
                );

                stageToApprovePo.Status = ApprovalStatus.Approved;
                stageToApprovePo.ApprovalTime = DateTime.UtcNow;
                stageToApprovePo.Comments = comments;
                stageToApprovePo.ApprovedById = userId;

                // Optionally mark purchase order as fully approved
                var allRequiredPoApproved = purchaseOrder
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequiredPoApproved)
                {
                    purchaseOrder.Approved = true;
                    purchaseOrder.Status = PurchaseOrderStatus.Approved;
                    purchaseOrder.Approved = true;
                    context.PurchaseOrders.Update(purchaseOrder);
                }
                await context.SaveChangesAsync();

                //activate next pending stages
                var nextPendingStages = purchaseOrder
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextPendingStages.Count != 0)
                {
                    // Get the current approval stages after the approval
                    var updatedApprovalStages = purchaseOrder
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = purchaseOrder.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );
                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.PurchaseOrderApprovals.Update(actualStage);
                    }
                }
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = purchaseOrder.Id,
                    }
                );
                return Result.Success();

            case nameof(BillingSheet):
                var billingSheet = await context
                    .BillingSheets.Include(bs => bs.Approvals)
                    .FirstOrDefaultAsync(bs => bs.Id == modelId);

                if (billingSheet is null)
                    return Error.Validation(
                        "BillingSheet.NotFound",
                        $"Billing Sheet {modelId} not found."
                    );

                var billingSheetApprovalStages = billingSheet
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var billingSheetCurrentApprovals = GetCurrentApprovalStage(
                    billingSheetApprovalStages,
                    userId,
                    roleIds
                );

                var billingSheetApprovingStage = billingSheetCurrentApprovals.FirstOrDefault();

                if (billingSheetApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the billing sheet stage in the actual tracked list
                var stageToApproveBs = billingSheet.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == billingSheetApprovingStage.Order
                );

                stageToApproveBs.Status = ApprovalStatus.Approved;
                stageToApproveBs.ApprovalTime = DateTime.UtcNow;
                stageToApproveBs.Comments = comments;
                stageToApproveBs.ApprovedById = userId;

                // Optionally mark billing sheet as fully approved
                var allRequiredBsApproved = billingSheet
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequiredBsApproved)
                {
                    billingSheet.Approved = true;
                    billingSheet.Status = BillingSheetStatus.Pending;
                    context.BillingSheets.Update(billingSheet);
                }
                await context.SaveChangesAsync();

                //activate next pending stages
                var nextBillingStages = billingSheet
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextBillingStages.Count != 0)
                {
                    // Get the current approval stages after the approval
                    var updatedApprovalStages = billingSheet
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = billingSheet.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );
                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.BillingSheetApprovals.Update(actualStage);
                    }
                }
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = billingSheet.Id,
                    }
                );
                return Result.Success();

            case nameof(StaffRequisition):
                var staffRequisition = await context
                    .StaffRequisitions.Include(lr => lr.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (staffRequisition is null)
                    return Error.Validation(
                        "StaffRequisition.NotFound",
                        $"Staff Requisition {modelId} not found."
                    );

                var staffRequisitionApprovalStages = staffRequisition
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var staffRequisitionCurrentApprovals = GetCurrentApprovalStage(
                    staffRequisitionApprovalStages,
                    userId,
                    roleIds
                );

                var staffRequisitionApprovingStage =
                    staffRequisitionCurrentApprovals.FirstOrDefault();

                if (staffRequisitionApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the leave request stage in the actual tracked list
                var stageToApproveSr = staffRequisition.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == staffRequisitionApprovingStage.Order
                );

                stageToApproveSr.Status = ApprovalStatus.Approved;
                stageToApproveSr.ApprovalTime = DateTime.UtcNow;
                stageToApproveSr.Comments = comments;
                stageToApproveSr.ApprovedById = userId;

                // Optionally mark staff requisition as fully approved
                var allRequiredSrApproved = staffRequisition
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);
                if (allRequiredSrApproved)
                {
                    staffRequisition.Approved = true;
                    staffRequisition.StaffRequisitionStatus = StaffRequisitionStatus.Approved;
                    context.StaffRequisitions.Update(staffRequisition);
                }
                await context.SaveChangesAsync();

                //activate next pending stages
                var nextStaffRequisitionStage = staffRequisition
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextStaffRequisitionStage.Count != 0)
                {
                    // Get the current approval stages after the approval
                    var updatedApprovalStages = staffRequisition
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = staffRequisition.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );
                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.StaffRequisitionApprovals.Update(actualStage);
                    }
                }
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = staffRequisition.Id,
                    }
                );
                return Result.Success();

            case nameof(LeaveRequest):
                var leaveRequest = await context
                    .LeaveRequests.Include(lr => lr.Approvals)
                    .Include(lr => lr.Employee)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (leaveRequest is null)
                    return Error.Validation(
                        "LeaveRequest.NotFound",
                        $"Leave Request {modelId} not found."
                    );

                var leaveRequestApprovalStages = leaveRequest
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var leaveRequestCurrentApprovals = GetCurrentApprovalStage(
                    leaveRequestApprovalStages,
                    userId,
                    roleIds
                );

                var leaveRequestApprovingStage = leaveRequestCurrentApprovals.FirstOrDefault();

                if (leaveRequestApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the leave request stage in the actual tracked list
                var stageToApproveLr = leaveRequest.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == leaveRequestApprovingStage.Order
                );

                stageToApproveLr.Status = ApprovalStatus.Approved;
                stageToApproveLr.ApprovalTime = DateTime.UtcNow;
                stageToApproveLr.Comments = comments;
                //context.LeaveRequestApprovals.Update(stageToApproveLr);

                // Optionally mark a leave request as fully approved
                var allRequiredLrApproved = leaveRequest
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);
                if (allRequiredLrApproved)
                {
                    leaveRequest.Approved = true;
                    leaveRequest.LeaveStatus = LeaveStatus.Approved;
                    context.LeaveRequests.Update(leaveRequest);
                }
                await context.SaveChangesAsync();

                //activate next pending stages
                var nextLeaveStage = leaveRequest
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextLeaveStage.Count != 0)
                {
                    // Get the current approval stages after the approval
                    var updatedApprovalStages = leaveRequest
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = leaveRequest.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );
                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.LeaveRequestApprovals.Update(actualStage);
                    }
                }
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = leaveRequest.Id,
                    }
                );
                return Result.Success();

            case nameof(PayrollRun):
                var payrollRun = await context
                    .PayrollRuns.Include(pr => pr.Approvals)
                    .FirstOrDefaultAsync(pr => pr.Id == modelId);

                if (payrollRun is null)
                    return Error.Validation(
                        "PayrollRun.NotFound",
                        $"Payroll run {modelId} not found."
                    );

                var payrollRunApprovalStages = payrollRun
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var payrollRunCurrentApprovals = GetCurrentApprovalStage(
                    payrollRunApprovalStages,
                    userId,
                    roleIds
                );

                var payrollRunApprovingStage = payrollRunCurrentApprovals.FirstOrDefault();

                if (payrollRunApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                var stageToApprovePr = payrollRun.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == payrollRunApprovingStage.Order
                );

                stageToApprovePr.Status = ApprovalStatus.Approved;
                stageToApprovePr.ApprovalTime = DateTime.UtcNow;
                stageToApprovePr.Comments = comments;
                stageToApprovePr.ApprovedById = userId;

                var allRequiredPrApproved = payrollRun
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequiredPrApproved)
                {
                    payrollRun.Approved = true;
                    payrollRun.Status = PayrollRunStatus.Approved;
                    context.PayrollRuns.Update(payrollRun);
                }
                await context.SaveChangesAsync();

                var nextPayrollRunStages = payrollRun
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextPayrollRunStages.Count != 0)
                {
                    var updatedApprovalStages = payrollRun
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = payrollRun.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );
                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.PayrollRunApprovals.Update(actualStage);
                    }
                }
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = payrollRun.Id,
                    }
                );
                return Result.Success();

            case nameof(PerformanceReview):
                var performanceReview = await context
                    .PerformanceReviews.Include(pr => pr.Approvals)
                    .FirstOrDefaultAsync(pr => pr.Id == modelId);

                if (performanceReview is null)
                    return Error.Validation(
                        "PerformanceReview.NotFound",
                        $"Performance review {modelId} not found."
                    );

                var performanceReviewApprovalStages = performanceReview
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var performanceReviewCurrentApprovals = GetCurrentApprovalStage(
                    performanceReviewApprovalStages,
                    userId,
                    roleIds
                );

                var performanceReviewApprovingStage = performanceReviewCurrentApprovals.FirstOrDefault();

                if (performanceReviewApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                var stageToApprovePrf = performanceReview.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == performanceReviewApprovingStage.Order
                );

                stageToApprovePrf.Status = ApprovalStatus.Approved;
                stageToApprovePrf.ApprovalTime = DateTime.UtcNow;
                stageToApprovePrf.Comments = comments;
                stageToApprovePrf.ApprovedById = userId;

                var allRequiredPrfApproved = performanceReview
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequiredPrfApproved)
                {
                    performanceReview.Approved = true;
                    performanceReview.Status = PerformanceReviewStatus.Completed;
                    context.PerformanceReviews.Update(performanceReview);
                }
                await context.SaveChangesAsync();

                var nextPerformanceReviewStages = performanceReview
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextPerformanceReviewStages.Count != 0)
                {
                    var updatedApprovalStages = performanceReview
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = performanceReview.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );
                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.PerformanceReviewApprovals.Update(actualStage);
                    }
                }
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = performanceReview.Id,
                    }
                );
                return Result.Success();

            case nameof(OvertimeRequest):
                var overtimeRequest = await context
                    .OvertimeRequests.Include(lr => lr.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (overtimeRequest is null)
                    return Error.Validation(
                        "OvertimeRequest.NotFound",
                        $"Overtime Request {modelId} not found."
                    );

                var overtimeRequestApprovalStages = overtimeRequest
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var overtimeRequestCurrentApprovals = GetCurrentApprovalStage(
                    overtimeRequestApprovalStages,
                    userId,
                    roleIds
                );

                var overtimeRequestApprovingStage =
                    overtimeRequestCurrentApprovals.FirstOrDefault();

                if (overtimeRequestApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the overtime request stage in the actual tracked list
                var stageToApproveOr = overtimeRequest.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == overtimeRequestApprovingStage.Order
                );

                stageToApproveOr.Status = ApprovalStatus.Approved;
                stageToApproveOr.ApprovalTime = DateTime.UtcNow;
                stageToApproveOr.Comments = comments;
                //context.OvertimeRequestApprovals.Update(stageToApproveOr);

                // Optionally mark a overtime request as fully approved
                var allRequiredOrApproved = overtimeRequest
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);
                if (allRequiredOrApproved)
                {
                    overtimeRequest.Approved = true;
                    overtimeRequest.Status = OvertimeStatus.Approved;
                    overtimeRequest.ApprovalStatus = ApprovalStatus.Approved;
                    context.OvertimeRequests.Update(overtimeRequest);
                }
                await context.SaveChangesAsync();

                //activate next pending stages
                var nextOvertimeStage = overtimeRequest
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextOvertimeStage.Count != 0)
                {
                    // Get the current approval stages after the approval
                    var updatedApprovalStages = overtimeRequest
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = overtimeRequest.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );
                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.OvertimeRequestApprovals.Update(actualStage);
                    }
                }
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = overtimeRequest.Id,
                    }
                );
                return Result.Success();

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

                var stageToApproveRe = ResponseApprovalRoundManager.DecisionStage(currentResponseApprovals, userId, roleIds);
                if (stageToApproveRe is null)
                    return Error.Validation("Approval.Unauthorized", "You are not authorized to decide this response at this time.");

                var reportingReview = await ProductAssayReportingRuntime.PrepareApproval(context, response, userId,
                    calculationClient, httpContextAccessor?.HttpContext?.Request.Headers.IfMatch.ToString());
                if (reportingReview.IsFailure) return reportingReview;
                if (!(await APP.Services.Authorization.CurrentPermissionSet.Load(context, userId)).Contains(PermissionKeys.CanApproveResponse))
                    return Error.Forbidden("Response.Permission", "Your certificate approval permission changed. Reload before approving.");

                stageToApproveRe.Status = ApprovalStatus.Approved;
                stageToApproveRe.ApprovalTime = DateTime.UtcNow;
                stageToApproveRe.Comments = comments;
                stageToApproveRe.ApprovedById = userId;
                //context.ResponseApprovals.Update(stageToApproveRe);

                // Optionally mark a leave request as fully approved
                var allRequiredReApproved = currentResponseApprovals
                    .Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequiredReApproved)
                {
                    var finalApproval = await ResponseFinalApproval.ApplyAsync(
                        context, response, userId);
                    if (!finalApproval.IsSuccess)
                        return finalApproval;
                }
                else
                {
                    ResponseApprovalRoundManager.ActivateEligible(currentResponseApprovals, DateTime.UtcNow);
                }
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
            catch (Exception error) when (IsResponseDecisionConflict(error))
            {
                context.ChangeTracker.Clear();
                return Error.Conflict("Response.ApprovalChanged", "Another decision changed this approval. Reload the response before trying again.");
            }

            case nameof(ProformaInvoice):
                var proformaInvoice = await context
                    .ProformaInvoices.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .Include(proformaInvoice => proformaInvoice.AllocateProductionOrder)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (proformaInvoice is null)
                    return Error.Validation(
                        "AllocationProductionOrder.NotFound",
                        $"Allocation production order {modelId} not found."
                    );

                var allocateProductionOrderApprovalStages = proformaInvoice
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var allocationCurrentApprovals = GetCurrentApprovalStage(
                    allocateProductionOrderApprovalStages,
                    userId,
                    roleIds
                );

                var allocationApprovingStage = allocationCurrentApprovals.FirstOrDefault();

                if (allocationApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the leave request stage in the actual tracked list
                var stageToApproveAl = proformaInvoice.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == allocationApprovingStage.Order
                );

                stageToApproveAl.Status = ApprovalStatus.Approved;
                stageToApproveAl.ApprovalTime = DateTime.UtcNow;
                stageToApproveAl.Comments = comments;
                stageToApproveAl.ApprovedById = userId;
                //context.ProductionOrderApprovals.Update(stageToApproveAl);

                // Optionally mark a leave request as fully approved
                var allRequiredAlApproved = proformaInvoice
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequiredAlApproved)
                {
                    proformaInvoice.Approved = true;
                    proformaInvoice.AllocateProductionOrder.Approved = true;
                    context.ProformaInvoices.Update(proformaInvoice);
                }

                await context.SaveChangesAsync();

                //activate next pending stages
                var nextAllocationStage = proformaInvoice
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextAllocationStage.Count != 0)
                {
                    // Get the current approval stages after the approval
                    var updatedApprovalStages = proformaInvoice
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = proformaInvoice.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );
                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.ProformaInvoiceApprovals.Update(actualStage);
                    }
                }
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = proformaInvoice.Id,
                    }
                );
                return Result.Success();

            case nameof(ShipmentDocument):
                var shipmentDocument = await context
                    .ShipmentDocuments.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (shipmentDocument is null)
                    return Error.Validation(
                        "ShipmentDocument.NotFound",
                        $"Shipment document {modelId} not found."
                    );

                var shipmentDocumentOrderApprovalStages = shipmentDocument
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var shipmentDocumentCurrentApprovals = GetCurrentApprovalStage(
                    shipmentDocumentOrderApprovalStages,
                    userId,
                    roleIds
                );

                var shipmentDocumentApprovingStage =
                    shipmentDocumentCurrentApprovals.FirstOrDefault();

                if (shipmentDocumentApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the leave request stage in the actual tracked list
                var stageToApproveSd = shipmentDocument.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == shipmentDocumentApprovingStage.Order
                );

                stageToApproveSd.Status = ApprovalStatus.Approved;
                stageToApproveSd.ApprovalTime = DateTime.UtcNow;
                stageToApproveSd.Comments = comments;
                stageToApproveSd.ApprovedById = userId;
                //context.ProductionOrderApprovals.Update(stageToApproveAl);

                // Optionally mark a leave request as fully approved
                var allRequireSdlApproved = shipmentDocument
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequireSdlApproved)
                {
                    shipmentDocument.Approved = true;
                }

                context.ShipmentDocuments.Update(shipmentDocument);
                await context.SaveChangesAsync();

                //activate next pending stages
                var nextShipmentStage = shipmentDocument
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextShipmentStage.Count != 0)
                {
                    // Get the current approval stages after the approval
                    var updatedApprovalStages = shipmentDocument
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = shipmentDocument.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );
                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.ShipmentDocumentApprovals.Update(actualStage);
                    }
                }
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = shipmentDocument.Id,
                    }
                );
                return Result.Success();

            case nameof(JobRequest):
                var jobRequest = await context
                    .JobRequests.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (jobRequest is null)
                    return Error.Validation(
                        "JobRequest.NotFound",
                        $"Job request {modelId} not found."
                    );

                var jobRequestOrderApprovalStages = jobRequest
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var jobRequestCurrentApprovals = GetCurrentApprovalStage(
                    jobRequestOrderApprovalStages,
                    userId,
                    roleIds
                );

                var jobRequestApprovingStage = jobRequestCurrentApprovals.FirstOrDefault();

                if (jobRequestApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the job request stage in the actual tracked list
                var stageToApproveJr = jobRequest.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == jobRequestApprovingStage.Order
                );

                stageToApproveJr.Status = ApprovalStatus.Approved;
                stageToApproveJr.ApprovalTime = DateTime.UtcNow;
                stageToApproveJr.Comments = comments;
                stageToApproveJr.ApprovedById = userId;

                // Check if the job request is fully approved
                var allRequireJrApproved = jobRequest
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequireJrApproved)
                {
                    jobRequest.Approved = true;
                }

                context.JobRequests.Update(jobRequest);
                await context.SaveChangesAsync();

                // Activate next pending stages
                var nextJobRequestStage = jobRequest
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextJobRequestStage.Count != 0)
                {
                    // Get the current approval stages after the approval
                    var updatedApprovalStages = jobRequest
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = jobRequest.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );

                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.JobRequestApprovals.Update(actualStage);
                    }
                }

                await context.SaveChangesAsync();

                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = jobRequest.Id,
                    }
                );

                return Result.Success();

            case nameof(ProductionExtraPacking):
                var productionExtraPacking = await context
                    .ProductionExtraPackings.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (productionExtraPacking is null)
                    return Error.Validation(
                        "ProductionExtraPacking.NotFound",
                        $"Production extra packing {modelId} not found."
                    );

                var productionExtraPackingOrderApprovalStages = productionExtraPacking
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var productionExtraPackingCurrentApprovals = GetCurrentApprovalStage(
                    productionExtraPackingOrderApprovalStages,
                    userId,
                    roleIds
                );

                var productionExtraPackingApprovingStage =
                    productionExtraPackingCurrentApprovals.FirstOrDefault();

                if (productionExtraPackingApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the production extra packing stage in the actual tracked list
                var stageToApprovePep = productionExtraPacking.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == productionExtraPackingApprovingStage.Order
                );

                stageToApprovePep.Status = ApprovalStatus.Approved;
                stageToApprovePep.ApprovalTime = DateTime.UtcNow;
                stageToApprovePep.Comments = comments;
                stageToApprovePep.ApprovedById = userId;

                // Check if the production extra packing is fully approved
                var allRequirePepApproved = productionExtraPacking
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequirePepApproved)
                {
                    productionExtraPacking.Approved = true;
                    productionExtraPacking.Status = ProductionExtraPackingStatus.InProgress;
                }

                context.ProductionExtraPackings.Update(productionExtraPacking);
                await context.SaveChangesAsync();

                // Activate next pending stages
                var nextPepStage = productionExtraPacking
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextPepStage.Count != 0)
                {
                    // Get the current approval stages after the approval
                    var updatedApprovalStages = productionExtraPacking
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = productionExtraPacking.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );

                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.ProductionExtraPackingApprovals.Update(actualStage);
                    }
                }

                await context.SaveChangesAsync();

                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = productionExtraPacking.Id,
                    }
                );

                return Result.Success();

            case nameof(FinishedGoodsTransferNote):
                var finishedGoodsTransferNote = await context
                    .FinishedGoodsTransferNotes.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (finishedGoodsTransferNote is null)
                    return Error.Validation(
                        "FinishedGoodsTransferNote.NotFound",
                        $"Finished goods transfer note {modelId} not found."
                    );

                var fgtnOrderApprovalStages = finishedGoodsTransferNote
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var fgtnCurrentApprovals = GetCurrentApprovalStage(
                    fgtnOrderApprovalStages,
                    userId,
                    roleIds
                );

                var fgtnApprovingStage = fgtnCurrentApprovals.FirstOrDefault();

                if (fgtnApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the finished goods transfer note stage in the actual tracked list
                var stageToApproveFgtn = finishedGoodsTransferNote.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == fgtnApprovingStage.Order
                );

                stageToApproveFgtn.Status = ApprovalStatus.Approved;
                stageToApproveFgtn.ApprovalTime = DateTime.UtcNow;
                stageToApproveFgtn.Comments = comments;
                stageToApproveFgtn.ApprovedById = userId;

                // Check if the finished goods transfer note is fully approved
                var allRequireFgtnApproved = finishedGoodsTransferNote
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequireFgtnApproved)
                {
                    finishedGoodsTransferNote.Approved = true;
                }

                context.FinishedGoodsTransferNotes.Update(finishedGoodsTransferNote);
                await context.SaveChangesAsync();

                // Activate next pending stages
                var nextFgtnStage = finishedGoodsTransferNote
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextFgtnStage.Count != 0)
                {
                    // Get the current approval stages after the approval
                    var updatedApprovalStages = finishedGoodsTransferNote
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = finishedGoodsTransferNote.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );

                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.FinishedGoodsTransferNoteApprovals.Update(actualStage);
                    }
                }

                await context.SaveChangesAsync();

                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = finishedGoodsTransferNote.Id,
                    }
                );

                return Result.Success();

            case nameof(StockAdjustment):
                var stockAdjustment = await context
                    .StockAdjustments.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .Include(a => a.Lines)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (stockAdjustment is null)
                    return Error.Validation(
                        "StockAdjustment.NotFound",
                        $"Stock adjustment {modelId} not found."
                    );

                var stockAdjustmentOrderApprovalStages = stockAdjustment
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var stockAdjustmentCurrentApprovals = GetCurrentApprovalStage(
                    stockAdjustmentOrderApprovalStages,
                    userId,
                    roleIds
                );

                var stockAdjustmentApprovingStage =
                    stockAdjustmentCurrentApprovals.FirstOrDefault();

                if (stockAdjustmentApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the stage
                var stageToApproveSa = stockAdjustment.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == stockAdjustmentApprovingStage.Order
                );

                stageToApproveSa.Status = ApprovalStatus.Approved;
                stageToApproveSa.ApprovalTime = DateTime.UtcNow;
                stageToApproveSa.Comments = comments;
                stageToApproveSa.ApprovedById = userId;

                // Check if fully approved
                var allRequireSaApproved = stockAdjustment
                    .Approvals.Where(s => s.Required)
                    .All(s => s.Status == ApprovalStatus.Approved);

                if (allRequireSaApproved)
                {
                    stockAdjustment.Approved = true;
                    // Apply the adjustment
                    var stockRepo =
                        serviceProvider.GetRequiredService<IStockAdjustmentRepository>();
                    var applyResult = await stockRepo.ApplyStockAdjustment(
                        stockAdjustment.Id,
                        userId
                    );
                    if (!applyResult.IsSuccess)
                        return applyResult.Error;
                }

                context.StockAdjustments.Update(stockAdjustment);
                await context.SaveChangesAsync();

                // Activate next stages
                var nextSaStage = stockAdjustment
                    .Approvals.Where(s =>
                        s.Status == ApprovalStatus.Pending && s.ActivatedAt == null
                    )
                    .OrderBy(s => s.Order)
                    .ToList();

                if (nextSaStage.Count != 0)
                {
                    var updatedApprovalStages = stockAdjustment
                        .Approvals.Select(item => new ResponsibleApprovalStage
                        {
                            RoleId = item.RoleId,
                            UserId = item.UserId,
                            Order = item.Order,
                            Status = item.Status,
                            Required = item.Required,
                            ApprovalTime = item.ApprovalTime,
                            ActivatedAt = item.ActivatedAt,
                            Comments = item.Comments,
                        })
                        .ToList();

                    var newlyActiveStages = GetNextApprovalStages(
                            updatedApprovalStages,
                            userId,
                            roleIds
                        )
                        .Where(s => !s.ActivatedAt.HasValue)
                        .ToList();

                    foreach (var stageToActivate in newlyActiveStages)
                    {
                        var actualStage = stockAdjustment.Approvals.First(ra =>
                            ra.Status == ApprovalStatus.Pending
                            && !ra.ActivatedAt.HasValue
                            && ra.Order == stageToActivate.Order
                            && (
                                ra.UserId == stageToActivate.UserId
                                    && stageToActivate.UserId.HasValue
                                || (
                                    ra.RoleId == stageToActivate.RoleId
                                    && stageToActivate.RoleId.HasValue
                                )
                            )
                        );

                        actualStage.ActivatedAt = DateTime.UtcNow;
                        context.StockAdjustmentApprovals.Update(actualStage);
                    }
                }

                await context.SaveChangesAsync();

                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Approved,
                        ModelId = stockAdjustment.Id,
                    }
                );

                return Result.Success();

            default:
                return Error.Validation(
                    "Approval.InvalidType",
                    $"Unsupported model type: {modelType}"
                );
        }
    }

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

        if (modelType == nameof(StockDiscrepancy))
            return await StockDiscrepancyApprovalHandler.ReviewAsync(
                context, modelId, userId, roleIds, comments, ApprovalStatus.Rejected);
        if (modelType == nameof(ShipmentDiscrepancy))
            return await ShipmentDiscrepancyApprovalHandler.ReviewAsync(
                context, modelId, userId, roleIds, comments, ApprovalStatus.Rejected);
        if (modelType == StockRequisitionIssueApprovalHandler.ModelType)
            return Error.Conflict("StockRequisitionIssue.Review", "Issued stock is checked on its review: confirm or return it from Pending reviews.");
        if (modelType == nameof(StaffRequisition))
            return await StaffAndProductionApprovalHandler.ReviewStaffAsync(
                context, modelId, userId, roleIds, comments, ApprovalStatus.Rejected);
        if (modelType == nameof(ProductionOrder))
            return await StaffAndProductionApprovalHandler.ReviewProductionAsync(
                context, modelId, userId, roleIds, comments, ApprovalStatus.Rejected);

        if (modelType == nameof(AllocateProductionOrder))
            return await AllocateProductionOrderApprovalHandler.RejectAsync(
                context, modelId, userId, roleIds, comments);

        if (modelType == nameof(CustomerQuotation))
            return await CustomerQuotationApprovalHandler.RejectAsync(
                context, modelId, userId, roleIds, comments);

        if (modelType == nameof(SupplierPricingAgreement))
            return await SupplierPricingAgreementApprovalHandler.RejectAsync(
                context, modelId, userId, roleIds, comments);

        if (modelType == CostingPriceListApprovalHandler.ModelType)
            return await CostingPriceListApprovalHandler.Decide(context, modelId, userId, comments, false);

        if (modelType == ApprovedVendorListApprovalHandler.ModelType)
            return await ApprovedVendorListApprovalHandler.RejectAsync(
                context, modelId, userId, roleIds, comments);

        if (modelType == StpRevisionApprovalHandler.ModelType)
            return await StpRevisionApprovalHandler.RejectAsync(
                context, modelId, userId, roleIds, comments);

        if (modelType == nameof(RndProject))
            return await RndProjectApprovalHandler.RejectAsync(
                context, modelId, userId, roleIds, comments);
        if (modelType == nameof(RndFormulation))
            return await RndFormulationApprovalHandler.RejectAsync(
                context, modelId, userId, roleIds, comments);
        if (modelType == nameof(RndTechnologyTransfer))
            return await RndTechnologyTransferApprovalHandler.RejectAsync(
                context, modelId, userId, roleIds, comments);

        // Rebuilt QC module — same re-authentication gate as ApproveItem above.
        if (QcWorksheetModelTypes.IsQcWorksheetModelType(modelType))
            return await QcApprovalHandler.RejectAsync(
                context,
                serviceProvider.GetService<IQcReauthContext>(),
                modelType, modelId, userId, roleIds, comments);

        if (modelType is "PurchaseRequisition" or "StockRequisition" or "TrialRequisition")
        {
            var requisition = await context
                .Requisitions.Include(r => r.Approvals).Include(r => r.Items).ThenInclude(i => i.Material)
                .FirstOrDefaultAsync(r => r.Id == modelId);

            if (requisition is null)
                return RequisitionErrors.NotFound(modelId);

            var expectedType = modelType switch
            {
                "PurchaseRequisition" => RequisitionType.Purchase,
                "StockRequisition" => RequisitionType.Stock,
                "TrialRequisition" => RequisitionType.Trial,
                _ => throw new NotSupportedException($"Unsupported requisition modelType '{modelType}'."),
            };

            if (requisition.RequisitionType != expectedType)
            {
                return Error.Validation(
                    "Approval.TypeMismatch",
                    $"Requisition type mismatch. Expected {expectedType} but got {requisition.RequisitionType}."
                );
            }

            if (requisition.RequisitionType == RequisitionType.Stock)
            {
                var valid = await StockRequisitionRejection.Validate(context, requisition, userId, comments);
                if (valid.IsFailure) return valid;
                roleIds = await context.UserRoles.Where(role => role.UserId == userId).Select(role => role.RoleId).ToListAsync();
            }
            var approvalStages = requisition
                .Approvals.Select(item => new ResponsibleApprovalStage
                {
                    RoleId = item.RoleId,
                    UserId = item.UserId,
                    Order = item.Order,
                    Status = item.Status,
                    Required = item.Required,
                    ApprovalTime = item.ApprovalTime,
                    ActivatedAt = item.ActivatedAt,
                    Comments = item.Comments,
                })
                .ToList();

            var currentApprovals = GetCurrentApprovalStage(approvalStages, userId, roleIds);

            var approvableStage = currentApprovals.FirstOrDefault();

            if (approvableStage == null)
            {
                return Error.Validation(
                    "Approval.Unauthorized",
                    "You are not authorized to approve this resource at this time."
                );
            }

            // Reject the stage in the actual tracked list (not the mapped one)
            var stageToApprove = requisition.Approvals.First(stage => stage.Order == approvableStage.Order
                && stage.Status == ApprovalStatus.Pending && stage.ActivatedAt.HasValue && (
                (stage.UserId == approvableStage.UserId && stage.UserId == userId)
                || (
                    stage.RoleId == approvableStage.RoleId
                    && approvableStage.RoleId.HasValue
                    && roleIds.Contains(approvableStage.RoleId.Value)
                ))
            );

            if (requisition.RequisitionType == RequisitionType.Stock)
            {
                var valid = await StockRequisitionRejection.Validate(context, requisition, userId, comments);
                if (valid.IsFailure) return valid;
                StockRequisitionRejection.Apply(requisition);
            }
            stageToApprove.Status = ApprovalStatus.Rejected;
            stageToApprove.ApprovalTime = DateTime.UtcNow;
            stageToApprove.Comments = comments;
            stageToApprove.ApprovedById = userId;
            context.RequisitionApprovals.Update(stageToApprove);
            await context.SaveChangesAsync();
            if (requisition.RequisitionType == RequisitionType.Stock
                && !(await APP.Services.Authorization.CurrentPermissionSet.Load(context, userId)).Contains(StockRequisitionRejection.Key(requisition.Items[0].Material.Kind)))
                return Error.Forbidden("StockRequisition.Permission", "Your current permissions changed before recording the rejection.");
            await AddApprovalLogs(
                new CreateApprovalLog
                {
                    UserId = userId,
                    Comments = comments,
                    Status = ApprovalStatus.Rejected,
                    ModelId = requisition.Id,
                }
            );
            return Result.Success();
        }

        // Handle other models
        switch (modelType)
        {
            case nameof(PurchaseOrder):
                var purchaseOrder = await context
                    .PurchaseOrders.Include(po => po.Approvals)
                    .FirstOrDefaultAsync(po => po.Id == modelId);

                if (purchaseOrder is null)
                    return Error.Validation(
                        "PurchaseOrder.NotFound",
                        $"Purchase Order {modelId} not found."
                    );

                var purchaseOrderApprovalStages = purchaseOrder
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var purchaseOrderCurrentApprovals = GetCurrentApprovalStage(
                    purchaseOrderApprovalStages,
                    userId,
                    roleIds
                );

                var purchaseOrderApprovingStage = purchaseOrderCurrentApprovals.FirstOrDefault();

                if (purchaseOrderApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the purchase order stage in the actual tracked list
                var stageToApprovePo = purchaseOrder.Approvals.First(stage =>
                    (stage.UserId == purchaseOrderApprovingStage.UserId && stage.UserId == userId)
                    || (
                        stage.RoleId == purchaseOrderApprovingStage.RoleId
                        && purchaseOrderApprovingStage.RoleId.HasValue
                        && roleIds.Contains(purchaseOrderApprovingStage.RoleId.Value)
                    )
                );

                stageToApprovePo.Status = ApprovalStatus.Rejected;
                stageToApprovePo.Comments = comments;
                stageToApprovePo.ApprovedById = userId;
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = purchaseOrder.Id,
                    }
                );
                break;

            case nameof(BillingSheet):
                var billingSheet = await context
                    .BillingSheets.Include(bs => bs.Approvals)
                    .FirstOrDefaultAsync(bs => bs.Id == modelId);

                if (billingSheet is null)
                    return Error.Validation(
                        "BillingSheet.NotFound",
                        $"Billing Sheet {modelId} not found."
                    );

                var billingSheetApprovalStages = billingSheet
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var billingSheetCurrentApprovals = GetCurrentApprovalStage(
                    billingSheetApprovalStages,
                    userId,
                    roleIds
                );

                var billingSheetApprovingStage = billingSheetCurrentApprovals.FirstOrDefault();

                if (billingSheetApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the billing sheet stage in the actual tracked list
                var stageToApproveBs = billingSheet.Approvals.First(stage =>
                    (stage.UserId == billingSheetApprovingStage.UserId && stage.UserId == userId)
                    || (
                        stage.RoleId == billingSheetApprovingStage.RoleId
                        && billingSheetApprovingStage.RoleId.HasValue
                        && roleIds.Contains(billingSheetApprovingStage.RoleId.Value)
                    )
                );

                stageToApproveBs.Status = ApprovalStatus.Rejected;
                stageToApproveBs.ApprovalTime = DateTime.UtcNow;
                stageToApproveBs.Comments = comments;
                await context.SaveChangesAsync();
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = billingSheet.Id,
                    }
                );
                break;

            case nameof(LeaveRequest):
            {
                var leaveRequest = await context
                    .LeaveRequests.Include(lr => lr.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (leaveRequest is null)
                    return Error.Validation(
                        "LeaveRequest.NotFound",
                        $"Leave Request {modelId} not found."
                    );

                var leaveRequestApprovalStages = leaveRequest
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var leaveRequestCurrentApprovals = GetCurrentApprovalStage(
                    leaveRequestApprovalStages,
                    userId,
                    roleIds
                );

                var leaveRequestApprovingStage = leaveRequestCurrentApprovals.FirstOrDefault();

                if (leaveRequestApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the leave request stage in the actual tracked list
                var stageToApproveLr = leaveRequest.Approvals.First(stage =>
                    (stage.UserId == leaveRequestApprovingStage.UserId && stage.UserId == userId)
                    || (
                        stage.RoleId == leaveRequestApprovingStage.RoleId
                        && leaveRequestApprovingStage.RoleId.HasValue
                        && roleIds.Contains(leaveRequestApprovingStage.RoleId.Value)
                    )
                );

                stageToApproveLr.Status = ApprovalStatus.Rejected;
                stageToApproveLr.ApprovalTime = DateTime.UtcNow;
                stageToApproveLr.Comments = comments;
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = leaveRequest.Id,
                    }
                );
                await context.SaveChangesAsync();

                await using var transaction = await context.Database.BeginTransactionAsync();

                var employee = await context.Employees.FirstOrDefaultAsync(e =>
                    e.Id == leaveRequest.EmployeeId
                );

                if (employee != null)
                {
                    employee.AnnualLeaveDays +=
                        leaveRequest.PaidDays ?? 0 + leaveRequest.UnpaidDays ?? 0;
                    await context.SaveChangesAsync();
                }

                leaveRequest.LeaveStatus = LeaveStatus.Rejected;

                await context.SaveChangesAsync();
                await transaction.CommitAsync();

                break;
            }

            case nameof(PayrollRun):
            {
                var payrollRun = await context
                    .PayrollRuns.Include(pr => pr.Approvals)
                    .FirstOrDefaultAsync(pr => pr.Id == modelId);

                if (payrollRun is null)
                    return Error.Validation(
                        "PayrollRun.NotFound",
                        $"Payroll run {modelId} not found."
                    );

                var payrollRunApprovalStages = payrollRun
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var payrollRunCurrentApprovals = GetCurrentApprovalStage(
                    payrollRunApprovalStages,
                    userId,
                    roleIds
                );

                var payrollRunApprovingStage = payrollRunCurrentApprovals.FirstOrDefault();

                if (payrollRunApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                var stageToApprovePr = payrollRun.Approvals.First(stage =>
                    (stage.UserId == payrollRunApprovingStage.UserId && stage.UserId == userId)
                    || (
                        stage.RoleId == payrollRunApprovingStage.RoleId
                        && payrollRunApprovingStage.RoleId.HasValue
                        && roleIds.Contains(payrollRunApprovingStage.RoleId.Value)
                    )
                );

                stageToApprovePr.Status = ApprovalStatus.Rejected;
                stageToApprovePr.ApprovalTime = DateTime.UtcNow;
                stageToApprovePr.Comments = comments;

                payrollRun.Status = PayrollRunStatus.Draft;
                context.PayrollRuns.Update(payrollRun);

                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = payrollRun.Id,
                    }
                );
                await context.SaveChangesAsync();

                break;
            }

            case nameof(PerformanceReview):
            {
                var performanceReview = await context
                    .PerformanceReviews.Include(pr => pr.Approvals)
                    .FirstOrDefaultAsync(pr => pr.Id == modelId);

                if (performanceReview is null)
                    return Error.Validation(
                        "PerformanceReview.NotFound",
                        $"Performance review {modelId} not found."
                    );

                var performanceReviewApprovalStages = performanceReview
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var performanceReviewCurrentApprovals = GetCurrentApprovalStage(
                    performanceReviewApprovalStages,
                    userId,
                    roleIds
                );

                var performanceReviewApprovingStage = performanceReviewCurrentApprovals.FirstOrDefault();

                if (performanceReviewApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                var stageToApprovePrf = performanceReview.Approvals.First(stage =>
                    (stage.UserId == performanceReviewApprovingStage.UserId && stage.UserId == userId)
                    || (
                        stage.RoleId == performanceReviewApprovingStage.RoleId
                        && performanceReviewApprovingStage.RoleId.HasValue
                        && roleIds.Contains(performanceReviewApprovingStage.RoleId.Value)
                    )
                );

                stageToApprovePrf.Status = ApprovalStatus.Rejected;
                stageToApprovePrf.ApprovalTime = DateTime.UtcNow;
                stageToApprovePrf.Comments = comments;

                performanceReview.Status = PerformanceReviewStatus.ManagerReview;
                context.PerformanceReviews.Update(performanceReview);

                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = performanceReview.Id,
                    }
                );
                await context.SaveChangesAsync();

                break;
            }

            case nameof(OvertimeRequest):
                var overtimeRequest = await context
                    .OvertimeRequests.Include(lr => lr.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (overtimeRequest is null)
                    return Error.Validation(
                        "OvertimeRequest.NotFound",
                        $"overtime Request {modelId} not found."
                    );

                var overtimeRequestApprovalStages = overtimeRequest
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var overtimeRequestCurrentApprovals = GetCurrentApprovalStage(
                    overtimeRequestApprovalStages,
                    userId,
                    roleIds
                );

                var overtimeRequestApprovingStage =
                    overtimeRequestCurrentApprovals.FirstOrDefault();

                if (overtimeRequestApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the overtime request stage in the actual tracked list
                var stageToApproveOr = overtimeRequest.Approvals.First(stage =>
                    (stage.UserId == overtimeRequestApprovingStage.UserId && stage.UserId == userId)
                    || (
                        stage.RoleId == overtimeRequestApprovingStage.RoleId
                        && overtimeRequestApprovingStage.RoleId.HasValue
                        && roleIds.Contains(overtimeRequestApprovingStage.RoleId.Value)
                    )
                );

                stageToApproveOr.Status = ApprovalStatus.Rejected;
                stageToApproveOr.ApprovalTime = DateTime.UtcNow;
                stageToApproveOr.Comments = comments;
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = overtimeRequest.Id,
                    }
                );
                await context.SaveChangesAsync();

                overtimeRequest.Status = OvertimeStatus.Rejected;
                context.OvertimeRequests.Update(overtimeRequest);
                await context.SaveChangesAsync();
                break;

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
                var stageToApproveRe = ResponseApprovalRoundManager.DecisionStage(currentResponseApprovals, userId, roleIds);
                if (stageToApproveRe is null)
                    return Error.Validation("Approval.Unauthorized", "You are not authorized to decide this response at this time.");

                stageToApproveRe.Status = ApprovalStatus.Rejected;
                stageToApproveRe.ApprovalTime = DateTime.UtcNow;
                stageToApproveRe.Comments = comments;
                stageToApproveRe.ApprovedById = userId;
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
                await context.SaveChangesAsync();
                if (responseDecision is not null) await responseDecision.CommitAsync();
                break;
            }
            catch (Exception error) when (IsResponseDecisionConflict(error))
            {
                context.ChangeTracker.Clear();
                return Error.Conflict("Response.ApprovalChanged", "Another decision changed this approval. Reload the response before trying again.");
            }

            case nameof(ProformaInvoice):
                var proformaInvoice = await context
                    .ProformaInvoices.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (proformaInvoice is null)
                    return Error.Validation("Proforma.NotFound", $"Invoice {modelId} not found.");

                var allocationApprovalStages = proformaInvoice
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var allocationCurrentApprovals = GetCurrentApprovalStage(
                    allocationApprovalStages,
                    userId,
                    roleIds
                );

                var allocationApprovingStage = allocationCurrentApprovals.FirstOrDefault();

                if (allocationApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the leave request stage in the actual tracked list
                var stageToApproveAl = proformaInvoice.Approvals.First(stage =>
                    (stage.UserId == allocationApprovingStage.UserId && stage.UserId == userId)
                    || (
                        stage.RoleId == allocationApprovingStage.RoleId
                        && allocationApprovingStage.RoleId.HasValue
                        && roleIds.Contains(allocationApprovingStage.RoleId.Value)
                    )
                );

                stageToApproveAl.Status = ApprovalStatus.Rejected;
                stageToApproveAl.ApprovalTime = DateTime.UtcNow;
                stageToApproveAl.Comments = comments;
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = proformaInvoice.Id,
                    }
                );
                await context.SaveChangesAsync();
                break;

            case nameof(ShipmentDocument):
                var shipmentDocument = await context
                    .ShipmentDocuments.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (shipmentDocument is null)
                    return Error.Validation(
                        "ShipmentDocument.NotFound",
                        $"Shipment document {modelId} not found."
                    );

                var shipmentDocumentApprovalStages = shipmentDocument
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var shipmentDocumentCurrentApprovals = GetCurrentApprovalStage(
                    shipmentDocumentApprovalStages,
                    userId,
                    roleIds
                );

                var shipmentDocumentApprovingStage =
                    shipmentDocumentCurrentApprovals.FirstOrDefault();

                if (shipmentDocumentApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve the leave request stage in the actual tracked list
                var stageToApproveSd = shipmentDocument.Approvals.First(stage =>
                    (
                        stage.UserId == shipmentDocumentApprovingStage.UserId
                        && stage.UserId == userId
                    )
                    || (
                        stage.RoleId == shipmentDocumentApprovingStage.RoleId
                        && shipmentDocumentApprovingStage.RoleId.HasValue
                        && roleIds.Contains(shipmentDocumentApprovingStage.RoleId.Value)
                    )
                );

                stageToApproveSd.Status = ApprovalStatus.Rejected;
                stageToApproveSd.ApprovalTime = DateTime.UtcNow;
                stageToApproveSd.Comments = comments;
                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = shipmentDocument.Id,
                    }
                );
                await context.SaveChangesAsync();
                break;

            case nameof(JobRequest):
                var jobRequest = await context
                    .JobRequests.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (jobRequest is null)
                    return Error.Validation(
                        "JobRequest.NotFound",
                        $"Job request {modelId} not found."
                    );

                var jobRequestApprovalStages = jobRequest
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var jobRequestCurrentApprovals = GetCurrentApprovalStage(
                    jobRequestApprovalStages,
                    userId,
                    roleIds
                );

                var jobRequestApprovingStage = jobRequestCurrentApprovals.FirstOrDefault();

                if (jobRequestApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve/Reject the stage in the actual tracked list
                var stageToApproveJr = jobRequest.Approvals.First(stage =>
                    (stage.UserId == jobRequestApprovingStage.UserId && stage.UserId == userId)
                    || (
                        stage.RoleId == jobRequestApprovingStage.RoleId
                        && jobRequestApprovingStage.RoleId.HasValue
                        && roleIds.Contains(jobRequestApprovingStage.RoleId.Value)
                    )
                );

                stageToApproveJr.Status = ApprovalStatus.Rejected;
                stageToApproveJr.ApprovalTime = DateTime.UtcNow;
                stageToApproveJr.Comments = comments;

                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = jobRequest.Id,
                    }
                );

                await context.SaveChangesAsync();
                break;

            case nameof(ProductionExtraPacking):
                var productionExtraPacking = await context
                    .ProductionExtraPackings.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (productionExtraPacking is null)
                    return Error.Validation(
                        "ProductionExtraPacking.NotFound",
                        $"Production extra packing {modelId} not found."
                    );

                var productionExtraPackingApprovalStages = productionExtraPacking
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var productionExtraPackingCurrentApprovals = GetCurrentApprovalStage(
                    productionExtraPackingApprovalStages,
                    userId,
                    roleIds
                );

                var productionExtraPackingApprovingStage =
                    productionExtraPackingCurrentApprovals.FirstOrDefault();

                if (productionExtraPackingApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve/Reject the stage in the actual tracked list
                var stageToApprovePep = productionExtraPacking.Approvals.First(stage =>
                    (
                        stage.UserId == productionExtraPackingApprovingStage.UserId
                        && stage.UserId == userId
                    )
                    || (
                        stage.RoleId == productionExtraPackingApprovingStage.RoleId
                        && productionExtraPackingApprovingStage.RoleId.HasValue
                        && roleIds.Contains(productionExtraPackingApprovingStage.RoleId.Value)
                    )
                );

                stageToApprovePep.Status = ApprovalStatus.Rejected;
                stageToApprovePep.ApprovalTime = DateTime.UtcNow;
                stageToApprovePep.Comments = comments;

                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = productionExtraPacking.Id,
                    }
                );

                await context.SaveChangesAsync();
                break;

            case nameof(FinishedGoodsTransferNote):
                var finishedGoodsTransferNote = await context
                    .FinishedGoodsTransferNotes.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (finishedGoodsTransferNote is null)
                    return Error.Validation(
                        "FinishedGoodsTransferNote.NotFound",
                        $"Finished goods transfer note {modelId} not found."
                    );

                var fgtnApprovalStages = finishedGoodsTransferNote
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var fgtnCurrentApprovals = GetCurrentApprovalStage(
                    fgtnApprovalStages,
                    userId,
                    roleIds
                );

                var fgtnApprovingStage = fgtnCurrentApprovals.FirstOrDefault();

                if (fgtnApprovingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to approve this resource at this time."
                    );
                }

                // Approve/Reject the stage in the actual tracked list
                var stageToApproveFgtn = finishedGoodsTransferNote.Approvals.First(stage =>
                    (stage.UserId == fgtnApprovingStage.UserId && stage.UserId == userId)
                    || (
                        stage.RoleId == fgtnApprovingStage.RoleId
                        && fgtnApprovingStage.RoleId.HasValue
                        && roleIds.Contains(fgtnApprovingStage.RoleId.Value)
                    )
                );

                stageToApproveFgtn.Status = ApprovalStatus.Rejected;
                stageToApproveFgtn.ApprovalTime = DateTime.UtcNow;
                stageToApproveFgtn.Comments = comments;

                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = finishedGoodsTransferNote.Id,
                    }
                );

                await context.SaveChangesAsync();
                break;

            case nameof(StockAdjustment):
                var stockAdjustment = await context
                    .StockAdjustments.AsSplitQuery()
                    .Include(a => a.Approvals)
                    .FirstOrDefaultAsync(lr => lr.Id == modelId);

                if (stockAdjustment is null)
                    return Error.Validation(
                        "StockAdjustment.NotFound",
                        $"Stock adjustment {modelId} not found."
                    );

                var stockAdjustmentRejectionStages = stockAdjustment
                    .Approvals.Select(item => new ResponsibleApprovalStage
                    {
                        RoleId = item.RoleId,
                        UserId = item.UserId,
                        Order = item.Order,
                        Status = item.Status,
                        Required = item.Required,
                        ApprovalTime = item.ApprovalTime,
                        ActivatedAt = item.ActivatedAt,
                        Comments = item.Comments,
                    })
                    .ToList();

                var stockAdjustmentCurrentRejections = GetCurrentApprovalStage(
                    stockAdjustmentRejectionStages,
                    userId,
                    roleIds
                );

                var stockAdjustmentRejectingStage =
                    stockAdjustmentCurrentRejections.FirstOrDefault();

                if (stockAdjustmentRejectingStage == null)
                {
                    return Error.Validation(
                        "Approval.Unauthorized",
                        "You are not authorized to reject this resource at this time."
                    );
                }

                // Reject the stage
                var stageToRejectSa = stockAdjustment.Approvals.First(stage =>
                    stage.Status != ApprovalStatus.Approved
                    && stage.Order == stockAdjustmentRejectingStage.Order
                );

                stageToRejectSa.Status = ApprovalStatus.Rejected;
                stageToRejectSa.Comments = comments;
                stageToRejectSa.ApprovedById = userId;

                await context.SaveChangesAsync();

                await AddApprovalLogs(
                    new CreateApprovalLog
                    {
                        UserId = userId,
                        Comments = comments,
                        Status = ApprovalStatus.Rejected,
                        ModelId = stockAdjustment.Id,
                    }
                );
                break;

            default:
                return Error.Validation(
                    "Approval.InvalidType",
                    $"Unsupported model type: {modelType}"
                );
        }

        return Result.Success();
    }

    public async Task<List<ApprovalEntity>> GetEntitiesRequiringApproval(
        Guid userId,
        List<Guid> roleIds,
        string modelType
    )
    {
        if (string.IsNullOrWhiteSpace(modelType)) modelType = null;
        var entitiesRequiringApproval = new List<ApprovalEntity>();
        var pending = await PendingApprovalQueries.For(context, userId, roleIds ?? []);

        if (modelType is null or nameof(StockDiscrepancy))
        {
            var reports = await pending.StockDiscrepancies.AsSplitQuery()
                .Include(item => item.ShelfMaterialBatch).ThenInclude(shelf => shelf.MaterialBatch)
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
                            BatchNumber = r.ProductionScheduleProduct?.BatchNumber,
                            ProductName = r.ProductionScheduleProduct?.Product?.Name,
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
                        Department = mapper.Map<DepartmentDto>(sa.CreatedBy?.Department),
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
                    Code = payment.Reference,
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

        if (modelType is null or "RndTechnologyTransfer")
        {
            var rndTransfers = await pending.RndTechnologyTransfers.AsSplitQuery()
                .Include(item => item.Approvals).ThenInclude(stage => stage.ApprovedBy)
                .Include(item => item.RndProject).ThenInclude(project => project.Department)
                .Include(item => item.RndProject).ThenInclude(project => project.RequestedBy)
                .ToListAsync();
            entitiesRequiringApproval.AddRange(rndTransfers.Select(item => new ApprovalEntity
            {
                ModelType = nameof(RndTechnologyTransfer), Id = item.Id,
                Code = $"{item.RndProject.Code} · Transfer", CreatedAt = item.CreatedAt,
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

        if (!string.IsNullOrEmpty(modelType))
        {
            entitiesRequiringApproval = entitiesRequiringApproval
                .Where(a => a.ModelType == modelType)
                .ToList();
        }

        await ResponseApprovalIdentity.Apply(context, entitiesRequiringApproval);
        return entitiesRequiringApproval.OrderByDescending(a => a.CreatedAt).ToList();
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
        await Collect(context.CostingPriceListApprovals.Where(stage => stage.ActivatedAt.HasValue));
        await Collect(context.AllocateProductionOrderApprovals);
        await Collect(context.RndProjectApprovals);
        await Collect(context.RndFormulationApprovals.Where(stage => stage.ActivatedAt.HasValue));
        await Collect(context.RndTechnologyTransferApprovals.Where(stage => stage.ActivatedAt.HasValue));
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

    public async Task<List<PendingApprovalKey>> GetPendingApprovalKeys(Guid userId, List<Guid> roleIds)
    {
        var keys = new List<PendingApprovalKey>();
        foreach (var query in (await PendingApprovalQueries.For(context, userId, roleIds ?? [])).Keys())
            keys.AddRange(await query.ToListAsync());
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

            case nameof(RndTechnologyTransfer):
                var rndTransfer = await context.RndTechnologyTransfers
                    .Include(item => item.RndProject).ThenInclude(project => project.Department)
                    .Include(item => item.RndProject).ThenInclude(project => project.RequestedBy)
                    .FirstOrDefaultAsync(item => item.Id == modelId);
                if (rndTransfer is null)
                    return Error.NotFound("RndTechnologyTransfer.NotFound", "Technology transfer not found.");
                return new ApprovalEntity
                {
                    ModelType = modelType, Id = modelId,
                    Code = $"{rndTransfer.RndProject.Code} · Transfer",
                    CreatedAt = rndTransfer.CreatedAt,
                    Department = mapper.Map<DepartmentDto>(rndTransfer.RndProject.Department),
                    RequestedBy = mapper.Map<UserDto>(rndTransfer.RndProject.RequestedBy),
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

    private static List<ResponsibleApprovalStage> GetNextApprovalStages(
        List<ResponsibleApprovalStage> stages,
        Guid _,
        IReadOnlyCollection<Guid> __
    )
    {
        var nextOrder = stages
            .Where(stage => stage.Status == ApprovalStatus.Pending
                            && !stage.ActivatedAt.HasValue)
            .OrderBy(stage => stage.Order)
            .Select(stage => (int?)stage.Order)
            .FirstOrDefault();
        return nextOrder.HasValue
            ? stages.Where(stage => stage.Status == ApprovalStatus.Pending
                                    && !stage.ActivatedAt.HasValue
                                    && stage.Order == nextOrder.Value).ToList()
            : [];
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
    )
    {
        var result = new List<ResponsibleApprovalStage>();

        // Sort by order first
        var sortedStages = stages
            .Where(s => s.Status == ApprovalStatus.Pending && s.ActivatedAt.HasValue)
            .OrderBy(s => s.Order).ToList();

        // Find the next required unapproved stage
        var nextRequired = sortedStages.FirstOrDefault(s =>
            s.Required
            && s.Status != ApprovalStatus.Approved
            && (s.UserId == userId || (s.RoleId.HasValue && roleIds.Contains(s.RoleId.Value)))
        );

        if (nextRequired == null)
        {
            // If there's no more required stages, return any unapproved unrequired ones
            result.AddRange(
                sortedStages.Where(s =>
                    !s.Required
                    && s.Status != ApprovalStatus.Approved
                    && (s.UserId == userId || (s.RoleId.HasValue && roleIds.Contains(s.RoleId.Value)))
                )
            );
            return result;
        }

        // Get all unrequired unapproved stages that come *before* the required one
        var priorUnrequired = sortedStages
            .Where(s =>
                !s.Required && s.Status != ApprovalStatus.Approved && s.Order < nextRequired.Order
                && (s.UserId == userId || (s.RoleId.HasValue && roleIds.Contains(s.RoleId.Value)))
            )
            .ToList();

        result.AddRange(priorUnrequired);
        result.Add(nextRequired);

        return result;
    }

    public async Task CreateInitialApprovalsAsync(string modelType, Guid modelId, Guid? triggeringActorId = null)
    {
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
                await StockDiscrepancyApprovalHandler.CreateAsync(context, modelId, stages, approval!);
                break;
            case nameof(ShipmentDiscrepancy):
                await ShipmentDiscrepancyApprovalHandler.CreateAsync(context, modelId, stages, approval!);
                break;
            case StockRequisitionIssueApprovalHandler.ModelType:
                await StockRequisitionIssueApprovalHandler.CreateAsync(context, modelId, stages, approval!);
                break;
            case "RawStockRequisition":
            case "PackageStockRequisition":
            case "PurchaseRequisition":
            case "TrialRequisition":
            case "Requisition":
                await CreateRequisitionApprovals(modelId, stages, approval);
                break;
            case nameof(BillingSheet):
                await CreateBillingSheetApprovals(modelId, stages, approval);
                break;
            case nameof(PurchaseOrder):
                await CreatePurchaseOrderApprovals(modelId, stages, approval);
                break;
            case nameof(LeaveRequest):
                await CreateLeaveRequestApprovals(modelId, stages, approval);
                break;
            case nameof(OvertimeRequest):
                await CreateOvertimeRequestApprovals(modelId, stages, approval);
                break;
            case nameof(PayrollRun):
                await CreatePayrollRunApprovals(modelId, stages, approval);
                break;
            case nameof(PerformanceReview):
                await CreatePerformanceReviewApprovals(modelId, stages, approval);
                break;
            case nameof(Response):
                await CreateResponseApprovals(modelId, stages, approval);
                break;
            case nameof(ProformaInvoice):
                await CreateProformaInvoiceApprovals(modelId, stages, approval);
                break;
            case nameof(ShipmentDocument):
                await CreateShipmentDocumentApprovals(modelId, stages, approval);
                break;
            case nameof(JobRequest):
                await CreateJobRequestApprovals(modelId, stages, approval);
                break;
            case nameof(ProductionExtraPacking):
                await CreateProductionExtraPackingApprovals(modelId, stages, approval);
                break;
            case nameof(FinishedGoodsTransferNote):
                await CreateFinishedGoodsTransferNoteApprovals(modelId, stages, approval);
                break;
            case nameof(StockAdjustment):
                await CreateStockAdjustmentApprovals(modelId, stages, approval);
                break;
            case nameof(AllocateProductionOrder):
                await AllocateProductionOrderApprovalHandler.CreateAsync(
                    context, modelId, stages, approval);
                break;
            case nameof(StaffRequisition):
                await CreateStaffRequisitionApprovals(modelId, stages, approval);
                break;
            case nameof(ProductionOrder):
                await CreateProductionOrderApprovals(modelId, stages, approval);
                break;
            case nameof(CustomerQuotation):
                await CustomerQuotationApprovalHandler.CreateAsync(
                    context, modelId, stages, approval);
                break;
            case nameof(SupplierPricingAgreement):
                await SupplierPricingAgreementApprovalHandler.CreateAsync(
                    context, modelId, stages, approval);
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
                await RndProjectApprovalHandler.CreateAsync(context, modelId, stages, approval);
                break;
            case nameof(RndFormulation):
                await RndFormulationApprovalHandler.CreateAsync(context, modelId, stages, approval);
                break;
            case nameof(RndTechnologyTransfer):
                await RndTechnologyTransferApprovalHandler.CreateAsync(context, modelId, stages, approval);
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


    private async Task CreateRequisitionApprovals(
        Guid requisitionId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var contentRevision = await context.Requisitions.Where(item => item.Id == requisitionId)
            .Select(item => item.ContentRevision).SingleAsync();
        var exists = await context.RequisitionApprovals.AnyAsync(a =>
            a.RequisitionId == requisitionId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new RequisitionApproval
            {
                Required = stage.Required,
                Order = stage.Order,
                RequisitionId = requisitionId,
                ContentRevision = contentRevision,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.RequisitionApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateBillingSheetApprovals(
        Guid sheetId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.BillingSheetApprovals.AnyAsync(a =>
            a.BillingSheetId == sheetId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new BillingSheetApproval
            {
                Required = stage.Required,
                Order = stage.Order,
                BillingSheetId = sheetId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.BillingSheetApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreatePurchaseOrderApprovals(
        Guid orderId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var previousRound = await context.PurchaseOrderApprovals
            .Where(a => a.PurchaseOrderId == orderId)
            .ToListAsync();

        // A round still waiting on someone is the current one, so checking twice changes nothing.
        if (previousRound.Any(a => a.Status == ApprovalStatus.Pending))
            return;

        // Every step of an earlier round was decided (a revised order checked again, or a rejected one).
        // Those rows would block the new round: approve picks the first undecided row of an order, and an
        // old rejected row never becomes approved. Decisions stay in ApprovalActionLogs, so replace the rows.
        if (previousRound.Count != 0)
        {
            context.PurchaseOrderApprovals.RemoveRange(previousRound);
            var order = await context.PurchaseOrders.FirstOrDefaultAsync(po => po.Id == orderId);
            if (order is not null)
                order.Approved = false;
        }

        var approvals = stages
            .Select(stage => new PurchaseOrderApproval
            {
                Required = stage.Required,
                Order = stage.Order,
                PurchaseOrderId = orderId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.PurchaseOrderApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateLeaveRequestApprovals(
        Guid leaveRequestId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.LeaveRequestApprovals.AnyAsync(a =>
            a.LeaveRequestId == leaveRequestId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new LeaveRequestApproval
            {
                Required = stage.Required,
                Order = stage.Order,
                LeaveRequestId = leaveRequestId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.LeaveRequestApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreatePayrollRunApprovals(
        Guid payrollRunId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.PayrollRunApprovals.AnyAsync(a =>
            a.PayrollRunId == payrollRunId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new PayrollRunApproval
            {
                Required = stage.Required,
                Order = stage.Order,
                PayrollRunId = payrollRunId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.PayrollRunApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreatePerformanceReviewApprovals(
        Guid performanceReviewId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.PerformanceReviewApprovals.AnyAsync(a =>
            a.PerformanceReviewId == performanceReviewId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new PerformanceReviewApproval
            {
                Required = stage.Required,
                Order = stage.Order,
                PerformanceReviewId = performanceReviewId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.PerformanceReviewApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateOvertimeRequestApprovals(
        Guid overtimeRequestId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.OvertimeRequestApprovals.AnyAsync(a =>
            a.OvertimeRequestId == overtimeRequestId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new OvertimeRequestApproval
            {
                Required = stage.Required,
                Order = stage.Order,
                OvertimeRequestId = overtimeRequestId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.OvertimeRequestApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateResponseApprovals(
        Guid responseId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        await ResponseApprovalRoundManager.StartAsync(context, responseId, stages, approval);
    }

    private async Task CreateProductionOrderApprovals(
        Guid productionOrderId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.ProductionOrderApprovals.AnyAsync(a =>
            a.ProductionOrderId == productionOrderId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new ProductionOrderApprovals
            {
                Required = stage.Required,
                Order = stage.Order,
                ProductionOrderId = productionOrderId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.ProductionOrderApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateShipmentDocumentApprovals(
        Guid shipmentDocumentId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.ShipmentDocumentApprovals.AnyAsync(a =>
            a.ShipmentDocumentId == shipmentDocumentId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new ShipmentDocumentApproval
            {
                Required = stage.Required,
                Order = stage.Order,
                ShipmentDocumentId = shipmentDocumentId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.ShipmentDocumentApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateStaffRequisitionApprovals(
        Guid staffRequisitionId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.StaffRequisitionApprovals.AnyAsync(a =>
            a.StaffRequisitionId == staffRequisitionId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new StaffRequisitionApproval()
            {
                Required = stage.Required,
                Order = stage.Order,
                StaffRequisitionId = staffRequisitionId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.StaffRequisitionApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateJobRequestApprovals(
        Guid jobRequestId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.JobRequestApprovals.AnyAsync(a =>
            a.JobRequestId == jobRequestId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new JobRequestApproval()
            {
                Required = stage.Required,
                Order = stage.Order,
                JobRequestId = jobRequestId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.JobRequestApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateProductionExtraPackingApprovals(
        Guid productionExtraPackingId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.ProductionExtraPackingApprovals.AnyAsync(a =>
            a.ProductionExtraPackingId == productionExtraPackingId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new ProductionExtraPackingApproval()
            {
                Required = stage.Required,
                Order = stage.Order,
                ProductionExtraPackingId = productionExtraPackingId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.ProductionExtraPackingApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateFinishedGoodsTransferNoteApprovals(
        Guid finishedGoodsTransferNoteId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.FinishedGoodsTransferNoteApprovals.AnyAsync(a =>
            a.FinishedGoodsTransferNoteId == finishedGoodsTransferNoteId
            && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new FinishedGoodsTransferNoteApproval()
            {
                Required = stage.Required,
                Order = stage.Order,
                FinishedGoodsTransferNoteId = finishedGoodsTransferNoteId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.FinishedGoodsTransferNoteApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateStockAdjustmentApprovals(
        Guid adjustmentId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.StockAdjustmentApprovals.AnyAsync(a =>
            a.StockAdjustmentId == adjustmentId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new StockAdjustmentApproval
            {
                Required = stage.Required,
                Order = stage.Order,
                StockAdjustmentId = adjustmentId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.StockAdjustmentApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private async Task CreateProformaInvoiceApprovals(
        Guid proformaInvoiceId,
        List<ApprovalStage> stages,
        Approval approval
    )
    {
        var exists = await context.ProformaInvoiceApprovals.AnyAsync(a =>
            a.ProformaInvoiceId == proformaInvoiceId && a.ApprovalId == approval.Id
        );
        if (exists)
            return;

        var approvals = stages
            .Select(stage => new ProformaInvoiceApproval
            {
                Required = stage.Required,
                Order = stage.Order,
                ProformaInvoiceId = proformaInvoiceId,
                CreatedAt = DateTime.UtcNow,
                ApprovalId = approval.Id,
                UserId = stage.UserId,
                RoleId = stage.RoleId,
                ActivatedAt = stage.Order == 1 ? DateTime.UtcNow : null,
            })
            .ToList();

        await context.ProformaInvoiceApprovals.AddRangeAsync(approvals);
        await context.SaveChangesAsync();
    }

    private static bool IsResponseDecisionConflict(Exception error) =>
        (error is DbUpdateException ? error.InnerException : error) is PostgresException
        { SqlState: PostgresErrorCodes.SerializationFailure };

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

    public async Task ProcessApprovalEscalations(Guid userId, Guid roleId)
    {
        var cacheKey = "ApprovalsWithEscalation";
        if (!cache.TryGetValue(cacheKey, out List<Approval> approvalsWithEscalation))
        {
            approvalsWithEscalation = await context.Approvals.ToListAsync();

            var cacheEntryOptions = new MemoryCacheEntryOptions().SetSlidingExpiration(
                TimeSpan.FromMinutes(10)
            ); // Adjust expiration as needed

            cache.Set(cacheKey, approvalsWithEscalation, cacheEntryOptions);
        }

        // Get entities that are not fully approved
        var unapprovedRequisitions = await context
            .Requisitions.AsSplitQuery()
            .Where(r => !r.Approved)
            .Include(requisition => requisition.Approvals)
            .ToListAsync();

        var unapprovedBillingSheets = await context
            .BillingSheets.AsSplitQuery()
            .Where(r => !r.Approved)
            .Include(requisition => requisition.Approvals)
            .ToListAsync();

        var unapprovedPurchaseOrders = await context
            .PurchaseOrders.AsSplitQuery()
            .Where(r => !r.Approved)
            .Include(requisition => requisition.Approvals)
            .ToListAsync();

        var unapprovedLeaveRequests = await context
            .LeaveRequests.AsSplitQuery()
            .Where(r => !r.Approved)
            .Include(requisition => requisition.Approvals)
            .ToListAsync();

        var unapprovedOverTimeRequests = await context
            .OvertimeRequests.AsSplitQuery()
            .Where(r => !r.Approved)
            .Include(requisition => requisition.Approvals)
            .ToListAsync();

        foreach (var approval in approvalsWithEscalation)
        {
            switch (approval.ItemType)
            {
                case "PurchaseRequisition":
                case "StockRequisition":
                    var requisition = unapprovedRequisitions.FirstOrDefault(r =>
                        r.Approvals.Any(a => a.ApprovalId == approval.Id)
                    );
                    if (requisition != null)
                    {
                        await ProcessRequisitionEscalations(
                            requisition,
                            approval.EscalationDuration,
                            userId,
                            roleId
                        );
                    }
                    break;
                case "BillingSheet":
                    var billingSheet = unapprovedBillingSheets.FirstOrDefault(bs =>
                        bs.Approvals.Any(a => a.ApprovalId == approval.Id)
                    );
                    if (billingSheet != null)
                    {
                        await ProcessBillingSheetEscalations(
                            billingSheet,
                            approval.EscalationDuration,
                            userId,
                            roleId
                        );
                    }
                    break;
                case "PurchaseOrder":
                    var purchaseOrder = unapprovedPurchaseOrders.FirstOrDefault(po =>
                        po.Approvals.Any(a => a.ApprovalId == approval.Id)
                    );
                    if (purchaseOrder != null)
                    {
                        await ProcessPurchaseOrderEscalations(
                            purchaseOrder,
                            approval.EscalationDuration,
                            userId,
                            roleId
                        );
                    }
                    break;
                case nameof(LeaveRequest):
                    var leaveRequest = unapprovedLeaveRequests.FirstOrDefault(po =>
                        po.Approvals.Any(a => a.ApprovalId == approval.Id)
                    );
                    if (leaveRequest != null)
                    {
                        await ProcessLeaveRequestEscalations(
                            leaveRequest,
                            approval.EscalationDuration,
                            userId,
                            roleId
                        );
                    }
                    break;

                case nameof(OvertimeRequest):
                    var overtimeRequest = unapprovedOverTimeRequests.FirstOrDefault(po =>
                        po.Approvals.Any(a => a.ApprovalId == approval.Id)
                    );
                    if (overtimeRequest != null)
                    {
                        await ProcessOvertimeRequestEscalations(
                            overtimeRequest,
                            approval.EscalationDuration,
                            userId,
                            roleId
                        );
                    }
                    break;
            }
        }
    }

    private async Task ProcessRequisitionEscalations(
        Requisition requisition,
        TimeSpan escalationDuration,
        Guid userId,
        Guid roleId
    )
    {
        if (requisition is null || requisition.Approvals.Count == 0)
            return;

        var currentApprovalStages = GetCurrentApprovalStage(
            requisition
                .Approvals.Select(a => new ResponsibleApprovalStage
                {
                    Status = a.Status,
                    Required = a.Required,
                    Order = a.Order,
                    CreatedAt = a.CreatedAt,
                    ActivatedAt = a.ActivatedAt, // Include ActivatedAt
                })
                .ToList(),
            userId,
            roleId
        );

        if (currentApprovalStages.Count <= 1)
            return;

        var stagesToAutoApprove = currentApprovalStages
            .Where(s =>
                s.Status == ApprovalStatus.Pending
                && s.ActivatedAt.HasValue
                && DateTime.UtcNow - s.ActivatedAt.Value > escalationDuration
            )
            .ToList();

        if (stagesToAutoApprove.Count != 0)
        {
            foreach (var stage in stagesToAutoApprove)
            {
                //var actualStage = requisition.Approvals.First(a => a.Id == stage.Id);
                stage.Status = ApprovalStatus.Approved;
                stage.ApprovalTime = DateTime.UtcNow;
                stage.Comments = "Approval stage exceeded escalation duration.";
                // You might want to record who auto-approved it (e.g., a system user)
            }

            // Check if the requisition is now fully approved
            var allRequiredApproved = requisition
                .Approvals.Where(s => s.Required)
                .All(s => s.Status == ApprovalStatus.Approved);

            if (allRequiredApproved)
            {
                requisition.Approved = true;
            }

            context.Requisitions.Update(requisition);
            await context.SaveChangesAsync();
        }
    }

    private async Task ProcessBillingSheetEscalations(
        BillingSheet billingSheet,
        TimeSpan escalationDuration,
        Guid userId,
        Guid roleId
    )
    {
        if (billingSheet is null || billingSheet.Approvals.Count == 0)
            return;

        var currentApprovalStages = GetCurrentApprovalStage(
            billingSheet
                .Approvals.Select(a => new ResponsibleApprovalStage
                {
                    Status = a.Status,
                    Required = a.Required,
                    Order = a.Order,
                    CreatedAt = a.CreatedAt,
                    ActivatedAt = a.ActivatedAt,
                })
                .ToList(),
            userId,
            roleId
        );

        if (currentApprovalStages.Count <= 1)
            return;

        var stagesToAutoApprove = currentApprovalStages
            .Where(s =>
                s.Status == ApprovalStatus.Pending
                && s.ActivatedAt.HasValue
                && DateTime.UtcNow - s.ActivatedAt.Value > escalationDuration
            )
            .ToList();

        if (stagesToAutoApprove.Count != 0)
        {
            foreach (var stage in stagesToAutoApprove)
            {
                //var actualStage = billingSheet.Approvals.First(a => a.Id == stage.Id);
                stage.Status = ApprovalStatus.Approved;
                stage.ApprovalTime = DateTime.UtcNow;
                stage.Comments = "Approval stage exceeded escalation duration.";
            }

            var allRequiredApproved = billingSheet
                .Approvals.Where(s => s.Required)
                .All(s => s.Status == ApprovalStatus.Approved);

            if (allRequiredApproved)
            {
                billingSheet.Approved = true;
            }

            context.BillingSheets.Update(billingSheet);
            await context.SaveChangesAsync();
        }
    }

    private async Task ProcessPurchaseOrderEscalations(
        PurchaseOrder purchaseOrder,
        TimeSpan escalationDuration,
        Guid userId,
        Guid roleId
    )
    {
        if (purchaseOrder is null || purchaseOrder.Approvals.Count == 0)
            return;

        var currentApprovalStages = GetCurrentApprovalStage(
            purchaseOrder
                .Approvals.Select(a => new ResponsibleApprovalStage
                {
                    Status = a.Status,
                    Required = a.Required,
                    Order = a.Order,
                    CreatedAt = a.CreatedAt,
                    ActivatedAt = a.ActivatedAt,
                })
                .ToList(),
            userId,
            roleId
        );

        if (currentApprovalStages.Count <= 1)
            return;

        var stagesToAutoApprove = currentApprovalStages
            .Where(s =>
                s.Status == ApprovalStatus.Pending
                && s.ActivatedAt.HasValue
                && DateTime.UtcNow - s.ActivatedAt.Value > escalationDuration
            )
            .ToList();

        if (stagesToAutoApprove.Count != 0)
        {
            foreach (var stage in stagesToAutoApprove)
            {
                //var actualStage = purchaseOrder.Approvals.First(a => a.Id == stage.Id);
                stage.Status = ApprovalStatus.Approved;
                stage.ApprovalTime = DateTime.UtcNow;
                stage.Comments = "Approval stage exceeded escalation duration.";
            }

            var allRequiredApproved = purchaseOrder
                .Approvals.Where(s => s.Required)
                .All(s => s.Status == ApprovalStatus.Approved);

            if (allRequiredApproved)
            {
                purchaseOrder.Approved = true;
            }

            await context.SaveChangesAsync();
        }
    }

    private async Task ProcessLeaveRequestEscalations(
        LeaveRequest leaveRequest,
        TimeSpan escalationDuration,
        Guid userId,
        Guid roleId
    )
    {
        if (leaveRequest is null || leaveRequest.Approvals.Count == 0)
            return;

        var currentApprovalStages = GetCurrentApprovalStage(
            leaveRequest
                .Approvals.Select(a => new ResponsibleApprovalStage
                {
                    Status = a.Status,
                    Required = a.Required,
                    Order = a.Order,
                    CreatedAt = a.CreatedAt,
                    ActivatedAt = a.ActivatedAt,
                })
                .ToList(),
            userId,
            roleId
        );

        if (currentApprovalStages.Count <= 1)
            return;

        var stagesToAutoApprove = currentApprovalStages
            .Where(s =>
                s.Status == ApprovalStatus.Pending
                && s.ActivatedAt.HasValue
                && DateTime.UtcNow - s.ActivatedAt.Value > escalationDuration
            )
            .ToList();

        if (stagesToAutoApprove.Count != 0)
        {
            foreach (var stage in stagesToAutoApprove)
            {
                //var actualStage = purchaseOrder.Approvals.First(a => a.Id == stage.Id);
                stage.Status = ApprovalStatus.Approved;
                stage.ApprovalTime = DateTime.UtcNow;
                stage.Comments = "Approval stage exceeded escalation duration.";
            }

            var allRequiredApproved = leaveRequest
                .Approvals.Where(s => s.Required)
                .All(s => s.Status == ApprovalStatus.Approved);

            if (allRequiredApproved)
            {
                leaveRequest.Approved = true;
                leaveRequest.LeaveStatus = LeaveStatus.Approved;
            }

            await context.SaveChangesAsync();
        }
    }

    private async Task ProcessOvertimeRequestEscalations(
        OvertimeRequest overtimeRequest,
        TimeSpan escalationDuration,
        Guid userId,
        Guid roleId
    )
    {
        if (overtimeRequest is null || overtimeRequest.Approvals.Count == 0)
            return;

        var currentApprovalStages = GetCurrentApprovalStage(
            overtimeRequest
                .Approvals.Select(a => new ResponsibleApprovalStage
                {
                    Status = a.Status,
                    Required = a.Required,
                    Order = a.Order,
                    CreatedAt = a.CreatedAt,
                    ActivatedAt = a.ActivatedAt,
                })
                .ToList(),
            userId,
            roleId
        );

        if (currentApprovalStages.Count <= 1)
            return;

        var stagesToAutoApprove = currentApprovalStages
            .Where(s =>
                s.Status == ApprovalStatus.Pending
                && s.ActivatedAt.HasValue
                && DateTime.UtcNow - s.ActivatedAt.Value > escalationDuration
            )
            .ToList();

        if (stagesToAutoApprove.Count != 0)
        {
            foreach (var stage in stagesToAutoApprove)
            {
                //var actualStage = purchaseOrder.Approvals.First(a => a.Id == stage.Id);
                stage.Status = ApprovalStatus.Approved;
                stage.ApprovalTime = DateTime.UtcNow;
                stage.Comments = "Approval stage exceeded escalation duration.";
            }

            var allRequiredApproved = overtimeRequest
                .Approvals.Where(s => s.Required)
                .All(s => s.Status == ApprovalStatus.Approved);

            if (allRequiredApproved)
            {
                overtimeRequest.Approved = true;
                overtimeRequest.ApprovalStatus = ApprovalStatus.Approved;
                overtimeRequest.Status = OvertimeStatus.Approved;
            }

            await context.SaveChangesAsync();
        }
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
        context.RndFormulationApprovals.IgnoreQueryFilters(), context.RndTechnologyTransferApprovals.IgnoreQueryFilters(), context.FinishedGoodsTransferNoteApprovals.IgnoreQueryFilters(),
        context.ProductionExtraPackingApprovals.IgnoreQueryFilters(), context.PaymentApprovals.IgnoreQueryFilters(), context.ResponseApprovals.IgnoreQueryFilters(),
        context.ApprovedVendorListApprovals, context.CostingPriceListApprovals, context.StpRevisionApprovals,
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
