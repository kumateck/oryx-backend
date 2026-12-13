using APP.IRepository;
using APP.Services.QcWorksheets;
using APP.Utils;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <inheritdoc />
public sealed partial class RndTrialService(ApplicationDbContext context, IQcSignatureService signatures) : IRndTrialService
{
    private async Task<Result> Change(Guid trialId, Guid userId, string permission, Func<RndTrialWork, Task<Error>> change)
    {
        var result = await RndTrialWork.Run(context, trialId, userId, permission, async work =>
            await change(work) is { } refused ? Result.Failure<bool>(refused) : Result.Success(true));
        return result.IsFailure ? Result.Failure(result.Errors) : Result.Success();
    }

    private Task<Result> Change(Guid trialId, Guid userId, string permission, Func<RndTrialWork, Error> change) =>
        Change(trialId, userId, permission, work => Task.FromResult(change(work)));

    public Task<Result> Plan(Guid trialId, PlanRndTrialRequest request, Guid userId) =>
        Change(trialId, userId, PermissionKeys.CanEditRndTrialBatch, work =>
        {
            if (work.Trial.Status != RndTrialBatchStatus.Planned)
                return RndTrialErrors.State("Plan", "The plan is fixed once the trial starts. Add a stage instead.");
            if (work.Trial.IsStrict) return RndTrialErrors.State("PlanStrict", "Pilot, exhibit, scale-up and validation trials take their stages from an approved procedure.");
            if (request.Stages.Count == 0) return RndTrialErrors.Invalid("Stages", "Add at least one stage.");
            if (request.Stages.Any(item => string.IsNullOrWhiteSpace(item.Name)))
                return RndTrialErrors.Invalid("StageName", "Every stage needs a name.");

            context.RndTrialStages.RemoveRange(work.Stages);
            var number = 0;
            foreach (var item in request.Stages)
                context.RndTrialStages.Add(NewStage(work, item, ++number));
            work.Trial.ProcedureId = null;
            work.Log(RndAction.Planned, $"Planned {number} stages: {string.Join(", ", request.Stages.Select(item => item.Name.Trim()))}.".Clip());
            return null;
        });

    public Task<Result> ChangeDepartment(Guid trialId, ChangeRndTrialDepartmentRequest request, Guid userId) =>
        Change(trialId, userId, PermissionKeys.CanEditRndTrialBatch, async work =>
        {
            if (work.Closed() is { } closed) return closed;
            if (work.Trial.DepartmentId == request.DepartmentId) return null;
            if (work.Trial.StartedAt is not null && string.IsNullOrWhiteSpace(request.Reason)) return RndTrialErrors.Invalid("Reason", "Say why the department is being changed.");
            var waiting = await RndStockRequisitions.Open(context, trialId);
            if (waiting.Count > 0) return RndTrialErrors.State("MaterialRequested", $"Requisition {string.Join(" and ", waiting.Select(item => item.Code))} is still with the present store. Wait for it or cancel it first.");
            var choice = (await RndTrialDepartments.List(context, work.Trial.RndProjectId)).SingleOrDefault(item => item.Id == request.DepartmentId);
            if (choice is null) return RndTrialDepartments.Unknown;
            work.Trial.DepartmentId = choice.Id;
            work.Log(RndAction.DepartmentChanged, $"The {choice.Name} store now supplies the trial.", request.Reason?.Trim());
            return null;
        });

    public Task<Result> Start(Guid trialId, Guid userId) =>
        Change(trialId, userId, PermissionKeys.CanStartRndTrial, async work =>
        {
            var trial = work.Trial;
            if (trial.Status != RndTrialBatchStatus.Planned) return RndTrialErrors.State("Started", "This trial has already been started.");
            if (!trial.RndProject.Approved || trial.RndProject.Status is not (RndProjectStatus.InDevelopment or RndProjectStatus.TechnologyTransfer))
                return RndTrialErrors.State("Project", "The project must be approved and in development or transfer.");
            if (trial.DepartmentId is null) return RndTrialErrors.State("NoDepartment", "Choose the department that supplies this trial first.");
            if (work.Stages.Count == 0) return RndTrialErrors.State("NoPlan", "Choose a procedure, or plan at least one stage, first.");

            var formula = await LockFormula(trial.RndFormulationId);
            if (formula is null) return RndTrialErrors.State("Formula", "The trial's formula was not found.");
            if (formula.Status == RndFormulationStatus.Superseded)
                return RndTrialErrors.State("FormulaSuperseded", "This formula version has been replaced. Create a trial on the current version.");
            if (trial.IsStrict && formula.Status != RndFormulationStatus.Approved)
                return RndTrialErrors.State("FormulaApproval", "Pilot, exhibit, scale-up and validation trials need an approved formula.");
            var lines = formula.Items.Where(item => item.DeletedAt == null).OrderBy(item => item.Order).ToList();
            if (lines.Count == 0) return RndTrialErrors.State("FormulaEmpty", "The formula has no materials.");
            if (lines.FirstOrDefault(item => item.Material?.DeletedAt is not null) is { } removed)
                return RndTrialErrors.State("FormulaMaterial", $"{removed.Material.Name} was removed from the material list. Choose another material in a new formula version.");
            if (lines.FirstOrDefault(item => item.BaseQuantity <= 0 && item.Percentage is not > 0) is { } empty)
                return RndTrialErrors.State("FormulaQuantity", $"{empty.Material?.Name ?? "A material"} has no quantity in the formula.");

            if (await LockProcedure(work) is { } procedure) return procedure;

            var size = await context.RndTrialBatches.Where(item => item.Id == trial.Id)
                .Select(item => new { Unit = item.BatchSizeUoM.Symbol, One = (decimal?)item.RndProject.Product.BaseQuantity, OneUnit = item.RndProject.Product.BaseUoM.Symbol }).SingleAsync();
            var units = RndBatchQuantities.Units(trial.BatchSize, size.Unit, size.One ?? 0, size.OneUnit);
            foreach (var line in lines)
            {
                var needed = RndBatchQuantities.Needed(line.BaseQuantity, line.BaseUoM?.Symbol, line.Percentage, line.OveragePercent, trial.BatchSize, size.Unit, units);
                context.RndTrialFormulaLines.Add(new RndTrialFormulaLine
                {
                    Id = Guid.NewGuid(), RndTrialBatchId = trial.Id, Order = line.Order, MaterialId = line.MaterialId,
                    MaterialCode = line.Material?.Code, MaterialName = line.Material?.Name, MaterialType = line.MaterialType?.Name,
                    Grade = line.Grade, BaseQuantity = line.BaseQuantity, PrescribedQuantity = needed.Quantity, PrescribedUnit = needed.Unit,
                    Unit = line.BaseUoM?.Symbol, Percentage = line.Percentage, Function = line.Function,
                    OveragePercent = line.OveragePercent, OverageReason = line.OverageReason,
                });
            }
            formula.LockedAt ??= work.Now;
            (trial.FormulaVersion, trial.Status) = (formula.Version, RndTrialBatchStatus.InProgress);
            (trial.StartedAt, trial.StartedById) = (work.Now, userId);
            trial.ManufacturingDate ??= work.Now;
            work.Log(RndAction.Started, $"Started with formula version {formula.Version}.");
            return null;
        });

    public Task<Result<Guid>> AddStage(Guid trialId, AddRndTrialStageRequest request, Guid userId) =>
        RndTrialWork.Run<Guid>(context, trialId, userId, PermissionKeys.CanRecordRndTrialStage, work => Task.FromResult(Add(work, request)));

    private Result<Guid> Add(RndTrialWork work, AddRndTrialStageRequest request)
    {
        if (work.NotInProgress() is { } refused) return refused;
        if (string.IsNullOrWhiteSpace(request.Name)) return RndTrialErrors.Invalid("StageName", "The stage needs a name.");
        if (string.IsNullOrWhiteSpace(request.Reason)) return RndTrialErrors.Invalid("Reason", "Say why the stage is being added.");

        var stages = work.Stages;
        var planned = stages.Where(item => item.Status == RndTrialStageStatus.Planned).ToList();
        var before = request.BeforeStageId.HasValue ? planned.SingleOrDefault(item => item.Id == request.BeforeStageId) : null;
        if (request.BeforeStageId.HasValue && before is null)
            return RndTrialErrors.Invalid("Before", "Choose a stage that has not been started.");
        RndTrialStage repeats = null;
        if (request.RepeatsStageId.HasValue)
        {
            repeats = work.UnresolvedRejections().SingleOrDefault(item => item.Id == request.RepeatsStageId);
            if (repeats is null) return RndTrialErrors.Invalid("Repeats", "Choose a rejected stage that still has to be repeated.");
            if (stages.Any(item => item.RepeatsStageId == repeats.Id && item.Status != RndTrialStageStatus.Skipped))
                return RndTrialErrors.State("RepeatExists", "A repeat of this stage is already on the trial.");
            before = planned.FirstOrDefault();
        }

        var number = before?.Number ?? stages.Max(item => item.Number) + 1;
        foreach (var later in stages.Where(item => item.Number >= number)) later.Number++;
        var stage = NewStage(work, request, number);
        (stage.AddedReason, stage.RepeatsStageId) = (request.Reason.Trim(), repeats?.Id);
        stage.NeedsRelease |= repeats is not null;
        // A repeat is recorded against the same instructions and limits as the stage it repeats.
        stage.DefinitionJson = repeats?.DefinitionJson;
        context.RndTrialStages.Add(stage);
        work.Log(RndAction.StageAdded, repeats is null ? $"Added stage {number}, {stage.Name}." : $"Added stage {number}, {stage.Name}, to repeat stage {repeats.Number}.",
            stage.AddedReason, stage);
        return stage.Id;
    }

    public Task<Result> StartStage(Guid trialId, Guid stageId, Guid userId) =>
        Change(trialId, userId, PermissionKeys.CanRecordRndTrialStage, async work =>
        {
            if (work.NotInProgress() is { } refused) return refused;
            var stage = work.Stages.SingleOrDefault(item => item.Id == stageId);
            if (stage is null) return RndTrialErrors.StageNotFound;
            if (stage.Status != RndTrialStageStatus.Planned) return RndTrialErrors.State("StageStarted", "This stage has already been started or closed.");
            if (work.RunningStage is { } running) return RndTrialErrors.State("StageRunning", $"Finish stage {running.Number}, {running.Name}, first.");
            var rejected = work.UnresolvedRejections();
            if (rejected.Count > 0 && rejected.All(item => item.Id != stage.RepeatsStageId))
                return RndTrialErrors.State("Rejected",
                    $"QC rejected stage {rejected[0].Number}, {rejected[0].Name}. Repeat it, or end or abort the trial.");
            var next = work.Stages.First(item => item.Status == RndTrialStageStatus.Planned);
            if (next.Id != stage.Id) return RndTrialErrors.State("StageOrder", $"Stage {next.Number}, {next.Name}, comes next. Do it or skip it with a reason.");

            (stage.Status, stage.StartedAt, stage.StartedById) = (RndTrialStageStatus.Running, work.Now, userId);
            work.Log(RndAction.StageStarted, $"Started stage {stage.Number}, {stage.Name}.", stage: stage);
            await WatchWait(work, stage);
            return null;
        });

    public Task<Result> CompleteStage(Guid trialId, Guid stageId, CompleteRndTrialStageRequest request, Guid userId) =>
        Change(trialId, userId, PermissionKeys.CanRecordRndTrialStage, async work =>
        {
            if (work.NotInProgress() is { } refused) return refused;
            var stage = work.Stages.SingleOrDefault(item => item.Id == stageId);
            if (stage is null) return RndTrialErrors.StageNotFound;
            if (stage.Status != RndTrialStageStatus.Running) return RndTrialErrors.State("StageNotRunning", "Only the stage being worked on can be completed.");
            if (string.IsNullOrWhiteSpace(request.Notes)) return RndTrialErrors.Invalid("Notes", "Record what was done and seen.");
            var definition = RndStageRules.Definition(stage);
            if (RndStageRules.Outstanding(stage, definition, includeCheck: false) is { Count: > 0 } missing)
                return RndTrialErrors.State("Outstanding", $"Still to be recorded: {string.Join(", ", missing)}.");
            if (await AddCalculations(work, stage, definition) is { } problem) return problem;
            if (definition?.NeedsSecondCheck == true && !RndStageRules.IsChecked(stage))
                return RndTrialErrors.State("NeedsCheck", "A second person must check the stage record. A check given before the last change no longer counts.");
            if (stage.NeedsRelease && !work.Requests.Any(item => item.RndTrialStageId == stage.Id && item.HoldsTrial
                    && item.Status is RndTestRequestStatus.Released or RndTestRequestStatus.ReleasedForDevelopment))
                return RndTrialErrors.State("NeedsRelease", "This stage needs a sample released by QC. Raise a test request that holds the trial.");

            (stage.Status, stage.Notes) = (RndTrialStageStatus.Completed, request.Notes.Trim());
            (stage.FinishedAt, stage.FinishedById) = (work.Now, userId);
            work.Log(RndAction.StageCompleted, $"Completed stage {stage.Number}, {stage.Name}.", stage: stage);
            return null;
        });

    public Task<Result> SkipStage(Guid trialId, Guid stageId, RndTrialReasonRequest request, Guid userId) =>
        Change(trialId, userId, PermissionKeys.CanRecordRndTrialStage, work =>
        {
            if (work.NotInProgress() is { } refused) return refused;
            var stage = work.Stages.SingleOrDefault(item => item.Id == stageId);
            if (stage is null) return RndTrialErrors.StageNotFound;
            if (stage.Status != RndTrialStageStatus.Planned) return RndTrialErrors.State("StageStarted", "Only a stage that has not been started can be skipped.");
            if (string.IsNullOrWhiteSpace(request.Reason)) return RndTrialErrors.Invalid("Reason", "Say why the stage is being skipped.");
            return Skip(work, stage, request.Reason.Trim());
        });

    /// <summary>Skipping a QC gate leaves material untested, so the trial can no longer support a submission.</summary>
    private static Error Skip(RndTrialWork work, RndTrialStage stage, string reason)
    {
        if (stage.NeedsRelease && work.Trial.ScaleType == RndTrialBatchScaleType.ExhibitScale)
            return RndTrialErrors.State("ExhibitGate", $"Stage {stage.Number}, {stage.Name}, needs a QC release and cannot be skipped on an exhibit batch.");
        if (stage.NeedsRelease) work.LimitToDevelopment($"Stage {stage.Number}, {stage.Name}, was skipped without its QC release.");
        (stage.Status, stage.SkipReason) = (RndTrialStageStatus.Skipped, reason);
        (stage.FinishedAt, stage.FinishedById) = (work.Now, work.Actor.Id);
        work.Log(RndAction.StageSkipped, $"Skipped stage {stage.Number}, {stage.Name}.", reason, stage);
        return null;
    }

    public Task<Result> Hold(Guid trialId, RndTrialReasonRequest request, Guid userId) =>
        Change(trialId, userId, PermissionKeys.CanHoldRndTrial, work =>
        {
            if (work.Trial.Status is not (RndTrialBatchStatus.InProgress or RndTrialBatchStatus.WaitingForQc))
                return RndTrialErrors.State("Hold", "Only a running trial can be put on hold.");
            if (string.IsNullOrWhiteSpace(request.Reason)) return RndTrialErrors.Invalid("Reason", "Say why the trial is being held.");
            (work.Trial.Status, work.Trial.HoldReason) = (RndTrialBatchStatus.OnHold, request.Reason.Trim());
            work.Log(RndAction.Held, "Put the trial on hold.", work.Trial.HoldReason);
            return null;
        });

    public Task<Result> Resume(Guid trialId, Guid userId) =>
        Change(trialId, userId, PermissionKeys.CanHoldRndTrial, work =>
        {
            if (work.Trial.Status != RndTrialBatchStatus.OnHold) return RndTrialErrors.State("Resume", "The trial is not on hold.");
            (work.Trial.Status, work.Trial.HoldReason) = (RndTrialBatchStatus.InProgress, null);
            work.Settle();
            work.Log(RndAction.Resumed, "Resumed the trial.");
            return null;
        });

    private async Task<RndFormulation> LockFormula(Guid id)
    {
        if (context.Database.IsRelational())
            await context.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "RndFormulations" WHERE "Id" = {id} FOR UPDATE""");
        return await context.RndFormulations.IgnoreQueryFilters().AsSplitQuery()
            .Include(item => item.Items.Where(line => line.DeletedAt == null)).ThenInclude(item => item.Material)
            .Include(item => item.Items).ThenInclude(item => item.MaterialType)
            .Include(item => item.Items).ThenInclude(item => item.BaseUoM)
            .SingleOrDefaultAsync(item => item.Id == id && item.DeletedAt == null);
    }

    private static RndTrialStage NewStage(RndTrialWork work, RndTrialStageRequest request, int number) => new()
    {
        Id = Guid.NewGuid(), RndTrialBatchId = work.Trial.Id, Number = number, Name = request.Name.Trim(),
        Instructions = request.Instructions?.Trim(), NeedsRelease = request.NeedsRelease,
    };
}

internal static class RndText
{
    /// <summary>Keeps a generated event line within its column.</summary>
    internal static string Clip(this string text) => text.Length <= 2000 ? text : text[..1999] + "…";
}
