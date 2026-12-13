using APP.Repository;
using APP.Services.Rnd;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using SHARED;
using Xunit;
using static APP.Tests.Rnd.RndTrialDatabase;

namespace APP.Tests.Rnd;

/// <summary>What is recorded while a trial runs: stage entries, checks, weighings, stock and deviations.</summary>
[Collection(RndTrialDatabase.Shared)]
public class RndTrialRecordTests(RndTrialDatabase lab)
{
    private const RndTrialBatchScaleType Lab = RndTrialBatchScaleType.LabScale;
    private const RndTrialBatchScaleType Pilot = RndTrialBatchScaleType.PilotScale;

    private static RndProcedureStage Full(string name) => new()
    {
        Name = name, Instructions = "Follow the sheet.", NeedsLineClearance = true, NeedsSecondCheck = true, MaxWaitHours = 24,
        Equipment = [new RndStageEquipment { Key = "oven", Name = "Oven", NeedsCalibration = true }],
        Parameters =
        [
            new RndStageParameter { Key = "time", Name = "Drying time", Unit = "min", Lower = 10, Target = 12, Upper = 15, IsCritical = true },
            new RndStageParameter { Key = "look", Name = "Appearance", IsText = true },
        ],
        Yield = new RndStageYield { Theoretical = 10, Unit = "kg", LowerPercent = 95, UpperPercent = 101 },
        Calculations = [new RndStageCalculation { Key = "rate", Name = "Output rate", Expression = "yield / time", Unit = "kg/min" }],
    };

    private Task<Result<Guid>> Record(Guid trial, Guid stage, RndStageEntryKind kind, string key = null!, decimal? value = null, string text = null!,
        DateTime? until = null, Guid? corrects = null, string reason = null!, Guid? by = null) => lab.Trial(service => service.RecordEntry(trial, stage,
        new RecordRndStageEntryRequest { Kind = kind, Key = key, Value = value, Text = text, ValidUntil = until, CorrectsId = corrects, CorrectionReason = reason }, by ?? lab.Scientist));

    private Task<Result> Check(Guid trial, Guid stage, Guid by) => lab.Trial(service => service.CheckStage(trial, stage, new SignRndRequest { Password = "right" }, by));

    private async Task<(Guid Trial, Guid Stage)> Following(RndTrialBatchScaleType scale, params RndProcedureStage[] stages)
    {
        var formula = await lab.Formula();
        var procedure = await lab.Procedure(formula, stages);
        var trial = await lab.Planned(formula, scale, "Placeholder");
        Ok(await lab.Trial(service => service.ChooseProcedure(trial, new ChooseRndTrialProcedureRequest { ProcedureId = procedure }, lab.Scientist)));
        Ok(await lab.Trial(service => service.Start(trial, lab.Scientist)));
        return (trial, await lab.Begin(trial, stages[0].Name));
    }

    [RndDatabaseFact]
    public async Task A_stage_is_complete_only_when_everything_its_procedure_asks_for_is_recorded_and_checked()
    {
        var (trial, stage) = await Following(Lab, Full("Drying"));
        var nextYear = DateTime.UtcNow.AddYears(1);
        Refused("RndTrial.ClearanceFirst", await Record(trial, stage, RndStageEntryKind.Parameter, "time", 12));
        Ok(await Record(trial, stage, RndStageEntryKind.LineClearance, text: "Previous product removed."));
        Refused("RndTrial.Calibration", await Record(trial, stage, RndStageEntryKind.Equipment, "oven", text: "OV-1"));
        Refused("RndTrial.CalibrationExpired", await Record(trial, stage, RndStageEntryKind.Equipment, "oven", text: "OV-1", until: DateTime.UtcNow.AddDays(-2)));
        Ok(await Record(trial, stage, RndStageEntryKind.Equipment, "oven", text: "OV-1", until: nextYear));
        Refused("RndTrial.Key", await Record(trial, stage, RndStageEntryKind.Parameter, "speed", 12));
        Refused("RndTrial.Outstanding", await lab.Complete(trial, stage));
        Refused("RndTrial.Kind", await Record(trial, stage, RndStageEntryKind.Check, text: "Looks fine"));
        Ok(await Record(trial, stage, RndStageEntryKind.Parameter, "time", 12));
        Ok(await Record(trial, stage, RndStageEntryKind.Parameter, "look", text: "White powder"));
        Ok(await Record(trial, stage, RndStageEntryKind.Yield, value: 9.6m));
        Refused("RndTrial.NeedsCheck", await lab.Complete(trial, stage));
        Refused("RndTrial.CheckOwn", await Check(trial, stage, lab.Scientist));
        Ok(await Check(trial, stage, lab.Reviewer));

        // A change after the check makes the check worthless.
        var entries = (await lab.Record(trial)).Stages[0].Entries;
        var time = entries.Single(item => item.Key == "time");
        Refused("RndTrial.AlreadyRecorded", await Record(trial, stage, RndStageEntryKind.Parameter, "time", 14));
        Refused("RndTrial.CorrectionReason", await Record(trial, stage, RndStageEntryKind.Parameter, "time", 14, corrects: time.Id));
        Ok(await Record(trial, stage, RndStageEntryKind.Parameter, "time", 12.5m, corrects: time.Id, reason: "Misread the timer."));
        Refused("RndTrial.NeedsCheck", await lab.Complete(trial, stage));
        Ok(await Check(trial, stage, lab.Reviewer));
        Ok(await lab.Complete(trial, stage));

        var record = await lab.Record(trial);
        entries = record.Stages[0].Entries;
        Assert.Equal([12m, 12.5m], entries.Where(item => item.Key == "time").Select(item => item.Value!.Value));
        Assert.Equal([0.8m, 0.768m], entries.Where(item => item.Kind == RndStageEntryKind.Calculation).Select(item => item.Value!.Value));
        Assert.Equal(2, record.Signatures.Count(item => item.Meaning == RndSignatureMeaning.StageChecked));
        Assert.Empty(record.Deviations);
    }

    [RndDatabaseFact]
    public async Task A_missed_limit_or_a_long_wait_raises_a_deviation_that_must_be_closed_before_the_review()
    {
        var (trial, stage) = await Following(Lab, new RndProcedureStage { Name = "Blending", Instructions = "Blend." }, Full("Drying"));
        Ok(await lab.Complete(trial, stage));
        await lab.Sql($"UPDATE \"RndTrialStages\" SET \"FinishedAt\" = now() - interval '30 hours' WHERE \"Id\" = '{stage}'");
        var drying = await lab.Begin(trial, "Drying");
        Ok(await Record(trial, drying, RndStageEntryKind.LineClearance, text: "Clear."));
        Ok(await Record(trial, drying, RndStageEntryKind.Equipment, "oven", text: "OV-1", until: DateTime.UtcNow.AddYears(1)));
        Ok(await Record(trial, drying, RndStageEntryKind.Parameter, "time", 15.0001m));
        Ok(await Record(trial, drying, RndStageEntryKind.Parameter, "look", text: "White"));
        Ok(await Record(trial, drying, RndStageEntryKind.Yield, value: 9.4m));
        Ok(await Check(trial, drying, lab.Reviewer));
        Ok(await lab.Complete(trial, drying));
        Ok(await lab.End(trial));
        var deviations = (await lab.Record(trial)).Deviations;
        Assert.Equal([RndDeviationSource.WaitExceeded, RndDeviationSource.LimitMissed, RndDeviationSource.LimitMissed], deviations.Select(item => item.Source));
        Refused("RndTrial.DeviationOpen", await Review(trial));

        var assess = new AssessRndDeviationRequest { Severity = RndDeviationSeverity.Major, RootCause = "Timer", Impact = "None on assay", CorrectiveAction = "Replace the timer", LimitsToDevelopment = true };
        foreach (var item in deviations)
        {
            Refused("Rnd.NotAssessed", await Close(item.Id, lab.Reviewer));
            Ok(await lab.Deviations(service => service.Assess(item.Id, assess, lab.Scientist)));
            Refused("Rnd.CloseOwn", await Close(item.Id, lab.Scientist));
            Ok(await Close(item.Id, lab.Reviewer));
        }
        Assert.True((await lab.Record(trial)).DevelopmentUseOnly);
        Ok(await Review(trial));
        Refused("Rnd.Reviewed", await lab.Deviations(service => service.RaiseDeviation(new RaiseRndDeviationRequest
            { RndProjectId = lab.Project, RndTrialBatchId = trial, Description = "Too late" }, lab.Scientist)));
    }

    private Task<Result> Review(Guid trial) => lab.Trial(service => service.ReviewRecord(trial, new ReviewRndTrialRecordRequest { Password = "right" }, lab.Reviewer));
    private Task<Result> Close(Guid deviation, Guid by) =>
        lab.Deviations(service => service.Close(deviation, new CloseRndDeviationRequest { ClosureNote = "Action is done.", Password = "right" }, by));

    [RndDatabaseFact]
    public async Task Pilot_scale_and_above_needs_an_approved_procedure_written_for_its_formula()
    {
        var formula = await lab.Formula();
        var trial = await lab.Planned(formula, Pilot, "Blending");
        Refused("RndTrial.PlanStrict", await lab.Trial(service => service.Plan(trial, new PlanRndTrialRequest { Stages = [new RndTrialStageRequest { Name = "x" }] }, lab.Scientist)));
        var other = await lab.Procedure(await lab.Formula(), Stage("Blending"));
        Refused("RndTrial.ProcedureFormula", await lab.Trial(service => service.ChooseProcedure(trial, new ChooseRndTrialProcedureRequest { ProcedureId = other }, lab.Scientist)));
        var draft = await lab.Procedure(formula, Stage("Blending"));
        await lab.Sql($"UPDATE \"RndDocuments\" SET \"Status\" = {(int)RndDocumentStatus.Draft} WHERE \"Id\" = '{draft}'");
        Refused("RndTrial.ProcedureApproval", await lab.Trial(service => service.ChooseProcedure(trial, new ChooseRndTrialProcedureRequest { ProcedureId = draft }, lab.Scientist)));
        Ok(await lab.Trial(service => service.Start(trial, lab.Scientist)));
        Ok(await lab.Complete(trial, await lab.Begin(trial, "Blending")));
        Refused("RndTrial.MaterialWeight", await lab.End(trial));
        await lab.UseMaterial(trial);
        Ok(await lab.End(trial));
    }

    private async Task<(decimal Shelf, decimal Consumed, decimal Cards, decimal Events)> Stock()
    {
        await using var db = lab.Open();
        var shelf = await db.ShelfMaterialBatches.Where(item => item.Id == lab.Shelf).Select(item => item.Quantity).SingleAsync();
        var consumed = await db.MaterialBatches.Where(item => item.Id == lab.Lot).Select(item => item.ConsumedQuantity).SingleAsync();
        var cards = await db.BinCardInformation.Where(item => item.MaterialBatchId == lab.Lot).SumAsync(item => item.QuantityReceived - item.QuantityIssued);
        var events = await db.MaterialBatchEvents.Where(item => item.BatchId == lab.Lot && item.Type == EventType.Consumed).SumAsync(item => item.Quantity);
        return (shelf, consumed, cards, events);
    }

    [RndDatabaseFact]
    public async Task Stock_moves_once_at_issue_and_back_at_return_and_every_total_agrees()
    {
        var trial = await lab.Started(Lab, "Blending");
        var before = await Stock();
        Ok(await lab.Ask(trial, 10));
        Assert.Equal(before, await Stock());
        var (requisition, lot) = (await lab.Waiting(trial)) is var waiting ? (waiting.RequisitionId, waiting.Id) : default;
        Refused("RndTrial.MaterialRequested", await AfterWork(trial));
        Refused("RndTrial.Permission", await lab.Issue(requisition, lab.PackagingStore));
        var twice = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => lab.Issue(requisition, lab.Store)));
        Assert.Single(twice, item => item.IsSuccess);
        var issued = await Stock();
        Assert.Equal((before.Shelf - 10, before.Consumed + 10, before.Cards - 10, before.Events + 10), issued);

        var weight = await lab.Weigh(lot, 6);
        Ok(weight);
        Refused("RndTrial.TooMuch", await lab.Weigh(lot, 4.0001m));
        Refused("RndTrial.CheckOwn", await lab.CheckWeight(lot, weight.Value, lab.Scientist));
        var corrected = await lab.Weigh(lot, 5.5m, weight.Value, "Read the wrong line.");
        Ok(corrected);
        Refused("RndTrial.WeightReplaced", await lab.CheckWeight(lot, weight.Value));
        Ok(await lab.CheckWeight(lot, corrected.Value));
        Refused("RndTrial.MaterialOpen", await lab.End(trial, end => end.RemainingStagesReason = "Done"));
        Refused("RndTrial.TooMuch", await lab.Reconcile(lot, returned: 5));
        Refused("RndTrial.Note", await lab.Reconcile(lot, returned: 4));
        Ok(await lab.Reconcile(lot, returned: 4, note: "Dust on the scoop."));
        Refused("RndTrial.LotStatus", await lab.Reconcile(lot, returned: 1));
        Assert.Equal((before.Shelf - 6, before.Consumed + 6, before.Cards - 6, before.Events + 6), await Stock());

        var record = await lab.Record(trial);
        Assert.Equal(0.5m, record.Materials.Single().Variance);
        Assert.Equal(RndDeviationSource.MaterialVariance, Assert.Single(record.Deviations).Source);
    }

    private async Task<Result> AfterWork(Guid trial)
    {
        Ok(await lab.Complete(trial, await lab.Begin(trial, "Blending")));
        return await lab.End(trial);
    }

    [RndDatabaseFact]
    public async Task Test_requests_can_be_listed_for_one_project()
    {
        var trial = await lab.Started(Lab, "Blending");
        var request = await lab.Request(trial, await lab.Begin(trial, "Blending"));
        async Task<IEnumerable<Guid>> Found(Guid? project) => (await lab.Test(service => service.GetTestRequests(1, 100, null, null, false, project))).Value.Data.Select(item => item.Id);
        Assert.Contains(request, await Found(lab.Project));
        Assert.Contains(request, await Found(null));
        Assert.Empty(await Found(Guid.NewGuid()));
    }

    [RndDatabaseFact]
    public async Task The_record_still_reads_in_full_after_its_people_and_material_are_removed()
    {
        var trial = await lab.Started(Lab, "Blending*");
        var request = await lab.Request(trial, await lab.Begin(trial, "Blending"));
        await lab.Tested(request, 100);
        Ok(await lab.Decide(request, RndTestDecision.Release));
        try
        {
            await lab.Sql($"UPDATE \"Materials\" SET \"DeletedAt\" = now() WHERE \"Id\" = '{lab.Material}'");
            await lab.Sql($"UPDATE users SET \"DeletedAt\" = now() WHERE \"Id\" IN ('{lab.Analyst}', '{lab.QcHead}')");
            var record = await lab.Record(trial);
            Assert.Equal("Lactose", Assert.Single(record.Formula).MaterialName);
            var test = (await lab.Test(service => service.GetTestRequest(request))).Value;
            Assert.Equal("Esi Test", Assert.Single(record.Signatures).SignerName);
            Assert.Equal(100m, test.Tests.Single().Results.Single().Value);
        }
        finally
        {
            await lab.Sql($"UPDATE \"Materials\" SET \"DeletedAt\" = NULL WHERE \"Id\" = '{lab.Material}'");
            await lab.Sql($"UPDATE users SET \"DeletedAt\" = NULL WHERE \"Id\" IN ('{lab.Analyst}', '{lab.QcHead}')");
        }
    }
}
