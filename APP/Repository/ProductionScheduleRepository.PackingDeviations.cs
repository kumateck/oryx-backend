using DOMAIN.Entities.Base;
using System.Text.Json;
using APP.Services.Approvals;
using APP.Services.Authorization;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.ProductionSchedules.Packing;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Routes;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class ProductionScheduleRepository
{
    private static readonly Error PackingDenied = Error.Forbidden("PackingDeviation.Access",
        "You do not have access to this batch or packing action.");
    private static bool OutsideTolerance(decimal expected, decimal packed) =>
        Math.Abs(packed - expected) > expected * 0.02m;

    private static Error CheckYield(CreateFinalPacking request, decimal expected)
    {
        var packed = request.YieldTotalQuantityPacked;
        if (request.Materials is null || request.Materials.Any(item => item == null))
            return Error.Validation("FinalPacking.Materials", "Check the packing materials.");
        if (expected <= 0 || packed <= 0 || decimal.Truncate(packed) != packed)
            return Error.Validation("FinalPacking.Count", "A positive expected yield and a whole packed count are required.");
        if (Math.Abs(packed - expected) >= expected * 0.02m && string.IsNullOrWhiteSpace(request.PercentageVarianceDescription))
            return Error.Validation("FinalPacking.Reason", "Explain the packing yield variance.");
        return null;
    }

    private async Task<bool> PackingDepartment(Guid batchId, Guid actor) =>
        await context.ProductionScheduleProducts.AnyAsync(batch => batch.Id == batchId && !batch.Cancelled
            && batch.Product.DepartmentId != null && context.Users.Any(user => user.Id == actor && !user.IsDisabled
                && user.DepartmentId == batch.Product.DepartmentId));

    private async Task<bool> CurrentPackingStep(CreateFinalPacking request, Guid actor) =>
        await context.ProductionActivitySteps.AnyAsync(step => step.Id == request.ProductionActivityStepId
            && step.ProductionActivity.ProductionScheduleProductId == request.ProductionScheduleProductId
            && step.ProductionActivity.CompletedAt == null && step.ProductionActivity.Status != ProductionStatus.Cancelled
            && step.Status == ProductionStatus.InProgress && step.CompletedAt == null
            && step.ProductionActivity.Steps.Where(other => other.CompletedAt == null).OrderBy(other => other.Order)
                .ThenBy(other => other.Id).Select(other => other.Id).FirstOrDefault() == step.Id
            && (!step.IsCritical || step.ResponsibleUsers.Any(person => person.UserId == actor))
            && (step.ResponsibleUsers.Any(person => person.Action == OperationAction.FinalPackingAndPartialReturn)
                || step.Operation.Name.StartsWith("Final Packing")));

    private Task<PackingDeviation> LatestDeviation(Guid batchId) => context.PackingDeviations
        .Where(row => row.BatchId == batchId).OrderByDescending(row => row.RequestedAt).ThenByDescending(row => row.Id).FirstOrDefaultAsync();

    private static bool SameYield(PackingDeviation row, CreateFinalPacking request, decimal expected)
    {
        var prior = row.Submission();
        return row.StepId == request.ProductionActivityStepId && row.ExpectedYield == expected
            && prior.ProductPackingId == request.ProductPackingId && prior.TotalWeightReceived == request.TotalWeightReceived
            && prior.AverageVolumeFilledPerBottle == request.AverageVolumeFilledPerBottle
            && prior.YieldTotalQuantityPacked == request.YieldTotalQuantityPacked
            && prior.QualityControlAnalyticalSample == request.QualityControlAnalyticalSample
            && prior.RetainedSamples == request.RetainedSamples && prior.StabilitySamples == request.StabilitySamples
            && prior.TotalQuantityPacked == request.TotalQuantityPacked
            && prior.PercentageVarianceDescription?.Trim() == request.PercentageVarianceDescription?.Trim();
    }

    // Save the investigation alongside packing. QA never controls completion or warehouse release.
    private async Task ReportYieldDeviation(CreateFinalPacking request, FinalPacking packing, Guid actor)
    {
        if (!OutsideTolerance(packing.ExpectedYield, packing.YieldTotalQuantityPacked)) return;
        var previous = await LatestDeviation(packing.ProductionScheduleProductId);
        if (previous?.FinalPackingId == packing.Id && SameYield(previous, request, packing.ExpectedYield)) return;

        var batch = await context.ProductionScheduleProducts.Include(item => item.Product).Include(item => item.ProductPacking)
            .SingleAsync(item => item.Id == packing.ProductionScheduleProductId);
        request.SigningReason = null;
        request.TotalGainOrLoss = packing.TotalGainOrLoss;
        var report = new PackingDeviation
        {
            Id = Guid.NewGuid(), BatchId = batch.Id, StepId = packing.ProductionActivityStepId.Value,
            FinalPackingId = packing.Id, DepartmentId = batch.Product.DepartmentId.Value,
            BatchNumber = batch.BatchNumber, ProductName = batch.Product.Name, PackingStyle = batch.ProductPacking.Name,
            RequestedById = actor, RequestedAt = DateTime.UtcNow, ExpectedYield = packing.ExpectedYield,
            RequestJson = JsonSerializer.Serialize(request), Status = ApprovalStatus.Pending,
        };
        await DirectApprovals.AnnounceSubmissions(context, DirectApprovalTypes.PackingYield, [report.Id], actor);
        context.PackingDeviations.Add(report);
    }

    public async Task<Result<PackingDeviationDto>> GetPackingDeviationStatus(Guid batchId, Guid actor)
    {
        if (!(await CurrentPermissionSet.Load(context, actor)).Contains(PermissionKeys.CanViewPackingDeviationStatus)
            || !await PackingDepartment(batchId, actor)) return PackingDenied;
        var latest = await LatestDeviation(batchId);
        return Result.Success(latest?.Detail());
    }

    public async Task<Result<PackingDeviationDto>> GetQaPackingDeviation(Guid id, Guid actor)
    {
        var grants = await CurrentPermissionSet.Load(context, actor);
        if (!grants.Contains(PermissionKeys.CanViewQaPackingDeviations) || !grants.Contains(PermissionKeys.CanViewPendingApprovals))
            return PackingDenied;
        var report = await context.PackingDeviations.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id);
        if (report is null || report.RequestedById == actor && !await DirectApprovals.Named(context, DirectApprovalTypes.PackingYield, id, actor)
            || !(await ApprovalDepartmentScope.For(context, actor)).Covers(report.DepartmentId)
                && !await DirectApprovals.SharedStage(context, DirectApprovalTypes.PackingYield, id, actor))
            return PackingDenied;
        return report.Detail();
    }

    public Task<Result> DecidePackingDeviation(Guid id, Guid actor, bool approve, string comments) =>
        ProductionMaterialTransaction.Run(context, async () =>
        {
            async Task<bool> Allowed()
            {
                var grants = await CurrentPermissionSet.Load(context, actor);
                return grants.Contains(PermissionKeys.CanViewQaPackingDeviations) && grants.Contains(PermissionKeys.CanViewPendingApprovals)
                    && grants.Contains(approve ? PermissionKeys.CanApproveQaPackingDeviation : PermissionKeys.CanRejectQaPackingDeviation);
            }
            if (!await Allowed()) return PackingDenied;
            if ((comments?.Trim().Length ?? 0) < 3)
                return Error.Validation("PackingDeviation.Reason", "Record the QA investigation findings before deciding this deviation.");
            var report = await context.PackingDeviations.SingleOrDefaultAsync(item => item.Id == id);
            if (report?.Status != ApprovalStatus.Pending) return DirectApprovals.Changed;
            var outcome = approve ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
            var decision = await DirectApprovals.Decide(context, DirectApprovalTypes.PackingYield, id, actor, outcome, comments);
            if (decision.IsFailure) return decision.Error;
            if (decision.Value)
            {
                report.Status = outcome;
                report.Comments = comments?.Trim();
                report.DecidedById = actor;
                report.DecidedAt = DateTime.UtcNow;
            }
            if (!await Allowed()) return PackingDenied;
            return await DirectApprovals.Save(context);
        });
}
