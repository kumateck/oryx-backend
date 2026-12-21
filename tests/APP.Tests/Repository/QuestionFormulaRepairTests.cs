using System.Text.Json;
using System.Text.Json.Nodes;
using API.Controllers;
using APP.Repository;
using APP.Services.Forms;
using APP.Services.Formulas;
using AutoMapper;
using APP.Utils;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Forms.Request;
using DOMAIN.Entities.Formulas;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

public sealed class QuestionFormulaRepairTests
{
    private sealed class EngineFactAttribute : FactAttribute
    {
        public EngineFactAttribute()
        { if (Environment.GetEnvironmentVariable("ORYX_FORMULA_REPAIR_SERVICE_URL") is null) Skip = "Set ORYX_FORMULA_REPAIR_SERVICE_URL to an isolated local formula engine."; }
    }
    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        { if (Environment.GetEnvironmentVariable("ORYX_FORMULA_REPAIR_TEST_CONNECTION") is null) Skip = "Set ORYX_FORMULA_REPAIR_TEST_CONNECTION to an isolated PostgreSQL server (requires CREATE DATABASE)."; }
    }
    private const string Before = "{\"type\":0,\"expression\":\":a/:b\",\"decimalPlaces\":2}";
    private const string After = "{\"type\":0,\"expression\":\":a/:b*100\",\"decimalPlaces\":2}";
    private sealed class Actor : ICurrentUserService
    {
        public Guid? UserId { get; } = Guid.NewGuid();
        public Guid? DepartmentId { get; } = Guid.NewGuid();
        public string DepartmentType => "Production";
    }
    private sealed class Client : IFormulaCalculationClient
    {
        public bool Available { get; set; } = true;
        public Task<Result<bool>> IsReadyAsync(CancellationToken token = default) => Task.FromResult(Result.Success(Available));
        public Task<Result<FormulaServiceResponse>> ValidateAsync(JsonElement request, CancellationToken token = default) =>
            Task.FromResult(Available ? Result.Success(new FormulaServiceResponse("oryx-formula-service-response-v1", 0, "test", 5, "COMPLETED",
                "test", new string('a', 64), request.GetProperty("definitionHash").GetString(), request.GetProperty("definitionHash").GetString(),
                null, null, null, null, null, [], [], [], [], null, [])) : Result.Failure<FormulaServiceResponse>(Error.Conflict("Test.Unavailable", "Offline")));
        public JsonElement? Evaluated { get; private set; }
        /// <summary>Answers every result of the requested definition with 1.00, echoing the hashes the server checks.</summary>
        public Task<Result<FormulaServiceResponse>> EvaluateAsync(JsonElement request, CancellationToken token = default)
        {
            Evaluated = request.Clone();
            var results = request.GetProperty("definition").GetProperty("results").EnumerateArray()
                .Select(result => new { key = result.GetProperty("key").GetString(), roundedResult = "1.00", displayedResult = "1.00",
                    unit = result.TryGetProperty("unit", out var unit) ? unit.GetString() : null }).ToArray();
            var inputs = JsonSerializer.Deserialize<Dictionary<string, string?>>(request.GetProperty("resolvedInputs").GetRawText())!;
            return Task.FromResult(Result.Success(new FormulaServiceResponse("oryx-formula-service-response-v1", 1, "test", 5, "COMPLETED", "test", new string('a', 64),
                request.GetProperty("definitionHash").GetString(), request.GetProperty("definitionHash").GetString(),
                request.GetProperty("configurationHash").GetString(), request.GetProperty("configurationHash").GetString(),
                FormulaCanonicalJson.HashJson("oryx:formula-resolved-inputs:v1", JsonSerializer.Serialize(inputs), 262144),
                request.GetProperty("configuration").GetProperty("placementKey").GetString(), null, [], [], [], [],
                JsonSerializer.SerializeToElement(new { status = 0, results }), [])));
        }
    }
    private sealed class Fixture : IAsyncDisposable
    {
        public Actor Actor { get; } = new();
        public ApplicationDbContext Db { get; }
        public Client Calculation { get; } = new();
        public QuestionFormulaRepairService Service { get; }
        public Guid Question { get; } = Guid.NewGuid();
        public Guid Field { get; } = Guid.NewGuid();
        public Guid Response { get; } = Guid.NewGuid();
        public Guid Historical { get; } = Guid.NewGuid();
        public Guid Atr { get; } = Guid.NewGuid();
        public Fixture(string? postgres = null)
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>();
            if (postgres is null) options.UseInMemoryDatabase(Guid.NewGuid().ToString(), o => o.EnableNullChecks(false));
            else options.UseNpgsql(postgres);
            Db = new(options.Options, Actor);
            Service = new(Db, Actor, Calculation);
        }
        public async Task Seed(bool includeOpenResponse = true)
        {
            var role = Guid.NewGuid(); var form = Guid.NewGuid(); var section = Guid.NewGuid(); var product = Guid.NewGuid();
            var batch = Guid.NewGuid(); var bmr = Guid.NewGuid(); var step = Guid.NewGuid(); var ard = Guid.NewGuid();
            Db.Departments.Add(new Department { Id = Actor.DepartmentId!.Value, Name = "Tablets", Type = DepartmentType.Production });
            Db.Users.Add(new User { Id = Actor.UserId!.Value, DepartmentId = Actor.DepartmentId, UserName = "repair-operator" });
            Db.Roles.Add(new Role { Id = role, Name = "Assigned repair operator" });
            Db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = Actor.UserId.Value, RoleId = role });
            string[] grants = [PermissionKeys.CanViewQuestions, PermissionKeys.CanRepairQuestionFormula, PermissionKeys.CanRepairTestFormula,
                PermissionKeys.CanStartProductTest, PermissionKeys.CanViewProductAnalyticalTestRequests, PermissionKeys.CanExecuteFormulaResponse];
            for (var i = 0; i < grants.Length; i++)
            {
                Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = i + 1, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = grants[i] });
                Db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = i + 1, Key = grants[i], Type = "Action" });
            }
            Db.Forms.Add(new Form { Id = form, Name = "Assay" });
            Db.FormSections.Add(new FormSection { Id = section, FormId = form, Name = "Results" });
            Db.Questions.Add(new Question { Id = Question, Label = "Assay", Type = QuestionType.Formula });
            Db.QuestionOptions.Add(new QuestionOption { Id = Guid.NewGuid(), QuestionId = Question, Name = Before });
            Db.FormFields.Add(new FormField { Id = Field, FormSectionId = section, QuestionId = Question });
            if (includeOpenResponse)
                Db.Responses.Add(new Response { Id = Response, FormId = form, BatchManufacturingRecordId = bmr, ProductionActivityStepId = step, CreatedById = Actor.UserId });
            Db.Responses.Add(new Response { Id = Historical, FormId = form, CheckedAt = DateTime.UtcNow, Approved = true });
            Db.Products.Add(new Product { Id = product, Name = "Product", DepartmentId = Actor.DepartmentId!.Value });
            Db.ProductionScheduleProducts.Add(new ProductionScheduleProduct { Id = batch, ProductId = product });
            Db.ProductionActivitySteps.Add(new ProductionActivityStep { Id = step });
            Db.BatchManufacturingRecords.Add(new BatchManufacturingRecord
            { Id = bmr, ProductionScheduleProductId = batch, ProductionActivityStepId = step, BatchNumber = "TEST" });
            Db.ProductAnalyticalRawData.Add(new DOMAIN.Entities.ProductAnalyticalRawData.ProductAnalyticalRawData { Id = ard, FormId = form });
            Db.AnalyticalTestRequests.Add(new AnalyticalTestRequest { Id = Atr, ProductionScheduleProductId = batch, BatchManufacturingRecordId = bmr,
                ProductionActivityStepId = step, ChemicalArdId = ard, ArNumber = "AR-TEST", Status = AnalyticalTestStatus.Testing });
            Db.FormAssignees.Add(new FormAssignee { Id = Guid.NewGuid(), FormId = form, BatchManufacturingRecordId = bmr, ProductionActivityStepId = step,
                FieldAssignees = [new FormFieldAssignee { Id = Guid.NewGuid(), FormFieldId = Field, AssigneeId = Actor.UserId }] });
            await Db.SaveChangesAsync();
        }
        /// <summary>Approves <paramref name="definition"/> as the question's effective formula revision.</summary>
        public async Task Approve(string definition, int revision = 2, string? compiled = null, string? definitionHash = null)
        {
            var link = await Db.QuestionFormulaDefinitions.SingleOrDefaultAsync(item => item.QuestionId == Question);
            var formula = link?.FormulaDefinitionId ?? Guid.NewGuid();
            if (link is null)
            {
                Db.FormulaDefinitions.Add(new FormulaDefinition { Id = formula, Key = $"question-{Question:N}", Name = "Assay", PresentationPreset = "legacy" });
                Db.QuestionFormulaDefinitions.Add(new QuestionFormulaDefinition { Id = Guid.NewGuid(), QuestionId = Question, FormulaDefinitionId = formula });
            }
            var active = await Db.FormulaRevisions.SingleOrDefaultAsync(item => item.FormulaDefinitionId == formula && item.Status == FormulaRevisionStatus.Approved);
            if (active is not null)
            {
                active.Status = FormulaRevisionStatus.Retired;
                active.RetiredAt = DateTime.UtcNow;
                Db.FormulaRevisionAudits.Add(FormulaDefinitionMapping.Audit(active, FormulaRevisionStatus.Approved,
                    active.Status, "Superseded", "Test fixture.", Actor.UserId!.Value, Guid.NewGuid()));
                await Db.SaveChangesAsync();
            }
            var row = new FormulaRevision { Id = Guid.NewGuid(), FormulaDefinitionId = formula, Revision = revision,
                Status = FormulaRevisionStatus.Draft, AuthoringPayloadJson = definition,
                AuthoringPayloadHash = LegacyFormulaRepairDefinition.Hash(definition), TestCasesJson = "[]",
                ReleaseEvidenceHash = new string('e', 64), FormulaLanguageVersion = "oryx-formula-v1",
                NumericPolicyVersion = "oryx-decimal-v1-half-up",
                DefinitionJson = compiled ?? "{\"variables\":[],\"results\":[]}", DefinitionHash = definitionHash ?? new string('d', 64) };
            Db.FormulaRevisions.Add(row);
            await Db.SaveChangesAsync();
            // Revisions are created as drafts and move through review, each step with its audit row.
            foreach (var next in new[] { FormulaRevisionStatus.InReview, FormulaRevisionStatus.Approved })
            {
                var prior = row.Status;
                row.Status = next;
                if (next == FormulaRevisionStatus.Approved)
                { row.ApprovedById = Actor.UserId; row.ApprovedAt = DateTime.UtcNow; row.EffectiveAt = DateTime.UtcNow.AddMinutes(-1); }
                Db.FormulaRevisionAudits.Add(FormulaDefinitionMapping.Audit(row, prior, next, next.ToString(), "Test fixture.", Actor.UserId!.Value, Guid.NewGuid()));
                await Db.SaveChangesAsync();
            }
        }
        public async Task PrepareProductStart(bool grant = true)
        {
            var atr = await Db.AnalyticalTestRequests.SingleAsync(item => item.Id == Atr);
            var batch = await Db.ProductionScheduleProducts.SingleAsync(item => item.Id == atr.ProductionScheduleProductId);
            var ard = await Db.ProductAnalyticalRawData.SingleAsync(item => item.Id == atr.ChemicalArdId);
            var procedure = new DOMAIN.Entities.ProductStandardTestProcedures.ProductStandardTestProcedure
            { Id = Guid.NewGuid(), ProductId = batch.ProductId, StpNumber = "STP-TEST" };
            Db.Add(procedure);
            ard.StpId = procedure.Id;
            atr.Status = AnalyticalTestStatus.Assigned;
            if (grant)
            {
                var role = (await Db.UserRoles.SingleAsync(item => item.UserId == Actor.UserId)).RoleId;
                var key = PermissionKeys.CanChangeAnalyticalTestRequestStatus;
                Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = 250, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = key });
                Db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = 250, Key = key, Type = "Action" });
            }
            await Db.SaveChangesAsync();
        }

        /// <summary>Puts the same formula question on the worksheet a second time, assigned to the actor.</summary>
        public async Task<Guid> SecondField()
        {
            var first = await Db.FormFields.Include(f => f.FormSection).SingleAsync(f => f.Id == Field);
            var section = new FormSection { Id = Guid.NewGuid(), FormId = first.FormSection.FormId, Name = "Results (second sample)" };
            var field = new FormField { Id = Guid.NewGuid(), FormSectionId = section.Id, QuestionId = Question };
            Db.FormSections.Add(section); Db.FormFields.Add(field);
            var assignee = await Db.FormAssignees.SingleAsync();
            Db.FormFieldAssignees.Add(new FormFieldAssignee { Id = Guid.NewGuid(), FormAssigneeId = assignee.Id, FormFieldId = field.Id, AssigneeId = Actor.UserId });
            await Db.SaveChangesAsync();
            return field.Id;
        }
        /// <summary>
        /// A raw or packaging material under test on the same worksheet form: its sampling (the material test), material ARD,
        /// the actor's assignment and an open worksheet response. With <paramref name="grantKeys"/>, the actor gets the matching
        /// start-test and goods receipt note view keys.
        /// </summary>
        public async Task<(Guid Sampling, Guid Response)> AddMaterialTest(DOMAIN.Entities.Materials.MaterialKind kind, bool grantKeys,
            DOMAIN.Entities.Materials.Batch.BatchStatus status = DOMAIN.Entities.Materials.Batch.BatchStatus.Testing)
        {
            var form = (await Db.FormFields.Include(field => field.FormSection).SingleAsync(field => field.Id == Field)).FormSection.FormId;
            var material = Guid.NewGuid(); var batch = Guid.NewGuid(); var ard = Guid.NewGuid(); var sampling = Guid.NewGuid(); var response = Guid.NewGuid();
            Db.Materials.Add(new DOMAIN.Entities.Materials.Material { Id = material, Name = kind == DOMAIN.Entities.Materials.MaterialKind.Raw ? "Sucrose" : "Amber bottle", Kind = kind });
            Db.MaterialBatches.Add(new DOMAIN.Entities.Materials.Batch.MaterialBatch { Id = batch, MaterialId = material, BatchNumber = "GRN-1", Status = status });
            Db.MaterialAnalyticalRawData.Add(new DOMAIN.Entities.MaterialARD.MaterialAnalyticalRawData { Id = ard, FormId = form });
            Db.MaterialSamplings.Add(new DOMAIN.Entities.MaterialSampling.MaterialSampling { Id = sampling, MaterialBatchId = batch, ChemicalArdId = ard, ArNumber = "QCD/RM/26/0001" });
            Db.FormAssignees.Add(new FormAssignee { Id = Guid.NewGuid(), FormId = form, MaterialBatchId = batch, MaterialSamplingId = sampling,
                FieldAssignees = [new FormFieldAssignee { Id = Guid.NewGuid(), FormFieldId = Field, AssigneeId = Actor.UserId }] });
            Db.Responses.Add(new Response { Id = response, FormId = form, MaterialBatchId = batch, MaterialSamplingId = sampling, CreatedById = Actor.UserId });
            if (grantKeys)
            {
                var role = (await Db.UserRoles.FirstAsync(item => item.UserId == Actor.UserId)).RoleId;
                string[] keys = kind == DOMAIN.Entities.Materials.MaterialKind.Raw
                    ? [PermissionKeys.CanStartRawMaterialTest, PermissionKeys.CanViewRawMaterialGoodsReceiptNotes]
                    : [PermissionKeys.CanStartPackagingMaterialTest, PermissionKeys.CanViewPackagingMaterialGoodsReceiptNotes];
                for (var i = 0; i < keys.Length; i++)
                {
                    Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = 100 + i, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = keys[i] });
                    Db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = 100 + i, Key = keys[i], Type = "Action" });
                }
            }
            await Db.SaveChangesAsync();
            return (sampling, response);
        }
        public FormulaRepairCandidate Candidate(bool question = true, bool test = true) => new(After, question, test ? [new(Atr, Field)] : []);
        public async Task<ApplyFormulaRepairRequest> Request(FormulaRepairCandidate? candidate = null)
        {
            candidate ??= Candidate(); var preview = await Service.Preview(Question, candidate);
            Assert.True(preview.IsSuccess, preview.Error?.Description);
            Assert.Empty(preview.Value.Blockers);
            return new(candidate, preview.Value.PreviewToken, Guid.NewGuid(), "Correct a confirmed formula configuration error.");
        }
        public ValueTask DisposeAsync() => Db.DisposeAsync();
    }

    [Fact]
    public async Task Product_start_selects_the_approved_formula_once_and_repair_can_adopt_a_later_approval()
    {
        await using var f = new Fixture();
        await f.Seed(includeOpenResponse: false);
        await f.PrepareProductStart();
        await f.Approve(After);
        var active = await f.Db.FormulaRevisions.SingleAsync();
        f.Db.FormulaRevisions.Add(new FormulaRevision
        {
            FormulaDefinitionId = active.FormulaDefinitionId, Revision = 4, Status = FormulaRevisionStatus.Draft,
            AuthoringPayloadJson = Before, DefinitionJson = active.DefinitionJson, DefinitionHash = active.DefinitionHash
        });
        await f.Db.SaveChangesAsync();
        var start = new UpdateAnalyticalTestRequest { Status = AnalyticalTestStatus.Testing };
        var repository = new AnalyticalTestRequestRepository(f.Db, null!, null!);
        var outcome = await repository.UpdateAnalyticalTestRequest(f.Atr, start, f.Actor.UserId!.Value);
        Assert.True(outcome.IsSuccess, outcome.Error?.Description);
        var atr = await f.Db.AnalyticalTestRequests.SingleAsync();
        var startedAt = atr.TestedAt;
        Assert.Equal(After, ProductTestFormulaSelection.Read(atr.FormulaSelectionsJson)[f.Field].Definition);
        Assert.Equal(Before, (await f.Db.QuestionOptions.SingleAsync()).Name);
        Assert.Empty(f.Db.QuestionFormulaRepairs);
        Assert.Single(f.Db.Responses); // Only the historical response exists before the analyst saves.
        var unchanged = await f.Service.Preview(f.Question, new(After, false, [new(f.Atr, f.Field)]));
        Assert.Contains(unchanged.Value.Blockers, blocker => blocker.Contains("already uses this formula"));

        const string newer = "{\"type\":0,\"expression\":\":a/:b*1000\",\"decimalPlaces\":2}";
        await f.Approve(newer, revision: 3);
        Assert.True((await repository.UpdateAnalyticalTestRequest(f.Atr, start, f.Actor.UserId.Value)).IsSuccess);
        Assert.Equal(startedAt, atr.TestedAt);
        var beforeSave = Assert.Single((await f.Service.Context(f.Question, f.Atr)).Value.Tests);
        Assert.Null(beforeSave.ResponseId);
        Assert.Equal(After, beforeSave.CurrentDefinition);

        var mapper = new MapperConfiguration(config =>
        {
            config.CreateMap<Form, FormDto>().ForMember(dto => dto.CreatedBy, options => options.Ignore());
            config.CreateMap<Form, CollectionItemDto>();
            config.CreateMap<FormSection, FormSectionDto>().ForMember(dto => dto.CreatedBy, options => options.Ignore());
            config.CreateMap<FormSection, CollectionItemDto>();
            config.CreateMap<Question, CollectionItemDto>();
            config.CreateMap<FormField, FormFieldDto>().ForMember(dto => dto.CreatedBy, options => options.Ignore());
            config.CreateMap<Question, QuestionDto>().ForMember(dto => dto.CreatedBy, options => options.Ignore());
            config.CreateMap<QuestionOption, QuestionOptionDto>().ForMember(dto => dto.CreatedBy, options => options.Ignore());
        }).CreateMapper();
        var forms = new FormRepository(f.Db, mapper, null!, null!, null!);
        var formId = (await f.Db.Forms.SingleAsync()).Id;
        var draft = new SaveResponseDraftRequest
        {
            FormId = formId, FormFieldId = f.Field, BatchManufacturingRecordId = atr.BatchManufacturingRecordId,
            ProductionActivityStepId = atr.ProductionActivityStepId, Value = "{\"a\":2,\"b\":4}",
            FormulaConfigurationHash = LegacyFormulaRepairDefinition.Hash(Before)
        };
        var stale = await forms.SaveFormResponseDraft(draft, f.Actor.UserId.Value);
        Assert.Equal("Response.FormulaChanged", stale.Error.Code);
        draft.FormulaConfigurationHash = LegacyFormulaRepairDefinition.Hash(After);
        var saved = await forms.SaveFormResponseDraft(draft, f.Actor.UserId.Value);
        Assert.True(saved.IsSuccess, saved.Error?.Description);
        Assert.Equal(After, ReadFormula((await forms.GetForm(formId, saved.Value)).Value));

        var repair = new FormulaRepairCandidate(newer, false, [new(f.Atr, f.Field)]);
        Assert.True((await f.Service.Apply(f.Question, await f.Request(repair))).IsSuccess);
        Assert.Equal(newer, ReadFormula((await forms.GetForm(formId, saved.Value)).Value));
        Assert.Equal(After, ProductTestFormulaSelection.Read(atr.FormulaSelectionsJson)[f.Field].Definition);
    }

    private static string ReadFormula(FormDto form) =>
        Assert.Single(Assert.Single(Assert.Single(form.Sections).Fields).Question.Options).Name;

    [Theory]
    [InlineData(FormulaRevisionStatus.Draft)]
    [InlineData(FormulaRevisionStatus.InReview)]
    public async Task Product_start_keeps_the_formula_in_use_while_an_edit_of_it_is_not_approved(FormulaRevisionStatus status)
    {
        await using var f = new Fixture();
        await f.Seed(includeOpenResponse: false);
        await f.PrepareProductStart();
        // The formula was in use for a month before anyone saved an edit of it.
        (await f.Db.QuestionOptions.SingleAsync()).CreatedAt = DateTime.UtcNow.AddMonths(-1);
        await UnapprovedRevision(f, status, reviewed: false);

        var result = await new AnalyticalTestRequestRepository(f.Db, null!, null!).UpdateAnalyticalTestRequest(f.Atr,
            new UpdateAnalyticalTestRequest { Status = AnalyticalTestStatus.Testing }, f.Actor.UserId!.Value);

        Assert.True(result.IsSuccess, result.Error?.Description);
        var atr = await f.Db.AnalyticalTestRequests.SingleAsync();
        Assert.Equal(AnalyticalTestStatus.Testing, atr.Status);
        var selected = ProductTestFormulaSelection.Read(atr.FormulaSelectionsJson)[f.Field];
        Assert.Equal((null, Before), (selected.RevisionId, selected.Definition));
    }

    private static async Task UnapprovedRevision(Fixture f, FormulaRevisionStatus status, bool reviewed)
    {
        var formula = Guid.NewGuid();
        f.Db.FormulaDefinitions.Add(new FormulaDefinition { Id = formula, Key = $"question-{f.Question:N}", Name = "Assay", PresentationPreset = "legacy" });
        f.Db.QuestionFormulaDefinitions.Add(new QuestionFormulaDefinition { Id = Guid.NewGuid(), QuestionId = f.Question, FormulaDefinitionId = formula });
        var row = new FormulaRevision
        {
            Id = Guid.NewGuid(), FormulaDefinitionId = formula, Revision = 1, Status = FormulaRevisionStatus.Draft, AuthoringPayloadJson = After,
            DefinitionJson = "{}", DefinitionHash = new string('d', 64), ReviewedAt = reviewed ? DateTime.UtcNow : null
        };
        f.Db.FormulaRevisions.Add(row);
        await f.Db.SaveChangesAsync();
        if (status != FormulaRevisionStatus.Draft)
        {
            row.Status = status;
            f.Db.FormulaRevisionAudits.Add(FormulaDefinitionMapping.Audit(row, FormulaRevisionStatus.Draft, status, "SubmittedForReview", "Test fixture.", f.Actor.UserId!.Value, Guid.NewGuid()));
            await f.Db.SaveChangesAsync();
        }
    }

    [Theory]
    [InlineData(FormulaRevisionStatus.Draft, false, "is a draft nobody has submitted")]
    [InlineData(FormulaRevisionStatus.InReview, false, "waiting in Formula Reviews")]
    [InlineData(FormulaRevisionStatus.InReview, true, "waiting in Formula Approvals")]
    public async Task Product_start_says_where_an_unapproved_formula_is_waiting(FormulaRevisionStatus status, bool reviewed, string expected)
    {
        await using var f = new Fixture();
        await f.Seed(includeOpenResponse: false);
        await f.PrepareProductStart();
        await UnapprovedRevision(f, status, reviewed);

        var result = await new AnalyticalTestRequestRepository(f.Db, null!, null!).UpdateAnalyticalTestRequest(f.Atr,
            new UpdateAnalyticalTestRequest { Status = AnalyticalTestStatus.Testing }, f.Actor.UserId!.Value);

        var refusal = Assert.Single(result.Errors);
        Assert.Equal("ATR.FormulaApproval", refusal.Code);
        Assert.Contains(expected, refusal.Description);
        Assert.Contains("Repairing a test does not approve a formula.", refusal.Description);
        Assert.Equal(AnalyticalTestStatus.Assigned, (await f.Db.AnalyticalTestRequests.SingleAsync()).Status);
    }

    private static APP.Repository.FormRepository Templates(Fixture f) => new(f.Db, new AutoMapper.MapperConfiguration(map =>
    {
        map.CreateMap<DOMAIN.Entities.Forms.Request.CreateFormRequest, Form>();
        map.CreateMap<DOMAIN.Entities.Forms.Request.CreateFormSectionRequest, FormSection>();
        map.CreateMap<DOMAIN.Entities.Forms.Request.CreateFormFieldRequest, FormField>();
        map.CreateMap<DOMAIN.Entities.Forms.Request.UpdateFormFieldRequest, FormField>();
        map.CreateMap<DOMAIN.Entities.Forms.Request.CreateFormAssigneeRequest, FormAssignee>();
        map.CreateMap<DOMAIN.Entities.Forms.Request.CreateFormReviewerRequest, FormReviewer>();
    }).CreateMapper(), null!, null!, null!);

    [Fact]
    public async Task A_formula_nobody_approved_cannot_be_put_on_a_template_by_any_route()
    {
        await using var f = new Fixture(); await f.Seed();
        var form = await f.Db.Forms.SingleAsync();
        var section = await f.Db.FormSections.SingleAsync();
        var plain = new Question { Id = Guid.NewGuid(), Label = "Appearance", Type = QuestionType.ShortAnswer };
        var other = new FormField { Id = Guid.NewGuid(), FormSectionId = section.Id, QuestionId = plain.Id };
        f.Db.AddRange(plain, other); await f.Db.SaveChangesAsync();
        // Created with its first draft, as Formula question does.
        await UnapprovedRevision(f, FormulaRevisionStatus.Draft, reviewed: false);
        var user = f.Actor.UserId!.Value;
        var fields = new List<DOMAIN.Entities.Forms.Request.CreateFormFieldRequest> { new() { QuestionId = f.Question } };
        var sections = new DOMAIN.Entities.Forms.Request.CreateFormSectionRequest { Name = "New", Fields = fields };
        var before = await f.Db.FormFields.CountAsync();

        async Task Refused(Func<Task<Error?>> act)
        {
            var error = await act();
            Assert.Equal("Form.FormulaApproval", error?.Code);
            Assert.Contains("\"Assay\" revision 1 is a draft nobody has submitted", error!.Description);
            f.Db.ChangeTracker.Clear();
        }
        await Refused(async () => (await Templates(f).CreateForm(new() { Name = "New template", Sections = [sections] })).Error);
        await Refused(async () => (await Templates(f).AddFormSection(form.Id, sections, user)).Error);
        await Refused(async () => (await Templates(f).AddFormField(section.Id, fields[0], user)).Error);
        await Refused(async () => (await Templates(f).UpdateFormField(other.Id, new() { QuestionId = f.Question }, user)).Error);
        var blank = new Form { Id = Guid.NewGuid(), Name = "Blank" };
        f.Db.Add(blank); await f.Db.SaveChangesAsync();
        await Refused(async () => (await Templates(f).UpdateForm(new() { Name = "Blank", Sections = [sections] }, blank.Id, user)).Error);
        Assert.Equal(before, await f.Db.FormFields.CountAsync());

        // A template that already has the question can still be corrected.
        Assert.True((await Templates(f).UpdateFormField(f.Field, new() { QuestionId = f.Question, Rank = 4 }, user)).IsSuccess);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_approved_formula_or_one_in_use_before_its_edit_can_be_put_on_a_template(bool approved)
    {
        await using var f = new Fixture(); await f.Seed();
        if (approved) await f.Approve(After);
        else
        {
            (await f.Db.QuestionOptions.SingleAsync()).CreatedAt = DateTime.UtcNow.AddMonths(-6);
            await f.Db.SaveChangesAsync();
            await UnapprovedRevision(f, FormulaRevisionStatus.Draft, reviewed: false);
        }
        var section = await f.Db.FormSections.SingleAsync();
        var added = await Templates(f).AddFormField(section.Id, new() { QuestionId = f.Question }, f.Actor.UserId!.Value);
        Assert.True(added.IsSuccess, added.Error?.Description);
    }

    [Fact]
    public async Task Product_start_requires_the_existing_server_permission()
    {
        await using var f = new Fixture();
        await f.Seed();
        await f.PrepareProductStart(grant: false);
        var repository = new AnalyticalTestRequestRepository(f.Db, null!, null!);
        var result = await repository.UpdateAnalyticalTestRequest(f.Atr,
            new UpdateAnalyticalTestRequest { Status = AnalyticalTestStatus.Testing }, f.Actor.UserId!.Value);
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        var atr = await f.Db.AnalyticalTestRequests.SingleAsync();
        Assert.Equal(AnalyticalTestStatus.Assigned, atr.Status);
        Assert.Null(atr.FormulaSelectionsJson);

        var action = typeof(AnalyticalTestRequestController).GetMethod(
            nameof(AnalyticalTestRequestController.UpdateAnalyticalTestRequest), [typeof(Guid), typeof(UpdateAnalyticalTestRequest)])!;
        Assert.Equal(PermissionKeys.CanChangeAnalyticalTestRequestStatus,
            Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(action.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), entry => entry.Key == PermissionKeys.CanChangeAnalyticalTestRequestStatus);
    }

    [PostgresFact]
    public async Task Postgres_serializes_concurrent_product_starts_and_protects_the_captured_formula()
    {
        var admin = new Npgsql.NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ORYX_FORMULA_REPAIR_TEST_CONNECTION"));
        var database = "oryx_formula_start_" + Guid.NewGuid().ToString("N");
        await using var connection = new Npgsql.NpgsqlConnection(admin.ConnectionString);
        await connection.OpenAsync();
        await using (var create = new Npgsql.NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection))
            await create.ExecuteNonQueryAsync();
        var target = new Npgsql.NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = database }.ConnectionString;
        try
        {
            await using var f = new Fixture(target);
            await f.Db.Database.MigrateAsync();
            await using (var seed = await f.Db.Database.BeginTransactionAsync())
            {
                await f.Db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica");
                await f.Seed(includeOpenResponse: false);
                await f.PrepareProductStart();
                await f.Approve(After);
                await seed.CommitAsync();
            }
            f.Db.ChangeTracker.Clear();
            await using var other = new ApplicationDbContext(
                new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(target).Options, f.Actor);
            var start = new UpdateAnalyticalTestRequest { Status = AnalyticalTestStatus.Testing };
            var outcomes = await Task.WhenAll(
                new AnalyticalTestRequestRepository(f.Db, null!, null!).UpdateAnalyticalTestRequest(f.Atr, start, f.Actor.UserId!.Value),
                new AnalyticalTestRequestRepository(other, null!, null!).UpdateAnalyticalTestRequest(f.Atr, start, f.Actor.UserId.Value));
            Assert.All(outcomes, outcome => Assert.True(outcome.IsSuccess, outcome.Error?.Description));

            var atr = await f.Db.AnalyticalTestRequests.AsNoTracking().SingleAsync();
            Assert.Equal(AnalyticalTestStatus.Testing, atr.Status);
            Assert.NotNull(atr.TestedAt);
            Assert.Equal(After, ProductTestFormulaSelection.Read(atr.FormulaSelectionsJson)[f.Field].Definition);
            var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => f.Db.Database.ExecuteSqlRawAsync(
                """UPDATE "AnalyticalTestRequests" SET "FormulaSelectionsJson" = NULL"""));
            Assert.Equal(Npgsql.PostgresErrorCodes.CheckViolation, refused.SqlState);
        }
        finally
        {
            Npgsql.NpgsqlConnection.ClearAllPools();
            await using var drop = new Npgsql.NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task A_raw_material_test_is_listed_repaired_and_recalculated_like_a_product_test()
    {
        await using var f = new Fixture(); await f.Seed(includeOpenResponse: false);
        var (sampling, response) = await f.AddMaterialTest(DOMAIN.Entities.Materials.MaterialKind.Raw, grantKeys: true);

        var context = await f.Service.Context(f.Question, sampling);
        var test = Assert.Single(context.Value.Tests, item => item.AtrId == sampling);
        Assert.True(test.Eligible, test.Blocker);
        Assert.Equal(response, test.ResponseId);
        Assert.StartsWith("QCD/RM/26/0001", test.Label);

        var candidate = new FormulaRepairCandidate(After, false, [new(sampling, f.Field)]);
        Assert.True((await f.Service.Apply(f.Question, await f.Request(candidate))).IsSuccess);
        var pin = Assert.Single(await LegacyFormulaConfigurationReader.Latest(f.Db, [response]));
        Assert.Equal(After, pin.Definition);
        Assert.True(pin.RequiresRecalculation);
        // Saving the material worksheet finds its test and recalculates; here it stops because no readings are saved yet.
        Assert.Contains("readings", Assert.Single(await f.Service.RecalculatePending(response)));
    }

    [Fact]
    public async Task A_packaging_material_test_needs_the_packaging_test_keys_not_the_raw_ones()
    {
        await using var f = new Fixture(); await f.Seed(includeOpenResponse: false);
        var (sampling, _) = await f.AddMaterialTest(DOMAIN.Entities.Materials.MaterialKind.Package, grantKeys: false);
        var role = (await f.Db.UserRoles.FirstAsync(item => item.UserId == f.Actor.UserId)).RoleId;
        f.Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = 200, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = PermissionKeys.CanStartRawMaterialTest });
        f.Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = 201, RoleId = role, ClaimType = AppConstants.Permission, ClaimValue = PermissionKeys.CanViewRawMaterialGoodsReceiptNotes });
        await f.Db.SaveChangesAsync();

        var test = Assert.Single((await f.Service.Context(f.Question, sampling)).Value.Tests, item => item.AtrId == sampling);
        Assert.False(test.Eligible);
        Assert.Contains("CanStartPackagingMaterialTest", test.Blocker);
        Assert.True((await f.Service.Preview(f.Question, new FormulaRepairCandidate(After, false, [new(sampling, f.Field)]))).IsFailure);
    }

    [Fact]
    public async Task A_material_that_is_no_longer_under_test_cannot_be_repaired()
    {
        await using var f = new Fixture(); await f.Seed(includeOpenResponse: false);
        var (sampling, _) = await f.AddMaterialTest(DOMAIN.Entities.Materials.MaterialKind.Raw, grantKeys: true, DOMAIN.Entities.Materials.Batch.BatchStatus.Available);
        var test = Assert.Single((await f.Service.Context(f.Question, sampling)).Value.Tests, item => item.AtrId == sampling);
        Assert.False(test.Eligible);
        Assert.Equal("Only material tests that are assigned or being tested can be repaired.", test.Blocker);
    }

    [Fact]
    public async Task Test_repair_before_any_readings_creates_only_an_empty_draft_and_audited_configuration()
    {
        await using var f = new Fixture(); await f.Seed(includeOpenResponse: false);

        var context = await f.Service.Context(f.Question);
        var test = Assert.Single(context.Value.Tests);
        Assert.True(test.Eligible);
        Assert.Null(test.ResponseId);
        Assert.Single(f.Db.Responses);
        var candidate = f.Candidate(false, true);
        var request = await f.Request(candidate);
        Assert.Single(f.Db.Responses);
        Assert.True((await f.Service.Apply(f.Question, request)).IsSuccess);

        var draft = await f.Db.Responses.SingleAsync(r => r.Id != f.Historical);
        Assert.Empty(f.Db.FormResponses);
        Assert.Null(draft.CheckedAt);
        Assert.False(draft.Approved);
        Assert.Equal(Before, (await f.Db.QuestionOptions.SingleAsync()).Name);
        var pin = Assert.Single(await LegacyFormulaConfigurationReader.Latest(f.Db, [draft.Id]));
        Assert.Equal(After, pin.Definition);
        Assert.True(pin.RequiresRecalculation);
        Assert.Equal(draft.Id, Assert.Single((await f.Service.Apply(f.Question, request)).Value.ResponseIds));
        Assert.Equal(2, await f.Db.Responses.CountAsync());
        Assert.Single(f.Db.QuestionFormulaRepairs);
        Assert.True((await f.Service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash)).IsFailure);
    }

    [Fact]
    public async Task Unsaved_test_repair_rechecks_state_assignment_permission_and_preview_before_creating_a_draft()
    {
        await using var f = new Fixture(); await f.Seed(includeOpenResponse: false);
        var request = await f.Request(f.Candidate(false, true));
        var atr = await f.Db.AnalyticalTestRequests.SingleAsync();
        atr.Status = AnalyticalTestStatus.TestTaken;
        await f.Db.SaveChangesAsync();
        Assert.True((await f.Service.Apply(f.Question, request)).IsFailure);
        Assert.Single(f.Db.Responses);
        atr.Status = AnalyticalTestStatus.Testing;
        await f.Db.SaveChangesAsync();
        request = await f.Request(f.Candidate(false, true));
        var assignment = await f.Db.FormFieldAssignees.SingleAsync();
        assignment.AssigneeId = Guid.NewGuid();
        await f.Db.SaveChangesAsync();
        Assert.Equal(ErrorType.Forbidden, Assert.Single((await f.Service.Apply(f.Question, request)).Errors).Type);
        assignment.AssigneeId = f.Actor.UserId;
        await f.Db.SaveChangesAsync();
        request = await f.Request(f.Candidate(false, true));
        var claim = await f.Db.RoleClaims.SingleAsync(c => c.ClaimValue == PermissionKeys.CanRepairTestFormula);
        f.Db.RoleClaims.Remove(claim);
        await f.Db.SaveChangesAsync();
        Assert.Equal(ErrorType.Forbidden, Assert.Single((await f.Service.Apply(f.Question, request)).Errors).Type);
        Assert.Single(f.Db.Responses);
        Assert.Empty(f.Db.QuestionFormulaRepairs);
    }

    [Fact]
    public async Task A_draft_created_after_preview_requires_a_fresh_review()
    {
        await using var f = new Fixture(); await f.Seed(includeOpenResponse: false);
        var request = await f.Request(f.Candidate(false, true));
        var atr = await f.Db.AnalyticalTestRequests.SingleAsync();
        f.Db.Responses.Add(new Response { Id = f.Response, FormId = (await f.Db.Forms.SingleAsync()).Id,
            BatchManufacturingRecordId = atr.BatchManufacturingRecordId, ProductionActivityStepId = atr.ProductionActivityStepId });
        await f.Db.SaveChangesAsync();
        Assert.Equal("FormulaRepair.StalePreview", (await f.Service.Apply(f.Question, request)).Error.Code);
        Assert.Empty(f.Db.QuestionFormulaRepairs);
    }

    [Fact]
    public async Task An_unrelated_governed_response_does_not_block_repairing_a_legacy_test()
    {
        await using var f = new Fixture(); await f.Seed();
        (await f.Db.Responses.SingleAsync(r => r.Id == f.Historical)).FormRevisionId = Guid.NewGuid();
        await f.Db.SaveChangesAsync();
        Assert.Empty((await f.Service.Context(f.Question)).Value.Blockers);
        var legacyOnly = await f.Request(f.Candidate(false, true));
        Assert.True((await f.Service.Apply(f.Question, legacyOnly)).IsSuccess);
        var shared = await f.Service.Preview(f.Question, f.Candidate(true, false));
        Assert.NotEmpty(shared.Value.Blockers);
    }

    [Fact]
    public async Task Combined_repair_pins_unanswered_history_and_invalidates_only_selected_test()
    {
        await using var f = new Fixture(); await f.Seed();
        var reading = new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field, Value = "{\"a\":\"1.230000\",\"b\":\"2\"}" };
        f.Db.FormResponses.Add(reading); await f.Db.SaveChangesAsync();
        var original = reading.Value; var request = await f.Request();
        Assert.Empty(f.Db.QuestionFormulaRepairs); Assert.Empty(f.Db.LegacyFormulaConfigurationPins);
        var applied = await f.Service.Apply(f.Question, request); Assert.True(applied.IsSuccess, applied.Error?.Description);
        Assert.Equal(After, (await f.Db.QuestionOptions.SingleAsync()).Name);
        Assert.Equal(original, reading.Value); Assert.True(await LegacyFormulaConfigurationReader.Pending(f.Db, await f.Db.Responses.SingleAsync(r => r.Id == f.Response)));
        var pins = await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response, f.Historical]);
        Assert.Equal(Before, pins.Single(p => p.ResponseId == f.Historical).Definition);
        Assert.False(pins.Single(p => p.ResponseId == f.Historical).RequiresRecalculation);
        Assert.Equal(After, pins.Single(p => p.ResponseId == f.Response).Definition);
        Assert.Equal(f.Actor.UserId, (await f.Db.QuestionFormulaRepairs.SingleAsync()).ActorId);
        Assert.True((await f.Db.Responses.SingleAsync(r => r.Id == f.Historical)).Approved);
        var retry = await f.Service.Apply(f.Question, request); Assert.True(retry.IsSuccess); Assert.True(retry.Value.AlreadyApplied);
        Assert.Single(f.Db.QuestionFormulaRepairs);
        Assert.True((await f.Service.Apply(f.Question, request with { Reason = "A changed reason for a reused request." })).IsFailure);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Scopes_change_only_the_reviewed_targets(bool master, bool test)
    {
        await using var f = new Fixture(); await f.Seed();
        var request = await f.Request(f.Candidate(master, test)); Assert.True((await f.Service.Apply(f.Question, request)).IsSuccess);
        Assert.Equal(master ? After : Before, (await f.Db.QuestionOptions.SingleAsync()).Name);
        var pins = await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response, f.Historical]);
        Assert.Equal(test, pins.Single(p => p.ResponseId == f.Response).RequiresRecalculation);
        Assert.Equal(master ? 2 : 1, pins.Count);
    }

    [Fact]
    public async Task Stale_previews_closed_tests_and_revoked_permissions_never_write()
    {
        await using var f = new Fixture(); await f.Seed(); var request = await f.Request();
        var atr = await f.Db.AnalyticalTestRequests.SingleAsync(); atr.Status = AnalyticalTestStatus.TestTaken; await f.Db.SaveChangesAsync();
        Assert.True((await f.Service.Apply(f.Question, request)).IsFailure); Assert.Empty(f.Db.QuestionFormulaRepairs);
        atr.Status = AnalyticalTestStatus.Testing; await f.Db.SaveChangesAsync(); request = await f.Request();
        f.Db.FormResponses.Add(new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field, Value = "{\"a\":\"9\",\"b\":\"2\"}" }); await f.Db.SaveChangesAsync();
        Assert.True((await f.Service.Apply(f.Question, request)).IsFailure); Assert.Empty(f.Db.QuestionFormulaRepairs);
        request = await f.Request(); f.Db.RoleClaims.RemoveRange(f.Db.RoleClaims.Where(c => c.ClaimValue == PermissionKeys.CanRepairTestFormula)); await f.Db.SaveChangesAsync();
        Assert.True((await f.Service.Apply(f.Question, request)).IsFailure); Assert.Empty(f.Db.QuestionFormulaRepairs);
    }

    [Fact]
    public async Task Assignment_and_test_permissions_are_independent_of_repair_permission()
    {
        await using var f = new Fixture(); await f.Seed(); var assignment = await f.Db.FormFieldAssignees.SingleAsync();
        assignment.AssigneeId = Guid.NewGuid(); await f.Db.SaveChangesAsync();
        Assert.True((await f.Service.Preview(f.Question, f.Candidate())).IsFailure);
        // Assigned again, but without the permission to run product tests.
        assignment.AssigneeId = f.Actor.UserId;
        var start = await f.Db.RoleClaims.SingleAsync(claim => claim.ClaimValue == PermissionKeys.CanStartProductTest);
        f.Db.PermissionTypes.RemoveRange(f.Db.PermissionTypes.Where(type => type.RoleClaimId == start.Id)); f.Db.RoleClaims.Remove(start);
        await f.Db.SaveChangesAsync();
        Assert.True((await f.Service.Preview(f.Question, f.Candidate())).IsFailure);
    }

    [Fact]
    public async Task Offline_validation_and_changed_shape_are_blocked_and_audit_is_append_only()
    {
        await using var f = new Fixture(); await f.Seed(); f.Calculation.Available = false;
        Assert.True((await f.Service.Preview(f.Question, f.Candidate())).IsFailure); Assert.Empty(f.Db.QuestionFormulaRepairs);
        f.Calculation.Available = true;
        var changed = await f.Service.Preview(f.Question, f.Candidate() with { Definition = After.Replace("\"decimalPlaces\":2", "\"decimalPlaces\":4") });
        Assert.True(changed.IsSuccess); Assert.NotEmpty(changed.Value.Blockers);
        var request = await f.Request(); Assert.True((await f.Service.Apply(f.Question, request)).IsSuccess);
        (await f.Db.QuestionFormulaRepairs.SingleAsync()).Reason = "Tampered";
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Db.SaveChangesAsync());
    }

    [Fact]
    public async Task Saving_a_repaired_field_is_never_refused_whatever_configuration_the_page_was_opened_with()
    {
        await using var f = new Fixture(); await f.Seed();
        Assert.True((await f.Service.Apply(f.Question, await f.Request())).IsSuccess);
        var response = await f.Db.Responses.SingleAsync(r => r.Id == f.Response);
        var form = (await f.Db.FormFields.Include(x => x.FormSection).SingleAsync(x => x.Id == f.Field)).FormSection.FormId;
        var repository = new APP.Repository.FormRepository(f.Db, null!, null!, null!, null!);
        // A page opened before the repair (old hash) or an older client (no hash) still saves: the field behaves as new.
        foreach (var hash in new[] { null, LegacyFormulaRepairDefinition.Hash(Before) })
        {
            var saved = await repository.SaveFormResponseDraft(new SaveResponseDraftRequest
            {
                ResponseId = f.Response, FormId = form, FormFieldId = f.Field, Value = "{\"a\":\"1\"}", FormulaConfigurationHash = hash,
                BatchManufacturingRecordId = response.BatchManufacturingRecordId, ProductionActivityStepId = response.ProductionActivityStepId,
            }, f.Actor.UserId!.Value);
            Assert.True(saved.IsSuccess, saved.Error?.Description);
        }
        Assert.Equal("{\"a\":\"1\"}", (await f.Db.FormResponses.AsNoTracking().SingleAsync(a => a.ResponseId == f.Response && a.FormFieldId == f.Field)).Value);
    }

    [Fact]
    public async Task Preview_tokens_and_request_ids_are_bound_to_the_operator()
    {
        await using var f = new Fixture(); await f.Seed();
        var request = await f.Request();
        Assert.True((await f.Service.Apply(f.Question, request)).IsSuccess);
        var intruder = new Actor();
        f.Db.Users.Add(new User { Id = intruder.UserId!.Value, DepartmentId = f.Actor.DepartmentId, UserName = "second-operator" });
        f.Db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = intruder.UserId.Value, RoleId = (await f.Db.UserRoles.FirstAsync()).RoleId });
        await f.Db.SaveChangesAsync();
        var other = new QuestionFormulaRepairService(f.Db, intruder, f.Calculation);
        var reused = await other.Apply(f.Question, request);
        Assert.True(reused.IsFailure); Assert.Equal("FormulaRepair.RequestReused", reused.Error.Code);
        // A token reviewed by one operator cannot be applied by another, even with a fresh request ID.
        var candidate = f.Candidate(true, false) with { Definition = After.Replace("*100", "*1000") };
        var preview = await f.Service.Preview(f.Question, candidate); Assert.True(preview.IsSuccess); Assert.Empty(preview.Value.Blockers);
        var stolen = await other.Apply(f.Question, new(candidate, preview.Value.PreviewToken, Guid.NewGuid(), "Apply another operator's preview."));
        Assert.True(stolen.IsFailure); Assert.Equal("FormulaRepair.StalePreview", stolen.Error.Code);
        Assert.Single(f.Db.QuestionFormulaRepairs);
    }

    [Fact]
    public async Task History_names_the_operator_and_evidence_records_invalidated_readings()
    {
        await using var f = new Fixture(); await f.Seed();
        (await f.Db.Users.SingleAsync()).FirstName = "Ama"; (await f.Db.Users.SingleAsync()).LastName = "Mensah";
        f.Db.FormResponses.Add(new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field, Value = "{\"a\":\"1.50\",\"b\":\"3\"}" });
        await f.Db.SaveChangesAsync();
        var preview = await f.Service.Preview(f.Question, f.Candidate());
        var test = Assert.Single(preview.Value.Tests);
        Assert.True(test.HasReadings); Assert.True(test.ConfigurationChanges); Assert.False(test.MissingInputs);
        Assert.Contains("AR-TEST", test.Label);
        Assert.True((await f.Service.Apply(f.Question, await f.Request())).IsSuccess);
        var history = Assert.Single((await f.Service.History(f.Question)).Value);
        Assert.Equal("Ama Mensah", history.ActorName); Assert.True(history.UpdatedQuestion);
        Assert.Equal(1, history.RepairedTests); Assert.Equal(2, history.CapturedTests);
        var evidence = JsonDocument.Parse((await f.Db.QuestionFormulaRepairs.SingleAsync()).EvidenceJson).RootElement;
        Assert.Equal(1, evidence.GetProperty("invalidatedResults").GetArrayLength());
        Assert.Contains("1.50", evidence.GetProperty("preImage").GetProperty("answers")[0].GetProperty("Value").GetString());
        Assert.Equal(LegacyFormulaRepairDefinition.Hash(Before), evidence.GetProperty("definitionBeforeHash").GetString());
    }

    [Fact]
    public async Task Unchanged_question_only_repairs_are_blocked()
    {
        await using var f = new Fixture(); await f.Seed();
        var preview = await f.Service.Preview(f.Question, new(Before, true, []));
        Assert.True(preview.IsSuccess); Assert.NotEmpty(preview.Value.Blockers);
    }

    [Fact]
    public async Task Forms_with_repaired_history_refuse_field_replacement()
    {
        await using var f = new Fixture(); await f.Seed();
        Assert.True((await f.Service.Apply(f.Question, await f.Request())).IsSuccess);
        var repository = new APP.Repository.FormRepository(f.Db, null!, null!, null!, null!);
        var form = await f.Db.Forms.SingleAsync();
        var result = await repository.UpdateForm(new DOMAIN.Entities.Forms.Request.CreateFormRequest { Name = "Assay" }, form.Id, f.Actor.UserId!.Value);
        Assert.True(result.IsFailure); Assert.Equal("Form.FormulaRepairHistory", result.Error.Code);
        Assert.Single(f.Db.FormFields);
    }

    [Fact]
    public async Task Recalculation_follows_correction_returns_and_preserves_each_submitted_worksheet()
    {
        await using var f = new Fixture();
        await f.Seed();
        var db = f.Db;
        var second = await f.SecondField();
        var candidate = new FormulaRepairCandidate(After, false, [new(f.Atr, f.Field), new(f.Atr, second)]);
        Assert.True((await f.Service.Apply(f.Question, await f.Request(candidate))).IsSuccess);
        foreach (var field in new[] { f.Field, second })
            db.FormResponses.Add(new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response,
                FormFieldId = field, Value = "{\"a\":2,\"b\":4}" });
        var key = PermissionKeys.CanReturnProductTestForCorrection;
        db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = 250, RoleId = (await db.UserRoles.SingleAsync()).RoleId,
            ClaimType = AppConstants.Permission, ClaimValue = key });
        db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = 250, Key = key, Type = "Action" });
        db.RoleClaims.RemoveRange(db.RoleClaims.Where(c => c.ClaimValue == PermissionKeys.CanRepairQuestionFormula
            || c.ClaimValue == PermissionKeys.CanRepairTestFormula));
        await db.SaveChangesAsync();
        // Submission looks the step up through its query filter, which needs a live activity and operation.
        var step = await db.ProductionActivitySteps.IgnoreQueryFilters().SingleAsync();
        var activity = new ProductionActivity { Id = Guid.NewGuid() }; var operation = new Operation { Id = Guid.NewGuid(), Name = "Assay" };
        db.AddRange(activity, operation);
        step.ProductionActivityId = activity.Id; step.OperationId = operation.Id;
        await db.SaveChangesAsync();
        var corrections = new TestCorrectionService(db, f.Actor);
        var forms = new FormRepository(db, null!, null!, null!, new FormulaSubmissionService(db, null!, f.Calculation));
        var source = f.Response;
        Assert.Empty(await f.Service.RecalculatePending(source));
        var first = await forms.SubmitFormResponseFinal(source, f.Actor.UserId!.Value);
        Assert.True(first.IsSuccess, string.Join(" ", first.Errors.Select(e => e.Description)));
        for (var cycle = 1; cycle <= 2; cycle++)
        {
            var returned = await corrections.Return(source, TemplateRepairTestKind.Product, new("Check the readings again."));
            Assert.True(returned.IsSuccess, returned.Error?.Description);
            var draft = await db.Responses.SingleAsync(r => r.Id == returned.Value);
            Assert.NotEmpty(await f.Service.RecalculatePending(source));
            Assert.True(await LegacyFormulaConfigurationReader.Pending(db, draft));
            Assert.Empty(await f.Service.RecalculatePending(draft.Id, f.Field));
            Assert.Empty(await f.Service.RecalculatePending(draft.Id));
            Assert.False(await LegacyFormulaConfigurationReader.Pending(db, draft));
            var submitted = await forms.SubmitFormResponseFinal(draft.Id, f.Actor.UserId.Value);
            Assert.True(submitted.IsSuccess, string.Join(" ", submitted.Errors.Select(e => e.Description)));
            Assert.Equal(AnalyticalTestStatus.TestTaken, (await db.AnalyticalTestRequests.SingleAsync()).Status);
            Assert.Equal(2, await db.LegacyFormulaRepairFinalizations.CountAsync(item => item.ResponseId == draft.Id));
            var pins = await LegacyFormulaConfigurationReader.Latest(db, [draft.Id]);
            var evaluations = await db.LegacyFormulaRepairEvaluations.ToListAsync();
            Assert.Equal(2 * (cycle + 1), evaluations.Count);
            Assert.All(pins, pin => Assert.Single(evaluations, evaluation => evaluation.PinId == pin.Id));
            source = draft.Id;
        }
    }

    [Fact]
    public async Task Recalculation_requires_the_execution_permission_even_for_the_assigned_analyst()
    {
        const string key = PermissionKeys.CanExecuteFormulaResponse;
        var action = typeof(FormulaRepairController).GetMethod(nameof(FormulaRepairController.Evaluate))!;
        Assert.Equal(key, Assert.Single(action.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(action.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), entry => entry.Key == key);
        await using var f = new Fixture();
        await f.Seed();
        f.Db.RoleClaims.RemoveRange(f.Db.RoleClaims.Where(c => c.ClaimValue == key));
        await f.Db.SaveChangesAsync();
        var result = await f.Service.Evaluate(new(f.Atr, f.Field), LegacyFormulaRepairDefinition.Hash(After));
        Assert.Equal(ErrorType.Forbidden, result.Error.Type);
        Assert.Empty(f.Db.LegacyFormulaRepairEvaluations);
    }

    [Fact]
    public async Task Unrelated_duplicate_responses_are_a_conflict_only_after_assignment_is_verified()
    {
        await using var f = new Fixture();
        await f.Seed();
        var source = await f.Db.Responses.SingleAsync(r => r.Id == f.Response);
        f.Db.Responses.Add(new Response { Id = Guid.NewGuid(), FormId = source.FormId,
            BatchManufacturingRecordId = source.BatchManufacturingRecordId,
            ProductionActivityStepId = source.ProductionActivityStepId, ReworkSequence = 1 });
        await f.Db.SaveChangesAsync();
        var target = new FormulaRepairTarget(f.Atr, f.Field);
        var conflict = await f.Service.Evaluate(target, LegacyFormulaRepairDefinition.Hash(After));
        Assert.Equal(ErrorType.Conflict, conflict.Error.Type);
        Assert.Contains("more than one", conflict.Error.Description);
        (await f.Db.FormFieldAssignees.SingleAsync()).AssigneeId = Guid.NewGuid();
        await f.Db.SaveChangesAsync();
        Assert.Equal(ErrorType.Forbidden, (await f.Service.Evaluate(target, LegacyFormulaRepairDefinition.Hash(After))).Error.Type);
        Assert.Empty(f.Db.LegacyFormulaRepairEvaluations);
    }

    [Fact]
    public async Task Saving_readings_writes_the_newest_answer_and_recalculation_needs_no_separate_step()
    {
        await using var f = new Fixture(); await f.Seed();
        Assert.True((await f.Service.Apply(f.Question, await f.Request(f.Candidate(false, true)))).IsSuccess);
        var pin = (await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response])).Single();
        var response = await f.Db.Responses.SingleAsync(r => r.Id == f.Response);
        var form = (await f.Db.FormFields.Include(x => x.FormSection).SingleAsync(x => x.Id == f.Field)).FormSection.FormId;
        // Two answer rows for the field (there is no unique index): recalculation reads the newest, so the save must write it.
        var older = new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field, Value = "{}" };
        var newest = new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field, Value = "{}" };
        f.Db.FormResponses.AddRange(older, newest); await f.Db.SaveChangesAsync();
        older.CreatedAt = DateTime.UtcNow.AddHours(-1); newest.CreatedAt = DateTime.UtcNow; await f.Db.SaveChangesAsync();
        var repository = new APP.Repository.FormRepository(f.Db, null!, null!, null!, null!);
        async Task Save(string value) => Assert.True((await repository.SaveFormResponseDraft(new SaveResponseDraftRequest
        {
            ResponseId = f.Response, FormId = form, FormFieldId = f.Field, Value = value, FormulaConfigurationHash = pin.DefinitionHash,
            BatchManufacturingRecordId = response.BatchManufacturingRecordId, ProductionActivityStepId = response.ProductionActivityStepId,
        }, f.Actor.UserId!.Value)).IsSuccess);

        await Save("{\"a\":\"1.23\"}");
        Assert.Equal("{\"a\":\"1.23\"}", (await f.Db.FormResponses.AsNoTracking().SingleAsync(a => a.Id == newest.Id)).Value);
        // Readings still missing: the field stays pending and the reason names the formula, nothing is recorded.
        var missing = await f.Service.RecalculatePending(f.Response, f.Field);
        Assert.Contains(missing, problem => problem.StartsWith("Assay:", StringComparison.Ordinal));
        Assert.Empty(f.Db.LegacyFormulaRepairEvaluations);

        await Save("{\"a\":\"1.23\",\"b\":\"2\"}");
        Assert.Empty(await f.Service.RecalculatePending(f.Response, f.Field));
        Assert.False(await LegacyFormulaConfigurationReader.Pending(f.Db, response));
        // Submission's recalculation finds nothing left to do and records nothing twice.
        Assert.Empty(await f.Service.RecalculatePending(f.Response));
        Assert.Single(f.Db.LegacyFormulaRepairEvaluations);
    }

    [Fact]
    public async Task Recalculation_refuses_stale_configuration_and_incomplete_readings_before_calling_the_engine()
    {
        await using var f = new Fixture(); await f.Seed();
        Assert.True((await f.Service.Apply(f.Question, await f.Request(f.Candidate(false, true)))).IsSuccess);
        var pin = (await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response])).Single();
        var stale = await f.Service.Evaluate(new(f.Atr, f.Field), LegacyFormulaRepairDefinition.Hash(Before));
        Assert.True(stale.IsFailure); Assert.Equal("FormulaRepair.StaleConfiguration", stale.Error.Code);
        var incomplete = await f.Service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash);
        Assert.True(incomplete.IsFailure); // No readings saved; the throwing test engine is never reached.
        (await f.Db.FormFieldAssignees.SingleAsync()).AssigneeId = Guid.NewGuid(); await f.Db.SaveChangesAsync();
        Assert.Equal(ErrorType.Forbidden, (await f.Service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash)).Error.Type);
        Assert.Empty(f.Db.LegacyFormulaRepairEvaluations);
    }

    [PostgresFact]
    public async Task Postgres_repair_can_create_an_empty_test_draft_atomically()
    {
        var admin = new Npgsql.NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ORYX_FORMULA_REPAIR_TEST_CONNECTION"));
        var database = "oryx_formula_unsaved_" + Guid.NewGuid().ToString("N");
        await using var connection = new Npgsql.NpgsqlConnection(admin.ConnectionString);
        await connection.OpenAsync();
        await using (var create = new Npgsql.NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection))
            await create.ExecuteNonQueryAsync();
        var target = new Npgsql.NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = database }.ConnectionString;
        try
        {
            await using var f = new Fixture(target);
            await f.Db.Database.EnsureCreatedAsync();
            await using (var seed = await f.Db.Database.BeginTransactionAsync())
            {
                await f.Db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica");
                await f.Seed(includeOpenResponse: false);
                await seed.CommitAsync();
            }
            var test = Assert.Single((await f.Service.Context(f.Question)).Value.Tests);
            Assert.Null(test.ResponseId);
            var request = await f.Request(f.Candidate(false, true));
            var result = await f.Service.Apply(f.Question, request);
            Assert.True(result.IsSuccess, result.Error?.Description);
            var draft = await f.Db.Responses.SingleAsync(r => r.Id != f.Historical);
            Assert.Equal(draft.Id, Assert.Single(result.Value.ResponseIds));
            Assert.Empty(f.Db.FormResponses);
            Assert.Equal(2, await f.Db.LegacyFormulaConfigurationPins.CountAsync());
            Assert.True((await f.Service.Apply(f.Question, request)).Value.AlreadyApplied);
            Assert.Equal(2, await f.Db.Responses.CountAsync());
        }
        finally
        {
            Npgsql.NpgsqlConnection.ClearAllPools();
            await using var drop = new Npgsql.NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", connection);
            await drop.ExecuteNonQueryAsync();
        }
    }

    [PostgresFact]
    public async Task Postgres_migration_enforces_append_only_history_and_serialises_with_draft_saves()
    {
        var admin = new Npgsql.NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ORYX_FORMULA_REPAIR_TEST_CONNECTION"));
        var database = "oryx_formula_repair_" + Guid.NewGuid().ToString("N");
        await using (var connection = new Npgsql.NpgsqlConnection(admin.ConnectionString))
        { await connection.OpenAsync(); await using var create = new Npgsql.NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection); await create.ExecuteNonQueryAsync(); }
        var target = new Npgsql.NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = database }.ConnectionString;
        try
        {
            await using var f = new Fixture(target);
            await f.Db.Database.MigrateAsync();
            // The fixture omits unrelated parents (BMRs, steps); skip FK checks for the seed only. Everything under test runs normally.
            await using (var seed = await f.Db.Database.BeginTransactionAsync())
            {
                await f.Db.Database.ExecuteSqlRawAsync("SET LOCAL session_replication_role = replica");
                await f.Seed(); await seed.CommitAsync();
            }
            f.Db.ChangeTracker.Clear();
            var request = await f.Request();
            // A formula draft save in flight holds the question lock shared; the repair must wait for it, not interleave.
            await using (var saver = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(target).Options, f.Actor))
            {
                await using var save = await saver.Database.BeginTransactionAsync();
                await LegacyFormulaConfigurationReader.LockQuestion(saver, f.Question, shared: true);
                var blocked = await Assert.ThrowsAnyAsync<Exception>(() => f.Service.Apply(f.Question, request));
                Assert.Contains("55P03", (blocked as Npgsql.PostgresException ?? blocked.InnerException as Npgsql.PostgresException)?.SqlState ?? blocked.ToString());
            }
            Assert.Empty(await f.Db.QuestionFormulaRepairs.AsNoTracking().ToListAsync());
            Assert.Equal(Before, await f.Db.QuestionOptions.AsNoTracking().Select(o => o.Name).SingleAsync());
            var applied = await f.Service.Apply(f.Question, request);
            Assert.True(applied.IsSuccess, applied.Error?.Description);
            Assert.True((await f.Service.Apply(f.Question, request)).Value.AlreadyApplied);
            Assert.Equal(3, await f.Db.LegacyFormulaConfigurationPins.CountAsync());
            foreach (var sql in new[] { "UPDATE \"QuestionFormulaRepairs\" SET \"Reason\" = 'Tampered reason text'",
                         "DELETE FROM \"LegacyFormulaConfigurationPins\"", "TRUNCATE \"LegacyFormulaRepairEvaluations\" CASCADE" })
            {
                var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => f.Db.Database.ExecuteSqlRawAsync(sql));
                Assert.Contains("append-only", refused.MessageText);
            }
            Assert.Equal("Correct a confirmed formula configuration error.", await f.Db.QuestionFormulaRepairs.AsNoTracking().Select(r => r.Reason).SingleAsync());
        }
        finally
        {
            Npgsql.NpgsqlConnection.ClearAllPools();
            await using var connection = new Npgsql.NpgsqlConnection(admin.ConnectionString); await connection.OpenAsync();
            await using var drop = new Npgsql.NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", connection); await drop.ExecuteNonQueryAsync();
        }
    }

    [Theory]
    [InlineData("(:a/:b)*purity")]
    [InlineData(":a/(:b")]
    [InlineData(":a+:b+")]
    [InlineData("process.exit()")]
    public void Invalid_expressions_are_rejected_on_the_server(string expression)
    {
        var candidate = JsonSerializer.Serialize(new { type = 0, expression, decimalPlaces = 2 });
        Assert.NotNull(LegacyFormulaRepairDefinition.Validate(Before, candidate));
    }

    [EngineFact]
    public async Task Real_engine_recalculation_binds_exact_saved_inputs_and_invalidates_after_later_edits()
    {
        await using var f = new Fixture(); await f.Seed();
        var answer = new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field,
            Value = "{\"a\":\"1.230000\",\"b\":\"2\"}" };
        f.Db.FormResponses.Add(answer); await f.Db.SaveChangesAsync();
        var url = new Uri(Environment.GetEnvironmentVariable("ORYX_FORMULA_REPAIR_SERVICE_URL")!);
        using var http = new HttpClient { BaseAddress = url };
        http.DefaultRequestHeaders.Authorization = new("Bearer", "test-only");
        var client = new FormulaCalculationClient(http, new(true, url, "test-only", TimeSpan.FromSeconds(5)));
        var service = new QuestionFormulaRepairService(f.Db, f.Actor, client);
        var preview = await service.Preview(f.Question, f.Candidate()); Assert.True(preview.IsSuccess, preview.Error?.Description);
        Assert.Empty(preview.Value.Blockers);
        var applied = await service.Apply(f.Question, new(f.Candidate(), preview.Value.PreviewToken, Guid.NewGuid(), "Confirmed against the controlled arithmetic example."));
        Assert.True(applied.IsSuccess, applied.Error?.Description);
        var pin = (await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response])).Single();
        var response = await f.Db.Responses.SingleAsync(r => r.Id == f.Response);
        var evaluated = await service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash);
        Assert.True(evaluated.IsSuccess, evaluated.Error?.Description);
        Assert.False(await LegacyFormulaConfigurationReader.Pending(f.Db, response));
        Assert.Contains("61.50", (await f.Db.LegacyFormulaRepairEvaluations.SingleAsync()).ResultsJson);
        Assert.Equal(evaluated.Value, (await service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash)).Value);
        answer.Value = "{\"a\":\"9.000000\",\"b\":\"0\"}"; await f.Db.SaveChangesAsync();
        Assert.True(await LegacyFormulaConfigurationReader.Pending(f.Db, response));
        Assert.True((await service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash)).IsFailure);
        Assert.Single(f.Db.LegacyFormulaRepairEvaluations);
        var repository = new APP.Repository.FormRepository(f.Db, null!, null!, null!, null!);
        var finalize = await repository.SubmitFormResponseFinal(response.Id, f.Actor.UserId!.Value);
        Assert.True(finalize.IsFailure); Assert.Equal("FormulaRepair.RecalculationRequired", finalize.Error.Code);
    }

    [EngineFact]
    public async Task Real_engine_recalculates_an_approved_repair_with_weight_inputs_and_a_percentage_result()
    {
        await using var f = new Fixture(); await f.Seed();
        var url = new Uri(Environment.GetEnvironmentVariable("ORYX_FORMULA_REPAIR_SERVICE_URL")!);
        using var http = new HttpClient { BaseAddress = url };
        http.DefaultRequestHeaders.Authorization = new("Bearer", "test-only");
        var client = new FormulaCalculationClient(http, new(true, url, "test-only", TimeSpan.FromSeconds(5)));
        var validationRequest = JsonNode.Parse(LegacyFormulaRepairDefinition.ValidationRequest(After).GetRawText())!;
        var definition = validationRequest["definition"]!;
        foreach (var variable in definition["variables"]!.AsArray()) variable!["unit"] = "g";
        foreach (var result in definition["results"]!.AsArray()) result!["unit"] = "%";
        // Changing the definition's units changes its executable hash. Ask the independent engine for that hash,
        // then validate the corrected request before recording it as an approved revision in this fixture.
        var identified = await client.ValidateAsync(JsonSerializer.SerializeToElement(validationRequest));
        Assert.True(identified.IsSuccess, identified.Error?.Description);
        Assert.NotNull(identified.Value.ComputedDefinitionHash);
        validationRequest["definitionHash"] = identified.Value.ComputedDefinitionHash;
        var validated = await client.ValidateAsync(JsonSerializer.SerializeToElement(validationRequest));
        Assert.True(validated.IsSuccess, validated.Error?.Description);
        Assert.Equal(5, validated.Value.Status);
        await f.Approve(After, compiled: definition.ToJsonString(), definitionHash: validated.Value.ComputedDefinitionHash);
        var candidate = new FormulaRepairCandidate(After, false, [new(f.Atr, f.Field)]);
        Assert.True((await f.Service.Apply(f.Question, await f.Request(candidate))).IsSuccess);
        var answer = new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field,
            Value = "{\"a\":\"2\",\"b\":\"4\"}" };
        f.Db.FormResponses.Add(answer); await f.Db.SaveChangesAsync();
        var pin = (await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response])).Single();
        var service = new QuestionFormulaRepairService(f.Db, f.Actor, client);

        var evaluated = await service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash);

        Assert.True(evaluated.IsSuccess, evaluated.Error?.Description);
        var execution = await f.Db.LegacyFormulaRepairEvaluations.SingleAsync();
        Assert.Contains("50.00", execution.ResultsJson);
        using var evidence = JsonDocument.Parse(execution.EvidenceJson);
        var engineResult = Assert.Single(evidence.RootElement.GetProperty("evaluation").GetProperty("results").EnumerateArray());
        Assert.Equal("%", engineResult.GetProperty("unit").GetString());
        Assert.Equal("50.00", engineResult.GetProperty("displayedResult").GetString());
        Assert.Equal("{\"a\":\"2\",\"b\":\"4\"}", answer.Value);
        Assert.False(await LegacyFormulaConfigurationReader.Pending(f.Db, await f.Db.Responses.SingleAsync(r => r.Id == f.Response)));
    }

    [EngineFact]
    public async Task Universal_assay_matches_the_real_engine_for_each_samples_own_weight()
    {
        var raw = """
            {"type":3,"expression":"(:sampleAvg/:standardAvg)*(:standardInput.wt/:sampleInput.wt)*(:wt/:ml*5*1000/:cl)*:purity",
            "decimalPlaces":2,"standardInTable":true,"noOfSamples":2,"standardInputs":[{"key":"wt"}],"sampleInputs":[[{"key":"wt"}],[{"key":"wt"}]],
            "manualVarLabels":{"wt":"Weight per ml","ml":"Volume","cl":"Claim","purity":"Purity"}}
            """;
        var values = """
            {"standardInputs":{"wt":"1"},"sampleInputs":[{"wt":"2"},{"wt":"4"}],"tableData":[["100","110","90"]],
            "manualVars":{"wt":{"raw":"2","evaluated":2},"ml":{"raw":"10","evaluated":10},"cl":{"raw":"5","evaluated":5},"purity":{"raw":"0.98","evaluated":0.98}}}
            """;
        Assert.Null(LegacyFormulaRepairDefinition.Validate(raw, raw));
        var compiled = LegacyFormulaRepairDefinition.Compile(raw);
        var url = new Uri(Environment.GetEnvironmentVariable("ORYX_FORMULA_REPAIR_SERVICE_URL")!);
        using var http = new HttpClient { BaseAddress = url };
        http.DefaultRequestHeaders.Authorization = new("Bearer", "test-only");
        var client = new FormulaCalculationClient(http, new(true, url, "test-only", TimeSpan.FromSeconds(5)));
        var validated = await client.ValidateAsync(LegacyFormulaRepairDefinition.ValidationRequest(raw));
        Assert.True(validated.IsSuccess); Assert.Equal(5, validated.Value.Status); Assert.Equal(compiled.Hash, validated.Value.ComputedDefinitionHash);
        var inputs = LegacyFormulaRepairDefinition.ResolveInputs(raw, values);
        Assert.Equal("2", inputs["sampleInput1.wt"]); Assert.Equal("4", inputs["sampleInput2.wt"]);
        Assert.Equal("110", inputs["sample1Avg"]); Assert.Equal("90", inputs["sample2Avg"]);
        Assert.Equal("0.98", inputs["purity"]);
    }

    [Fact]
    public async Task Context_offers_the_approved_revision_and_each_test_s_current_formula()
    {
        await using var f = new Fixture(); await f.Seed();
        await f.Approve(After, revision: 3);

        var context = await f.Service.Context(f.Question, f.Atr);

        Assert.True(context.IsSuccess);
        Assert.Equal(After, context.Value.ApprovedDefinition);
        Assert.Equal(3, context.Value.ApprovedRevision);
        Assert.Equal(Before, context.Value.Definition);
        Assert.Equal(Before, Assert.Single(context.Value.Tests).CurrentDefinition);
    }

    [Fact]
    public async Task With_an_approved_revision_only_that_formula_can_be_applied()
    {
        await using var f = new Fixture(); await f.Seed();
        await f.Approve(After);
        const string typed = "{\"type\":0,\"expression\":\":a/:b*10\",\"decimalPlaces\":2}";

        var other = await f.Service.Preview(f.Question, new(typed, false, [new(f.Atr, f.Field)]));
        var approved = await f.Service.Preview(f.Question, new(After, false, [new(f.Atr, f.Field)]));

        Assert.Contains(other.Value.Blockers, text => text.Contains("approved revision 2"));
        Assert.Empty(approved.Value.Blockers);
    }

    [Fact]
    public async Task One_repair_fixes_every_field_of_the_formula_on_the_worksheet()
    {
        await using var f = new Fixture(); await f.Seed(includeOpenResponse: false);
        var second = await f.SecondField();

        var context = await f.Service.Context(f.Question, f.Atr);
        Assert.Equal(2, context.Value.Tests.Count(test => test.AtrId == f.Atr && test.Eligible));
        var request = await f.Request(new(After, false, [new(f.Atr, f.Field), new(f.Atr, second)]));
        Assert.True((await f.Service.Apply(f.Question, request)).IsSuccess);

        var draft = await f.Db.Responses.SingleAsync(r => r.Id != f.Historical);
        var pins = await LegacyFormulaConfigurationReader.Latest(f.Db, [draft.Id]);
        Assert.Equal(new[] { f.Field, second }.Order(), pins.Select(pin => pin.FormFieldId).Order());
        Assert.All(pins, pin => Assert.Equal(After, pin.Definition));
    }

    [Fact]
    public async Task The_opened_test_explains_why_a_field_cannot_be_repaired()
    {
        await using var f = new Fixture(); await f.Seed();
        // The field is assigned to someone else on this test.
        foreach (var assignee in f.Db.FormFieldAssignees) assignee.AssigneeId = Guid.NewGuid();
        await f.Db.SaveChangesAsync();

        var listed = await f.Service.Context(f.Question);
        var opened = await f.Service.Context(f.Question, f.Atr);

        Assert.Empty(listed.Value.Tests);
        var test = Assert.Single(opened.Value.Tests);
        Assert.False(test.Eligible);
        Assert.Equal("You are not assigned to this field on this test.", test.Blocker);
    }

    [Fact]
    public async Task An_approved_revision_may_carry_settings_the_original_option_never_had()
    {
        await using var f = new Fixture(); await f.Seed();
        // The formula editor stores variable scopes; a hand-typed repair may not change them, the approved revision may.
        const string edited = "{\"type\":0,\"expression\":\":a/:b*100\",\"decimalPlaces\":2,\"variableScopes\":{}}";

        var typed = await f.Service.Preview(f.Question, new(edited, false, [new(f.Atr, f.Field)]));
        Assert.Contains(typed.Value.Blockers, text => text.EndsWith("Changed: variableScopes."));

        await f.Approve(edited);
        var approved = await f.Service.Preview(f.Question, new(edited, false, [new(f.Atr, f.Field)]));
        Assert.Empty(approved.Value.Blockers);
    }

    [Fact]
    public async Task An_approved_revision_replaces_the_test_s_formula_however_different_it_is()
    {
        await using var f = new Fixture(); await f.Seed();
        // A different type, inputs and precision: the approved revision still overrides what the test has.
        const string universal = "{\"type\":3,\"expression\":\":standardWeight/:sampleWeight*:purity\",\"decimalPlaces\":4,"
            + "\"manualVarLabels\":{\"standardWeight\":\"Standard weight\",\"sampleWeight\":\"Sample weight\",\"purity\":\"Purity\"}}";
        await f.Approve(universal);

        var request = await f.Request(new(universal, false, [new(f.Atr, f.Field)]));
        Assert.True((await f.Service.Apply(f.Question, request)).IsSuccess);

        var pin = (await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response])).Single(item => item.FormFieldId == f.Field);
        Assert.Equal(universal, pin.Definition);
        Assert.True(pin.RequiresRecalculation);
    }

    [Fact]
    public async Task An_assigned_analyst_repairs_another_department_s_product_and_sees_a_plain_label()
    {
        await using var f = new Fixture(); await f.Seed();
        // QC analysts are assigned to fields on every department's products, as on the worksheet itself.
        foreach (var product in f.Db.Products) product.DepartmentId = Guid.NewGuid();
        foreach (var section in f.Db.FormSections) section.Name = "<p><span style=\"color: black;\"><strong>Assay: </strong>Constituted &amp; stored</span></p>";
        await f.Db.SaveChangesAsync();

        var test = Assert.Single((await f.Service.Context(f.Question, f.Atr)).Value.Tests);

        Assert.True(test.Eligible, test.Blocker);
        Assert.Equal("AR-TEST · Assay: Constituted & stored", test.Label);
    }

    [Fact]
    public async Task The_approved_revision_replaces_the_readings_and_is_calculated_with_its_own_definition()
    {
        await using var f = new Fixture(); await f.Seed();
        f.Db.FormResponses.Add(new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field, Value = "{\"a\":\"9\",\"b\":\"3\",\"results\":[\"3\"]}" });
        await f.Db.SaveChangesAsync();
        // Named expressions and an averaged result: structures only the revision's compiled definition can calculate.
        const string approved = "{\"type\":0,\"expression\":\":ratio*100\",\"namedExpressions\":[{\"name\":\"ratio\",\"expression\":\":a/:b\"}],\"averageAllResults\":true}";
        const string compiled = "{\"formulaLanguageVersion\":\"oryx-formula-v1\",\"numericPolicyVersion\":\"oryx-decimal-v1-half-up\","
            + "\"variables\":[{\"key\":\"a\"},{\"key\":\"b\"}],\"derivedExpressions\":[{\"key\":\"ratio\",\"expression\":\":a/:b\"}],"
            + "\"results\":[{\"key\":\"sample1\",\"expression\":\":ratio*100\"},{\"key\":\"average\",\"expression\":\":ratio*100\"}]}";
        await f.Approve(approved, compiled: compiled);

        var preview = await f.Service.Preview(f.Question, new(approved, false, [new(f.Atr, f.Field)]));
        Assert.Empty(preview.Value.Blockers);
        Assert.Contains(preview.Value.MissingInputs, text => text.Contains("readings are cleared"));
        var request = new ApplyFormulaRepairRequest(new(approved, false, [new(f.Atr, f.Field)]), preview.Value.PreviewToken, Guid.NewGuid(), "Apply the approved assay revision.");
        Assert.True((await f.Service.Apply(f.Question, request)).IsSuccess);

        // The field starts again as if new: its old answer is removed (kept soft-deleted for the audit trail, and in the
        // repair evidence), so nothing is shown or calculated until readings are entered again.
        var removed = await f.Db.FormResponses.IgnoreQueryFilters().SingleAsync(a => a.ResponseId == f.Response);
        Assert.NotNull(removed.DeletedAt);
        Assert.Equal(f.Actor.UserId, removed.LastDeletedById);
        Assert.Empty(f.Db.FormResponses.Where(a => a.ResponseId == f.Response));
        Assert.Contains("\\u00229\\u0022", (await f.Db.QuestionFormulaRepairs.SingleAsync()).EvidenceJson.Replace("\\\"", "\\u0022"));
        var pin = (await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response])).Single();
        Assert.Equal(approved, pin.Definition);
        Assert.True((await f.Service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash)).IsFailure);

        // An ordinary save writes a fresh answer, and the server calculates it in the same step.
        var response = await f.Db.Responses.SingleAsync(r => r.Id == f.Response);
        var form = (await f.Db.FormFields.Include(x => x.FormSection).SingleAsync(x => x.Id == f.Field)).FormSection.FormId;
        var repository = new APP.Repository.FormRepository(f.Db, null!, null!, null!, null!);
        Assert.True((await repository.SaveFormResponseDraft(new SaveResponseDraftRequest
        {
            ResponseId = f.Response, FormId = form, FormFieldId = f.Field, Value = "{\"a\":\"2\",\"b\":\"4\"}", FormulaConfigurationHash = pin.DefinitionHash,
            BatchManufacturingRecordId = response.BatchManufacturingRecordId, ProductionActivityStepId = response.ProductionActivityStepId,
        }, f.Actor.UserId!.Value)).IsSuccess);
        var fresh = await f.Db.FormResponses.AsNoTracking().SingleAsync(a => a.ResponseId == f.Response);
        Assert.NotEqual(removed.Id, fresh.Id);
        Assert.Empty(await f.Service.RecalculatePending(f.Response, f.Field));
        Assert.False(await LegacyFormulaConfigurationReader.Pending(f.Db, response));
        var sent = f.Calculation.Evaluated!.Value;
        Assert.Equal(new string('d', 64), sent.GetProperty("definitionHash").GetString());
        Assert.Equal(2, sent.GetProperty("definition").GetProperty("results").GetArrayLength());
        Assert.Equal("2", sent.GetProperty("resolvedInputs").GetProperty("a").GetString());
        Assert.Equal("4", sent.GetProperty("resolvedInputs").GetProperty("b").GetString());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("g", "%")]
    [InlineData("mg", "mg/mL")]
    public async Task Approved_repair_placement_preserves_input_and_result_units(string? inputUnit, string? resultUnit)
    {
        await using var f = new Fixture(); await f.Seed();
        var definition = JsonNode.Parse(LegacyFormulaRepairDefinition.Compile(After).Definition.GetRawText())!;
        foreach (var variable in definition["variables"]!.AsArray()) variable!["unit"] = inputUnit;
        foreach (var result in definition["results"]!.AsArray()) result!["unit"] = resultUnit;
        await f.Approve(After, compiled: definition.ToJsonString());
        var candidate = new FormulaRepairCandidate(After, false, [new(f.Atr, f.Field)]);
        Assert.True((await f.Service.Apply(f.Question, await f.Request(candidate))).IsSuccess);
        f.Db.FormResponses.Add(new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field,
            Value = "{\"a\":\"2\",\"b\":\"4\"}" });
        await f.Db.SaveChangesAsync();
        var pin = (await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response])).Single();

        var evaluated = await f.Service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash);

        Assert.True(evaluated.IsSuccess, evaluated.Error?.Description);
        var sent = f.Calculation.Evaluated!.Value;
        var configuration = sent.GetProperty("configuration");
        Assert.All(configuration.GetProperty("bindings").EnumerateArray(), binding =>
            Assert.Equal(inputUnit, binding.GetProperty("source").GetProperty("unit").GetString()));
        Assert.All(configuration.GetProperty("resultTargets").EnumerateArray(), target =>
            Assert.Equal(resultUnit, target.GetProperty("unit").GetString()));
        Assert.Equal("2", sent.GetProperty("resolvedInputs").GetProperty("a").GetString());
        Assert.Equal("4", sent.GetProperty("resolvedInputs").GetProperty("b").GetString());
        Assert.False(await LegacyFormulaConfigurationReader.Pending(f.Db, await f.Db.Responses.SingleAsync(r => r.Id == f.Response)));
    }

    [Fact]
    public async Task A_recalculated_repair_result_becomes_final_with_the_submission_that_uses_it()
    {
        await using var f = new Fixture(); await f.Seed();
        var answer = new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field, Value = "{\"a\":\"9\",\"b\":\"3\"}" };
        f.Db.FormResponses.Add(answer);
        await f.Db.SaveChangesAsync();
        const string approved = "{\"type\":0,\"expression\":\":a/:b\"}";
        await f.Approve(approved, compiled: "{\"variables\":[{\"key\":\"a\"},{\"key\":\"b\"}],\"results\":[{\"key\":\"sample1\",\"expression\":\":a/:b\"}]}");
        var preview = await f.Service.Preview(f.Question, new(approved, false, [new(f.Atr, f.Field)]));
        Assert.True((await f.Service.Apply(f.Question, new(new(approved, false, [new(f.Atr, f.Field)]), preview.Value.PreviewToken, Guid.NewGuid(), "Apply the approved revision."))).IsSuccess);
        // The repair removed the old answer; the analyst's readings arrive as a fresh one.
        answer = new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field, Value = "{\"a\":\"2\",\"b\":\"4\"}" };
        f.Db.FormResponses.Add(answer);
        await f.Db.SaveChangesAsync();
        var pin = (await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response])).Single();
        Assert.True((await f.Service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash)).IsSuccess);

        async Task<FormResponseDto> Read()
        {
            var dto = new FormResponseDto { Id = answer.Id, FormField = new FormFieldDto { Question = new QuestionDto() } };
            await LegacyFormulaConfigurationReader.Attach(f.Db, [await f.Db.FormResponses.AsNoTracking().SingleAsync(a => a.Id == answer.Id)], [dto]);
            return dto;
        }

        var draft = await Read();
        Assert.True(draft.FormulaRepairEvaluated);
        Assert.False(draft.FormulaResultFinalized);

        var response = await f.Db.Responses.SingleAsync(r => r.Id == f.Response);
        await LegacyFormulaConfigurationReader.Finalize(f.Db, response, f.Actor.UserId!.Value);
        await f.Db.SaveChangesAsync();
        // Finalizing again (a retried submission) records nothing new.
        await LegacyFormulaConfigurationReader.Finalize(f.Db, response, f.Actor.UserId!.Value);
        await f.Db.SaveChangesAsync();

        Assert.True((await Read()).FormulaResultFinalized);
        var record = Assert.Single(f.Db.LegacyFormulaRepairFinalizations);
        Assert.Equal(f.Response, record.ResponseId);
        Assert.Equal((await f.Db.LegacyFormulaRepairEvaluations.SingleAsync()).Id, record.EvaluationId);
    }

    [Fact]
    public async Task A_newly_approved_formula_is_used_when_the_same_readings_are_recalculated()
    {
        await using var f = new Fixture();
        await f.Seed();
        const string definition = """{"type":2,"expression":"{\"mode\":\"capsule\",\"sampleCount\":2,\"nominal\":6}"}""";
        const string fourResults = """
            {"variables":[{"key":"capsulesWeight"},{"key":"shellsWeight"},{"key":"minimumContentWeight"},{"key":"maximumContentWeight"}],
             "results":[{"key":"contentWeight","expression":":capsulesWeight - :shellsWeight"}]}
            """;
        const string withAverage = """
            {"variables":[{"key":"capsulesWeight"},{"key":"shellsWeight"},{"key":"minimumContentWeight"},{"key":"maximumContentWeight"}],
             "results":[{"key":"contentWeight","expression":":capsulesWeight - :shellsWeight"},
             {"key":"averageContentWeight","expression":"(:capsulesWeight - :shellsWeight) / 2"}]}
            """;
        await f.Approve(definition, compiled: fourResults, definitionHash: new string('a', 64));
        var candidate = new FormulaRepairCandidate(definition, false, [new(f.Atr, f.Field)]);
        Assert.True((await f.Service.Apply(f.Question, await f.Request(candidate))).IsSuccess);
        f.Db.FormResponses.Add(new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field,
            Value = """{"inputs":{"bulkCapsules":"17","bulkShells":"4","capsWts":["8","9"],"shellWts":["1","3"]}}""" });
        await f.Db.SaveChangesAsync();
        Assert.Empty(await f.Service.RecalculatePending(f.Response));
        var response = await f.Db.Responses.SingleAsync(item => item.Id == f.Response);
        Assert.False(await LegacyFormulaConfigurationReader.Pending(f.Db, response));

        // A revision approved afterwards makes the same readings stale until they are calculated with it.
        await f.Approve(definition, revision: 3, compiled: withAverage, definitionHash: new string('b', 64));
        Assert.True(await LegacyFormulaConfigurationReader.Pending(f.Db, response));
        Assert.Empty(await f.Service.RecalculatePending(f.Response));
        Assert.False(await LegacyFormulaConfigurationReader.Pending(f.Db, response));

        var evaluations = await f.Db.LegacyFormulaRepairEvaluations.OrderBy(item => item.EvaluatedAt).ToListAsync();
        Assert.Equal([new string('a', 64), new string('b', 64)], evaluations.Select(item => item.BasisHash));
        Assert.Contains("averageContentWeight", evaluations[1].ResultsJson);
        Assert.DoesNotContain("averageContentWeight", evaluations[0].ResultsJson);
        // Recalculating again reuses the result made with the current revision.
        Assert.Empty(await f.Service.RecalculatePending(f.Response));
        Assert.Equal(2, await f.Db.LegacyFormulaRepairEvaluations.CountAsync());
    }

    [Fact]
    public async Task An_approved_capsule_repair_recalculates_saved_weights_and_ignores_archived_placements()
    {
        await using var f = new Fixture();
        await f.Seed();
        var archived = await f.SecondField();
        const string definition = """{"type":2,"expression":"{\"mode\":\"capsule\",\"sampleCount\":2,\"nominal\":6}"}""";
        const string compiled = """
            {"variables":[{"key":"capsulesWeight"},{"key":"shellsWeight"},
             {"key":"minimumContentWeight"},{"key":"maximumContentWeight"}],
             "results":[{"key":"contentWeight","expression":":capsulesWeight - :shellsWeight"},
             {"key":"range","expression":":maximumContentWeight - :minimumContentWeight"}]}
            """;
        await f.Approve(definition, compiled: compiled);
        var candidate = new FormulaRepairCandidate(definition, false, [new(f.Atr, f.Field), new(f.Atr, archived)]);
        Assert.True((await f.Service.Apply(f.Question, await f.Request(candidate))).IsSuccess);
        (await f.Db.FormFields.SingleAsync(field => field.Id == archived)).DeletedAt = DateTime.UtcNow;
        var answer = new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field,
            Value = """{"inputs":{"bulkCapsules":"17","bulkShells":"4","capsWts":["8","9"],"shellWts":["1",""]}}""" };
        f.Db.FormResponses.Add(answer);
        await f.Db.SaveChangesAsync();

        var problem = Assert.Single(await f.Service.RecalculatePending(f.Response));
        Assert.Contains("minimumContentWeight", problem);
        Assert.Null(f.Calculation.Evaluated);

        answer.Value = """{"inputs":{"bulkCapsules":"17","bulkShells":"4","capsWts":["8","9"],"shellWts":["1","3"]},"results":{"maxContent":999}}""";
        await f.Db.SaveChangesAsync();
        Assert.Empty(await f.Service.RecalculatePending(f.Response));
        var inputs = f.Calculation.Evaluated!.Value.GetProperty("resolvedInputs");
        Assert.Equal("17", inputs.GetProperty("capsulesWeight").GetString());
        Assert.Equal("4", inputs.GetProperty("shellsWeight").GetString());
        Assert.Equal("6", inputs.GetProperty("minimumContentWeight").GetString());
        Assert.Equal("7", inputs.GetProperty("maximumContentWeight").GetString());
        var response = await f.Db.Responses.SingleAsync(item => item.Id == f.Response);
        Assert.False(await LegacyFormulaConfigurationReader.Pending(f.Db, response));
        await LegacyFormulaConfigurationReader.Finalize(f.Db, response, f.Actor.UserId!.Value);
        await f.Db.SaveChangesAsync();
        Assert.Single(f.Db.LegacyFormulaRepairFinalizations);
        Assert.Equal(2, (await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response])).Count);
    }

    [Theory]
    [InlineData("tablet")]
    [InlineData("tube")]
    public void Uniformity_repair_uses_individual_weights_from_the_configured_sample(string mode)
    {
        var definition = $$"""{"type":2,"mode":"{{mode}}","sampleCount":" 2 "}""";
        var inputs = LegacyFormulaRepairDefinition.ResolveInputs(definition,
            """{"inputs":{"bulkTotal":20,"indWts":[11,"9",100]}}""",
            ["combinedWeight", "minimumWeight", "maximumWeight"], null);
        Assert.Equal("20", inputs["combinedWeight"]);
        Assert.Equal("9", inputs["minimumWeight"]);
        Assert.Equal("11", inputs["maximumWeight"]);
    }

    [Fact]
    public async Task Recalculation_uses_the_saved_readings_and_names_only_inputs_that_have_no_value()
    {
        await using var f = new Fixture(); await f.Seed();
        var answer = new FormResponse { Id = Guid.NewGuid(), ResponseId = f.Response, FormFieldId = f.Field, Value = "{\"a\":\"2\"}" };
        f.Db.FormResponses.Add(answer);
        await f.Db.SaveChangesAsync();
        var request = await f.Request(f.Candidate(question: false));
        Assert.True((await f.Service.Apply(f.Question, request)).IsSuccess);
        var pin = (await LegacyFormulaConfigurationReader.Latest(f.Db, [f.Response])).Single();

        var missing = await f.Service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash);
        Assert.Contains("Enter and save these readings, then recalculate: b", missing.Error.Description);

        answer.Value = "{\"a\":\"2\",\"b\":\"4\"}";
        await f.Db.SaveChangesAsync();
        var recalculated = await f.Service.Evaluate(new(f.Atr, f.Field), pin.DefinitionHash);
        Assert.True(recalculated.IsSuccess, recalculated.Error?.Description);
        Assert.Equal("2", f.Calculation.Evaluated!.Value.GetProperty("resolvedInputs").GetProperty("a").GetString());
    }
}
