using System.Security.Cryptography;
using System.Text;
using APP.Repository;
using APP.Utils;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.RndFormulations;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;
using static APP.Tests.Rnd.RndTrialDatabase;

namespace APP.Tests.Rnd;

/// <summary>
/// The R&amp;D trial loop on a real database: send a sample, wait for QC, continue when released, repeat, end the trial.
/// </summary>
[Collection(RndTrialDatabase.Shared)]
public class RndTrialLoopTests(RndTrialDatabase lab)
{
    private const RndTrialBatchScaleType Lab = RndTrialBatchScaleType.LabScale;
    private const RndTrialBatchScaleType Pilot = RndTrialBatchScaleType.PilotScale;
    private const RndTrialBatchScaleType Exhibit = RndTrialBatchScaleType.ExhibitScale;

    [RndDatabaseFact]
    public async Task A_trial_waits_for_each_release_and_ends_only_when_rnd_signs()
    {
        var trial = await lab.Started(Pilot, "Blending*", "Compression*");
        foreach (var name in new[] { "Blending", "Compression" })
        {
            var stage = await lab.Begin(trial, name);
            Refused("RndTrial.NeedsRelease", await lab.Complete(trial, stage));
            var request = await lab.Request(trial, stage);
            Assert.Equal(RndTrialBatchStatus.WaitingForQc, (await lab.Record(trial)).Status);
            Refused("RndTrial.WaitingForQc", await lab.Complete(trial, stage));
            Refused("RndTrial.OpenTest", await lab.End(trial));
            await lab.Tested(request, 99);
            Ok(await lab.Decide(request, RndTestDecision.Release));
            Assert.Equal(RndTrialBatchStatus.InProgress, (await lab.Record(trial)).Status);
            Ok(await lab.Complete(trial, stage));
        }

        Ok(await lab.End(trial, end => end.Outcome = RndTrialOutcome.MetObjective));
        var record = await lab.Record(trial);
        Assert.Equal(RndTrialBatchStatus.Ended, record.Status);
        Assert.Equal(95m, record.YieldPercent);
        Assert.False(record.DevelopmentUseOnly);
        Assert.Equal(2, record.TestRequests.Count);
        Assert.Equal([RndSignatureMeaning.WeighingChecked, RndSignatureMeaning.TestReleased, RndSignatureMeaning.TestReleased, RndSignatureMeaning.TrialEnded], record.Signatures.Select(item => item.Meaning));
        Assert.All(record.Events, item => Assert.False(string.IsNullOrWhiteSpace(item.ActorName)));
        Refused("RndTrial.Closed", await lab.Trial(service => service.AddStage(trial, new AddRndTrialStageRequest { Name = "More", Reason = "Late idea" }, lab.Scientist)));
    }

    [RndDatabaseFact]
    public async Task A_rejected_stage_must_be_repeated_and_released_before_work_continues()
    {
        var trial = await lab.Started(Pilot, "Blending*", "Compression");
        var blending = await lab.Begin(trial, "Blending");
        var request = await lab.Request(trial, blending);
        await lab.Tested(request, 80);
        Refused("RndTest.Failed", await lab.Decide(request, RndTestDecision.Release));
        Refused("RndTest.Note", await lab.Decide(request, RndTestDecision.Reject));
        Ok(await lab.Decide(request, RndTestDecision.Reject, "Assay is low."));

        var record = await lab.Record(trial);
        Assert.Equal(RndTrialStageStatus.Rejected, record.Stages[0].Status);
        Refused("RndTrial.Rejected", await lab.Trial(service => service.StartStage(trial, record.Stages[1].Id, lab.Scientist)));
        Refused("RndTrial.OutcomeRejected", await lab.End(trial, end =>
            (end.Outcome, end.RemainingStagesReason) = (RndTrialOutcome.MetObjective, "Stopped after the rejection.")));

        var repeat = new AddRndTrialStageRequest { Name = "Blending again", Reason = "Longer mixing", RepeatsStageId = blending };
        Ok(await lab.Trial(service => service.AddStage(trial, repeat, lab.Scientist)));
        Refused("RndTrial.RepeatExists", await lab.Trial(service => service.AddStage(trial, repeat, lab.Scientist)));
        record = await lab.Record(trial);
        Assert.Equal(["Blending", "Blending again", "Compression"], record.Stages.Select(item => item.Name));
        Assert.Equal([1, 2, 3], record.Stages.Select(item => item.Number));
        Assert.True(record.Stages[1].NeedsRelease);

        var again = await lab.Begin(trial, "Blending again");
        var second = await lab.Request(trial, again);
        await lab.Tested(second, 100);
        Ok(await lab.Decide(second, RndTestDecision.Release));
        Ok(await lab.Complete(trial, again));
        Ok(await lab.Complete(trial, await lab.Begin(trial, "Compression")));
        Ok(await lab.End(trial, end => end.Outcome = RndTrialOutcome.MetObjective));
    }

    [RndDatabaseFact]
    public async Task A_missed_limit_can_be_released_for_development_only_and_never_on_an_exhibit_batch()
    {
        var trial = await lab.Started(Lab, "Blending*");
        var stage = await lab.Begin(trial, "Blending");
        var request = await lab.Request(trial, stage);
        await lab.Tested(request, 94.9999m);
        Ok(await lab.Decide(request, RndTestDecision.ReleaseForDevelopment, "Needed to learn compression behaviour."));
        Ok(await lab.Complete(trial, stage));
        Assert.True((await lab.Record(trial)).DevelopmentUseOnly);
        Refused("RndTrial.ProductStability", await lab.End(trial, end => end.ProductDisposition = RndProductDisposition.SentToStability));

        var exhibit = await lab.Started(Exhibit, "Blending*", "Coating*");
        var exhibitStage = await lab.Begin(exhibit, "Blending");
        var exhibitRequest = await lab.Request(exhibit, exhibitStage);
        await lab.Tested(exhibitRequest, 90);
        Refused("RndTest.Exhibit", await lab.Decide(exhibitRequest, RndTestDecision.ReleaseForDevelopment, "Please"));
        var coating = (await lab.Record(exhibit)).Stages[1].Id;
        Ok(await lab.Decide(exhibitRequest, RndTestDecision.Reject, "Low"));
        Refused("RndTrial.ExhibitGate", await lab.Trial(service => service.SkipStage(exhibit, coating, new RndTrialReasonRequest { Reason = "No time" }, lab.Scientist)));
    }

    [RndDatabaseFact]
    public async Task Results_for_information_do_not_hold_the_trial_but_must_be_decided_before_it_ends()
    {
        var trial = await lab.Started(Lab, "Blending", "Compression");
        var stage = await lab.Begin(trial, "Blending");
        var request = await lab.Request(trial, stage, holds: false);
        Assert.Equal(RndTrialBatchStatus.InProgress, (await lab.Record(trial)).Status);
        Ok(await lab.Complete(trial, stage));
        Refused("RndTrial.OpenTest", await lab.End(trial, end => end.RemainingStagesReason = "Enough learned."));
        await lab.Tested(request, 10);
        Ok(await lab.Decide(request, RndTestDecision.Reject, "Far below the limit."));
        var record = await lab.Record(trial);
        Assert.Equal(RndTrialStageStatus.Completed, record.Stages[0].Status);
        Assert.True(record.DevelopmentUseOnly);
        Refused("RndTrial.Remaining", await lab.End(trial));
        Ok(await lab.End(trial, end => end.RemainingStagesReason = "Enough learned."));
        Assert.Equal(RndTrialStageStatus.Skipped, (await lab.Record(trial)).Stages[1].Status);
    }

    [RndDatabaseFact]
    public async Task The_person_who_asked_or_tested_cannot_decide()
    {
        var trial = await lab.Started(Lab, "Blending*");
        var request = await lab.Request(trial, await lab.Begin(trial, "Blending"));
        Refused("RndTest.Decide", await lab.Decide(request, RndTestDecision.Release));
        await lab.Tested(request, 100);
        Refused("RndTest.DecideTested", await lab.Decide(request, RndTestDecision.Release, by: lab.Analyst));
        Refused("RndTrial.Permission", await lab.Decide(request, RndTestDecision.Release, by: lab.Scientist));
        Refused("Test.Password", await lab.Decide(request, RndTestDecision.Release, password: "wrong"));
        Assert.Empty((await lab.Record(trial)).Signatures);
        Ok(await lab.Decide(request, RndTestDecision.Release));
        Refused("RndTest.Decide", await lab.Decide(request, RndTestDecision.Reject, "Changed my mind"));
    }

    [RndDatabaseFact]
    public async Task A_correction_keeps_the_first_result_and_needs_a_reason()
    {
        var trial = await lab.Started(Lab, "Blending*");
        var request = await lab.Request(trial, await lab.Begin(trial, "Blending"));
        await lab.Tested(request, 80);
        Refused("RndTest.Results", await lab.Enter(request, 99));
        Ok(await lab.Test(service => service.SendBack(request, new RndTrialReasonRequest { Reason = "Check the dilution." }, lab.QcHead)));
        var first = (await lab.Test(service => service.GetTestRequest(request))).Value.Tests.Single().Results.Single();
        Assert.False(first.Passed);
        Refused("RndTest.ResultExists", await lab.Enter(request, 99));
        Refused("RndTest.CorrectionReason", await lab.Enter(request, 99, first.Id));
        Ok(await lab.Enter(request, 99, first.Id, "Dilution factor was entered wrongly."));
        Ok(await lab.Test(service => service.SubmitResults(request, lab.Analyst)));
        Refused("RndTest.NoteCorrected", await lab.Decide(request, RndTestDecision.Release));
        Ok(await lab.Decide(request, RndTestDecision.Release, "Raw data checked."));
        var entries = (await lab.Test(service => service.GetTestRequest(request))).Value.Tests.Single().Results;
        Assert.Equal([80m, 99m], entries.Select(item => item.Value!.Value));
        Assert.Equal([false, true], entries.Select(item => item.Passed!.Value));
    }

    [RndDatabaseFact]
    public async Task Every_change_checks_the_current_permission()
    {
        var trial = await lab.Planned(await lab.Formula(), Lab, "Blending");
        Refused("RndTrial.Permission", await lab.Trial(service => service.Start(trial, lab.Outsider)));
        Assert.Equal(RndTrialBatchStatus.Planned, (await lab.Record(trial)).Status);
        Ok(await lab.Trial(service => service.Start(trial, lab.Scientist)));
        var stage = (await lab.Record(trial)).Stages.Single().Id;
        Refused("RndTrial.Permission", await lab.Trial(service => service.StartStage(trial, stage, lab.Outsider)));
        Refused("RndTrial.Permission", await lab.Trial(service => service.Hold(trial, new RndTrialReasonRequest { Reason = "x" }, lab.Outsider)));
        Refused("RndTrial.Permission", await lab.End(trial, by: lab.Outsider));
        Refused("RndTrial.Permission", await lab.Trial(service => service.Abort(trial, new AbortRndTrialRequest { Reason = "x", Password = "right" }, lab.Outsider)));
        Refused("RndTrial.Permission", await lab.Test(service => service.Create(trial, new CreateRndTestRequest { RndTrialStageId = stage, Purpose = "x" }, lab.Outsider)));
    }

    [RndDatabaseFact]
    public async Task Starting_fixes_the_formula_and_locks_the_version_used()
    {
        var draft = await lab.Formula(RndFormulationStatus.Draft);
        var pilot = await lab.Planned(draft, Pilot, "Blending");
        Refused("RndTrial.FormulaApproval", await lab.Trial(service => service.Start(pilot, lab.Scientist)));
        var trial = await lab.Planned(draft, Lab, "Blending");
        Ok(await lab.Trial(service => service.Start(trial, lab.Scientist)));
        Refused("RndTrial.Started", await lab.Trial(service => service.Start(trial, lab.Scientist)));
        Refused("RndTrial.Plan", await lab.Trial(service => service.Plan(trial, new PlanRndTrialRequest { Stages = [new RndTrialStageRequest { Name = "x" }] }, lab.Scientist)));

        await using var db = lab.Open();
        var formulas = new RndFormulationRepository(db, null!);
        var edit = new CreateRndFormulationRequest { Items = [new CreateRndFormulationItemRequest { MaterialId = lab.Material, BaseQuantity = 99, Order = 1 }] };
        Refused("RndFormulation.Locked", await formulas.UpdateFormulation(draft, edit, lab.Scientist));
        var line = (await lab.Record(trial)).Formula.Single();
        Assert.Equal(("Lactose", 10m, "kg"), (line.MaterialName, line.BaseQuantity, line.Unit));
    }

    [RndDatabaseFact]
    public async Task A_new_formula_version_retires_the_old_one_only_when_approved()
    {
        var current = await lab.Formula();
        await using var db = lab.Open();
        var formulas = new RndFormulationRepository(db, null!);
        var change = new CreateRndFormulationRequest { Items = [new CreateRndFormulationItemRequest { MaterialId = lab.Material, BaseQuantity = 12, Order = 1 }] };
        Refused("RndFormulation.ChangeReason", await formulas.CreateNewVersion(current, change, lab.Scientist));
        change.ChangeReason = "Improve flow";
        var created = await formulas.CreateNewVersion(current, change, lab.Scientist);
        Ok(created);
        Assert.Equal(RndFormulationStatus.Approved, (await db.RndFormulations.SingleAsync(item => item.Id == current)).Status);

        Ok(await formulas.UpdateFormulation(created.Value, new CreateRndFormulationRequest
            { Items = [new CreateRndFormulationItemRequest { MaterialId = lab.Material, BaseQuantity = 13, Order = 1 }] }, lab.Scientist));
        await using var fresh = lab.Open();
        var next = await fresh.RndFormulations.Include(item => item.Items).SingleAsync(item => item.Id == created.Value);
        Assert.Equal(13m, Assert.Single(next.Items).BaseQuantity);

        await RndFormulationApproval.Apply(fresh, next);
        await fresh.SaveChangesAsync();
        Assert.Equal(RndFormulationStatus.Superseded, (await fresh.RndFormulations.SingleAsync(item => item.Id == current)).Status);
    }

    [RndDatabaseFact]
    public async Task Aborting_closes_open_work_and_another_person_reviews_the_record()
    {
        var trial = await lab.Started(Lab, "Blending*", "Compression");
        var request = await lab.Request(trial, await lab.Begin(trial, "Blending"));
        Ok(await lab.Trial(service => service.Hold(trial, new RndTrialReasonRequest { Reason = "Power cut" }, lab.Scientist)));
        var abort = new AbortRndTrialRequest { Reason = "Equipment failed", Password = "right" };
        Refused("RndTrial.Product", await lab.Trial(service => service.Abort(trial, abort, lab.Scientist)));
        abort.ProductDisposition = RndProductDisposition.Destroyed;
        Ok(await lab.Trial(service => service.Abort(trial, abort, lab.Scientist)));

        var record = await lab.Record(trial);
        Assert.Equal(RndTrialBatchStatus.Aborted, record.Status);
        Assert.All(record.Stages, item => Assert.Equal(RndTrialStageStatus.Stopped, item.Status));
        Assert.Equal(RndTestRequestStatus.Cancelled, record.TestRequests.Single().Status);
        Refused("RndTrial.Closed", await lab.Test(service => service.CollectSample(request,
            new CollectRndTestSampleRequest { SampleQuantity = 1, SampleUoMId = lab.Unit, ContainersSampled = 1 }, lab.Scientist)));

        var review = new ReviewRndTrialRecordRequest { Password = "right" };
        Refused("RndTrial.ReviewSelf", await lab.Trial(service => service.ReviewRecord(trial, review, lab.Scientist)));
        Ok(await lab.Trial(service => service.ReviewRecord(trial, review, lab.Reviewer)));
        Refused("RndTrial.Reviewed", await lab.Trial(service => service.ReviewRecord(trial, review, lab.Reviewer)));
    }

    [RndDatabaseFact]
    public async Task Resuming_goes_back_to_waiting_when_a_sample_is_still_undecided()
    {
        var trial = await lab.Started(Lab, "Blending*");
        var request = await lab.Request(trial, await lab.Begin(trial, "Blending"));
        Ok(await lab.Trial(service => service.Hold(trial, new RndTrialReasonRequest { Reason = "Weekend" }, lab.Scientist)));
        Refused("RndTrial.OnHold", await lab.Complete(trial, (await lab.Record(trial)).Stages[0].Id));
        Ok(await lab.Trial(service => service.Resume(trial, lab.Scientist)));
        Assert.Equal(RndTrialBatchStatus.WaitingForQc, (await lab.Record(trial)).Status);
        Ok(await lab.Test(service => service.Cancel(request, new RndTrialReasonRequest { Reason = "Wrong stage" }, lab.Scientist)));
        Assert.Equal(RndTrialBatchStatus.InProgress, (await lab.Record(trial)).Status);
    }

    [RndDatabaseFact]
    public async Task The_database_refuses_to_change_or_remove_history()
    {
        var trial = await lab.Started(Lab, "Blending*");
        var request = await lab.Request(trial, await lab.Begin(trial, "Blending"));
        await lab.Tested(request, 100);
        Ok(await lab.Decide(request, RndTestDecision.Release));
        foreach (var table in new[] { "RndEvents", "RndSignatures", "RndTestResults", "RndTrialFormulaLines" })
        {
            await Assert.ThrowsAsync<PostgresException>(() => lab.Sql($"UPDATE \"{table}\" SET \"Id\" = \"Id\""));
            await Assert.ThrowsAsync<PostgresException>(() => lab.Sql($"DELETE FROM \"{table}\""));
            await Assert.ThrowsAsync<PostgresException>(() => lab.Sql($"TRUNCATE \"{table}\" CASCADE"));
        }

        await using var db = lab.Open();
        var signature = await db.RndSignatures.SingleAsync(item => item.RndTestRequestId == request);
        Assert.Equal("Esi Test", signature.SignerName);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(signature.SignedContent))), signature.ContentHash);
        Assert.Contains("\"Assay\"", signature.SignedContent);
    }

    [RndDatabaseFact]
    public async Task Two_people_acting_at_once_are_taken_in_turn()
    {
        var trial = await lab.Started(Lab, "Blending*");
        var request = await lab.Request(trial, await lab.Begin(trial, "Blending"));
        await lab.Tested(request, 100);
        var decisions = await Task.WhenAll(Enumerable.Range(0, 6).Select(index =>
            lab.Decide(request, index % 2 == 0 ? RndTestDecision.Release : RndTestDecision.Reject, "Race")));
        Assert.Single(decisions, item => item.IsSuccess);
        Assert.Single((await lab.Record(trial)).Signatures);

        var second = await lab.Started(Lab, "Blending");
        var stage = await lab.Begin(second, "Blending");
        var created = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => lab.Request(second, stage, holds: false)));
        Assert.Equal(6, (await lab.Record(second)).TestRequests.Where(item => created.Contains(item.Id)).Select(item => item.Code).Distinct().Count());
    }

    [RndDatabaseFact]
    public async Task Trials_created_at_once_get_different_codes()
    {
        var formula = await lab.Formula();
        var mapper = RndTestMapper.Create();
        var request = new CreateRndTrialBatchRequest { RndFormulationId = formula, BatchSize = 5, BatchSizeUoMId = lab.Unit, DepartmentId = lab.Department };
        var ids = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            await using var db = lab.Open();
            var created = await new RndTrialBatchRepository(db, mapper).CreateTrialBatch(lab.Project, request, lab.Scientist);
            Ok(created);
            return created.Value;
        }));
        await using var read = lab.Open();
        Assert.Equal(6, await read.RndTrialBatches.Where(item => ids.Contains(item.Id)).Select(item => item.BatchCode).Distinct().CountAsync());
        request.BatchSize = 0;
        Refused("RndTrialBatch.BatchSize", await new RndTrialBatchRepository(read, mapper).CreateTrialBatch(lab.Project, request, lab.Scientist));
    }

    [RndDatabaseFact]
    public async Task A_trial_cannot_end_while_its_linked_routine_testing_is_unapproved()
    {
        var trial = await lab.Started(Lab, "Blending");
        Ok(await lab.Complete(trial, await lab.Begin(trial, "Blending")));
        await using var db = lab.Open();
        var routine = new RoutineExecution
        {
            Id = Guid.NewGuid(), RoutineCode = "RUT/RND/" + trial.ToString("N")[..6], Type = RoutineType.Water, Origin = RoutineOrigin.Emergency,
            RoutineDate = DateTime.UtcNow, RndTrialBatchId = trial, Status = RoutineStatus.InProgress,
        };
        db.RoutineExecutions.Add(routine);
        await db.SaveChangesAsync();
        Refused("RndTrial.Routine", await lab.End(trial));
        routine.Status = RoutineStatus.Approved;
        await db.SaveChangesAsync();
        Ok(await lab.End(trial));
    }
}
