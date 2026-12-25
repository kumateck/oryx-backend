using System.Reflection;
using System.Text.Json;
using API.Authorization;
using API.Controllers;
using APP.Services.Authorization;
using DOMAIN.Entities.MaterialSpecifications;
using APP.Repository;
using APP.Services.Forms.CoaReporting;
using APP.Utils;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Formulas;
using DOMAIN.Entities.MaterialARD;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.MaterialSampling;
using DOMAIN.Entities.MaterialStandardTestProcedures;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.ProductSpecifications;
using DOMAIN.Entities.QualityRoutines;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

file sealed class CoaReportingActor(Guid id) : ICurrentUserService
{
    public Guid? UserId => id;
    public Guid? DepartmentId => null;
    public string DepartmentType => string.Empty;
}

/// <summary>"Report on COA" on template fields, its product specification override, and certificates leaving unreported tests out.</summary>
public sealed class CoaReportingTests
{
    [Theory]
    [InlineData(nameof(SpecificationCoaReportingController.Get), PermissionKeys.CanViewProductCoaReportedTests)]
    [InlineData(nameof(SpecificationCoaReportingController.Save), PermissionKeys.CanEditProductCoaReportedTests)]
    public void Each_endpoint_has_its_own_registered_permission(string action, string key)
    {
        var method = typeof(SpecificationCoaReportingController).GetMethod(action)!;
        Assert.Equal(key, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Empty(typeof(SpecificationCoaReportingController).GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), permission => permission.Key == key);
    }

    [Fact]
    public async Task Saving_overrides_without_the_edit_key_is_refused()
    {
        var f = new Fixture(PermissionKeys.CanViewProductCoaReportedTests, PermissionKeys.CanEditProductSpecification);
        var refused = await new SpecificationCoaReportingService(f.Db).Save(f.Spec.Id, AnalysisType.Microbial, f.HideTamc(), f.User);
        Assert.Equal(ErrorType.Forbidden, Assert.Single(refused.Errors).Type);
        Assert.Empty(f.Db.SpecificationCoaReportings);
        Assert.True((await f.Db.ProductSpecifications.SingleAsync(spec => spec.Id == f.Spec.Id)).IsVerified);
    }

    [Fact]
    public async Task Saved_overrides_cover_every_row_of_the_specification_number_and_need_approval_again()
    {
        var f = new Fixture(PermissionKeys.CanEditProductCoaReportedTests);
        var request = f.HideTamc();
        // Same as the template: accepted but not stored, so later template changes still reach it.
        request.Overrides.Add(new CoaReportingOverrideRequest { FormFieldId = f.EColiField, ReportOnCoa = true });
        var saved = await new SpecificationCoaReportingService(f.Db).Save(f.Spec.Id, AnalysisType.Microbial, request, f.User);

        Assert.True(saved.IsSuccess, string.Join("; ", saved.Errors.Select(error => error.Description)));
        var rows = await f.Db.SpecificationCoaReportings.ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal((f.TamcField, false), (row.FormFieldId, row.ReportOnCoa)));
        Assert.All(await f.Db.ProductSpecifications.ToListAsync(), spec => Assert.False(spec.IsVerified));
        var tamc = saved.Value.Fields.Single(field => field.FormFieldId == f.TamcField);
        Assert.Equal((true, (bool?)false, false), (tamc.TemplateReportOnCoa, tamc.Override, tamc.ReportOnCoa));
        Assert.False(saved.Value.Fields.Single(field => field.FormFieldId == f.ConclusionField).ReportOnCoa);
    }

    [Fact]
    public async Task An_override_on_a_field_outside_the_template_is_refused()
    {
        var f = new Fixture(PermissionKeys.CanEditProductCoaReportedTests);
        var request = new SaveCoaReportingRequest { Reason = "Report the tests the customer requires", Overrides = [new() { FormFieldId = Guid.NewGuid(), ReportOnCoa = true }] };
        var refused = await new SpecificationCoaReportingService(f.Db).Save(f.Spec.Id, AnalysisType.Microbial, request, f.User);
        Assert.Equal("CoaReporting.Field", Assert.Single(refused.Errors).Code);
    }

    [Fact]
    public async Task Hidden_fields_follow_the_template_unless_the_specification_overrides_them()
    {
        var f = new Fixture(PermissionKeys.CanEditProductCoaReportedTests);
        Assert.Equal([f.ConclusionField], await CoaReportingRuntime.HiddenFields(f.Db, f.Response));

        var request = f.HideTamc();
        request.Overrides.Add(new CoaReportingOverrideRequest { FormFieldId = f.ConclusionField, ReportOnCoa = true });
        Assert.True((await new SpecificationCoaReportingService(f.Db).Save(f.Spec.Id, AnalysisType.Microbial, request, f.User)).IsSuccess);

        Assert.Equal([f.TamcField], await CoaReportingRuntime.HiddenFields(f.Db, f.Response));
    }

    [Fact]
    public async Task The_combined_certificate_leaves_out_tests_not_reported_on_the_coa()
    {
        await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new CoaReportingActor(Guid.NewGuid()));
        var material = new Material { Id = Guid.NewGuid(), Name = "Alginate" };
        var batch = new MaterialBatch { Id = Guid.NewGuid(), MaterialId = material.Id, Material = material };
        var stp = new MaterialStandardTestProcedure { Id = Guid.NewGuid(), MaterialId = material.Id, Material = material };
        var form = new Form { Id = Guid.NewGuid(), Name = "Microbial" };
        var tamc = Field(form, "TAMC", reportOnCoa: true);
        var media = Field(form, "Culture media verification", reportOnCoa: false);
        var ard = new MaterialAnalyticalRawData
        {
            Id = Guid.NewGuid(), StpId = stp.Id, MaterialStandardTestProcedure = stp, FormId = form.Id,
            AnalysisType = AnalysisType.Chemical, IsVerified = true,
        };
        foreach (var (field, index) in new[] { (tamc, 0), (media, 1) })
            ard.CoaItems.Add(new CommercialCoaItem
            {
                Id = Guid.NewGuid(), MaterialArdId = ard.Id, FormFieldId = field.Id, DisplayLabel = field.Question.Label,
                SpecificationText = "Controlled limit", DisplayOrder = index,
            });
        var sample = new MaterialSampling
        {
            Id = Guid.NewGuid(), MaterialBatchId = batch.Id, MaterialBatch = batch, SampleDate = DateTime.UtcNow,
            ChemicalArdId = ard.Id, MicrobialRequired = false,
        };
        var response = new Response
        {
            Id = Guid.NewGuid(), FormId = form.Id, MaterialBatchId = batch.Id, MaterialSamplingId = sample.Id, Approved = true,
            FormResponses =
            [
                new FormResponse { Id = Guid.NewGuid(), FormFieldId = tamc.Id, Value = "<10 cfu/g", Complies = true },
                // Not reported, so its missing result does not block the certificate.
                new FormResponse { Id = Guid.NewGuid(), FormFieldId = media.Id, Value = "-", Complies = null },
            ],
        };
        context.AddRange(material, batch, stp, form, ard, sample, response);
        await context.SaveChangesAsync();

        var issued = await new CommercialCertificateRepository(context).GenerateForMaterial(sample.Id, Guid.NewGuid());

        Assert.True(issued.IsSuccess, string.Join("; ", issued.Errors.Select(error => error.Code + ": " + error.Description)));
        using var rows = JsonDocument.Parse((await context.CommercialCertificates.SingleAsync()).RowsJson);
        Assert.Equal("TAMC", Assert.Single(rows.RootElement.EnumerateArray()).GetProperty("DisplayLabel").GetString());
    }

    [Theory]
    [InlineData(nameof(SpecificationCoaReportingController.GetMaterial), QcTask.ViewCoaReportedTests,
        PermissionKeys.CanViewRawMaterialCoaReportedTests, PermissionKeys.CanViewPackagingMaterialCoaReportedTests)]
    [InlineData(nameof(SpecificationCoaReportingController.SaveMaterial), QcTask.EditCoaReportedTests,
        PermissionKeys.CanEditRawMaterialCoaReportedTests, PermissionKeys.CanEditPackagingMaterialCoaReportedTests)]
    public void Material_endpoints_check_the_key_for_the_specifications_material_kind(string action, QcTask task, string raw, string packaging)
    {
        var method = typeof(SpecificationCoaReportingController).GetMethod(action)!;
        var permission = Assert.Single(method.GetCustomAttributes<QcDocumentPermissionAttribute>());
        Assert.Equal((QcDocument.MaterialSpecification, task), (permission.Document, permission.Task));
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Equal(raw, QcDocumentPermissions.MaterialKey(QcDocument.MaterialSpecification, task, MaterialKind.Raw));
        Assert.Equal(packaging, QcDocumentPermissions.MaterialKey(QcDocument.MaterialSpecification, task, MaterialKind.Package));
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == raw);
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == packaging);
    }

    [Fact]
    public async Task A_raw_material_specification_refuses_the_packaging_key()
    {
        var f = new Fixture(PermissionKeys.CanEditPackagingMaterialCoaReportedTests);
        var material = f.AddMaterial(MaterialKind.Raw);
        var refused = await new SpecificationCoaReportingService(f.Db)
            .Save(SpecificationCoaReportingService.Subject.Material, material.Spec.Id, AnalysisType.Microbial, f.HideTamc(), f.User);
        Assert.Equal(ErrorType.Forbidden, Assert.Single(refused.Errors).Type);
        Assert.Empty(f.Db.SpecificationCoaReportings);
    }

    [Fact]
    public async Task A_material_specification_overrides_every_row_of_its_number_and_its_certificates_follow()
    {
        var f = new Fixture(PermissionKeys.CanEditRawMaterialCoaReportedTests);
        var material = f.AddMaterial(MaterialKind.Raw);
        Assert.Equal([f.ConclusionField], await CoaReportingRuntime.HiddenFields(f.Db, material.Response));

        var saved = await new SpecificationCoaReportingService(f.Db)
            .Save(SpecificationCoaReportingService.Subject.Material, material.Spec.Id, AnalysisType.Microbial, f.HideTamc(), f.User);

        Assert.True(saved.IsSuccess, string.Join("; ", saved.Errors.Select(error => error.Description)));
        var rows = await f.Db.SpecificationCoaReportings.ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Null(row.ProductSpecificationId));
        Assert.All(await f.Db.MaterialSpecifications.ToListAsync(), spec => Assert.False(spec.IsVerified));
        Assert.Equal(new HashSet<Guid> { f.TamcField, f.ConclusionField }, await CoaReportingRuntime.HiddenFields(f.Db, material.Response));
        // The product specification sharing the template is unaffected.
        Assert.Equal([f.ConclusionField], await CoaReportingRuntime.HiddenFields(f.Db, f.Response));
    }

    [Fact]
    public async Task A_chemical_formula_test_lists_its_outputs_and_saves_which_print_and_which_is_compared()
    {
        var f = new Fixture(PermissionKeys.CanEditProductCoaReportedTests);
        var (field, response) = f.AddUniformity();
        var service = new SpecificationCoaReportingService(f.Db);
        var listed = (await service.Get(f.Spec.Id, AnalysisType.Chemical)).Value.Fields.Single(item => item.FormFieldId == field);
        Assert.Equal(["contentWeight", "averageContentWeight", "averageCapsuleWeight", "plusDeviation", "minusDeviation"], listed.Outputs.Select(output => output.Key));
        Assert.Null(listed.OutputChoice);

        var saved = await service.Save(f.Spec.Id, AnalysisType.Chemical, f.AverageContentInMilligrams(field), f.User);

        Assert.True(saved.IsSuccess, string.Join("; ", saved.Errors.Select(error => error.Description)));
        Assert.Equal(2, await f.Db.SpecificationCoaOutputs.CountAsync());
        Assert.All(await f.Db.ProductSpecifications.ToListAsync(), spec => Assert.False(spec.IsVerified));
        var choice = saved.Value.Fields.Single(item => item.FormFieldId == field).OutputChoice!;
        Assert.Equal(["averageContentWeight", "plusDeviation", "minusDeviation"], choice.ReportedOutputKeys);
        Assert.Equal(("averageContentWeight", CoaUnitConversion.GramsToMilligrams), (choice.ComparedOutputKey, choice.ComparedUnit));
        Assert.Equal("Report average content in mg as the specification states", saved.Value.Reason);

        var applied = Assert.Single(await CoaReportingRuntime.OutputChoices(f.Db, response));
        Assert.Equal(field, applied.Key);
        Assert.Equal("averageContentWeight", applied.Value.ComparedOutputKey);
    }

    [Fact]
    public async Task A_formula_test_names_its_approved_revision_and_a_newer_one_awaiting_approval()
    {
        var f = new Fixture(PermissionKeys.CanEditProductCoaReportedTests);
        var (field, _) = f.AddUniformity();
        var service = new SpecificationCoaReportingService(f.Db);
        var listed = (await service.Get(f.Spec.Id, AnalysisType.Chemical)).Value.Fields.Single(item => item.FormFieldId == field);
        Assert.Equal(1, listed.OutputsRevision);
        Assert.Null(listed.PendingRevision);

        var approved = await f.Db.FormulaRevisions.SingleAsync();
        // Revisions can only be created as drafts; the fixture's approved revision is the one with an approval date.
        f.Db.FormulaRevisions.Add(new DOMAIN.Entities.Formulas.FormulaRevision { Id = Guid.NewGuid(), FormulaDefinitionId = approved.FormulaDefinitionId,
                Revision = 2, AuthoringPayloadJson = approved.AuthoringPayloadJson, DefinitionHash = "next", FormulaLanguageVersion = "oryx-formula-v1",
                NumericPolicyVersion = approved.NumericPolicyVersion, ReleaseEvidenceHash = "evidence", TestCasesJson = "[]", AuthoringPayloadHash = "authoring",
                DefinitionJson = approved.DefinitionJson });
        await f.Db.SaveChangesAsync();

        listed = (await service.Get(f.Spec.Id, AnalysisType.Chemical)).Value.Fields.Single(item => item.FormFieldId == field);
        Assert.Equal(1, listed.OutputsRevision);
        Assert.Equal((2, DOMAIN.Entities.Formulas.FormulaRevisionStatus.Draft), (listed.PendingRevision!.Revision, listed.PendingRevision.Status));
    }

    [Theory]
    [InlineData("averageCapsuleWeight", "averageContentWeight", CoaUnitConversion.AsRecorded, "CoaReporting.Compared")]
    [InlineData("averageContentWeight", "massBalance", CoaUnitConversion.AsRecorded, "CoaReporting.Compared")]
    [InlineData("massBalance", null, CoaUnitConversion.AsRecorded, "CoaReporting.Outputs")]
    [InlineData("averageContentWeight", null, CoaUnitConversion.GramsToMilligrams, "CoaReporting.Unit")]
    public async Task An_output_choice_that_does_not_match_the_formula_is_refused(string printed, string? compared, CoaUnitConversion unit, string code)
    {
        var f = new Fixture(PermissionKeys.CanEditProductCoaReportedTests);
        var (field, _) = f.AddUniformity();
        var request = new SaveCoaReportingRequest { Reason = "Report average content in mg as the specification states",
            Outputs = [new() { FormFieldId = field, ReportedOutputKeys = [printed], ComparedOutputKey = compared!, ComparedUnit = unit }] };
        var refused = await new SpecificationCoaReportingService(f.Db).Save(f.Spec.Id, AnalysisType.Chemical, request, f.User);
        Assert.Equal(code, Assert.Single(refused.Errors).Code);
        Assert.Empty(f.Db.SpecificationCoaOutputs);
    }

    [Fact]
    public async Task Printing_every_output_with_the_usual_comparison_stores_nothing()
    {
        var f = new Fixture(PermissionKeys.CanEditProductCoaReportedTests);
        var (field, _) = f.AddUniformity();
        var request = new SaveCoaReportingRequest { Reason = "Back to the template's outputs for every test",
            Outputs = [new() { FormFieldId = field, ReportedOutputKeys = ["contentWeight", "averageContentWeight", "averageCapsuleWeight", "plusDeviation", "minusDeviation"] }] };
        var saved = await new SpecificationCoaReportingService(f.Db).Save(f.Spec.Id, AnalysisType.Chemical, request, f.User);
        Assert.True(saved.IsSuccess);
        Assert.Empty(f.Db.SpecificationCoaOutputs);
    }

    private sealed class CoaPostgresFactAttribute : FactAttribute
    {
        public CoaPostgresFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("ORYX_TEMPLATE_REPAIR_TEST_CONNECTION") == null)
                Skip = "Set ORYX_TEMPLATE_REPAIR_TEST_CONNECTION to a disposable PostgreSQL server.";
        }
    }

    /// <summary>
    /// Deleting a choice only marks it deleted, and the unique index on (specification, field) still counts it. Saving a field
    /// again, clearing it and choosing it again must reuse that row; before, the second save broke the index and returned 409.
    /// </summary>
    [CoaPostgresFact]
    public async Task Postgres_saves_the_same_choices_again_after_changing_and_clearing_them()
    {
        var admin = new Npgsql.NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("ORYX_TEMPLATE_REPAIR_TEST_CONNECTION"));
        var database = "oryx_test_coa_reporting_" + Guid.NewGuid().ToString("N");
        await using var connection = new Npgsql.NpgsqlConnection(admin.ConnectionString); await connection.OpenAsync();
        await using (var command = new Npgsql.NpgsqlCommand($"CREATE DATABASE \"{database}\"", connection)) await command.ExecuteNonQueryAsync();
        var target = new Npgsql.NpgsqlConnectionStringBuilder(admin.ConnectionString) { Database = database }.ConnectionString;
        try
        {
            var f = new Fixture(target, [PermissionKeys.CanEditProductCoaReportedTests]);
            var (field, _) = f.AddUniformity(withResponse: false);
            await f.Db.Database.ExecuteSqlRawAsync("RESET session_replication_role");
            f.Db.ChangeTracker.Clear();
            var service = new SpecificationCoaReportingService(f.Db);
            async Task<SpecificationCoaReportingDto> Save(AnalysisType type, SaveCoaReportingRequest request)
            {
                var saved = await service.Save(f.Spec.Id, type, request, f.User);
                Assert.True(saved.IsSuccess, string.Join("; ", saved.Errors.Select(error => error.Description)));
                f.Db.ChangeTracker.Clear();
                return saved.Value;
            }
            SaveCoaReportingRequest Unit(CoaUnitConversion unit, string reason)
            {
                var request = f.AverageContentInMilligrams(field);
                request.Reason = reason; request.Outputs[0].ComparedUnit = unit;
                return request;
            }

            await Save(AnalysisType.Chemical, Unit(CoaUnitConversion.AsRecorded, "complies with specs as recorded"));
            var changed = await Save(AnalysisType.Chemical, Unit(CoaUnitConversion.GramsToMilligrams, "recorded in g, the specification is in mg"));
            Assert.Equal(CoaUnitConversion.GramsToMilligrams, changed.Fields.Single(item => item.FormFieldId == field).OutputChoice!.ComparedUnit);
            var cleared = await Save(AnalysisType.Chemical, new SaveCoaReportingRequest { Reason = "Back to every output and the usual result" });
            Assert.Null(cleared.Fields.Single(item => item.FormFieldId == field).OutputChoice);
            var again = await Save(AnalysisType.Chemical, Unit(CoaUnitConversion.MilligramsToGrams, "recorded in mg, the specification is in g"));
            Assert.Equal(CoaUnitConversion.MilligramsToGrams, again.Fields.Single(item => item.FormFieldId == field).OutputChoice!.ComparedUnit);
            // One row per specification row and field, live, carrying the latest choice and reason.
            var outputs = await f.Db.SpecificationCoaOutputs.IgnoreQueryFilters().ToListAsync();
            Assert.Equal(2, outputs.Count);
            Assert.All(outputs, row => Assert.Equal((null, CoaUnitConversion.MilligramsToGrams, "recorded in mg, the specification is in g"),
                (row.DeletedAt, row.ComparedUnit, row.Reason)));

            await Save(AnalysisType.Microbial, f.HideTamc());
            await Save(AnalysisType.Microbial, f.HideTamc());
            await Save(AnalysisType.Microbial, new SaveCoaReportingRequest { Reason = "Every microbial test follows the template" });
            Assert.Empty(await f.Db.SpecificationCoaReportings.ToListAsync());
            await Save(AnalysisType.Microbial, f.HideTamc());
            var reportings = await f.Db.SpecificationCoaReportings.IgnoreQueryFilters().ToListAsync();
            Assert.Equal(2, reportings.Count);
            Assert.All(reportings, row => Assert.Equal((null, f.TamcField, false), (row.DeletedAt, row.FormFieldId, row.ReportOnCoa)));
        }
        finally
        {
            Npgsql.NpgsqlConnection.ClearAllPools();
            await using var drop = new Npgsql.NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", connection); await drop.ExecuteNonQueryAsync();
        }
    }

    private static FormField Field(Form form, string label, bool reportOnCoa)
    {
        var section = new FormSection { Id = Guid.NewGuid(), FormId = form.Id, Form = form, Name = label, Fields = [] };
        var question = new Question { Id = Guid.NewGuid(), Label = label, Type = QuestionType.ShortAnswer };
        var field = new FormField { Id = Guid.NewGuid(), FormSectionId = section.Id, FormSection = section, QuestionId = question.Id, Question = question, ReportOnCoa = reportOnCoa };
        section.Fields.Add(field);
        form.Sections.Add(section);
        return field;
    }

    private sealed class Fixture
    {
        public readonly Guid User = Guid.NewGuid();
        public readonly ApplicationDbContext Db;
        public readonly Guid MicroForm = Guid.NewGuid(), TamcField = Guid.NewGuid(), EColiField = Guid.NewGuid(), ConclusionField = Guid.NewGuid();
        public ProductSpecification Spec = null!;
        public Response Response = null!;

        public Fixture(params string[] grants) : this(null, grants) { }

        /// <summary>With a connection, the fixture migrates that empty database and seeds it with foreign key triggers off.</summary>
        public Fixture(string? connection, string[] grants)
        {
            var options = new DbContextOptionsBuilder<ApplicationDbContext>();
            if (connection is null) options.UseInMemoryDatabase(Guid.NewGuid().ToString());
            else options.UseNpgsql(connection);
            Db = new ApplicationDbContext(options.Options, new CoaReportingActor(User));
            if (connection is not null)
            {
                Db.Database.Migrate();
                Db.Database.OpenConnection();
                Db.Database.ExecuteSqlRaw("SET session_replication_role = replica");
            }
            var role = new Role { Id = Guid.NewGuid(), Name = "qc", NormalizedName = "QC", DisplayName = "qc" };
            Db.Roles.Add(role);
            Db.Users.Add(new User { Id = User, UserName = "qc", Email = "qc@example.com", FirstName = "Q", LastName = "C" });
            Db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = User, RoleId = role.Id });
            for (var index = 0; index < grants.Length; index++)
            {
                Db.RoleClaims.Add(new IdentityRoleClaim<Guid> { Id = index + 1, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = grants[index] });
                Db.PermissionTypes.Add(new PermissionType { Id = Guid.NewGuid(), Key = grants[index], RoleClaimId = index + 1, Type = "Access" });
            }
            Db.Forms.Add(new Form { Id = MicroForm, Name = "Paracetamol syrup microbial" });
            var order = 0;
            void Add(Guid id, string name, bool reportOnCoa)
            {
                var section = Guid.NewGuid();
                Db.FormSections.Add(new FormSection { Id = section, FormId = MicroForm, Name = name, Order = order++, AnalysisType = AnalysisType.Microbial });
                Db.FormFields.Add(new FormField { Id = id, FormSectionId = section, ReportOnCoa = reportOnCoa,
                    Question = new Question { Id = Guid.NewGuid(), Label = name, Type = QuestionType.ShortAnswer } });
            }
            Add(TamcField, "TAMC", true);
            Add(EColiField, "Escherichia coli", true);
            Add(ConclusionField, "Conclusion", false);
            var product = Guid.NewGuid(); var other = Guid.NewGuid(); var batch = Guid.NewGuid(); var bmr = Guid.NewGuid(); var step = Guid.NewGuid();
            Db.Products.AddRange(new Product { Id = product, Name = "Paracetamol 120mg Syrup" }, new Product { Id = other, Name = "Paracetamol 250mg Syrup" });
            Spec = new ProductSpecification { Id = Guid.NewGuid(), ProductId = product, SpecificationNumber = "QCD/SPC/FP/120", FormId = Guid.NewGuid(), MicrobialFormId = MicroForm, IsVerified = true, TestStage = TestStage.Finished };
            var shared = new ProductSpecification { Id = Guid.NewGuid(), ProductId = other, SpecificationNumber = "QCD/SPC/FP/120", FormId = Spec.FormId, MicrobialFormId = MicroForm, IsVerified = true, TestStage = TestStage.Finished };
            Db.ProductSpecifications.AddRange(Spec, shared);
            Db.ProductionScheduleProducts.Add(new ProductionScheduleProduct { Id = batch, ProductId = product });
            Db.ProductionActivitySteps.Add(new ProductionActivityStep { Id = step });
            Db.BatchManufacturingRecords.Add(new BatchManufacturingRecord { Id = bmr, ProductionScheduleProductId = batch, ProductionActivityStepId = step, BatchNumber = "B1" });
            Db.AnalyticalTestRequests.Add(new AnalyticalTestRequest { Id = Guid.NewGuid(), ProductionScheduleProductId = batch, BatchManufacturingRecordId = bmr, ProductionActivityStepId = step, Stage = TestStage.Finished });
            Response = new Response { Id = Guid.NewGuid(), FormId = MicroForm, BatchManufacturingRecordId = bmr, ProductionActivityStepId = step };
            Db.Responses.Add(Response);
            Db.SaveChanges();
        }

        /// <summary>A material whose specification (and a second row with the same number) uses the same microbial template.</summary>
        public (MaterialSpecification Spec, Response Response) AddMaterial(MaterialKind kind)
        {
            var material = new Material { Id = Guid.NewGuid(), Name = "Sucrose", Kind = kind };
            var other = new Material { Id = Guid.NewGuid(), Name = "Sucrose (second supplier)", Kind = kind };
            Db.Materials.AddRange(material, other);
            var spec = new MaterialSpecification { Id = Guid.NewGuid(), MaterialId = material.Id, SpecificationNumber = "QCD/SPC/RM/001", FormId = Guid.NewGuid(), MicrobialFormId = MicroForm, IsVerified = true };
            Db.MaterialSpecifications.AddRange(spec, new MaterialSpecification { Id = Guid.NewGuid(), MaterialId = other.Id,
                SpecificationNumber = "QCD/SPC/RM/001", FormId = spec.FormId, MicrobialFormId = MicroForm, IsVerified = true });
            var batch = new MaterialBatch { Id = Guid.NewGuid(), MaterialId = material.Id, BatchNumber = "RM1" };
            Db.MaterialBatches.Add(batch);
            var response = new Response { Id = Guid.NewGuid(), FormId = MicroForm, MaterialBatchId = batch.Id };
            Db.Responses.Add(response);
            Db.SaveChanges();
            return (spec, response);
        }

        /// <summary>The chemical template, with a capsule Uniformity of Weight formula whose revision is approved, and a response to it.</summary>
        public (Guid Field, Response Response) AddUniformity(bool withResponse = true)
        {
            const string authoring = "{\"mode\":\"capsule\",\"sampleCount\":20,\"nominal\":0.6225}";
            var question = new Question { Id = Guid.NewGuid(), Label = "Uniformity of content weight", Type = QuestionType.Formula,
                Options = [new QuestionOption { Id = Guid.NewGuid(), Name = authoring }] };
            var section = Guid.NewGuid();
            Db.Forms.Add(new Form { Id = Spec.FormId, Name = "Capsules chemical" });
            Db.FormSections.Add(new FormSection { Id = section, FormId = Spec.FormId, Name = "Uniformity of content weight", AnalysisType = AnalysisType.Chemical });
            var field = new FormField { Id = Guid.NewGuid(), FormSectionId = section, ReportOnCoa = true, QuestionId = question.Id, Question = question };
            Db.FormFields.Add(field);
            var definition = new FormulaDefinition { Id = Guid.NewGuid(), Key = "uniformity", Name = "Uniformity" };
            Db.FormulaDefinitions.Add(definition);
            Db.QuestionFormulaDefinitions.Add(new QuestionFormulaDefinition { Id = Guid.NewGuid(), QuestionId = question.Id, FormulaDefinitionId = definition.Id });
            var results = new[] { "contentWeight", "averageContentWeight", "averageCapsuleWeight", "plusDeviation", "minusDeviation" }
                .Select(key => new { key, label = key, expression = ":capsulesWeight", unit = key.EndsWith("Deviation") ? "%" : null });
            Db.FormulaRevisions.Add(new DOMAIN.Entities.Formulas.FormulaRevision { Id = Guid.NewGuid(), FormulaDefinitionId = definition.Id, Revision = 1, ApprovedAt = DateTime.UtcNow, AuthoringPayloadJson = authoring, DefinitionHash = new string('b', 64), FormulaLanguageVersion = "oryx-formula-v1",
                NumericPolicyVersion = "oryx-decimal-v1-half-up", ReleaseEvidenceHash = new string('c', 64), TestCasesJson = "[]", AuthoringPayloadHash = new string('a', 64),
                DefinitionJson = JsonSerializer.Serialize(new { variables = Array.Empty<object>(), results }) });
            var response = new Response { Id = Guid.NewGuid(), FormId = Spec.FormId,
                BatchManufacturingRecordId = Response.BatchManufacturingRecordId, ProductionActivityStepId = Response.ProductionActivityStepId };
            if (withResponse) Db.Responses.Add(response);
            Db.SaveChanges();
            return (field.Id, response);
        }

        public SaveCoaReportingRequest AverageContentInMilligrams(Guid field) => new()
        {
            Reason = "Report average content in mg as the specification states",
            Outputs = [new CoaOutputChoiceRequest { FormFieldId = field, ReportedOutputKeys = ["averageContentWeight", "plusDeviation", "minusDeviation"],
                ComparedOutputKey = "averageContentWeight", ComparedUnit = CoaUnitConversion.GramsToMilligrams }],
        };

        public SaveCoaReportingRequest HideTamc() => new()
        {
            Reason = "The customer certificate reports E. coli only",
            Overrides = [new CoaReportingOverrideRequest { FormFieldId = TamcField, ReportOnCoa = false }],
        };
    }
}
