using APP.Services.Rnd;
using DOMAIN.Entities.RndDocuments;
using DOMAIN.Entities.RndTestRequests;
using DOMAIN.Entities.RndTrialBatches;
using SHARED;
using Xunit;
using static APP.Tests.Rnd.RndTrialDatabase;

namespace APP.Tests.Rnd;

/// <summary>Writing, reviewing, approving and replacing a controlled document.</summary>
[Collection(RndTrialDatabase.Shared)]
public class RndDocumentTests(RndTrialDatabase lab)
{
    private static SignRndRequest Signed => new() { Password = "right", Comment = "Read in full." };

    private Task<Result<Guid>> Create(RndDocumentKind kind, RndDocumentContent content, Guid? formula = null, Guid? by = null) => lab.Documents(service =>
        service.Create(new CreateRndDocumentRequest { RndProjectId = lab.Project, Kind = kind, Title = "Tablet procedure", RndFormulationId = formula, Content = content }, by ?? lab.Scientist));

    private static RndDocumentContent Procedure(params RndProcedureStage[] stages) =>
        new() { Procedure = new RndProcedureContent { BatchSize = 10, BatchSizeUnit = "kg", Stages = [.. stages] } };

    private async Task<RndDocumentDto> Read(Guid id) => (await lab.Documents(service => service.GetDocument(id, lab.Scientist))).Value;

    private async Task Approve(Guid id)
    {
        Ok(await lab.Documents(service => service.Submit(id, lab.Scientist)));
        Ok(await lab.Documents(service => service.Review(id, Signed, lab.Reviewer)));
        Ok(await lab.Documents(service => service.Approve(id, Signed, lab.Quality)));
    }

    [RndDatabaseFact]
    public async Task Three_different_people_write_review_and_approve_and_a_new_version_replaces_the_old_only_when_approved()
    {
        var formula = await lab.Formula();
        Refused("Rnd.Formula", await Create(RndDocumentKind.Procedure, Procedure(), Guid.NewGuid()));
        Refused("RndTrial.Permission", await Create(RndDocumentKind.Procedure, Procedure(), formula, lab.Outsider));
        var created = await Create(RndDocumentKind.Procedure, Procedure(), formula);
        Ok(created);
        var id = created.Value;
        Refused("Rnd.Incomplete", await lab.Documents(service => service.Submit(id, lab.Scientist)));

        var loaded = await Read(id);
        var save = new SaveRndDocumentRequest { Title = "Tablet procedure", RndFormulationId = formula, Content = Procedure(Stage("Blending")), LoadedHash = loaded.ContentHash };
        Ok(await lab.Documents(service => service.Save(id, save, lab.Scientist)));
        Refused("Rnd.Changed", await lab.Documents(service => service.Save(id, save, lab.Scientist)));
        Ok(await lab.Documents(service => service.Submit(id, lab.Scientist)));
        Refused("Rnd.NotDraft", await lab.Documents(service => service.Save(id, save, lab.Scientist)));
        Refused("Rnd.NotReviewed", await lab.Documents(service => service.Approve(id, Signed, lab.Quality)));
        Refused("Rnd.ReviewOwn", await lab.Documents(service => service.Review(id, Signed, lab.Scientist)));
        Refused("Test.Password", await lab.Documents(service => service.Review(id, new SignRndRequest { Password = "wrong" }, lab.Reviewer)));
        Refused("Rnd.Reason", await lab.Documents(service => service.SendBack(id, new RndTrialReasonRequest(), lab.Reviewer)));
        Ok(await lab.Documents(service => service.SendBack(id, new RndTrialReasonRequest { Reason = "Give the mixing time." }, lab.Reviewer)));
        Assert.Equal(RndDocumentStatus.Draft, (await Read(id)).Status);
        Ok(await lab.Documents(service => service.Submit(id, lab.Scientist)));
        Ok(await lab.Documents(service => service.Review(id, Signed, lab.Reviewer)));
        Refused("Rnd.ApproveReviewed", await lab.Documents(service => service.Approve(id, Signed, lab.Reviewer)));
        Refused("Rnd.ApproveOwn", await lab.Documents(service => service.Approve(id, Signed, lab.Scientist)));
        Ok(await lab.Documents(service => service.Approve(id, Signed, lab.Quality)));

        Refused("Rnd.Reason", await lab.Documents(service => service.NewVersion(id, new RndTrialReasonRequest(), lab.Scientist)));
        var next = await lab.Documents(service => service.NewVersion(id, new RndTrialReasonRequest { Reason = "Longer mixing" }, lab.Scientist));
        Ok(next);
        Refused("Rnd.Newer", await lab.Documents(service => service.NewVersion(id, new RndTrialReasonRequest { Reason = "Again" }, lab.Scientist)));
        Assert.Equal(RndDocumentStatus.Approved, (await Read(id)).Status);
        await Approve(next.Value);
        var (first, second) = (await Read(id), await Read(next.Value));
        Assert.Equal(RndDocumentStatus.Superseded, first.Status);
        Assert.Equal((first.Code, 2, first.Id), (second.Code, second.Version, second.SupersedesId!.Value));
        Assert.Equal([RndSignatureMeaning.DocumentReviewed, RndSignatureMeaning.DocumentApproved], second.Signatures.Select(item => item.Meaning));
        Assert.Equal(["Yaw Test", "Abena Test"], second.Signatures.Select(item => item.SignerName));
        Assert.Contains(first.Events, item => item.Reason == "Give the mixing time.");
    }

    [RndDatabaseFact]
    public async Task Someone_who_saved_the_draft_cannot_review_it()
    {
        var formula = await lab.Formula();
        var id = (await Create(RndDocumentKind.Procedure, Procedure(Stage("Blending")), formula)).Value;
        Ok(await lab.Documents(async service => await service.Save(id, new SaveRndDocumentRequest
            { Title = "Edited", RndFormulationId = formula, Content = Procedure(Stage("Mixing")), LoadedHash = (await Read(id)).ContentHash }, lab.Reviewer)));
        Ok(await lab.Documents(service => service.Submit(id, lab.Scientist)));
        Refused("Rnd.ReviewOwn", await lab.Documents(service => service.Review(id, Signed, lab.Reviewer)));
        Ok(await lab.Documents(service => service.Review(id, Signed, lab.Quality)));
    }

    [RndDatabaseFact]
    public async Task A_version_used_by_a_trial_cannot_change_and_the_trial_keeps_what_it_followed()
    {
        var formula = await lab.Formula();
        var id = (await Create(RndDocumentKind.Procedure, Procedure(Stage("Blending")), formula)).Value;
        var trial = await lab.Planned(formula, RndTrialBatchScaleType.LabScale, "Placeholder");
        Ok(await lab.Trial(service => service.ChooseProcedure(trial, new ChooseRndTrialProcedureRequest { ProcedureId = id }, lab.Scientist)));
        var save = new SaveRndDocumentRequest { Title = "Edited", RndFormulationId = formula, Content = Procedure(Stage("Mixing")), LoadedHash = (await Read(id)).ContentHash };
        Ok(await lab.Documents(service => service.Save(id, save, lab.Scientist)));
        Refused("RndTrial.ProcedureChanged", await lab.Trial(service => service.Start(trial, lab.Scientist)));
        Ok(await lab.Trial(service => service.ChooseProcedure(trial, new ChooseRndTrialProcedureRequest { ProcedureId = id }, lab.Scientist)));
        Ok(await lab.Trial(service => service.Start(trial, lab.Scientist)));

        save.LoadedHash = (await Read(id)).ContentHash;
        Refused("Rnd.Locked", await lab.Documents(service => service.Save(id, save, lab.Scientist)));
        Refused("Rnd.Locked", await lab.Documents(service => service.Withdraw(id, new RndTrialReasonRequest { Reason = "Not needed" }, lab.Scientist)));
        Ok(await lab.Documents(service => service.NewVersion(id, new RndTrialReasonRequest { Reason = "Change speed" }, lab.Scientist)));
        Assert.Equal("Mixing", Assert.Single((await lab.Record(trial)).Stages).Name);
    }

    [RndDatabaseFact]
    public async Task Reading_a_document_needs_the_key_for_its_own_kind()
    {
        var id = (await Create(RndDocumentKind.Procedure, Procedure(Stage("Blending")), await lab.Formula())).Value;
        Refused("RndTrial.Permission", await lab.Documents(service => service.GetDocument(id, lab.Outsider)));
        Refused("RndTrial.Permission", await lab.Documents(service => service.GetDocuments(1, 10, null, RndDocumentKind.Procedure, null, null, lab.Analyst)));
        var row = Assert.Single((await lab.Documents(service => service.GetDocuments(1, 50, null, RndDocumentKind.Procedure, null, lab.Project, lab.Scientist))).Value.Data, item => item.Id == id);
        // The list reads only its columns, but they are all filled: project, formula version and the author's name.
        var document = await Read(id);
        Assert.Equal(document.ProjectCode, row.ProjectCode); Assert.NotNull(row.ProjectCode); Assert.Equal(document.ProjectTitle, row.ProjectTitle);
        Assert.Equal(document.FormulaVersion, row.FormulaVersion); Assert.NotNull(row.FormulaVersion);
        Assert.Equal(lab.Scientist, row.Author.Id); Assert.Equal(document.Author.Name, row.Author.Name); Assert.StartsWith("Ama", row.Author.Name);
        Assert.Null(row.SubmittedBy);
        Assert.Equal(row.Author.Name, Assert.Single(document.Versions).Author.Name);
    }
}

/// <summary>What each kind of document must contain before anyone is asked to review it.</summary>
public class RndDocumentRuleTests
{
    private static string Refusal(RndDocumentKind kind, RndDocumentContent content) => RndDocumentRules.Incomplete(kind, content)?.Description ?? "";

    internal static RndProductDesignContent Design() => new()
    {
        Profile = [.. Enum.GetValues<RndProfileElement>().Select(element => new RndProfileItem { Element = element, Target = "Set", Justification = "Reference product" })],
        Attributes = [new RndQualityAttribute { Key = "assay", Name = "Assay", Target = "95 to 105%", IsCritical = true, Justification = "Dose" }],
        Risks = [new RndRisk { Key = "r1", Cause = "Poor flow", Effect = "Weight varies", Severity = 4, Probability = 3, Detectability = 2, AttributeKeys = ["assay"] }],
        Controls = [new RndControl { Type = RndControlType.FinishedProduct, Name = "Assay", Limit = "95 to 105%", AttributeKeys = ["assay"] }],
    };

    [Fact]
    public void A_design_needs_its_profile_a_critical_attribute_and_a_control_for_it()
    {
        Assert.Equal("", Refusal(RndDocumentKind.ProductDesign, new() { ProductDesign = Design() }));
        var design = Design();
        design.Profile.RemoveAll(item => item.Element == RndProfileElement.Strength);
        Assert.Contains("strength", Refusal(RndDocumentKind.ProductDesign, new() { ProductDesign = design }));
        (design = Design()).Controls.Clear();
        Assert.Contains("controls Assay", Refusal(RndDocumentKind.ProductDesign, new() { ProductDesign = design }));
        (design = Design()).Risks[0].Probability = 5;
        design.Risks[0].Detectability = 5;
        Assert.Contains("is high", Refusal(RndDocumentKind.ProductDesign, new() { ProductDesign = design }));
        (design = Design()).Risks[0].AttributeKeys = ["unknown"];
        Assert.Contains("Link risk", Refusal(RndDocumentKind.ProductDesign, new() { ProductDesign = design }));
    }

    [Theory]
    [InlineData("loss / mass * 100", "")]
    [InlineData("loss / weight", "cannot be worked out")]
    [InlineData("loss +", "cannot be worked out")]
    [InlineData("later + 1", "cannot be worked out")]
    public void A_calculation_may_only_use_values_recorded_before_it(string expression, string refusal)
    {
        var stage = RndTrialDatabase.Stage("Drying");
        stage.Parameters = [new RndStageParameter { Key = "loss", Name = "Loss" }, new RndStageParameter { Key = "mass", Name = "Mass" }];
        stage.Calculations = [new RndStageCalculation { Key = "lod", Name = "Loss on drying", Expression = expression }, new RndStageCalculation { Key = "later", Name = "Later", Expression = "lod" }];
        var found = Refusal(RndDocumentKind.Procedure, new() { Procedure = new RndProcedureContent { BatchSize = 1, BatchSizeUnit = "kg", Stages = [stage] } });
        if (refusal == "") Assert.Equal("", found);
        else Assert.Contains(refusal, found);
    }

    [Fact]
    public void A_procedure_names_limits_that_fit_and_lists_tests_for_every_release()
    {
        var stage = RndTrialDatabase.Stage("Blending");
        RndDocumentContent Content() => new() { Procedure = new RndProcedureContent { BatchSize = 1, BatchSizeUnit = "kg", Stages = [stage] } };
        Assert.Equal("", Refusal(RndDocumentKind.Procedure, Content()));
        stage.NeedsRelease = true;
        Assert.Contains("list its tests", Refusal(RndDocumentKind.Procedure, Content()));
        stage.NeedsRelease = false;
        stage.Parameters = [new RndStageParameter { Key = "time", Name = "Time", IsCritical = true }];
        Assert.Contains("needs a limit", Refusal(RndDocumentKind.Procedure, Content()));
        stage.Parameters[0].Lower = 12;
        stage.Parameters[0].Upper = 10;
        Assert.Contains("do not fit", Refusal(RndDocumentKind.Procedure, Content()));
        stage.Parameters = [new RndStageParameter { Key = "time", Name = "Time" }, new RndStageParameter { Key = "time", Name = "Time again" }];
        Assert.Equal("Rnd.KeyTwice", RndDocumentRules.Malformed(RndDocumentKind.Procedure, Content()).Code);
        stage.Parameters = [new RndStageParameter { Key = "mixing time", Name = "Time" }];
        Assert.Equal("Rnd.Key", RndDocumentRules.Malformed(RndDocumentKind.Procedure, Content()).Code);
        Assert.Equal("Rnd.Content", RndDocumentRules.Malformed(RndDocumentKind.ProductDesign, Content()).Code);
    }

    internal static RndStabilityProtocolContent Stability(RndStabilityPurpose purpose) => new()
    {
        Purpose = purpose, Objective = "Set the shelf life", ContainerClosure = "PVC blister", ProductionBatchSize = 100,
        Conditions =
        [
            new RndStabilityConditionPlan { Key = "lt", Type = RndStabilityConditionType.LongTerm, Temperature = 30, Humidity = 75, Months = [0, 3, 6, 9, 12] },
            new RndStabilityConditionPlan { Key = "acc", Type = RndStabilityConditionType.Accelerated, Temperature = 40, Humidity = 75, Months = [0, 3, 6] },
        ],
        Tests = [new RndStabilityTestPlan { Key = "assay", SignificantChangePercent = 5, Test = new CreateRndTestRequestTest { Name = "Assay", Method = "USP <621>", LimitType = RndTestLimitType.Range, LowerLimit = 95, UpperLimit = 105, Unit = "%" } }],
    };

    [Fact]
    public void A_registration_protocol_follows_the_ich_schedule_or_justifies_what_it_leaves_out()
    {
        Assert.Equal("", Refusal(RndDocumentKind.StabilityProtocol, new() { StabilityProtocol = Stability(RndStabilityPurpose.Registration) }));
        var protocol = Stability(RndStabilityPurpose.Registration);
        protocol.Conditions[0].Months = [0, 6, 12];
        Assert.Contains("leaves out month 3, 9", Refusal(RndDocumentKind.StabilityProtocol, new() { StabilityProtocol = protocol }));
        protocol.Justification = "Bracketed with the 50 mg strength.";
        Assert.Equal("", Refusal(RndDocumentKind.StabilityProtocol, new() { StabilityProtocol = protocol }));
        protocol.Conditions[0].Months = [0, 3, 6];
        Assert.Contains("at least 12 months", Refusal(RndDocumentKind.StabilityProtocol, new() { StabilityProtocol = protocol }));
        protocol = Stability(RndStabilityPurpose.Registration);
        protocol.Conditions.RemoveAt(1);
        Assert.Contains("accelerated", Refusal(RndDocumentKind.StabilityProtocol, new() { StabilityProtocol = protocol }));
    }
}
