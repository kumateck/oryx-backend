using APP.Services.Approvals;
using APP.Services.Authorization;
using APP.Services.Production;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.Routes;
using DOMAIN.Entities.StepSigning;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class ProductionScheduleRepository
{
    private const int LongestReconciliationNote = 1000;
    private static readonly Error ReconciliationDenied = Error.Forbidden("RawMaterialReconciliation.Access",
        "You do not have access to this batch or this raw material reconciliation action.");
    private static readonly Error ReconciliationChanged = Error.Conflict("RawMaterialReconciliation.Changed",
        "This reconciliation has already been signed or replaced. Reload the step.");

    /// <summary>One signature for the raw materials received together. All of them are recorded, or none.</summary>
    public async Task<Result<List<Guid>>> RecordRawMaterialReconciliation(Guid stepId, RecordRawMaterialReconciliationRequest request, Guid actor)
    {
        var lines = request.Materials ?? [];
        if (lines.Count == 0) return Error.Validation("RawMaterialReconciliation.Materials", "Choose at least one raw material to reconcile.");
        if (lines.Any(line => line is null) || lines.DistinctBy(line => line.MaterialId).Count() != lines.Count)
            return Error.Validation("RawMaterialReconciliation.Materials", "Each raw material can be reconciled only once.");
        foreach (var line in lines)
            if (LineProblem(line) is { } problem) return problem;

        if (!await MayReconcile(stepId, actor, PermissionKeys.CanRecordRawMaterialReconciliation)) return ReconciliationDenied;
        var step = await context.ProductionActivitySteps.Include(item => item.ProductionActivity).SingleAsync(item => item.Id == stepId);
        var transferredTo = await context.ProductionActivitySteps
            .Where(item => item.Id == request.TransferToStepId && item.ProductionActivityId == step.ProductionActivityId && item.Order >= step.Order)
            .Select(item => item.Operation.Name).SingleOrDefaultAsync();
        if (transferredTo is null)
            return Error.Validation("RawMaterialReconciliation.TransferTo", "Choose the stage of this batch that receives the materials.");
        var materials = (await RawMaterialsToReconcile.Read(context, step.ProductionActivity.ProductionScheduleProductId)).ToDictionary(item => item.Material.Id!.Value);
        foreach (var line in lines)
        {
            if (!materials.TryGetValue(line.MaterialId, out var material))
                return Error.Validation("RawMaterialReconciliation.Materials", "Only the raw materials of this batch can be reconciled.");
            if (!material.Issued)
                return Error.Conflict("RawMaterialReconciliation.NotIssued", $"{material.Material.Name} has not been issued to this batch yet.");
        }
        var chosen = lines.Select(line => line.MaterialId).ToList();
        var recorded = await context.RawMaterialReconciliations.Where(item => item.ProductionActivityStepId == stepId && chosen.Contains(item.MaterialId)
            && item.Status != RawMaterialReconciliationStatus.SentBack).Select(item => item.MaterialId).ToListAsync();
        if (recorded.Count > 0)
            return Error.Conflict("RawMaterialReconciliation.Recorded", $"{materials[recorded[0]].Material.Name} has already been reconciled on this step.");

        var now = DateTime.UtcNow;
        if (await StepSigningCheck.Check(context, step, StepSigningAction.RawMaterialReconciliation, actor, request.SigningReason, now) is { } refused)
            return refused;
        var records = lines.Select(line => new RawMaterialReconciliation
        {
            Id = Guid.NewGuid(), ProductionActivityStepId = stepId, MaterialId = line.MaterialId,
            Quantity = materials[line.MaterialId].Quantity, Unit = materials[line.MaterialId].Unit, NumberOfContainers = line.NumberOfContainers,
            WeightCheckOk = line.WeightCheckOk, LabelCheckOk = line.LabelCheckOk!.Value, DocumentationCheckOk = line.DocumentationCheckOk!.Value,
            TransferredTo = transferredTo, Remarks = Note(line.Remarks), ReceivedById = actor, ReceivedAt = now,
        }).ToList();
        context.RawMaterialReconciliations.AddRange(records);
        LogReconciliation(step, actor, now, $"{records.Count} raw material(s) reconciled for {transferredTo}. Waiting for the supervisor.");
        try { await context.SaveChangesAsync(); }
        // Two people recording the same material at once: the filtered unique index keeps the first.
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException || ApprovalDecision.IsConflict(error))
        {
            context.ChangeTracker.Clear();
            return ReconciliationChanged;
        }
        return records.Select(record => record.Id).ToList();
    }

    private static string Note(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Error LineProblem(RawMaterialReconciliationLine line)
    {
        if (line.NumberOfContainers <= 0)
            return Error.Validation("RawMaterialReconciliation.Containers", "Enter how many containers of each material were received.");
        if (line.LabelCheckOk is null || line.DocumentationCheckOk is null)
            return Error.Validation("RawMaterialReconciliation.Checks", "Answer the label check and the documentation check for each material.");
        var remarks = Note(line.Remarks);
        if (remarks?.Length > LongestReconciliationNote)
            return Error.Validation("RawMaterialReconciliation.Remarks", $"Keep the remarks under {LongestReconciliationNote} characters.");
        return remarks is null && (line.WeightCheckOk == false || line.LabelCheckOk == false || line.DocumentationCheckOk == false)
            ? Error.Validation("RawMaterialReconciliation.Remarks", "Explain in the remarks what was wrong with the check that failed.") : null;
    }

    /// <summary>One supervisor signature for the materials chosen. All of them are confirmed, or none.</summary>
    public async Task<Result> ConfirmRawMaterialReconciliation(Guid stepId, ConfirmRawMaterialReconciliationRequest request, Guid actor)
    {
        var ids = (request.Ids ?? []).Distinct().ToList();
        if (ids.Count == 0) return Error.Validation("RawMaterialReconciliation.Materials", "Choose at least one reconciliation to confirm.");
        if (!await MayReconcile(stepId, actor, PermissionKeys.CanConfirmRawMaterialReconciliation)) return ReconciliationDenied;
        var records = await context.RawMaterialReconciliations.Include(item => item.ProductionActivityStep)
            .Where(item => item.ProductionActivityStepId == stepId && ids.Contains(item.Id)).ToListAsync();
        if (records.Count != ids.Count) return ReconciliationDenied;
        foreach (var record in records)
            if (SupervisorProblem(record, actor) is { } problem) return problem;
        if (records.Any(record => !record.ChecksPassed))
            return Error.Validation("RawMaterialReconciliation.ChecksFailed",
                "A check was answered No. Send that material back so it can be corrected and recorded again.");

        var now = DateTime.UtcNow;
        var step = records[0].ProductionActivityStep;
        if (await StepSigningCheck.Check(context, step, StepSigningAction.RawMaterialReconciliation, actor, request.SigningReason, now) is { } refused)
            return refused;
        foreach (var record in records)
            (record.Status, record.SupervisorId, record.SupervisedAt) = (RawMaterialReconciliationStatus.Confirmed, actor, now);
        LogReconciliation(step, actor, now, $"{records.Count} raw material reconciliation(s) confirmed by the supervisor.");
        return await SaveReconciliation();
    }

    public async Task<Result> SendBackRawMaterialReconciliation(Guid id, string reason, Guid actor)
    {
        reason = reason?.Trim();
        if (string.IsNullOrEmpty(reason))
            return Error.Validation("RawMaterialReconciliation.Reason", "Say what must be corrected.");
        if (reason.Length > LongestReconciliationNote)
            return Error.Validation("RawMaterialReconciliation.Reason", $"Keep the reason under {LongestReconciliationNote} characters.");
        var record = await context.RawMaterialReconciliations.Include(item => item.ProductionActivityStep).SingleOrDefaultAsync(item => item.Id == id);
        if (record is null || !await MayReconcile(record.ProductionActivityStepId, actor, PermissionKeys.CanSendBackRawMaterialReconciliation)) return ReconciliationDenied;
        if (SupervisorProblem(record, actor) is { } problem) return problem;

        var now = DateTime.UtcNow;
        (record.Status, record.SupervisorId, record.SupervisedAt, record.SentBackReason) = (RawMaterialReconciliationStatus.SentBack, actor, now, reason);
        LogReconciliation(record.ProductionActivityStep, actor, now, "Raw material reconciliation sent back by the supervisor. The reason is on the record.");
        return await SaveReconciliation();
    }

    /// <summary>Why this person cannot sign the record as supervisor; null when they can. The receiver never signs twice.</summary>
    private static Error SupervisorProblem(RawMaterialReconciliation record, Guid actor) =>
        record.Status != RawMaterialReconciliationStatus.AwaitingSupervisor ? ReconciliationChanged
        : record.ReceivedById == actor ? Error.Forbidden("RawMaterialReconciliation.OwnRecord", "You received these materials, so someone else must sign as supervisor.")
        : null;

    /// <summary>The key, the batch's own department, and being responsible for the running step the materials arrive at.</summary>
    private async Task<bool> MayReconcile(Guid stepId, Guid actor, string permission)
    {
        var batchId = await context.ProductionActivitySteps.Where(step => step.Id == stepId
                && step.ProductionActivity.CompletedAt == null && step.ProductionActivity.Status != ProductionStatus.Cancelled
                && step.Status == ProductionStatus.InProgress && step.CompletedAt == null
                && step.ProductionActivity.Steps.Where(other => other.CompletedAt == null).OrderBy(other => other.Order)
                    .ThenBy(other => other.Id).Select(other => other.Id).FirstOrDefault() == step.Id
                && step.ResponsibleUsers.Any(person => person.UserId == actor)
                && step.ResponsibleUsers.Any(person => person.Action == OperationAction.RawMaterialReconciliation))
            .Select(step => (Guid?)step.ProductionActivity.ProductionScheduleProductId).SingleOrDefaultAsync();
        return batchId is { } batch && await PackingDepartment(batch, actor)
            && (await CurrentPermissionSet.Load(context, actor)).Contains(permission);
    }

    /// <summary>Why a step with this action cannot be completed yet; null when every raw material is reconciled and confirmed.</summary>
    private async Task<Error> ReconciliationOutstanding(ProductionActivityStep step)
    {
        if (step.ResponsibleUsers.All(person => person.Action != OperationAction.RawMaterialReconciliation)) return null;
        var materials = await RawMaterialsToReconcile.Read(context, step.ProductionActivity.ProductionScheduleProductId);
        if (materials.Count == 0)
            return Error.Conflict("RawMaterialReconciliation.Required", "This batch has no raw materials to reconcile yet. Request and issue them before this step is completed.");
        var confirmed = await context.RawMaterialReconciliations.Where(item => item.ProductionActivityStepId == step.Id
            && item.Status == RawMaterialReconciliationStatus.Confirmed).Select(item => item.MaterialId).ToListAsync();
        var left = materials.Where(item => !confirmed.Contains(item.Material.Id!.Value)).ToList();
        return left.Count == 0 ? null : Error.Conflict("RawMaterialReconciliation.Required",
            $"Every raw material must be reconciled and confirmed by a supervisor before this step is completed. Still open: {string.Join(", ", left.Take(5).Select(item => item.Material.Name))}{(left.Count > 5 ? $" and {left.Count - 5} more" : "")}.");
    }

    private void LogReconciliation(ProductionActivityStep step, Guid actor, DateTime now, string message) =>
        context.ProductionActivityLogs.Add(new ProductionActivityLog
        {
            ProductionActivityId = step.ProductionActivityId, UserId = actor, Timestamp = now, Message = message,
        });

    private async Task<Result> SaveReconciliation()
    {
        try { await context.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException)
        {
            context.ChangeTracker.Clear();
            return ReconciliationChanged;
        }
        return Result.Success();
    }
}
