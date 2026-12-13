using APP.Utils;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Rnd;

/// <summary>Following a procedure: taking stages from it, recording what it asks for, and the second person's check.</summary>
public sealed partial class RndTrialService
{
    public Task<Result> ChooseProcedure(Guid trialId, ChooseRndTrialProcedureRequest request, Guid userId) =>
        Change(trialId, userId, PermissionKeys.CanEditRndTrialBatch, async work =>
        {
            if (work.Trial.Status != RndTrialBatchStatus.Planned)
                return RndTrialErrors.State("Plan", "The plan is fixed once the trial starts. Add a stage instead.");
            var procedure = await context.RndDocuments.AsNoTracking().SingleOrDefaultAsync(item => item.Id == request.ProcedureId && item.Kind == RndDocumentKind.Procedure);
            if (await ProcedureProblem(work, procedure) is { } wrong) return wrong;
            var stages = Definitions(procedure);
            if (stages.Count == 0) return RndTrialErrors.State("ProcedureEmpty", "The procedure has no stages yet.");

            context.RndTrialStages.RemoveRange(work.Stages);
            for (var index = 0; index < stages.Count; index++) context.RndTrialStages.Add(FromDefinition(work, stages[index], index + 1));
            work.Trial.ProcedureId = procedure.Id;
            work.Log(RndAction.ProcedureChosen, $"Took {stages.Count} stages from {procedure.Code} version {procedure.Version}.");
            return null;
        });

    private async Task<Error> ProcedureProblem(RndTrialWork work, RndDocument procedure)
    {
        var trial = work.Trial;
        if (procedure is null || procedure.DeletedAt is not null || procedure.RndProjectId != trial.RndProjectId)
            return RndTrialErrors.Invalid("Procedure", "Choose a procedure on this project.");
        if (procedure.RndFormulationId != trial.RndFormulationId)
            return RndTrialErrors.State("ProcedureFormula", "This procedure was written for another formula version. Choose one written for the trial's formula.");
        if (procedure.Status is RndDocumentStatus.Superseded or RndDocumentStatus.Withdrawn)
            return RndTrialErrors.State("ProcedureReplaced", "This procedure version is no longer in use. Choose the current version.");
        if (trial.IsStrict && procedure.Status != RndDocumentStatus.Approved)
            return RndTrialErrors.State("ProcedureApproval", "Pilot, exhibit, scale-up and validation trials need an approved procedure.");
        return trial.RndTechnologyTransferId is { } transferId
            && !await context.RndTechnologyTransfers.AnyAsync(item => item.Id == transferId && item.ProcedureId == procedure.Id)
            ? RndTrialErrors.State("ProcedureTransfer", "A transfer batch must follow the procedure being transferred.") : null;
    }

    private static List<RndProcedureStage> Definitions(RndDocument procedure) => RndJson.Read<RndDocumentContent>(procedure.ContentJson)?.Procedure?.Stages ?? [];

    private static RndTrialStage FromDefinition(RndTrialWork work, RndProcedureStage definition, int number) => new()
    {
        Id = Guid.NewGuid(), RndTrialBatchId = work.Trial.Id, Number = number, Name = definition.Name?.Trim() is { Length: > 0 } name ? name : $"Stage {number}",
        Instructions = definition.Instructions?.Trim(), NeedsRelease = definition.NeedsRelease, DefinitionJson = RndJson.Write(definition),
    };

    /// <summary>Checks the procedure once more at the start, then fixes it so that nobody can change what the trial followed.</summary>
    private async Task<Error> LockProcedure(RndTrialWork work)
    {
        var trial = work.Trial;
        if (trial.ProcedureId is not { } id)
            return trial.IsStrict ? RndTrialErrors.State("NoProcedure", "Pilot, exhibit, scale-up and validation trials need an approved procedure. Choose one first.") : null;
        if (context.Database.IsRelational()) await context.Database.ExecuteSqlInterpolatedAsync($"""SELECT 1 FROM "RndDocuments" WHERE "Id" = {id} FOR UPDATE""");
        var procedure = await context.RndDocuments.SingleOrDefaultAsync(item => item.Id == id);
        if (await ProcedureProblem(work, procedure) is { } wrong) return wrong;
        if (!Definitions(procedure).Select(RndJson.Write).SequenceEqual(work.Stages.Select(item => item.DefinitionJson)))
            return RndTrialErrors.State("ProcedureChanged", "The procedure changed after its stages were copied. Choose it again to take the new stages.");
        procedure.LockedAt ??= work.Now;
        return null;
    }

    /// <summary>The wait is counted from the last stage that was completed.</summary>
    private static async Task WatchWait(RndTrialWork work, RndTrialStage stage)
    {
        if (RndStageRules.Definition(stage)?.MaxWaitHours is not { } longest) return;
        var before = work.Stages.Where(item => item.Number < stage.Number && item.Status == RndTrialStageStatus.Completed).MaxBy(item => item.FinishedAt);
        if (before?.FinishedAt is not { } finished) return;
        var waited = (decimal)(work.Now - finished).TotalHours;
        if (waited > longest)
            await work.Deviate(RndDeviationSource.WaitExceeded,
                $"{stage.Name} started {waited:0.#} hours after {before.Name} finished. The longest wait allowed is {RndStageRules.Number(longest)} hours.", stage);
    }

    private static Error Running(RndTrialWork work, Guid stageId, out RndTrialStage stage)
    {
        stage = work.Stages.SingleOrDefault(item => item.Id == stageId);
        return work.NotInProgress() is { } refused ? refused
            : stage is null ? RndTrialErrors.StageNotFound
            : stage.Status != RndTrialStageStatus.Running ? RndTrialErrors.State("StageNotRunning", "Only the stage being worked on can be recorded.") : null;
    }

    public Task<Result<Guid>> RecordEntry(Guid trialId, Guid stageId, RecordRndStageEntryRequest request, Guid userId) =>
        RndTrialWork.Run<Guid>(context, trialId, userId, PermissionKeys.CanRecordRndTrialStage, async work =>
        {
            if (Running(work, stageId, out var stage) is { } refused) return refused;
            var definition = RndStageRules.Definition(stage);
            var key = string.IsNullOrWhiteSpace(request.Key) ? null : request.Key.Trim();
            var entry = new RndStageEntry
            {
                Id = Guid.NewGuid(), RndTrialStageId = stage.Id, Kind = request.Kind, Key = key, Value = request.Value, Text = request.Text?.Trim(),
                RecordedById = userId, RecordedByName = work.ActorName, RecordedAt = work.Now,
            };
            if (Fill(entry, request, definition) is { } wrong) return wrong;
            if (definition?.NeedsLineClearance == true && request.Kind is not (RndStageEntryKind.LineClearance or RndStageEntryKind.Note)
                && RndStageRules.Find(stage.Entries, RndStageEntryKind.LineClearance) is null)
                return RndTrialErrors.State("ClearanceFirst", "Record the line clearance first.");

            if (request.Kind != RndStageEntryKind.Note && RndStageRules.Find(stage.Entries, request.Kind, key) is { } earlier)
            {
                if (request.CorrectsId != earlier.Id) return RndTrialErrors.State("AlreadyRecorded", $"{entry.Name} is already recorded. Correct that entry instead.");
                if (string.IsNullOrWhiteSpace(request.CorrectionReason)) return RndTrialErrors.Invalid("CorrectionReason", "Say why the entry is being corrected.");
                (entry.CorrectsId, entry.CorrectionReason) = (earlier.Id, request.CorrectionReason.Trim());
            }
            else if (request.CorrectsId is not null) return RndTrialErrors.Invalid("Corrects", "The entry being corrected is no longer the latest one. Reload the trial.");

            Append(stage, entry);
            work.Log(entry.CorrectsId is null ? RndAction.StageEntryRecorded : RndAction.StageEntryCorrected,
                $"{(entry.CorrectsId is null ? "Recorded" : "Corrected")} {Describe(entry)} at {stage.Name}.", entry.CorrectionReason, stage);
            if (entry.WithinLimits == false) await work.Deviate(RndDeviationSource.LimitMissed, $"{stage.Name}: {Describe(entry)}. The limit is {Limit(entry, definition)}.", stage);
            return entry.Id;
        });

    private void Append(RndTrialStage stage, RndStageEntry entry)
    {
        entry.Number = stage.Entries.Select(item => item.Number).DefaultIfEmpty().Max() + 1;
        context.RndStageEntries.Add(entry);
        if (!stage.Entries.Contains(entry)) stage.Entries.Add(entry);
    }

    private static string Describe(RndStageEntry entry)
    {
        var value = entry.Value is { } number ? $"{RndStageRules.Number(number)} {entry.Unit}".Trim() : entry.Text;
        return string.IsNullOrEmpty(value) ? entry.Name : $"{entry.Name}: {value}";
    }

    private static string Limit(RndStageEntry entry, RndProcedureStage definition)
    {
        if (entry.Kind == RndStageEntryKind.Yield)
            return $"{RndStageRules.Limits(definition.Yield.LowerPercent, definition.Yield.UpperPercent, "%")} of {RndStageRules.Number(definition.Yield.Theoretical)} {definition.Yield.Unit}".Trim();
        if (definition.Parameters.SingleOrDefault(item => item.Key == entry.Key) is { } parameter) return RndStageRules.Limits(parameter.Lower, parameter.Upper, parameter.Unit);
        var calculation = definition.Calculations.Single(item => item.Key == entry.Key);
        return RndStageRules.Limits(calculation.Lower, calculation.Upper, calculation.Unit);
    }

    /// <summary>Checks one entry against the procedure and fills in its name, unit and whether it is inside its limit.</summary>
    private static Error Fill(RndStageEntry entry, RecordRndStageEntryRequest request, RndProcedureStage definition)
    {
        switch (request.Kind)
        {
            case RndStageEntryKind.LineClearance or RndStageEntryKind.Note:
                (entry.Key, entry.Value, entry.Name) = (null, null, request.Kind == RndStageEntryKind.Note ? "Note" : "Line clearance");
                return string.IsNullOrEmpty(entry.Text) ? RndTrialErrors.Invalid("Text", request.Kind == RndStageEntryKind.Note ? "Write the note." : "Say what was checked and cleared.") : null;

            case RndStageEntryKind.Equipment:
                var equipment = definition?.Equipment.SingleOrDefault(item => item.Key == entry.Key);
                if (equipment is null) return RndTrialErrors.Invalid("Key", "Choose equipment from the procedure.");
                if (string.IsNullOrEmpty(entry.Text)) return RndTrialErrors.Invalid("Text", "Enter the equipment number.");
                (entry.Name, entry.Value) = (equipment.Name, null);
                if (!equipment.NeedsCalibration) return null;
                if (request.ValidUntil is not { } until) return RndTrialErrors.Invalid("Calibration", $"Enter the date {equipment.Name}'s calibration ends.");
                entry.ValidUntil = DateTime.SpecifyKind(until, DateTimeKind.Utc);
                return until.Date < DateTime.UtcNow.Date ? RndTrialErrors.State("CalibrationExpired", $"{equipment.Name} is out of calibration, so it cannot be used.") : null;

            case RndStageEntryKind.Parameter:
                var parameter = definition?.Parameters.SingleOrDefault(item => item.Key == entry.Key);
                if (parameter is null) return RndTrialErrors.Invalid("Key", "Choose a parameter from the procedure.");
                (entry.Name, entry.Unit) = (parameter.Name, parameter.Unit);
                if (parameter.IsText)
                {
                    entry.Value = null;
                    return string.IsNullOrEmpty(entry.Text) ? RndTrialErrors.Invalid("Text", $"Describe {parameter.Name}.") : null;
                }
                if (entry.Value is not { } value) return RndTrialErrors.Invalid("Value", $"Enter {parameter.Name}.");
                entry.WithinLimits = RndStageRules.Within(value, parameter.Lower, parameter.Upper);
                return null;

            case RndStageEntryKind.Yield:
                entry.Key = null;
                if (entry.Value is not { } made || made < 0) return RndTrialErrors.Invalid("Value", "Enter the yield.");
                (entry.Name, entry.Unit) = ("Yield", definition?.Yield?.Unit);
                if (definition?.Yield is { Theoretical: > 0 } expected)
                    entry.WithinLimits = RndStageRules.Within(made / expected.Theoretical * 100, expected.LowerPercent, expected.UpperPercent);
                return null;

            default: return RndTrialErrors.Invalid("Kind", "This kind of entry is added by the system.");
        }
    }

    /// <summary>Adds the calculations that are new or whose values changed, so the record always shows the latest working.</summary>
    private async Task<Error> AddCalculations(RndTrialWork work, RndTrialStage stage, RndProcedureStage definition)
    {
        var (answers, problem) = RndStageRules.Calculate(stage, definition);
        if (problem is not null) return RndTrialErrors.State("Calculation", problem);
        foreach (var (calculation, value) in answers)
        {
            var earlier = RndStageRules.Find(stage.Entries, RndStageEntryKind.Calculation, calculation.Key);
            if (earlier?.Value == value) continue;
            var entry = new RndStageEntry
            {
                Id = Guid.NewGuid(), RndTrialStageId = stage.Id, Kind = RndStageEntryKind.Calculation, Key = calculation.Key, Name = calculation.Name, Value = value,
                Unit = calculation.Unit, Text = calculation.Expression, WithinLimits = RndStageRules.Within(value, calculation.Lower, calculation.Upper),
                CorrectsId = earlier?.Id, CorrectionReason = earlier is null ? null : "A value it uses was corrected.",
                RecordedById = work.Actor.Id, RecordedByName = "Calculated by the system", RecordedAt = work.Now,
            };
            Append(stage, entry);
            if (entry.WithinLimits == false)
                await work.Deviate(RndDeviationSource.LimitMissed, $"{stage.Name}: {Describe(entry)}. The limit is {Limit(entry, definition)}.", stage);
        }
        return null;
    }

    public async Task<Result> CheckStage(Guid trialId, Guid stageId, SignRndRequest request, Guid userId)
    {
        var proof = await signatures.VerifyAsync(userId, request.Password);
        if (proof.IsFailure) return proof;
        return await Change(trialId, userId, PermissionKeys.CanCheckRndTrialStage, async work =>
        {
            if (Running(work, stageId, out var stage) is { } refused) return refused;
            var definition = RndStageRules.Definition(stage);
            if (definition?.NeedsSecondCheck != true) return RndTrialErrors.State("NoCheck", "The procedure does not ask for a check at this stage.");
            if (RndStageRules.Outstanding(stage, definition, includeCheck: false) is { Count: > 0 } missing)
                return RndTrialErrors.State("Outstanding", $"Still to be recorded: {string.Join(", ", missing)}.");
            if (stage.StartedById == userId || stage.Entries.Any(item => item.RecordedById == userId && item.Kind is not (RndStageEntryKind.Check or RndStageEntryKind.Calculation)))
                return RndTrialErrors.State("CheckOwn", "You worked on this stage, so someone else must check it.");
            if (await AddCalculations(work, stage, definition) is { } problem) return problem;
            if (RndStageRules.IsChecked(stage)) return RndTrialErrors.State("Checked", "This stage has already been checked.");
            Append(stage, new RndStageEntry
            {
                Id = Guid.NewGuid(), RndTrialStageId = stage.Id, Kind = RndStageEntryKind.Check, Name = "Second check", Text = request.Comment?.Trim(),
                RecordedById = userId, RecordedByName = work.ActorName, RecordedAt = work.Now,
            });
            work.Sign(RndSignatureMeaning.StageChecked, new { Stage = stage.Number, stage.Name, Comment = request.Comment?.Trim(), Entries = Entries(stage) });
            work.Log(RndAction.StageChecked, $"Checked stage {stage.Number}, {stage.Name}.", request.Comment?.Trim(), stage);
            return null;
        });
    }

    /// <summary>The entries as they are signed, corrections included.</summary>
    private static List<object> Entries(RndTrialStage stage) => stage.Entries.OrderBy(item => item.Number).Select(item => (object)new
    {
        item.Number, item.Kind, item.Key, item.Name, item.Value, item.Unit, item.Text, item.ValidUntil, item.WithinLimits, item.CorrectsId, item.CorrectionReason,
        item.RecordedByName, item.RecordedAt,
    }).ToList();
}
