using System.Reflection;
using System.Text.Json;
using API.Authorization;
using API.Controllers;
using APP.Repository;
using APP.Services.Authorization;
using APP.Services.Forms;
using APP.Services.Formulas;
using APP.Services.SpecificationLimits;
using APP.Utils;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.MaterialSpecifications;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;
using Xunit;
using Subject = APP.Services.SpecificationLimits.SpecificationLimitService.Subject;

#nullable enable
namespace APP.Tests.SpecificationLimits;

/// <summary>A specification's own limits, and the order a certificate uses: the specification's, then the template's, then the usual check.</summary>
public sealed class SpecificationLimitTests : IDisposable
{
    private const string Why = "Tighter limit agreed with the customer";
    private static int _claim = 950000;
    private readonly Guid user = Guid.NewGuid(), role = Guid.NewGuid(), form = Guid.NewGuid(), batch = Guid.NewGuid();
    private readonly Guid assay = Guid.NewGuid(), look = Guid.NewGuid(), water = Guid.NewGuid(), growth = Guid.NewGuid();
    private readonly Guid result = Guid.NewGuid(), seen = Guid.NewGuid(), moisture = Guid.NewGuid(), grown = Guid.NewGuid();
    private readonly MaterialSpecification spec, shared, other;
    private readonly Response response;
    private readonly ApplicationDbContext db;
    private readonly Client client = new();

    private sealed class Actor(Guid id) : ICurrentUserService
    {
        public Guid? UserId => id;
        public Guid? DepartmentId => null;
        public string DepartmentType => "";
    }

    /// <summary>Returns the "assay" input as the result, as the calculation service would.</summary>
    private sealed class Client : IFormulaCalculationClient
    {
        public bool Available = true;
        public Task<Result<bool>> IsReadyAsync(CancellationToken token = default) => Task.FromResult(Result.Success(Available));
        public Task<Result<FormulaServiceResponse>> ValidateAsync(JsonElement request, CancellationToken token = default) => throw new NotSupportedException();
        public Task<Result<FormulaServiceResponse>> EvaluateAsync(JsonElement request, CancellationToken token = default)
        {
            if (!Available) return Task.FromResult(Result.Failure<FormulaServiceResponse>(FormulaCalculationErrors.Unavailable));
            var inputs = JsonSerializer.Deserialize<Dictionary<string, string>>(request.GetProperty("resolvedInputs").GetRawText())!;
            var results = request.GetProperty("definition").GetProperty("results").EnumerateArray().Select(output => new
                { key = output.GetProperty("key").GetString(), exactResult = inputs["assay"], roundedResult = inputs["assay"], displayedResult = inputs["assay"], unit = (string?)null }).ToArray();
            return Task.FromResult(Result.Success(new FormulaServiceResponse("oryx-formula-service-response-v1", 1, "test", 5, "COMPLETED", "test", new string('a', 64),
                request.GetProperty("definitionHash").GetString(), request.GetProperty("definitionHash").GetString(),
                request.GetProperty("configurationHash").GetString(), request.GetProperty("configurationHash").GetString(),
                FormulaCanonicalJson.HashJson("oryx:formula-resolved-inputs:v1", JsonSerializer.Serialize(inputs), 262144),
                request.GetProperty("configuration").GetProperty("placementKey").GetString(), null, [], [], [], [],
                JsonSerializer.SerializeToElement(new { status = 0, results }), [])));
        }
    }

    public class CertificateApprovals : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? method, object?[]? args) => Task.CompletedTask;
    }

    public SpecificationLimitTests()
    {
        db = new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning)).Options, new Actor(user));
        db.Users.Add(new User { Id = user, UserName = "qc", Email = "qc@example.com", FirstName = "Ama", LastName = "Mensah" });
        db.Roles.Add(new Role { Id = role, Name = "qc", NormalizedName = "QC", DisplayName = "qc" });
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user, RoleId = role });
        db.Forms.Add(new Form { Id = form, Name = "Raw material" });
        void Test(Guid section, string name, int order, Guid field, QuestionType type, params string[] options)
        {
            db.FormSections.Add(new FormSection { Id = section, FormId = form, Name = $"<p>{name}</p>", Order = order });
            db.FormFields.Add(new FormField
            {
                Id = field, FormSectionId = section,
                Question = new Question { Id = Guid.NewGuid(), Label = name, Type = type, Options = options.Select(option => new QuestionOption { Id = Guid.NewGuid(), Name = option }).ToList() },
            });
        }
        Test(assay, "Assay", 0, result, QuestionType.Formula, "{\"type\":0,\"expression\":\":assay\",\"decimalPlaces\":2}");
        Test(look, "Description", 1, seen, QuestionType.Dropdown, "Complies", "Do not Comply", "Pale");
        Test(water, "Water", 2, moisture, QuestionType.ShortAnswer);
        Test(growth, "E. coli", 3, grown, QuestionType.GrowthObservation);
        var material = new Material { Id = Guid.NewGuid(), Name = "Maize starch", Code = "RM-1", Kind = MaterialKind.Raw };
        var second = new Material { Id = Guid.NewGuid(), Name = "Corn starch", Code = "RM-2", Kind = MaterialKind.Raw };
        var third = new Material { Id = Guid.NewGuid(), Name = "Talc", Code = "RM-3", Kind = MaterialKind.Raw };
        MaterialSpecification Specification(string number, Guid materialId) => new() { Id = Guid.NewGuid(), SpecificationNumber = number, RevisionNumber = "02", MaterialId = materialId, FormId = form, IsVerified = true, VerifiedAt = DateTime.UtcNow, VerifiedById = user };
        (spec, shared, other) = (Specification("RM/1", material.Id), Specification("RM/1", second.Id), Specification("RM/2", third.Id));
        db.Materials.AddRange(material, second, third);
        db.MaterialSpecifications.AddRange(spec, shared, other);
        var unit = new DOMAIN.Entities.Base.UnitOfMeasure { Id = Guid.NewGuid(), Name = "Kilogram", Symbol = "kg" };
        db.UnitOfMeasures.Add(unit);
        db.MaterialBatches.Add(new MaterialBatch { Id = batch, MaterialId = material.Id, UoMId = unit.Id, BatchNumber = "B1" });
        response = new Response
        {
            Id = Guid.NewGuid(), FormId = form, MaterialBatchId = batch,
            FormResponses = [Answer(result, "{\"assay\":98.5}"), Answer(seen, "Complies"), Answer(moisture, "<p>4.2%</p>"), Answer(grown, "Absent")],
        };
        db.Responses.Add(response);
        db.SaveChanges();
    }

    public void Dispose() => db.Dispose();

    private static FormResponse Answer(Guid field, string value) => new() { Id = Guid.NewGuid(), FormFieldId = field, Value = value, Complies = false };
    private SpecificationLimitService Service => new(db);

    private void Grant(params string[] keys)
    {
        foreach (var key in keys)
        {
            var claim = new IdentityRoleClaim<Guid> { Id = Interlocked.Increment(ref _claim), RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key };
            db.AddRange(claim, new PermissionType { Id = Guid.NewGuid(), Key = key, RoleClaimId = claim.Id, Type = "Access" });
        }
        db.SaveChanges();
    }

    private static AcceptanceRule Range(decimal min, decimal max) => new() { Kind = AcceptanceRuleKind.Range, Minimum = min, Maximum = max, Unit = "%" };
    private static AcceptanceRule AtMost(decimal max) => new() { Kind = AcceptanceRuleKind.Maximum, Maximum = max, Unit = "%" };
    private static AcceptanceRule Seen => new() { Kind = AcceptanceRuleKind.ExpectedAnswer, ExpectedAnswers = ["Complies"], FailingAnswers = ["Do not Comply"] };
    private static FormSectionLimit On(Guid field, AcceptanceRule rule, LimitStage stage = LimitStage.Release) => new() { FormFieldId = field, Rule = rule, AppliesTo = stage };
    private static SaveSpecificationLimitsRequest Change(Guid section, int revision, params FormSectionLimit[] limits) =>
        new() { Reason = Why, Sections = [new() { FormSectionId = section, Revision = revision, Limits = [.. limits] }] };
    private static string Code(Result refused) { Assert.True(refused.IsFailure); return refused.Errors[0].Code; }

    private void Template(Guid section, params FormSectionLimit[] limits)
    {
        var number = db.FormSectionLimitRevisions.Count(item => item.FormSectionId == section) + 1;
        db.FormSectionLimitRevisions.Add(new FormSectionLimitRevision { Id = Guid.NewGuid(), FormSectionId = section, Number = number, LimitsJson = LimitRules.Write([.. limits]), SavedById = user, SavedAt = DateTime.UtcNow });
        db.SaveChanges();
    }

    private async Task Own(Guid section, params FormSectionLimit[] limits)
    {
        Grant(PermissionKeys.CanEditRawMaterialAcceptanceLimits);
        var revision = (await Service.Get(Subject.Material, spec.Id)).Value.Tests.Single(test => test.FormSectionId == section).Revision;
        var saved = await Service.Save(Subject.Material, spec.Id, Change(section, revision, limits), user);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Errors[0].Description : null);
        Approve();
    }

    private void Approve() { foreach (var item in db.MaterialSpecifications) item.IsVerified = true; db.SaveChanges(); }

    private Task<Result> Generate(params (Guid Section, bool Complies)[] choices)
    {
        if (!db.RoleClaims.Any(claim => claim.ClaimValue == PermissionKeys.CanCheckRawMaterialTestResult)) Grant(PermissionKeys.CanCheckRawMaterialTestResult);
        if (!db.Approvals.Any())
        {
            var approval = new DOMAIN.Entities.Approvals.Approval { Id = Guid.NewGuid(), ItemType = nameof(Response) };
            approval.ApprovalStages = [new() { Id = Guid.NewGuid(), ApprovalId = approval.Id, Order = 1, Required = true, UserId = user }];
            db.Approvals.Add(approval);
            db.SaveChanges();
        }
        var repository = new FormRepository(db, null!, null!, DispatchProxy.Create<APP.IRepository.IApprovalRepository, CertificateApprovals>(), null!, client);
        return repository.GenerateCertificateOfAnalysis(batch, user, choices.Select(choice => new CertificateOfAnalysisComplies { FormSectionId = choice.Section, Complies = choice.Complies }).ToList());
    }

    private bool? Saved(Guid field) => db.FormResponses.Single(answer => answer.FormFieldId == field).Complies;
    private async Task<CertificateTestDecisionDto> Judged(Guid section) => (await CertificateAcceptance.Judge(db, response, client))!.Tests.Single(test => test.FormSectionId == section);

    [Theory]
    [InlineData("GetMaterial", QcDocument.MaterialSpecification, QcTask.ViewAcceptanceLimits)]
    [InlineData("SaveMaterial", QcDocument.MaterialSpecification, QcTask.EditAcceptanceLimits)]
    [InlineData("GetProduct", QcDocument.ProductSpecification, QcTask.ViewAcceptanceLimits)]
    [InlineData("SaveProduct", QcDocument.ProductSpecification, QcTask.EditAcceptanceLimits)]
    public void Each_endpoint_names_its_task_and_its_keys_are_registered_once(string action, QcDocument document, QcTask task)
    {
        var method = typeof(SpecificationAcceptanceLimitsController).GetMethod(action)!;
        var attribute = Assert.Single(method.GetCustomAttributes<QcDocumentPermissionAttribute>());
        Assert.Equal((document, task), (attribute.Document, attribute.Task));
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        var keys = QcDocumentPermissions.KeysFor(document, task).ToList();
        Assert.Equal(document == QcDocument.ProductSpecification ? 1 : 2, keys.Count);
        Assert.All(keys, key => Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == key));
    }

    [Theory]
    [InlineData(PermissionKeys.CanEditRawMaterialSpecification)]
    [InlineData(PermissionKeys.CanViewRawMaterialAcceptanceLimits)]
    [InlineData(PermissionKeys.CanEditPackagingMaterialAcceptanceLimits)]
    [InlineData(PermissionKeys.CanEditProductAcceptanceLimits)]
    public async Task Another_key_does_not_change_a_raw_material_specifications_limits(string key)
    {
        Grant(key);
        Assert.Equal("SpecificationLimit.Permission", Code(await Service.Save(Subject.Material, spec.Id, Change(assay, 0, On(result, Range(98, 102))), user)));
        Assert.Empty(db.SpecificationLimitRevisions);
        Assert.True(db.MaterialSpecifications.Single(item => item.Id == spec.Id).IsVerified);
    }

    [Fact]
    public async Task A_specification_sets_its_own_limit_for_every_item_of_its_number_and_needs_approval_again()
    {
        Grant(PermissionKeys.CanEditRawMaterialAcceptanceLimits);
        Template(assay, On(result, Range(95, 110)));
        var saved = await Service.Save(Subject.Material, spec.Id, Change(assay, 0, On(result, Range(98, 102))), user);
        var test = saved.Value.Tests[0];
        Assert.Equal(("Assay", 1, Why, "Ama Mensah", "98% to 102%", "95% to 110%"),
            (test.Name, test.Revision, test.Reason, test.SavedBy, Assert.Single(test.Limits).Text, Assert.Single(test.TemplateLimits).Text));
        Assert.Equal(["Assay", "Description", "Water", "E. coli"], saved.Value.Tests.Select(item => item.Name));
        Assert.Equal((result, QuestionType.Formula), (test.Questions.Single().FormFieldId, test.Questions.Single().Type));
        // The other item of the document gets the same limit; another specification of the same template does not.
        Assert.Equal("98% to 102%", Assert.Single((await Service.Get(Subject.Material, shared.Id)).Value.Tests[0].Limits).Text);
        Assert.Empty((await Service.Get(Subject.Material, other.Id)).Value.Tests[0].Limits);
        Assert.Equal([("RM/1", false), ("RM/1", false), ("RM/2", true)], db.MaterialSpecifications.OrderBy(item => item.SpecificationNumber).ToList().Select(item => (item.SpecificationNumber, item.IsVerified)));
    }

    [Fact]
    public async Task Going_back_to_the_templates_limit_keeps_the_history()
    {
        Grant(PermissionKeys.CanEditRawMaterialAcceptanceLimits);
        await Service.Save(Subject.Material, spec.Id, Change(assay, 0, On(result, Range(98, 102))), user);
        var back = await Service.Save(Subject.Material, spec.Id, Change(assay, 1), user);
        Assert.Equal((2, 0), (back.Value.Tests[0].Revision, back.Value.Tests[0].Limits.Count));
        Assert.Equal([1, 2], db.SpecificationLimitRevisions.Where(item => item.MaterialSpecificationId == spec.Id).OrderBy(item => item.Number).Select(item => item.Number).ToList());
    }

    [Fact]
    public async Task An_item_added_to_the_document_later_uses_the_documents_limits()
    {
        await Own(assay, On(result, Range(98, 102)));
        var added = new MaterialSpecification { Id = Guid.NewGuid(), SpecificationNumber = "RM/1", MaterialId = Guid.NewGuid(), FormId = form };
        db.MaterialSpecifications.Add(added);
        db.SaveChanges();
        Assert.Equal(1, (await SpecificationLimitService.Latest(db, Subject.Material, added.Id))[assay].Number);
    }

    [Fact]
    public async Task A_stale_unexplained_or_unusable_change_saves_nothing()
    {
        Grant(PermissionKeys.CanEditRawMaterialAcceptanceLimits);
        var unexplained = Change(assay, 0, On(result, Range(98, 102)));
        unexplained.Reason = "short";
        Assert.Equal("SpecificationLimit.Reason", Code(await Service.Save(Subject.Material, spec.Id, unexplained, user)));
        Assert.Equal("SpecificationLimit.Changed", Code(await Service.Save(Subject.Material, spec.Id, Change(assay, 3, On(result, Range(98, 102))), user)));
        Assert.Equal("SpecificationLimit.Invalid", Code(await Service.Save(Subject.Material, spec.Id, Change(look, 0, On(seen, Range(1, 2))), user)));
        Assert.Equal("SpecificationLimit.Test", Code(await Service.Save(Subject.Material, spec.Id, Change(Guid.NewGuid(), 0), user)));
        Assert.Equal("SpecificationLimit.Specification", Code(await Service.Save(Subject.Product, spec.Id, Change(assay, 0), user)));
        Assert.Empty(db.SpecificationLimitRevisions);
    }

    [Fact]
    public async Task A_question_with_a_microbial_limit_keeps_it()
    {
        Grant(PermissionKeys.CanEditRawMaterialAcceptanceLimits);
        db.SpecificationMicrobialLimits.Add(new SpecificationMicrobialLimit { Id = Guid.NewGuid(), MaterialSpecificationId = spec.Id, FormFieldId = grown, Kind = MicrobialLimitKind.Absent, Organism = "escherichia-coli", Quantity = 1, QuantityUnit = "g", Reason = Why });
        db.SaveChanges();
        Assert.Equal("Absence of Escherichia coli in 1 g", (await Service.Get(Subject.Material, spec.Id)).Value.Tests[3].Questions[0].MicrobialLimit);
        Assert.Equal("SpecificationLimit.Microbial", Code(await Service.Save(Subject.Material, spec.Id, Change(growth, 0, On(grown, new() { Kind = AcceptanceRuleKind.Presence })), user)));
    }

    [Fact]
    public async Task The_certificate_uses_the_specifications_limit_then_the_templates_then_its_usual_check()
    {
        Template(assay, On(result, Range(95, 98)));
        Template(water, On(moisture, AtMost(5)));
        await Own(assay, On(result, Range(98, 102)));
        // The preparer's choice cannot overrule a limit, and is still used for the test that has none.
        var generated = await Generate((assay, false), (water, false), (look, true), (growth, true));
        Assert.True(generated.IsSuccess, generated.IsFailure ? generated.Errors[0].Description : null);
        Assert.Equal((true, true, true, true), (Saved(result), Saved(moisture), Saved(seen), Saved(grown)));
        var record = CertificateAcceptance.Recorded(response)!;
        Assert.Equal((spec.Id, "02"), (record.SpecificationId!.Value, record.SpecificationRevision));
        Assert.Equal([(assay, LimitOrigin.Specification, AcceptanceVerdict.Complies), (water, LimitOrigin.Template, AcceptanceVerdict.Complies)], record.Tests.Select(test => (test.FormSectionId, test.Origin, test.Verdict)));
        Assert.Equal(("98% to 102%", "98.5"), (record.Tests[0].Limits[0].Text, record.Tests[0].Limits[0].Results[0]));
        Assert.Equal([result], CertificateAcceptance.SpecificationTexts(response).Keys);
    }

    [Fact]
    public async Task A_result_outside_the_specifications_limit_fails_although_the_template_and_the_preparer_accept_it()
    {
        Template(assay, On(result, Range(95, 110)));
        await Own(assay, On(result, Range(99, 101)));
        Assert.True((await Generate((assay, true), (look, true), (water, true), (growth, true))).IsSuccess);
        Assert.False(Saved(result));
    }

    [Fact]
    public async Task A_result_the_limit_cannot_judge_goes_to_a_person_and_never_to_a_looser_check()
    {
        Template(water, On(moisture, AtMost(5)));
        await Own(water, On(moisture, AtMost(3)));
        db.FormResponses.Single(answer => answer.FormFieldId == moisture).Value = "about 4";
        db.SaveChanges();
        var undecided = await Generate((assay, true), (look, true));
        Assert.Equal("Acceptance.Undecided", Code(undecided));
        Assert.Contains("Water", undecided.Errors[0].Description);
        Assert.True((await Generate((assay, true), (look, true), (water, true))).IsSuccess);
        var test = CertificateAcceptance.Recorded(response)!.Tests.Single();
        Assert.Equal((LimitOrigin.Specification, AcceptanceVerdict.NeedsReview, true, user), (test.Origin, test.Verdict, test.Complies!.Value, test.DecidedById!.Value));
        Assert.True(Saved(moisture));
    }

    [Fact]
    public async Task Limits_that_are_not_approved_do_not_reach_a_certificate()
    {
        Template(assay, On(result, Range(95, 110)));
        spec.IsVerified = false;
        db.SaveChanges();
        Assert.True((await CertificateAcceptance.Judge(db, response, client))!.SpecificationUnapproved);
        Assert.Equal("Acceptance.SpecificationUnapproved", Code(await Generate((assay, true))));
        Assert.Null(db.Responses.AsNoTracking().Single().AcceptanceSnapshotJson);
    }

    [Fact]
    public async Task Without_typed_limits_the_certificate_is_judged_as_before()
    {
        spec.IsVerified = false;
        db.SaveChanges();
        Assert.True((await Generate((assay, true), (look, false))).IsSuccess);
        Assert.Equal((true, false), (Saved(result), Saved(seen)));
        Assert.Null(response.AcceptanceSnapshotJson);
    }

    [Fact]
    public async Task A_later_change_of_a_limit_does_not_alter_a_submitted_certificate_until_it_is_resubmitted()
    {
        Template(water, On(moisture, AtMost(5)));
        Assert.True((await Generate()).IsSuccess);
        Template(water, On(moisture, AtMost(4)));
        Assert.Equal((AcceptanceVerdict.Complies, "NMT 5%"), (CertificateAcceptance.Recorded(response)!.Tests.Single().Verdict, CertificateAcceptance.Recorded(response)!.Tests.Single().Limits.Single().Text));
        Assert.True(Saved(moisture));

        Grant(PermissionKeys.CanEditRawMaterialCertificateOfAnalysis);
        db.ResponseApprovals.Add(new ResponseApproval { Id = Guid.NewGuid(), ResponseId = response.Id, ApprovalId = Guid.NewGuid(), ApprovalRound = 1, UserId = Guid.NewGuid(), Required = true, ActivatedAt = DateTime.UtcNow });
        db.SaveChanges();
        var saved = await new PendingCertificateService(db, null!, client).Save(response.Id, user, TemplateRepairTestKind.RawMaterial, new(0, "Limit corrected", "", [new() { FormSectionId = water, Complies = true }]));
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Errors[0].Description : null);
        Assert.False(Saved(moisture));
        Assert.Equal((2, "NMT 4%"), (CertificateAcceptance.Recorded(response)!.Tests.Single().Revision, CertificateAcceptance.Recorded(response)!.Tests.Single().Limits.Single().Text));
    }

    [Fact]
    public async Task An_unavailable_calculation_leaves_the_test_to_a_person()
    {
        Template(assay, On(result, Range(95, 110)));
        client.Available = false;
        Assert.Equal((AcceptanceVerdict.NeedsReview, (bool?)null), ((await Judged(assay)).Verdict, (await Judged(assay)).Complies));
    }

    [Theory]
    [InlineData("Complies", AcceptanceVerdict.Complies)]
    [InlineData("\"Do not Comply\"", AcceptanceVerdict.DoesNotComply)]
    [InlineData("{\"value\":\"Complies\",\"label\":\"Complies\"}", AcceptanceVerdict.Complies)]
    [InlineData("Pale", AcceptanceVerdict.NeedsReview)]
    [InlineData("", AcceptanceVerdict.Pending)]
    public async Task A_chosen_answer_is_read_however_it_was_stored(string stored, AcceptanceVerdict verdict)
    {
        Template(look, On(seen, Seen));
        db.FormResponses.Single(answer => answer.FormFieldId == seen).Value = stored;
        db.SaveChanges();
        Assert.Equal(verdict, (await Judged(look)).Verdict);
    }

    [Fact]
    public async Task A_microbial_limit_and_a_template_limit_must_both_be_met()
    {
        Template(growth, On(grown, new() { Kind = AcceptanceRuleKind.Presence, MustBePresent = true }));
        Assert.Equal(AcceptanceVerdict.DoesNotComply, (await Judged(growth)).Verdict);
        db.SpecificationMicrobialLimits.Add(new SpecificationMicrobialLimit { Id = Guid.NewGuid(), MaterialSpecificationId = spec.Id, FormFieldId = grown, Kind = MicrobialLimitKind.Absent, Organism = "escherichia-coli", Quantity = 1, QuantityUnit = "g", Reason = Why });
        spec.MicrobialFormId = form;
        db.SaveChanges();
        // The specification's microbial limit covers the same question, so it decides instead of the template's.
        Assert.Null(await CertificateAcceptance.Judge(db, response, client));
    }

    [Fact]
    public async Task A_test_that_misses_its_microbial_limit_fails_although_its_other_result_complies()
    {
        var count = Guid.NewGuid();
        db.FormFields.Add(new FormField { Id = count, FormSectionId = growth, Question = new Question { Id = Guid.NewGuid(), Label = "Colour", Type = QuestionType.ShortAnswer } });
        db.FormResponses.Add(new FormResponse { Id = Guid.NewGuid(), ResponseId = response.Id, FormFieldId = count, Value = "White" });
        db.SpecificationMicrobialLimits.Add(new SpecificationMicrobialLimit { Id = Guid.NewGuid(), MaterialSpecificationId = spec.Id, FormFieldId = grown, Kind = MicrobialLimitKind.Absent, Organism = "escherichia-coli", Quantity = 1, QuantityUnit = "g", Reason = Why });
        spec.MicrobialFormId = form;
        Template(growth, On(count, new() { Kind = AcceptanceRuleKind.ExpectedAnswer, ExpectedAnswers = ["White"] }));
        Assert.True((await Judged(growth)).Complies);
        db.FormResponses.Single(answer => answer.FormFieldId == grown).Value = "Present";
        db.SaveChanges();
        Assert.False((await Judged(growth)).Complies);
    }

    [Fact]
    public async Task A_limit_a_person_judges_leaves_the_templates_wording_on_the_certificate()
    {
        await Own(look, On(seen, new() { Kind = AcceptanceRuleKind.Descriptive }));
        Assert.Equal("Acceptance.Undecided", Code(await Generate((assay, true))));
        Assert.True((await Generate((assay, true), (look, true), (water, true), (growth, true))).IsSuccess);
        Assert.Empty(CertificateAcceptance.SpecificationTexts(response));
        Assert.Equal(user, CertificateAcceptance.Recorded(response)!.Tests.Single().DecidedById);
    }

    [Fact]
    public async Task A_specification_states_only_its_own_limits_for_the_stage_it_is_written_for()
    {
        Template(water, On(moisture, AtMost(5)));
        await Own(assay, On(result, Range(98, 102)), On(result, Range(90, 110), LimitStage.ShelfLife));
        await Own(look, On(seen, new() { Kind = AcceptanceRuleKind.Descriptive }));
        var stated = Assert.Single(await SpecificationLimitService.Texts(db, Subject.Material, spec.Id));
        Assert.Equal((assay, "98% to 102%"), (stated.FormSectionId, stated.Text));
    }

    [Fact]
    public void In_process_stages_use_in_process_limits_and_shelf_life_limits_never_judge_a_release()
    {
        var release = On(result, Range(95, 105));
        var inProcess = On(result, Range(97, 103), LimitStage.InProcess);
        var shelfLife = On(result, Range(90, 110), LimitStage.ShelfLife);
        Assert.Equal([inProcess], CertificateAcceptance.Applying([release, inProcess, shelfLife], TestStage.Bulk));
        Assert.Equal([release], CertificateAcceptance.Applying([release, shelfLife], TestStage.Intermediate));
        Assert.Equal([release], CertificateAcceptance.Applying([release, inProcess, shelfLife], TestStage.Finished));
        Assert.Equal([release], CertificateAcceptance.Applying([release, inProcess, shelfLife], null));
        Assert.Empty(CertificateAcceptance.Applying([shelfLife], TestStage.Finished));
    }

    [Fact]
    public async Task A_question_under_a_specifications_own_limit_counts_as_limited()
    {
        Assert.False(await FormSectionLimitService.Checks(db, assay, result));
        await Own(assay, On(result, Range(98, 102)));
        Assert.True(await FormSectionLimitService.Checks(db, assay, result));
        await Own(assay);
        Assert.False(await FormSectionLimitService.Checks(db, assay, result));
    }
}
