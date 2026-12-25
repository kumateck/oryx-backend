using APP.Mapper;
using APP.Repository;
using AutoMapper;
using DOMAIN.Entities.AnalyticalTestRequests;
using DOMAIN.Entities.Checklists;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Forms;
using DOMAIN.Entities.Forms.Request;
using DOMAIN.Entities.Grns;
using DOMAIN.Entities.MaterialSampling;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Materials.Batch;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

public sealed class QcWorksheetReadTests
{
    [Fact]
    public async Task Atr_queue_and_details_show_the_replacement_from_the_exact_worksheet()
    {
        await using var db = NewContext();
        using var services = MapperServices(db);
        var mapper = services.GetRequiredService<IMapper>();
        var previous = new User { Id = Guid.NewGuid(), FirstName = "Previous", LastName = "Analyst" };
        var replacement = new User { Id = Guid.NewGuid(), FirstName = "Current", LastName = "Analyst" };
        var other = new User { Id = Guid.NewGuid(), FirstName = "Other", LastName = "Analyst" };
        var product = new Product { Id = Guid.NewGuid(), Name = "Product" };
        var schedule = new ProductionSchedule { Id = Guid.NewGuid() };
        var scheduleProduct = new ProductionScheduleProduct
        {
            Id = Guid.NewGuid(), Product = product, ProductionSchedule = schedule
        };
        var batch = new BatchManufacturingRecord { Id = Guid.NewGuid() };
        var step = new ProductionActivityStep { Id = Guid.NewGuid() };
        var atr = new AnalyticalTestRequest
        {
            Id = Guid.NewGuid(), Status = AnalyticalTestStatus.Testing, Stage = TestStage.Bulk,
            ProductionScheduleProduct = scheduleProduct, BatchManufacturingRecord = batch, ProductionActivityStep = step,
            Assignees = [new() { User = previous }], SampledBy = other, SampledAt = DateTime.UtcNow.AddHours(-3)
        };
        var assignment = new FormAssignee
        {
            Id = Guid.NewGuid(), FormId = Guid.NewGuid(), BatchManufacturingRecordId = batch.Id,
            ProductionActivityStepId = step.Id, Stage = TestStage.Bulk,
            FieldAssignees =
            [
                new() { FormFieldId = Guid.NewGuid(), Assignee = previous },
                new() { FormFieldId = Guid.NewGuid(), Assignee = previous }
            ]
        };
        db.AddRange(atr, assignment, new FormAssignee
        {
            Id = Guid.NewGuid(), FormId = Guid.NewGuid(), BatchManufacturingRecordId = batch.Id,
            ProductionActivityStepId = Guid.NewGuid(), Stage = TestStage.Bulk,
            FieldAssignees = [new() { FormFieldId = Guid.NewGuid(), Assignee = other }]
        }, replacement);
        await db.SaveChangesAsync();
        var forms = new FormRepository(db, mapper, null!, null!, null!);
        var changed = await forms.ReassignFormAssignee(new ReassignFormAssigneeRequest
        {
            FormAssigneeId = assignment.Id, OldAssigneeId = previous.Id, NewAssigneeId = replacement.Id
        });
        Assert.True(changed.IsSuccess);

        db.ChangeTracker.Clear();
        var repository = new AnalyticalTestRequestRepository(db, mapper, null!);
        var queue = await repository.GetAnalyticalTestRequests(1, 10, "", AnalyticalTestStatus.Testing);
        var details = await repository.GetAnalyticalTestRequest(atr.Id);

        // One batch's requests only, as its finished test asks for them to find the bulk test.
        var ofBatch = await repository.GetAnalyticalTestRequests(1, 10, "", null, batch.Id);
        var ofAnother = await repository.GetAnalyticalTestRequests(1, 10, "", null, Guid.NewGuid());
        Assert.Equal(atr.Id, Assert.Single(ofBatch.Value.Data).Id);
        Assert.Empty(ofAnother.Value.Data);

        Assert.Equal(replacement.Id, Assert.Single(Assert.Single(queue.Value.Data).Assignees).Id);
        // The queue shows who took the sample, and when.
        Assert.Equal(other.Id, Assert.Single(queue.Value.Data).SampledBy?.Id);
        Assert.Equal(replacement.Id, Assert.Single(details.Value.Assignees).Id);
        Assert.Equal(AnalyticalTestStatus.Testing, details.Value.Status);
    }

    [Theory]
    [InlineData(MaterialKind.Raw)]
    [InlineData(MaterialKind.Package)]
    public async Task Received_batch_worksheet_uses_the_current_sample_response_and_assignments(MaterialKind kind)
    {
        await using var db = NewContext();
        using var services = MapperServices(db);
        var mapper = services.GetRequiredService<IMapper>();
        var material = new Material { Id = Guid.NewGuid(), Kind = kind };
        var note = new Grn { Id = Guid.NewGuid(), GrnNumber = "GRN-1" };
        var batch = new MaterialBatch
        {
            Id = Guid.NewGuid(), Material = material, Grn = note,
            Checklist = new Checklist { Id = Guid.NewGuid() },
            UoM = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Gram", Symbol = "g" }
        };
        var oldSample = new MaterialSampling
        {
            Id = Guid.NewGuid(), MaterialBatch = batch, Grn = note,
            ArNumber = "OLD", SampleDate = DateTime.UtcNow.AddDays(-1), ChemicalArdId = Guid.NewGuid()
        };
        var currentSample = new MaterialSampling
        {
            Id = Guid.NewGuid(), MaterialBatch = batch, Grn = note,
            ArNumber = "CURRENT", SampleDate = DateTime.UtcNow, ChemicalArdId = Guid.NewGuid()
        };
        var form = new Form { Id = Guid.NewGuid(), Name = "Worksheet" };
        var oldResponse = new Response
        {
            Id = Guid.NewGuid(), MaterialBatch = batch, MaterialSamplingId = oldSample.Id, Form = form
        };
        var oldAssignment = new FormAssignee
        {
            Id = Guid.NewGuid(), MaterialBatch = batch, MaterialSamplingId = oldSample.Id, Form = form
        };
        db.AddRange(oldSample, currentSample, oldResponse, oldAssignment);
        await db.SaveChangesAsync();

        var worksheet = new MaterialAnalyticalRawDataRepository(db, mapper);
        var forms = new FormRepository(db, mapper, null!, null!, null!);
        var before = await worksheet.GetRelevantMaterialInfoForArd(batch.Id);
        Assert.True(before.IsSuccess, string.Join(", ", before.Errors.Select(error => error.Description)));
        Assert.Equal("CURRENT", before.Value.ArNumber);
        Assert.Null(before.Value.WorksheetResponseId);
        Assert.True((await forms.GetFormAssigneeByBatch(batch.Id, null, null)).IsFailure);

        var currentResponse = new Response
        {
            Id = Guid.NewGuid(), MaterialBatch = batch, MaterialSamplingId = currentSample.Id, Form = form
        };
        var currentAssignment = new FormAssignee
        {
            Id = Guid.NewGuid(), MaterialBatch = batch, MaterialSamplingId = currentSample.Id, Form = form
        };
        db.AddRange(currentResponse, currentAssignment);
        await db.SaveChangesAsync();

        var current = (await worksheet.GetRelevantMaterialInfoForArd(batch.Id)).Value;
        Assert.Equal(currentResponse.Id, current.WorksheetResponseId);
        Assert.Equal(form.Id, current.WorksheetFormId);
        Assert.Equal(currentAssignment.Id, (await forms.GetFormAssigneeByBatch(batch.Id, null, null)).Value.Id);
    }

    [Theory]
    [InlineData(MaterialKind.Raw)]
    [InlineData(MaterialKind.Package)]
    public async Task Migrated_opening_stock_opens_its_worksheet_without_a_receipt_note_or_checklist(MaterialKind kind)
    {
        await using var db = NewContext();
        using var services = MapperServices(db);
        var batch = new MaterialBatch
        {
            Id = Guid.NewGuid(), Material = new Material { Id = Guid.NewGuid(), Kind = kind },
            MigrationGrnNumber = "OLD-GRN-7", TotalQuantity = 25,
            UoM = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Gram", Symbol = "g" }
        };
        // A retest sample: taken from stock already held, so it has no receipt note either.
        db.Add(new MaterialSampling
        {
            Id = Guid.NewGuid(), MaterialBatch = batch, ArNumber = "RETEST-1",
            SampleDate = DateTime.UtcNow, ChemicalArdId = Guid.NewGuid()
        });
        await db.SaveChangesAsync();

        var result = await new MaterialAnalyticalRawDataRepository(db, services.GetRequiredService<IMapper>())
            .GetRelevantMaterialInfoForArd(batch.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal("RETEST-1", result.Value.ArNumber);
        Assert.Equal("OLD-GRN-7", result.Value.GrnNumber);
        Assert.Equal(25, result.Value.QuantityReceived);
        Assert.Null(result.Value.Supplier);
        Assert.Null(result.Value.Manufacturer);
    }

    [Fact]
    public async Task Atr_details_carry_the_product_state_and_pack_style_for_the_request_form()
    {
        await using var db = NewContext();
        using var services = MapperServices(db);
        var product = new Product { Id = Guid.NewGuid(), Name = "Paracetamol Syrup" };
        var atr = new AnalyticalTestRequest
        {
            Id = Guid.NewGuid(), Status = AnalyticalTestStatus.Testing, Stage = TestStage.Bulk,
            State = new ProductState { Id = Guid.NewGuid(), Name = "Liquid" }, Filled = "100 mL",
            ProductionScheduleProduct = new ProductionScheduleProduct
            {
                Id = Guid.NewGuid(), Product = product, ProductionSchedule = new ProductionSchedule { Id = Guid.NewGuid() },
                ProductPacking = new ProductPacking { Id = Guid.NewGuid(), Product = product, Name = "1 x 100 mL" }
            },
            BatchManufacturingRecord = new BatchManufacturingRecord { Id = Guid.NewGuid() },
            ProductionActivityStep = new ProductionActivityStep { Id = Guid.NewGuid() }
        };
        db.Add(atr);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var repository = new AnalyticalTestRequestRepository(db, services.GetRequiredService<IMapper>(), null!);

        // By id (the ATR page) and by production step (the certificate's approval page) return the same full request.
        foreach (var details in new[] { (await repository.GetAnalyticalTestRequest(atr.Id)).Value,
                     (await repository.GetAnalyticalTestRequestByActivityStep(atr.ProductionActivityStep.Id)).Value })
        {
            Assert.Equal("Liquid", details.State?.Name);
            Assert.Equal("1 x 100 mL", details.ProductionScheduleProduct.ProductPacking?.Name);
            Assert.Equal("Paracetamol Syrup", details.ProductionScheduleProduct.Product?.Name);
            Assert.Equal("100 mL", details.Filled);
        }
        Assert.True((await repository.GetAnalyticalTestRequestByActivityStep(Guid.NewGuid())).IsFailure);
    }

    private static ApplicationDbContext NewContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
        new QcReader());

    private static ServiceProvider MapperServices(ApplicationDbContext db) => new ServiceCollection()
        .AddSingleton(db).AddLogging().AddHttpContextAccessor().AddAutoMapper(configure => { }, typeof(OryxMapper)).BuildServiceProvider();

    private sealed class QcReader : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "";
    }
}
