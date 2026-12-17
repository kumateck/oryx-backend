using APP.Repository;
using APP.Services.Transactions;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Users;
using System.Text.Json;
using APP.Services.Authorization;
using APP.Services.Formulas;
using DOMAIN.Entities.Formulas;
using APP.Utils;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Products.Production;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Services.Forms;

public sealed class TestCorrectionService(ApplicationDbContext db, ICurrentUserService actor)
{
    public static string ReturnKey(TemplateRepairTestKind kind) => kind switch {
        TemplateRepairTestKind.Product => PermissionKeys.CanReturnProductTestForCorrection,
        TemplateRepairTestKind.RawMaterial => PermissionKeys.CanReturnRawMaterialTestForCorrection,
        _ => PermissionKeys.CanReturnPackagingMaterialTestForCorrection };
    public static string WorksheetKey(TemplateRepairTestKind kind) => kind switch {
        TemplateRepairTestKind.Product => PermissionKeys.CanReturnProductCertificateToWorksheet,
        TemplateRepairTestKind.RawMaterial => PermissionKeys.CanReturnRawMaterialCertificateToWorksheet,
        TemplateRepairTestKind.PackagingMaterial => PermissionKeys.CanReturnPackagingMaterialCertificateToWorksheet,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)) };
    public static string HistoryKey(TemplateRepairTestKind kind) => kind switch {
        TemplateRepairTestKind.Product => PermissionKeys.CanViewProductTestCorrectionHistory,
        TemplateRepairTestKind.RawMaterial => PermissionKeys.CanViewRawMaterialTestCorrectionHistory,
        _ => PermissionKeys.CanViewPackagingMaterialTestCorrectionHistory };
    private static Error Denied() => Error.Forbidden("TestCorrection.Permission", "You cannot perform this action on this kind of test.");
    private static Error Blocked(string message) => Error.Conflict("TestCorrection.State", message);
    private IQueryable<Response> Cycle(Response source) => db.Responses.Where(r => r.FormId == source.FormId
        && r.MaterialBatchId == source.MaterialBatchId && r.MaterialSamplingId == source.MaterialSamplingId
        && r.BatchManufacturingRecordId == source.BatchManufacturingRecordId
        && r.ProductionActivityStepId == source.ProductionActivityStepId && r.RoutineTrackId == null);

    private async Task<bool> Matches(Response response, TemplateRepairTestKind kind)
    {
        if (response.RoutineTrackId != null) return false;
        if (kind == TemplateRepairTestKind.Product)
            return response.MaterialBatchId == null && response.BatchManufacturingRecordId != null
                && response.ProductionActivityStepId != null && await db.AnalyticalTestRequests.AnyAsync(a =>
                    a.BatchManufacturingRecordId == response.BatchManufacturingRecordId && a.ProductionActivityStepId == response.ProductionActivityStepId);
        return response.BatchManufacturingRecordId == null && response.MaterialBatchId != null
            && await db.MaterialBatches.AnyAsync(b => b.Id == response.MaterialBatchId && b.Material.Kind ==
                (kind == TemplateRepairTestKind.RawMaterial ? MaterialKind.Raw : MaterialKind.Package));
    }

    public async Task<Result<TestCorrectionStateDto>> History(Guid responseId, TemplateRepairTestKind kind)
    {
        var grants = await CurrentPermissionSet.Load(db, actor.UserId);
        if (!grants.Contains(HistoryKey(kind))) return Denied();
        var response = await db.Responses.AsNoTracking().SingleOrDefaultAsync(r => r.Id == responseId);
        if (response == null) return Error.NotFound("TestCorrection.Response", "The worksheet was not found.");
        if (!await Matches(response, kind)) return Denied();
        var cycleIds = Cycle(response).Select(r => r.Id);
        var history = await (from h in db.TestCorrectionReturns.AsNoTracking()
            join u in db.Users.IgnoreQueryFilters() on h.ReturnedById equals u.Id
            where cycleIds.Contains(h.SourceResponseId)
            orderby h.ReturnedAt descending
            select new TestCorrectionHistoryItemDto(h.Id, h.SourceResponseId, h.CorrectionResponseId, h.ReturnedById,
                u.FirstName + " " + u.LastName, h.ReturnedAt, h.Reason)).ToListAsync();
        var problem = await Problem(response, kind);
        return new TestCorrectionStateDto(responseId, grants.Contains(ReturnKey(kind)) && problem == null, problem, history);
    }

    private async Task<string> Problem(Response response, TemplateRepairTestKind kind, bool fromCertificate = false)
    {
        if (!fromCertificate && (response.CheckedAt != null || response.Approved || response.Rejected
            || await db.ResponseApprovals.AnyAsync(a => a.ResponseId == response.Id)))
            return "A certificate or approval already exists. Return a pending certificate from its approval page.";
        if (await db.ResponseReworkTasks.AnyAsync(t => t.NewResponseId == response.Id || t.SourceResponseId == response.Id))
            return "This worksheet belongs to a formal QA rework cycle.";
        var latest = await Cycle(response).OrderByDescending(r => r.ReworkSequence).ThenByDescending(r => r.CreatedAt).Select(r => r.Id).FirstAsync();
        if (latest != response.Id || await db.TestCorrectionReturns.AnyAsync(h => h.SourceResponseId == response.Id))
            return "This worksheet has already been returned. Reload the current worksheet.";
        if (kind == TemplateRepairTestKind.Product)
        {
            var tests = await db.AnalyticalTestRequests.Where(a => a.BatchManufacturingRecordId == response.BatchManufacturingRecordId
                && a.ProductionActivityStepId == response.ProductionActivityStepId).ToListAsync();
            var bmr = await db.BatchManufacturingRecords.SingleOrDefaultAsync(b => b.Id == response.BatchManufacturingRecordId);
            if (tests.Count != 1 || tests[0].Status != AnalyticalTestStatus.TestTaken || tests[0].ReleasedAt != null
                || bmr?.Status != (fromCertificate ? BatchManufacturingStatus.Checked : BatchManufacturingStatus.TestTaken))
                return "The test is no longer at the expected stage. Reload the current results.";
        }
        else
        {
            var batch = await db.MaterialBatches.IgnoreAutoIncludes().SingleAsync(b => b.Id == response.MaterialBatchId);
            var retest = await APP.Services.Materials.MaterialRetestTesting.ActiveAsync(db, batch.Id);
            if (retest != null)
            {
                if (retest.Status != (fromCertificate ? MaterialRetestStatus.Checked : MaterialRetestStatus.TestTaken) || retest.CoaId != null
                    || !await db.MaterialSamplings.AnyAsync(s => s.Id == response.MaterialSamplingId && s.MaterialRetestRequestId == retest.Id))
                    return "Only the current retest at this stage can be returned.";
            }
            else if (batch.Status != (fromCertificate ? BatchStatus.Checked : BatchStatus.TestTaken))
                return "The test is no longer at the expected stage. Reload the current results.";
        }
        return null;
    }

    public Task<Result<Guid>> Return(Guid responseId, TemplateRepairTestKind kind, ReturnTestForCorrectionRequest request) =>
        ReferenceMaintenanceTransaction.Run<Guid>(db, () => ReturnCore(responseId, kind, request.Reason, null));

    public Task<Result<Guid>> ReturnFromCertificate(Guid responseId, TemplateRepairTestKind kind, RequestCertificateChange request) =>
        ReferenceMaintenanceTransaction.Run<Guid>(db, () => ReturnCore(responseId, kind, request.Reason, request.Version));

    private async Task<Result<Guid>> ReturnCore(Guid responseId, TemplateRepairTestKind kind, string reason, int? certificateVersion)
    {
        var key = certificateVersion.HasValue ? WorksheetKey(kind) : ReturnKey(kind);
        if (!(await CurrentPermissionSet.Load(db, actor.UserId)).Contains(key)) return Denied();
        reason = reason?.Trim() ?? "";
        if (reason.Length is < 1 or > 2000) return Error.Validation("TestCorrection.Reason", "Enter a reason of 1–2000 characters.");
        var query = db.Responses.Include(r => r.FormResponses).AsSplitQuery();
        if (certificateVersion.HasValue) query = query.Include(r => r.Approvals);
        var source = await query.SingleOrDefaultAsync(r => r.Id == responseId);
        if (source == null) return Error.NotFound("TestCorrection.Response", "The worksheet was not found.");
        if (!await Matches(source, kind)) return Denied();
        await TestCorrectionGuard.Lock(db, source.MaterialBatchId, source.BatchManufacturingRecordId, source.ProductionActivityStepId);
        if (certificateVersion is int version)
        {
            var error = await PendingCertificateService.ValidateRequest(db, source, kind, version, actor.UserId.Value);
            if (error != null) return error;
        }
        var problem = await Problem(source, kind, certificateVersion.HasValue);
        if (problem != null) return Blocked(problem);
        var next = new Response {
            Id = Guid.NewGuid(), FormId = source.FormId, FormRevisionId = source.FormRevisionId,
            MaterialBatchId = source.MaterialBatchId, MaterialSamplingId = source.MaterialSamplingId,
            BatchManufacturingRecordId = source.BatchManufacturingRecordId, ProductionActivityStepId = source.ProductionActivityStepId,
            ReworkSequence = source.ReworkSequence + 1,
            FormResponses = source.FormResponses.GroupBy(a => a.FormFieldId).Select(g => g.OrderByDescending(a => a.CreatedAt).First()).Select(a => new FormResponse {
                Id = Guid.NewGuid(), FormFieldId = a.FormFieldId, FormFieldRevisionId = a.FormFieldRevisionId,
                Value = a.Value, Complies = a.Complies, CreatedById = a.CreatedById, CreatedAt = a.CreatedAt }).ToList()
        };
        string previous;
        if (kind == TemplateRepairTestKind.Product)
        {
            var test = await db.AnalyticalTestRequests.SingleAsync(a => a.BatchManufacturingRecordId == source.BatchManufacturingRecordId
                && a.ProductionActivityStepId == source.ProductionActivityStepId);
            var bmr = await db.BatchManufacturingRecords.SingleAsync(b => b.Id == source.BatchManufacturingRecordId);
            previous = JsonSerializer.Serialize(new { test.Status, test.TestedAt, test.TestedById, BatchStatus = bmr.Status });
            test.Status = AnalyticalTestStatus.Testing; test.TestedAt = null; test.TestedById = null;
            bmr.Status = BatchManufacturingStatus.Testing;
        }
        else
        {
            var batch = await db.MaterialBatches.IgnoreAutoIncludes().SingleAsync(b => b.Id == source.MaterialBatchId);
            var retest = await APP.Services.Materials.MaterialRetestTesting.ActiveAsync(db, batch.Id);
            previous = JsonSerializer.Serialize(new { batch.Status, RetestId = retest?.Id, RetestStatus = retest?.Status });
            if (retest != null) await APP.Services.Materials.MaterialRetestTesting.AdvanceAsync(db, batch.Id, MaterialRetestStatus.Testing, actor.UserId, reason);
            else batch.Status = BatchStatus.Testing;
        }
        db.Responses.Add(next);
        // Carry repaired definitions into the new draft, but never copy a prior finalization or calculated execution.
        foreach (var pin in await LegacyFormulaConfigurationReader.Latest(db, [source.Id]))
            db.LegacyFormulaConfigurationPins.Add(new LegacyFormulaConfigurationPin {
                Id = Guid.NewGuid(), ResponseId = next.Id, FormFieldId = pin.FormFieldId, Sequence = 1,
                RepairId = pin.RepairId, Definition = pin.Definition, DefinitionHash = pin.DefinitionHash,
                RequiresRecalculation = true, CapturedAt = DateTime.UtcNow });
        db.TestCorrectionReturns.Add(new TestCorrectionReturn {
            Id = Guid.NewGuid(), SourceResponseId = source.Id, CorrectionResponseId = next.Id,
            ReturnedById = actor.UserId.Value, ReturnedAt = DateTime.UtcNow, Reason = reason, PreviousState = previous });
        if (certificateVersion.HasValue)
        {
            // Retire only undecided stages. Keep the checked response and all signatures as submitted.
            foreach (var stage in ResponseApprovalRoundManager.Current(source.Approvals).Where(s => s.Status == ApprovalStatus.Pending))
                stage.ActivatedAt = null;
            var analysts = await db.FormFieldAssignees.Where(a => a.AssigneeId.HasValue && a.FormAssignee.FormId == source.FormId
                && a.FormAssignee.MaterialBatchId == source.MaterialBatchId && a.FormAssignee.MaterialSamplingId == source.MaterialSamplingId
                && a.FormAssignee.BatchManufacturingRecordId == source.BatchManufacturingRecordId
                && a.FormAssignee.ProductionActivityStepId == source.ProductionActivityStepId)
                .Select(a => a.AssigneeId.Value).Distinct().ToListAsync();
            var recipients = analysts.Append(source.CheckedById.Value).Distinct().Select(id => new UserDto { Id = id }).ToList();
            var number = kind == TemplateRepairTestKind.Product
                ? await db.BatchManufacturingRecords.Where(b => b.Id == source.BatchManufacturingRecordId).Select(b => b.BatchNumber).SingleAsync()
                : await db.MaterialBatches.Where(b => b.Id == source.MaterialBatchId).Select(b => b.BatchNumber).SingleAsync();
            new APP.Services.NotificationService.NotificationService(db).StageInApp(new NotificationDto {
                Type = NotificationType.CertificateChangeRequested, Recipients = recipients,
                Message = $"QA returned the worksheet for batch {number} for correction. Open the worksheet to review the reason and resubmit."
            });
        }
        if (!(await CurrentPermissionSet.Load(db, actor.UserId)).Contains(key)) { db.ChangeTracker.Clear(); return Denied(); }
        await db.SaveChangesAsync();
        return next.Id;
    }
}
