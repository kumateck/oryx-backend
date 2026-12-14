using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <summary>The signed steps: ending a trial, aborting it, and the second person's review of its record.</summary>
public sealed partial class RndTrialService
{
    public async Task<Result> End(Guid trialId, EndRndTrialRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        return await Change(trialId, userId, PermissionKeys.CanEndRndTrial, async work =>
        {
            var trial = work.Trial;
            if (work.OpenRequests.FirstOrDefault() is { } open)
                return RndTrialErrors.State("OpenTest", $"{open.Code} has no QC decision. Wait for it, or cancel it if testing has not begun.");
            if (work.NotInProgress() is { } refused) return refused;
            if (work.RunningStage is { } running) return RndTrialErrors.State("StageRunning", $"Finish stage {running.Number}, {running.Name}, first.");
            if (work.Stages.All(item => item.Status is RndTrialStageStatus.Planned or RndTrialStageStatus.Skipped))
                return RndTrialErrors.State("NothingDone", "No stage was worked on. Abort the trial instead.");
            if (request.Outcome is null) return RndTrialErrors.Invalid("Outcome", "Choose the outcome.");
            if (string.IsNullOrWhiteSpace(request.Conclusion)) return RndTrialErrors.Invalid("Conclusion", "Write the conclusion.");
            if (work.UnresolvedRejections().FirstOrDefault() is { } rejected && request.Outcome == RndTrialOutcome.MetObjective)
                return RndTrialErrors.State("OutcomeRejected", $"Stage {rejected.Number}, {rejected.Name}, was rejected and not repeated, so the objective was not met.");
            if (Product(request.ProductDisposition, request.ProductDispositionNote, work) is { } product) return product;
            if (request.ProductDisposition != RndProductDisposition.NothingMade && request.ActualYield is null)
                return RndTrialErrors.Invalid("Yield", "Enter the actual yield.");
            if (request.ActualYield < 0) return RndTrialErrors.Invalid("Yield", "The yield cannot be negative.");
            if (await context.RoutineExecutions.AnyAsync(item => item.RndTrialBatchId == trial.Id && item.Status != RoutineStatus.Approved))
                return RndTrialErrors.State("Routine", "Every Water or Environmental routine linked to this trial must be approved first.");

            if (await MaterialProblem(work) is { } material) return material;

            var remaining = work.Stages.Where(item => item.Status == RndTrialStageStatus.Planned).ToList();
            if (remaining.Count > 0 && string.IsNullOrWhiteSpace(request.RemainingStagesReason))
                return RndTrialErrors.Invalid("Remaining", $"Say why these stages were not done: {string.Join(", ", remaining.Select(item => item.Name))}.");
            foreach (var stage in remaining)
                if (Skip(work, stage, request.RemainingStagesReason.Trim()) is { } gate) return gate;

            trial.Status = RndTrialBatchStatus.Ended;
            (trial.Outcome, trial.Conclusion, trial.ActualYield) = (request.Outcome, request.Conclusion.Trim(), request.ActualYield);
            Finish(work, request.ProductDisposition, request.ProductDispositionNote);
            work.Sign(RndSignatureMeaning.TrialEnded, await Summary(work));
            work.Log(RndAction.Ended, $"Ended the trial. Outcome: {Words(request.Outcome.Value)}.");
            return null;
        });
    }

    public async Task<Result> Abort(Guid trialId, AbortRndTrialRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        // Cancelling its requisitions frees stock, so the stock tables are locked before the trial.
        return await ProductionMaterialTransaction.Run(context, () => Change(trialId, userId, PermissionKeys.CanAbortRndTrial, async work =>
        {
            var trial = work.Trial;
            if (work.Closed() is { } closed) return closed;
            if (string.IsNullOrWhiteSpace(request.Reason)) return RndTrialErrors.Invalid("Reason", "Say why the trial is being aborted.");
            if (trial.StartedAt.HasValue && Product(request.ProductDisposition, request.ProductDispositionNote, work) is { } product) return product;

            trial.AbortReason = request.Reason.Trim();
            foreach (var open in work.OpenRequests.ToList())
            {
                (open.Status, open.DecisionNote) = (RndTestRequestStatus.Cancelled, $"Trial aborted: {trial.AbortReason}".Clip());
                (open.DecidedAt, open.DecidedById) = (work.Now, userId);
                work.Log(RndAction.TestCancelled, $"Cancelled {open.Code} because the trial was aborted.", trial.AbortReason, request: open);
            }
            foreach (var stage in work.Stages.Where(item => item.Status is RndTrialStageStatus.Planned or RndTrialStageStatus.Running))
                (stage.Status, stage.FinishedAt, stage.FinishedById) = (RndTrialStageStatus.Stopped, work.Now, userId);
            foreach (var requisition in await RndStockRequisitions.Open(context, trial.Id))
                await RndStockRequisitions.Cancel(context, work, requisition, $"Trial aborted: {trial.AbortReason}".Clip());
            (trial.Status, trial.HoldReason) = (RndTrialBatchStatus.Aborted, null);
            Finish(work, request.ProductDisposition, request.ProductDispositionNote);
            work.Sign(RndSignatureMeaning.TrialAborted, await Summary(work));
            work.Log(RndAction.Aborted, "Aborted the trial.", trial.AbortReason);
            return null;
        }));
    }

    public async Task<Result> ReviewRecord(Guid trialId, ReviewRndTrialRecordRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        return await Change(trialId, userId, PermissionKeys.CanReviewRndTrialRecord, async work =>
        {
            var trial = work.Trial;
            if (trial.Status is not (RndTrialBatchStatus.Ended or RndTrialBatchStatus.Aborted))
                return RndTrialErrors.State("ReviewStatus", "The trial must be ended before its record is reviewed.");
            if (trial.RecordReviewedAt.HasValue) return RndTrialErrors.State("Reviewed", "This record has already been reviewed.");
            if (trial.EndedById == userId)
                return RndTrialErrors.State("ReviewSelf", "Someone other than the person who closed the trial must review its record.");
            if (await context.RndMaterialLots.FirstOrDefaultAsync(item => item.RndTrialBatchId == trial.Id && item.Status == RndMaterialLotStatus.Issued) is { } lot)
                return RndTrialErrors.State("MaterialOpen", $"{lot.MaterialName}, lot {lot.LotNumber}, has not been accounted for.");
            var deviations = await context.RndDeviations.Where(item => item.RndTrialBatchId == trial.Id && item.Status != RndDeviationStatus.Closed).Select(item => item.Code).ToListAsync();
            if (deviations.Count > 0) return RndTrialErrors.State("DeviationOpen", $"Close these deviations first: {string.Join(", ", deviations)}.");
            (trial.RecordReviewedAt, trial.RecordReviewedById, trial.RecordReviewComment) = (work.Now, userId, request.Comment?.Trim());
            work.Sign(RndSignatureMeaning.TrialRecordReviewed, await Summary(work));
            work.Log(RndAction.RecordReviewed, "Reviewed the trial record.", trial.RecordReviewComment);
            return null;
        });
    }

    /// <summary>Everything taken from the store is accounted for, and a strict batch shows a checked weight for each material.</summary>
    private async Task<Error> MaterialProblem(RndTrialWork work)
    {
        var lots = await context.RndMaterialLots.AsNoTracking().Include(item => item.Weighings).ThenInclude(item => item.Check)
            .Where(item => item.RndTrialBatchId == work.Trial.Id).ToListAsync();
        if (lots.FirstOrDefault(item => item.Status == RndMaterialLotStatus.Requested) is { } waiting)
            return RndTrialErrors.State("MaterialRequested", $"The store has not answered the request for {waiting.MaterialName}. Wait for it or cancel it.");
        if (lots.FirstOrDefault(item => item.Status == RndMaterialLotStatus.Issued) is { } open)
            return RndTrialErrors.State("MaterialOpen", $"Account for {open.MaterialName}, lot {open.LotNumber}, first.");
        if (!work.Trial.IsStrict) return null;
        var weighed = lots.Where(item => item.Status == RndMaterialLotStatus.Reconciled && RndMaterialService.Current(item).Any(weight => weight.Check is not null))
            .Select(item => item.MaterialId).ToHashSet();
        // Water from the site's own system has no lots to issue. What was used is recorded in the stage.
        var missing = await context.RndTrialFormulaLines.IgnoreQueryFilters().Where(item => item.RndTrialBatchId == work.Trial.Id && !item.Material.IsUnlimited && !weighed.Contains(item.MaterialId)).Select(item => item.MaterialName).ToListAsync();
        return missing.Count > 0 ? RndTrialErrors.State("MaterialWeight", $"These materials have no checked weight: {string.Join(", ", missing)}.") : null;
    }

    private static Error Product(RndProductDisposition? disposition, string note, RndTrialWork work)
    {
        if (disposition is null) return RndTrialErrors.Invalid("Product", "Say what happens to the product made.");
        if (disposition == RndProductDisposition.Other && string.IsNullOrWhiteSpace(note))
            return RndTrialErrors.Invalid("ProductNote", "Describe what happens to the product made.");
        return disposition == RndProductDisposition.SentToStability && work.Trial.DevelopmentUseOnly
            ? RndTrialErrors.State("ProductStability", "This trial is for development use only, so its product cannot go to a stability study.")
            : null;
    }

    private static void Finish(RndTrialWork work, RndProductDisposition? disposition, string note)
    {
        (work.Trial.ProductDisposition, work.Trial.ProductDispositionNote) = (disposition, note?.Trim());
        (work.Trial.EndedAt, work.Trial.EndedById) = (work.Now, work.Actor.Id);
    }

    internal static string Words(RndTrialOutcome outcome) => outcome switch
    {
        RndTrialOutcome.MetObjective => "met its objective",
        RndTrialOutcome.PartlyMetObjective => "partly met its objective",
        RndTrialOutcome.DidNotMeetObjective => "did not meet its objective",
        _ => "inconclusive",
    };

    /// <summary>What the signer puts their name to: the formula, every stage, every decision and the close.</summary>
    private async Task<object> Summary(RndTrialWork work)
    {
        var trial = work.Trial;
        var formula = await context.RndTrialFormulaLines.AsNoTracking().Where(item => item.RndTrialBatchId == trial.Id).OrderBy(item => item.Order)
            .Select(item => new { item.MaterialCode, item.MaterialName, item.Grade, item.BaseQuantity, item.PrescribedQuantity, item.PrescribedUnit, item.Unit, item.Percentage, item.Function, item.OveragePercent, item.OverageReason }).ToListAsync();
        var lots = await context.RndMaterialLots.AsNoTracking().Include(item => item.Weighings).ThenInclude(item => item.Check)
            .Where(item => item.RndTrialBatchId == trial.Id && item.IssuedAt != null).OrderBy(item => item.RequestedAt).ToListAsync();
        var procedure = await context.RndDocuments.AsNoTracking().Where(item => item.Id == trial.ProcedureId).Select(item => new { item.Code, item.Version, item.ContentHash }).SingleOrDefaultAsync();
        return new
        {
            trial.Purpose, Procedure = procedure, trial.FormulaVersion, trial.ScaleType, trial.BatchSize, trial.StartedAt, trial.Status, trial.Outcome, trial.Conclusion, trial.ActualYield,
            trial.ProductDisposition, trial.ProductDispositionNote, trial.DevelopmentUseOnly, trial.DevelopmentUseReason, trial.AbortReason,
            trial.EndedAt, trial.EndedById, trial.RecordReviewComment, Formula = formula,
            Stages = work.Stages.Select(item => new { item.Number, item.Name, item.NeedsRelease, item.Status, item.StartedAt, item.FinishedAt, item.Notes, item.SkipReason, Entries = Entries(item) }),
            Materials = lots.Select(item => new { item.MaterialCode, item.MaterialName, item.LotNumber, item.Unit, item.Quantity, item.IssuedAt, item.IssuedById, item.ReturnedQuantity,
                item.DestroyedQuantity, item.Variance, item.ReconciliationNote, Weighings = item.Weighings.OrderBy(weight => weight.WeighedAt).Select(weight => new
                    { weight.Gross, weight.Tare, weight.Net, weight.Balance, weight.CalibrationValidUntil, weight.CorrectsId, weight.CorrectionReason, weight.WeighedByName, weight.WeighedAt, weight.Check?.CheckedByName, weight.Check?.CheckedAt }) }),
            Tests = work.Requests.OrderBy(item => item.Code).Select(item => new { item.Code, item.ArNumber, item.Status, item.HoldsTrial, item.DecidedAt, item.DecidedById, item.DecisionNote }),
        };
    }
}
