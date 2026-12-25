using System.Reflection;
using API.Controllers;
using APP.Mapper;
using APP.Repository;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Materials;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ProductionSchedules;
using DOMAIN.Entities.Requisitions;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Routes;
using DOMAIN.Entities.StepSigning;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

public class RawMaterialReconciliationTests
{
    private const string RecordKey = PermissionKeys.CanRecordRawMaterialReconciliation;
    private const string ConfirmKey = PermissionKeys.CanConfirmRawMaterialReconciliation;
    private const string SendBackKey = PermissionKeys.CanSendBackRawMaterialReconciliation;

    [Theory]
    [InlineData(nameof(ProductionScheduleController.RecordRawMaterialReconciliation), RecordKey)]
    [InlineData(nameof(ProductionScheduleController.ConfirmRawMaterialReconciliation), ConfirmKey)]
    [InlineData(nameof(ProductionScheduleController.SendBackRawMaterialReconciliation), SendBackKey)]
    public void Each_action_has_one_registered_permission(string action, string permission)
    {
        var method = typeof(ProductionScheduleController).GetMethod(action)!;
        Assert.Equal(permission, Assert.Single(method.GetCustomAttributes<AuthorizeAttribute>()).Policy);
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Single(PermissionUtils.GeneratePermissions(), item => item.Key == permission);
    }

    [Fact]
    public async Task The_step_completes_only_after_a_second_person_confirms()
    {
        await using var f = await Fixture.Create();
        Assert.Equal("RawMaterialReconciliation.Required", Code(await f.Complete()));

        var recorded = await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, f.Request(), f.Receiver);
        var id = Assert.Single(recorded.Value);
        Assert.Equal("RawMaterialReconciliation.Required", Code(await f.Complete()));

        Assert.True((await f.Confirm(id, null!, f.Supervisor)).IsSuccess);
        var saved = Assert.Single(f.Db.RawMaterialReconciliations);
        Assert.Equal((4, "Mixing", f.Receiver, (Guid?)f.Supervisor, RawMaterialReconciliationStatus.Confirmed),
            (saved.NumberOfContainers, saved.TransferredTo, saved.ReceivedById, saved.SupervisorId, saved.Status));
        Assert.Null(saved.WeightCheckOk);
        Assert.NotNull(saved.SupervisedAt);
        Assert.Equal(2, f.Db.ProductionActivityLogs.Count());
        // The second signature cannot be repeated or taken back.
        Assert.Equal("RawMaterialReconciliation.Changed", Code(await f.Repository.SendBackRawMaterialReconciliation(id, "Late", f.Supervisor)));
        Assert.True((await f.Complete()).IsSuccess);
        Assert.Equal(ProductionStatus.Completed, f.Db.ProductionActivitySteps.Single(step => step.Id == f.Step.Id).Status);
    }

    [Fact]
    public async Task Every_raw_material_of_the_batch_is_reconciled_before_the_step_completes()
    {
        await using var f = await Fixture.Create();
        var salt = f.Issue("Salt");
        var starch = f.Issue("Starch", issued: false);
        f.Issue("Bottle", kind: MaterialKind.Package);
        await f.Db.SaveChangesAsync();
        var listed = (await f.Read()).Value.RawMaterialsToReconcile;
        Assert.Equal([("Salt", true), ("Starch", false), ("Sugar", true)], listed.Select(item => (item.Material.Name, item.Issued)).Order());
        Assert.All(listed, item => Assert.Equal((25m, "kg"), (item.Quantity, item.Unit)));

        var request = f.Request();
        request.Materials = [Fixture.Line(f.Sugar), Fixture.Line(starch)];
        Assert.Equal("RawMaterialReconciliation.NotIssued", Code(await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, request, f.Receiver)));
        request.Materials = [Fixture.Line(f.Sugar), Fixture.Line(f.Sugar)];
        Assert.Equal("RawMaterialReconciliation.Materials", Code(await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, request, f.Receiver)));
        request.Materials = [Fixture.Line(new Material { Id = Guid.NewGuid() })];
        Assert.Equal("RawMaterialReconciliation.Materials", Code(await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, request, f.Receiver)));
        request.Materials = [];
        Assert.Equal("RawMaterialReconciliation.Materials", Code(await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, request, f.Receiver)));
        Assert.Empty(f.Db.RawMaterialReconciliations);

        request.Materials = [Fixture.Line(f.Sugar), Fixture.Line(salt)];
        var ids = (await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, request, f.Receiver)).Value;
        Assert.True((await f.Repository.ConfirmRawMaterialReconciliation(f.Step.Id, new() { Ids = ids }, f.Supervisor)).IsSuccess);
        var open = await f.Complete();
        Assert.Equal("RawMaterialReconciliation.Required", Code(open));
        Assert.Contains("Still open: Starch.", open.Errors[0].Description);

        f.Requisition.Items.ForEach(item => item.Status = RequestStatus.Completed);
        await f.Db.SaveChangesAsync();
        request.Materials = [Fixture.Line(starch)];
        var last = Assert.Single((await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, request, f.Receiver)).Value);
        Assert.True((await f.Confirm(last, null!, f.Supervisor)).IsSuccess);
        Assert.True((await f.Complete()).IsSuccess);
    }

    [RawMaterialReconciliationPostgresFact]
    public async Task PostgreSQL_reads_the_batch_materials_and_keeps_one_standing_record_for_each()
    {
        var connection = Environment.GetEnvironmentVariable(RawMaterialReconciliationPostgresFactAttribute.Variable)!;
        var name = "oryx_reconciliation_" + Guid.NewGuid().ToString("N");
        await using var admin = new Npgsql.NpgsqlConnection(connection);
        await admin.OpenAsync();
        await new Npgsql.NpgsqlCommand($"CREATE DATABASE {name}", admin).ExecuteNonQueryAsync();
        try
        {
            var test = new Npgsql.NpgsqlConnectionStringBuilder(connection) { Database = name, Pooling = false }.ConnectionString;
            await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(test).Options, new NoUser());
            await db.Database.EnsureCreatedAsync();
            // Only the rules under test matter here, not the rest of the batch's required links.
            await db.Database.OpenConnectionAsync();
            await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            var sugar = new Material { Id = Guid.NewGuid(), Name = "Sugar", Code = "RM-1", Kind = MaterialKind.Raw };
            var kg = new UnitOfMeasure { Id = Guid.NewGuid(), Name = "Kilogram", Symbol = "kg" };
            var batch = Guid.NewGuid();
            db.AddRange(sugar, kg, new Requisition { Id = Guid.NewGuid(), Code = "RM-1", RequisitionType = RequisitionType.Stock, Status = RequestStatus.Completed, Approved = true,
                ProductionScheduleProductId = batch, RequestedById = Guid.NewGuid(), DepartmentId = Guid.NewGuid(),
                Items = [new RequisitionItem { Id = Guid.NewGuid(), MaterialId = sugar.Id, UoMId = kg.Id, Quantity = 25 }] });
            db.Add(new ProductionExtraPacking { Id = Guid.NewGuid(), ProductionScheduleProductId = batch, MaterialId = sugar.Id, UoMId = kg.Id, Quantity = 2, IssuedAt = DateTime.UtcNow });
            await db.SaveChangesAsync();
            var read = Assert.Single(await RawMaterialsToReconcile.Read(db, batch));
            Assert.Equal(("Sugar", 27m, "kg", true), (read.Material.Name, read.Quantity, read.Unit, read.Issued));

            var step = Guid.NewGuid();
            RawMaterialReconciliation Record(RawMaterialReconciliationStatus status) => new()
                { Id = Guid.NewGuid(), ProductionActivityStepId = step, MaterialId = sugar.Id, NumberOfContainers = 1, ReceivedById = Guid.NewGuid(), ReceivedAt = DateTime.UtcNow, Status = status };
            db.AddRange(Record(RawMaterialReconciliationStatus.SentBack), Record(RawMaterialReconciliationStatus.SentBack), Record(RawMaterialReconciliationStatus.AwaitingSupervisor));
            await db.SaveChangesAsync();
            db.Add(Record(RawMaterialReconciliationStatus.Confirmed));
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(Npgsql.PostgresErrorCodes.UniqueViolation, Assert.IsType<Npgsql.PostgresException>(error.InnerException).SqlState);
        }
        finally
        {
            await new Npgsql.NpgsqlCommand($"DROP DATABASE IF EXISTS {name} WITH (FORCE)", admin).ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task One_failed_material_stops_the_whole_confirmation()
    {
        await using var f = await Fixture.Create();
        var salt = f.Issue("Salt");
        await f.Db.SaveChangesAsync();
        var request = f.Request();
        var failed = Fixture.Line(salt);
        (failed.WeightCheckOk, failed.Remarks) = (false, "2 kg short");
        request.Materials.Add(failed);
        var ids = (await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, request, f.Receiver)).Value;
        Assert.Equal("RawMaterialReconciliation.ChecksFailed", Code(await f.Repository.ConfirmRawMaterialReconciliation(f.Step.Id, new() { Ids = ids }, f.Supervisor)));
        Assert.All(f.Db.RawMaterialReconciliations, item => Assert.Equal(RawMaterialReconciliationStatus.AwaitingSupervisor, item.Status));
    }

    [Fact]
    public async Task The_receiver_cannot_also_sign_as_supervisor()
    {
        await using var f = await Fixture.Create();
        var both = f.Person(true, RecordKey, ConfirmKey, SendBackKey);
        await f.Db.SaveChangesAsync();
        var id = Assert.Single((await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, f.Request(), both)).Value);
        Assert.Equal("RawMaterialReconciliation.OwnRecord", Code(await f.Confirm(id, null!, both)));
        Assert.Equal("RawMaterialReconciliation.OwnRecord", Code(await f.Repository.SendBackRawMaterialReconciliation(id, "Recount", both)));
        Assert.Equal(RawMaterialReconciliationStatus.AwaitingSupervisor, f.Db.RawMaterialReconciliations.Single().Status);
    }

    [Fact]
    public async Task A_failed_check_needs_remarks_cannot_be_confirmed_and_is_kept_when_sent_back()
    {
        await using var f = await Fixture.Create();
        var failed = f.Request();
        failed.Materials[0].LabelCheckOk = false;
        Assert.Equal("RawMaterialReconciliation.Remarks", Code(await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, failed, f.Receiver)));
        failed.Materials[0].Remarks = "One drum has no label";
        var first = Assert.Single((await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, failed, f.Receiver)).Value);
        Assert.Equal("RawMaterialReconciliation.Recorded", Code(await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, f.Request(), f.Receiver)));
        Assert.Equal("RawMaterialReconciliation.ChecksFailed", Code(await f.Confirm(first, null!, f.Supervisor)));
        Assert.Equal("RawMaterialReconciliation.Reason", Code(await f.Repository.SendBackRawMaterialReconciliation(first, " ", f.Supervisor)));
        Assert.True((await f.Repository.SendBackRawMaterialReconciliation(first, "Label the drum", f.Supervisor)).IsSuccess);
        Assert.Equal("RawMaterialReconciliation.Required", Code(await f.Complete()));

        var second = Assert.Single((await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, f.Request(), f.Receiver)).Value);
        Assert.True((await f.Confirm(second, null!, f.Supervisor)).IsSuccess);
        var read = (await f.Read()).Value.RawMaterialReconciliations;
        Assert.Equal([RawMaterialReconciliationStatus.SentBack, RawMaterialReconciliationStatus.Confirmed], read.Select(item => item.Status));
        Assert.Equal("Label the drum", read[0].SentBackReason);
        Assert.Equal(f.Receiver, read[1].ReceivedBy.Id);
        Assert.Equal(f.Supervisor, read[1].Supervisor.Id);
    }

    [Fact]
    public async Task Missing_answers_and_stages_outside_the_run_are_refused()
    {
        await using var f = await Fixture.Create();
        async Task Refused(string code, Action<RecordRawMaterialReconciliationRequest> change)
        {
            var request = f.Request();
            change(request);
            Assert.Equal(code, Code(await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, request, f.Receiver)));
        }
        await Refused("RawMaterialReconciliation.Containers", request => request.Materials[0].NumberOfContainers = 0);
        await Refused("RawMaterialReconciliation.Checks", request => request.Materials[0].LabelCheckOk = null);
        await Refused("RawMaterialReconciliation.Checks", request => request.Materials[0].DocumentationCheckOk = null);
        await Refused("RawMaterialReconciliation.TransferTo", request => request.TransferToStepId = Guid.NewGuid());
        await Refused("RawMaterialReconciliation.TransferTo", request => request.TransferToStepId = f.Earlier.Id);
        Assert.Empty(f.Db.RawMaterialReconciliations);
    }

    [Fact]
    public async Task Only_responsible_people_of_the_department_with_the_exact_key_may_act()
    {
        await using var f = await Fixture.Create();
        var wrongKey = f.Person(true, ConfirmKey, SendBackKey, PermissionKeys.CanUpdateProductionStep);
        var notResponsible = f.Person(false, RecordKey, ConfirmKey, SendBackKey);
        var elsewhere = f.Person(true, RecordKey, ConfirmKey, SendBackKey);
        var confirmOnly = f.Person(true, ConfirmKey);
        var recordOnly = f.Person(true, RecordKey);
        await f.Db.SaveChangesAsync();
        (await f.Db.Users.SingleAsync(user => user.Id == elsewhere)).DepartmentId = Guid.NewGuid();
        await f.Db.SaveChangesAsync();
        foreach (var person in new[] { wrongKey, notResponsible, elsewhere, Guid.NewGuid() })
            Assert.Equal("RawMaterialReconciliation.Access", Code(await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, f.Request(), person)));

        var id = Assert.Single((await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, f.Request(), f.Receiver)).Value);
        foreach (var person in new[] { recordOnly, notResponsible, elsewhere })
            Assert.Equal("RawMaterialReconciliation.Access", Code(await f.Confirm(id, null!, person)));
        Assert.Equal("RawMaterialReconciliation.Access", Code(await f.Repository.SendBackRawMaterialReconciliation(id, "Recount", confirmOnly)));
    }

    [Theory]
    [InlineData("not started")]
    [InlineData("no action")]
    [InlineData("not current")]
    public async Task Only_the_running_current_step_with_the_action_takes_a_record(string cause)
    {
        await using var f = await Fixture.Create();
        if (cause == "not started") f.Step.Status = ProductionStatus.New;
        if (cause == "no action") f.Step.ResponsibleUsers.ForEach(person => person.Action = OperationAction.Dispatch);
        if (cause == "not current") f.Earlier.CompletedAt = null;
        await f.Db.SaveChangesAsync();
        Assert.Equal("RawMaterialReconciliation.Access", Code(await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, f.Request(), f.Receiver)));
    }

    [Fact]
    public async Task The_shift_check_applies_to_both_signatures()
    {
        await using var f = await Fixture.Create();
        f.Db.StepSigningRules.Add(new StepSigningRules { Id = Guid.NewGuid(), Mode = StepSigningMode.Warn });
        await f.Db.SaveChangesAsync();
        var request = f.Request();
        Assert.Equal("ProductionStep.ReasonNeeded", Code(await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, request, f.Receiver)));
        request.SigningReason = "Covering for a colleague";
        var id = Assert.Single((await f.Repository.RecordRawMaterialReconciliation(f.Step.Id, request, f.Receiver)).Value);
        Assert.Equal("ProductionStep.ReasonNeeded", Code(await f.Confirm(id, null!, f.Supervisor)));
        Assert.True((await f.Confirm(id, "Called in", f.Supervisor)).IsSuccess);
        Assert.All(f.Db.StepExceptions, item => Assert.Equal(StepSigningAction.RawMaterialReconciliation, item.Action));
        Assert.Equal(2, f.Db.StepExceptions.Count());
    }

    [Theory]
    [InlineData(false, OperationAction.Dispatch)]
    [InlineData(true, OperationAction.Atr)]
    [InlineData(true, OperationAction.StockRequisitionOrIssue)]
    [InlineData(true, OperationAction.FinalPackingAndPartialReturn)]
    public async Task A_procedure_cannot_put_it_on_an_automated_step_or_beside_an_action_that_finishes_the_step(bool critical, OperationAction other)
    {
        await using var f = await Fixture.Create();
        var repository = new ProductRepository(f.Db, null!);
        var result = await repository.CreateRoute([new CreateRouteRequest
        {
            OperationId = Guid.NewGuid(), Order = 1, IsCritical = critical,
            ResponsibleUsers = [new() { UserId = f.Receiver, Action = OperationAction.RawMaterialReconciliation }, new() { UserId = f.Supervisor, Action = other }],
        }], f.Product.Id, f.Receiver);
        Assert.Equal("Route.Validation", Code(result));
    }

    private static string Code(Result result) => result.IsSuccess ? "" : result.Errors[0].Code;

    private sealed record NoUser : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => "NonProduction";
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly ServiceProvider services;
        private readonly Department department = new() { Id = Guid.NewGuid(), Name = "Syrup", Type = DepartmentType.Production };
        public ApplicationDbContext Db { get; }
        public Product Product { get; }
        public ProductionActivityStep Earlier { get; }
        public ProductionActivityStep Step { get; }
        public ProductionActivityStep Next { get; }
        public Guid Receiver { get; }
        public Requisition Requisition { get; }
        public Material Sugar { get; }
        private readonly UnitOfMeasure kg = new() { Id = Guid.NewGuid(), Name = "Kilogram", Symbol = "kg" };
        public Guid Supervisor { get; }
        public ProductionScheduleRepository Repository => MakeRepository();
        private ProductionScheduleRepository MakeRepository() => new(Db, services.GetRequiredService<IMapper>(), null!, null!, new QuietWorker(), null!, new NoOpProductionActivityStepEventPublisher());

        private Fixture()
        {
            Db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new NoUser());
            var collection = new ServiceCollection();
            collection.AddLogging();
            collection.AddSingleton(Db);
            var http = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
            http.HttpContext.Request.Host = new HostString("oryx.test");
            collection.AddSingleton<IHttpContextAccessor>(http);
            collection.AddAutoMapper(configuration => { }, typeof(OryxMapper));
            services = collection.BuildServiceProvider();
            Product = new Product { Id = Guid.NewGuid(), Name = "Kofof", Department = department, DepartmentId = department.Id };
            var schedule = new ProductionSchedule { Id = Guid.NewGuid(), Code = "PS1" };
            var batch = new ProductionScheduleProduct { Id = Guid.NewGuid(), Product = Product, ProductId = Product.Id, ProductionSchedule = schedule, ProductionScheduleId = schedule.Id };
            var run = new ProductionActivity { Id = Guid.NewGuid(), ProductionScheduleProduct = batch, ProductionScheduleProductId = batch.Id };
            ProductionActivityStep Add(string name, int order, ProductionStatus status)
            {
                var step = new ProductionActivityStep { Id = Guid.NewGuid(), ProductionActivity = run, ProductionActivityId = run.Id, Order = order, Status = status,
                    IsCritical = true, CompletedAt = status == ProductionStatus.Completed ? DateTime.UtcNow : null, Operation = new Operation { Id = Guid.NewGuid(), Name = name } };
                run.Steps.Add(step);
                return step;
            }
            Earlier = Add("Dispensing", 1, ProductionStatus.Completed);
            Step = Add("Raw material reconciliation", 2, ProductionStatus.InProgress);
            Next = Add("Mixing", 3, ProductionStatus.New);
            Requisition = new Requisition { Id = Guid.NewGuid(), Code = "RM-1", RequisitionType = RequisitionType.Stock, Approved = true, Items = [], Approvals = [],
                ProductionScheduleProduct = batch, ProductionScheduleProductId = batch.Id };
            Sugar = Issue("Sugar");
            Db.AddRange(department, run, Requisition);
            Receiver = Person(true, RecordKey, PermissionKeys.CanViewPlannedProducts);
            Supervisor = Person(true, ConfirmKey, SendBackKey);
        }

        public static async Task<Fixture> Create()
        {
            var fixture = new Fixture();
            await fixture.Db.SaveChangesAsync();
            return fixture;
        }

        public RecordRawMaterialReconciliationRequest Request() => new()
        {
            TransferToStepId = Next.Id, Materials = [Line(Sugar)],
        };
        public static RawMaterialReconciliationLine Line(Material material) => new()
            { MaterialId = material.Id, NumberOfContainers = 4, LabelCheckOk = true, DocumentationCheckOk = true };
        public Task<Result> Confirm(Guid id, string reason, Guid actor) =>
            Repository.ConfirmRawMaterialReconciliation(Step.Id, new() { Ids = [id], SigningReason = reason }, actor);
        /// <summary>A line on the batch's raw material requisition.</summary>
        public Material Issue(string name, bool issued = true, MaterialKind kind = MaterialKind.Raw)
        {
            var material = new Material { Id = Guid.NewGuid(), Name = name, Code = "M-" + name, Kind = kind };
            Db.Add(new RequisitionItem { Id = Guid.NewGuid(), Requisition = Requisition, RequisitionId = Requisition.Id, Material = material, MaterialId = material.Id, Quantity = 25, UoM = kg, UoMId = kg.Id,
                Status = issued ? RequestStatus.Completed : RequestStatus.Pending });
            return material;
        }

        public Guid Person(bool responsible, params string[] keys)
        {
            var user = new User { Id = Guid.NewGuid(), FirstName = "Test", LastName = "Person", DepartmentId = department.Id };
            var role = new Role { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString() };
            Db.AddRange(user, role, new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
            foreach (var key in keys)
            {
                var claim = new IdentityRoleClaim<Guid> { RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
                Db.Add(claim);
                Db.Add(new PermissionType { Id = Guid.NewGuid(), RoleClaimId = claim.Id, Key = key, Type = "Access" });
            }
            if (responsible)
            {
                var link = new ProductionActivityStepUser { Id = Guid.NewGuid(), ProductionActivityStepId = Step.Id, User = user, UserId = user.Id, Action = OperationAction.RawMaterialReconciliation };
                Step.ResponsibleUsers.Add(link);
                Db.Add(link);
            }
            return user.Id;
        }

        public Task<Result> Complete() => Repository.UpdateStatusOfProductionActivityStep(Step.Id, ProductionStatus.Completed, Receiver);
        public Task<Result<ProductionStepRecordsDto>> Read() => ProductionStepRecordsQuery.Read(Db, services.GetRequiredService<IMapper>(),
            Step.ProductionActivityId, Step.Id, Receiver, CancellationToken.None);
        public async ValueTask DisposeAsync() { await Db.DisposeAsync(); await services.DisposeAsync(); }
    }
}

public sealed class RawMaterialReconciliationPostgresFactAttribute : FactAttribute
{
    public const string Variable = "ORYX_RECONCILIATION_TEST_CONNECTION";
    public RawMaterialReconciliationPostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable))) Skip = $"Set {Variable} to a throwaway PostgreSQL server.";
    }
}

file sealed class QuietWorker : APP.Services.Background.IBackgroundWorkerService
{
    public void EnqueueLog(DOMAIN.Entities.ActivityLogs.CreateActivityLog log) { }
    public void EnqueuePrevStateCapture(DOMAIN.Entities.ActivityLogs.PrevStateCaptureRequest prevStateCaptureRequest) { }
    public void EnqueueNotification(string message, DOMAIN.Entities.Notifications.NotificationType type, Guid? departmentId = null,
        List<User> users = null!, Guid? shipmentDocumentId = null, string relatedEntityType = null!, Guid? relatedEntityId = null, string relatedEntityCode = null!,
        string relatedEntityName = null!, string relatedEntityStatus = null!, string relatedEntityPriority = null!) { }
    public Task DoWork(CancellationToken stoppingToken) => Task.CompletedTask;
}
