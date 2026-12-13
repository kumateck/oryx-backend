using APP.Services.Rnd;
using DOMAIN.Entities.RndDeviations;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndMaterials;
using DOMAIN.Entities.RndStabilityStudies;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using SHARED;
using Xunit;
using static APP.Tests.Rnd.RndTrialDatabase;

namespace APP.Tests.Rnd;

/// <summary>From a reviewed batch to a shelf life: chambers, pulls, results and the conclusion.</summary>
[Collection(RndTrialDatabase.Shared)]
public class RndStabilityTests(RndTrialDatabase lab)
{
    private async Task<Guid> Chamber(decimal temperature, decimal? humidity, int calibratedDays = 200)
    {
        var created = await lab.Stability(service => service.CreateChamber(new CreateRndStabilityChamberRequest
        {
            Code = "CH-" + Guid.NewGuid().ToString("N")[..8], Name = $"Chamber {temperature:0}", TargetTemperature = temperature, TargetHumidity = humidity,
            CalibrationDueDate = DateTime.UtcNow.AddDays(calibratedDays),
        }, lab.Scientist));
        Ok(created);
        return created.Value;
    }

    private async Task<Guid> Batch(bool reviewed = true)
    {
        var trial = await lab.Started(RndTrialBatchScaleType.PilotScale, "Blending");
        Ok(await lab.Complete(trial, await lab.Begin(trial, "Blending")));
        Ok(await lab.End(trial, end => (end.Outcome, end.ProductDisposition) = (RndTrialOutcome.MetObjective, RndProductDisposition.SentToStability)));
        if (reviewed) Ok(await lab.Trial(service => service.ReviewRecord(trial, new ReviewRndTrialRecordRequest { Password = "right" }, lab.Reviewer)));
        return trial;
    }

    private Task<Guid> Protocol(Action<RndStabilityProtocolContent> change = null!)
    {
        var content = RndDocumentRuleTests.Stability(RndStabilityPurpose.Registration);
        change?.Invoke(content);
        return lab.Document(RndDocumentKind.StabilityProtocol, RndJson.Write(new RndDocumentContent { StabilityProtocol = content }));
    }

    private Task<Result<Guid>> Start(Guid trial, Guid protocol, Guid longTerm, Guid accelerated, DateTime? on = null) => lab.Stability(service => service.CreateStudy(new CreateRndStabilityStudyRequest
    {
        RndTrialBatchId = trial, ProtocolId = protocol, StartDate = on ?? DateTime.UtcNow,
        Chambers = [new RndStabilityChamberChoice { ConditionKey = "lt", RndStabilityChamberId = longTerm }, new RndStabilityChamberChoice { ConditionKey = "acc", RndStabilityChamberId = accelerated }],
    }, lab.Scientist));

    private Task<Result<Guid>> Pull(Guid pull, string note = null!) => lab.Stability(service =>
        service.Pull(pull, new PullRndStabilitySampleRequest { Quantity = 1, UoMId = lab.Unit, Containers = 1, Note = note }, lab.Scientist));

    private async Task Analyse(Guid request, decimal value, RndTestDecision decision)
    {
        Ok(await lab.Test(service => service.ReceiveSample(request, new ReceiveRndTestSampleRequest { ArNumber = "AR-" + Guid.NewGuid().ToString("N")[..8] }, lab.Analyst)));
        Ok(await lab.Enter(request, value));
        Ok(await lab.Test(service => service.SubmitResults(request, lab.Analyst)));
        Ok(await lab.Decide(request, decision, "Reviewed."));
    }

    private Task<Result> Close(Guid study, bool complete, decimal? life, Guid? by = null) => lab.Stability(service => service.Close(study,
        new CloseRndStabilityStudyRequest { IsComplete = complete, Conclusion = "Assay falls slowly.", ShelfLifeMonths = life, Password = "right" }, by ?? lab.Reviewer));

    [RndDatabaseFact]
    public async Task A_study_needs_a_reviewed_batch_an_approved_protocol_and_chambers_that_hold_the_conditions()
    {
        var (longTerm, accelerated) = (await Chamber(30, 75), await Chamber(40, 75));
        var protocol = await Protocol();
        Refused("Rnd.TrialReview", await Start(await Batch(reviewed: false), protocol, longTerm, accelerated));
        var trial = await Batch();
        Refused("Rnd.Protocol", await Start(trial, Guid.NewGuid(), longTerm, accelerated));
        Refused("Rnd.ChamberTemperature", await Start(trial, protocol, accelerated, accelerated));
        Refused("Rnd.ChamberHumidity", await Start(trial, protocol, await Chamber(30, 60), accelerated));
        Refused("Rnd.ChamberCalibration", await Start(trial, protocol, await Chamber(30, 75, -2), accelerated));
        Refused("Rnd.StartDate", await Start(trial, protocol, longTerm, accelerated, DateTime.UtcNow.AddDays(2)));
        var created = await Start(trial, protocol, longTerm, accelerated);
        Ok(created);
        Refused("Rnd.StudyExists", await Start(trial, protocol, longTerm, accelerated));
        var study = (await lab.Stability(service => service.GetStudy(created.Value))).Value;
        // Month 0 once, then 3, 6, 9 and 12 months at long term and 3 and 6 months accelerated.
        Assert.Equal([0, 3, 3, 6, 6, 9, 12], study.PullPoints.Select(item => item.TimePointMonths));
        Assert.Contains(study.Warnings, item => item.Contains("1 of the usual 3 primary batches"));
        Refused("Rnd.ChamberInUse", await lab.Stability(service => service.UpdateChamber(longTerm,
            new CreateRndStabilityChamberRequest { Code = "X-" + longTerm.ToString("N")[..6], Name = "Changed", TargetTemperature = 25, TargetHumidity = 60 }, lab.Scientist)));
    }

    [RndDatabaseFact]
    public async Task Pulls_raise_test_requests_results_build_the_trend_and_the_shelf_life_cannot_pass_the_evidence()
    {
        var created = await Start(await Batch(), await Protocol(), await Chamber(30, 75), await Chamber(40, 75));
        Ok(created);
        var study = created.Value;
        async Task<RndStabilityStudyDto> Read() => (await lab.Stability(service => service.GetStudy(study))).Value;
        var pulls = (await Read()).PullPoints;
        // The schedule is moved back so that the first six months are due now and the rest is still to come.
        await lab.Sql($"UPDATE \"RndStabilityPullPoints\" SET \"DueDate\" = now() WHERE \"RndStabilityStudyId\" = '{study}' AND \"TimePointMonths\" <= 6 AND \"ConditionKey\" = 'lt'");
        async Task<Guid> Take(string condition, int month, string note = null!)
        {
            var taken = await Pull(pulls.Single(item => item.ConditionKey == condition && item.TimePointMonths == month).Id, note);
            Ok(taken);
            return taken.Value;
        }

        var first = await Take("lt", 0);
        Refused("Rnd.PullDone", await Pull(pulls.Single(item => item.TimePointMonths == 0).Id));
        Assert.Empty((await Read()).Series.SelectMany(item => item.Points));
        await Analyse(first, 100, RndTestDecision.Release);
        await Analyse(await Take("lt", 3), 99, RndTestDecision.Release);
        var accelerated = pulls.Single(item => item.ConditionKey == "acc" && item.TimePointMonths == 3).Id;
        Refused("Rnd.Note", await Pull(accelerated));
        Refused("Rnd.NotMissed", await lab.Stability(service => service.Miss(accelerated, new RndTrialReasonRequest { Reason = "Forgot" }, lab.Scientist)));
        var early = await Pull(accelerated, "The chamber is moving rooms.");
        Ok(early);
        Refused("Rnd.Testing", await Close(study, false, null));
        await Analyse(early.Value, 94, RndTestDecision.Reject);
        await Analyse(await Take("lt", 6), 98, RndTestDecision.Release);

        var read = await Read();
        var longTerm = read.Series.Single(item => item.ConditionKey == "lt");
        Assert.Equal([0, 3, 6], longTerm.Points.Select(item => item.Months));
        Assert.False(longTerm.SignificantChange);
        Assert.Equal(-0.333333m, longTerm.Trend.SlopePerMonth);
        var stressed = read.Series.Single(item => item.ConditionKey == "acc");
        Assert.Equal([0, 3], stressed.Points.Select(item => item.Months));
        Assert.True(stressed.SignificantChange);
        Refused("Rnd.PullsLeft", await Close(study, true, null));

        Refused("Rnd.DeviationOpen", await Close(study, false, null));
        var deviations = (await lab.Deviations(service => service.GetDeviations(1, 100, null, null, lab.Project))).Value.Data.Where(item => item.RndStabilityStudyId == study).ToList();
        Assert.Equal([RndDeviationSource.PullWindowMissed, RndDeviationSource.StabilityLimitMissed], deviations.Select(item => item.Source).Order());
        foreach (var deviation in deviations)
        {
            Ok(await lab.Deviations(service => service.Assess(deviation.Id, new AssessRndDeviationRequest
                { Severity = RndDeviationSeverity.Minor, RootCause = "Move", Impact = "None", CorrectiveAction = "None needed" }, lab.Scientist)));
            Ok(await lab.Deviations(service => service.Close(deviation.Id, new CloseRndDeviationRequest { ClosureNote = "Agreed.", Password = "right" }, lab.Reviewer)));
        }
        Refused("RndTrial.Permission", await Close(study, false, null, lab.Outsider));
        var tooLong = await Close(study, false, 36);
        Assert.True(tooLong.IsFailure);
        Ok(await Close(study, false, 6));
        read = await Read();
        Assert.Equal((RndStabilityStudyStatus.Terminated, 6m), (read.Status, read.ConcludedShelfLifeMonths!.Value));
        Refused("Rnd.StudyClosed", await Pull(pulls.Single(item => item.TimePointMonths == 12).Id));
    }

    [RndDatabaseFact]
    public async Task A_registration_study_needs_validated_methods()
    {
        var created = await lab.Methods(methods => methods.CreateMethod(lab.Project, new DOMAIN.Entities.RndAnalyticalMethods.CreateRndAnalyticalMethodRequest
            { MaterialId = lab.Material, MethodName = "Assay by HPLC", Purpose = "Stability" }, lab.Scientist));
        Ok(created);
        var protocol = await Protocol(content => content.Tests[0].Test.RndAnalyticalMethodId = created.Value);
        Refused("Rnd.MethodNotValidated", await Start(await Batch(), protocol, await Chamber(30, 75), await Chamber(40, 75)));
    }
}

/// <summary>The arithmetic behind the trend, checked against values worked out by hand.</summary>
public class RndStabilityMathTests
{
    [Fact]
    public void A_perfect_line_is_supported_until_it_crosses_the_limit()
    {
        var trend = RndStabilityMath.Trend([(0, 100m), (3, 99.25m), (6, 98.5m), (9, 97.75m), (12, 97m)], 95m, null);
        Assert.Equal((-0.25m, 100m), (trend.SlopePerMonth, trend.Intercept));
        Assert.InRange(trend.SupportedMonths!.Value, 19, 20);
    }

    [Fact]
    public void Scatter_shortens_the_supported_time()
    {
        // Least squares: slope -0.5, intercept 100.4, residual variance 0.9 on 3 degrees of freedom, one-sided t 2.3534.
        var trend = RndStabilityMath.Trend([(0, 101m), (3, 98m), (6, 97m), (9, 97m), (12, 94m)], 90m, null);
        Assert.Equal((-0.5m, 100.4m), (trend.SlopePerMonth, trend.Intercept));
        double Bound(int month) => 100.4 - 0.5 * month - 2.3534 * Math.Sqrt(0.9) * Math.Sqrt(0.2 + Math.Pow(month - 6, 2) / 90);
        Assert.True(Bound(trend.SupportedMonths!.Value) >= 90);
        Assert.True(Bound(trend.SupportedMonths!.Value + 1) < 90);
        Assert.Null(RndStabilityMath.Trend([(0, 101m), (3, 98m)], 90m, null));
    }

    [Fact]
    public void Both_limits_use_the_wider_interval()
    {
        (int, decimal)[] points = [(0, 101m), (3, 98m), (6, 97m), (9, 97m), (12, 94m)];
        Assert.True(RndStabilityMath.Trend(points, 90m, 110m).SupportedMonths < RndStabilityMath.Trend(points, 90m, null).SupportedMonths);
    }

    [Theory]
    [InlineData("2 + 3 * 4", "14")]
    [InlineData("(2 + 3) * 4", "20")]
    [InlineData("-x + 10", "6")]
    [InlineData("x / 8", "0.5")]
    public void A_calculation_follows_the_usual_order(string expression, string answer) =>
        Assert.Equal(decimal.Parse(answer, System.Globalization.CultureInfo.InvariantCulture), RndArithmetic.Evaluate(expression, name => name == "x" ? 4 : null).Answer);

    [Theory]
    [InlineData("1 / (x - 4)")]
    [InlineData("y + 1")]
    [InlineData("2 2")]
    [InlineData("")]
    public void A_calculation_that_cannot_be_done_says_why(string expression)
    {
        var (answer, problem) = RndArithmetic.Evaluate(expression, name => name == "x" ? 4 : null);
        Assert.Null(answer);
        Assert.False(string.IsNullOrWhiteSpace(problem));
    }
}
