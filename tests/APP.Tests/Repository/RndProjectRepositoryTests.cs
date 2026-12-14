using APP.Utils;
using APP.Mapper;
using APP.Repository;
using APP.Tests.Rnd;
using AutoMapper;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Products;
using DOMAIN.Entities.RndProjects;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

file class NoCurrentUserService : ICurrentUserService
{
    public Guid? UserId => null;
    public Guid? DepartmentId => null;
    public string DepartmentType => string.Empty;
}

public class RndProjectRepositoryTests
{
    private static ApplicationDbContext CreateContext() =>
        new(
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options,
            new NoCurrentUserService()
        );

    private static IMapper CreateMapper()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddAutoMapper(cfg => { }, typeof(OryxMapper));
        return services.BuildServiceProvider().GetRequiredService<IMapper>();
    }

    private static ApprovalRepository CreateApprovalRepository(ApplicationDbContext context) =>
        new(
            context,
            null!,
            null!,
            null!,
            NullLogger<ApprovalRepository>.Instance,
            null!,
            new NoOpProductionActivityStepEventPublisher()
        );

    private static RndProjectRepository CreateRepository(ApplicationDbContext context) =>
        new(context, CreateMapper(), CreateApprovalRepository(context));

    private static async Task<Department> SeedDepartment(ApplicationDbContext context)
    {
        var department = new Department
        {
            Id = Guid.NewGuid(),
            Code = "RND",
            Name = "Research & Development",
            Type = DepartmentType.RnD,
        };
        context.Departments.Add(department);
        await context.SaveChangesAsync();
        return department;
    }

    // RndProject.RequestedBy is a required relationship to User, and User carries a
    // global soft-delete query filter - any query touching that navigation (as
    // GetProject/GetProjects does) silently excludes rows whose RequestedBy doesn't
    // exist as a real row, so tests that read projects back need a real seeded User.
    private static async Task<User> SeedUser(ApplicationDbContext context)
    {
        var user = new User { Id = Guid.NewGuid() };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user;
    }

    private static Approval ConfiguredApproval(Guid approverId)
    {
        var approval = new Approval
        {
            Id = Guid.NewGuid(),
            ItemType = nameof(RndProject),
            ApprovalStages = [],
        };
        approval.ApprovalStages.Add(new ApprovalStage
        {
            Id = Guid.NewGuid(),
            ApprovalId = approval.Id,
            Approval = approval,
            Order = 1,
            Required = true,
            UserId = approverId,
        });
        return approval;
    }

    [Fact]
    public async Task CreateProject_works_at_a_site_without_an_rnd_department()
    {
        await using var context = CreateContext();

        var result = await CreateRepository(context).CreateProject(
            new CreateRndProjectRequest { Title = "New capsule formulation", Objective = "Make a better tablet" },
            Guid.NewGuid()
        );

        Assert.True(result.IsSuccess);
        Assert.Null((await context.RndProjects.IgnoreQueryFilters().SingleAsync()).DepartmentId);
    }

    [Fact]
    public async Task CreateProject_generates_sequential_code()
    {
        await using var context = CreateContext();
        await SeedDepartment(context);
        var repository = CreateRepository(context);

        var first = await repository.CreateProject(
            new CreateRndProjectRequest { Title = "Project One", Objective = "Make a better tablet" },
            Guid.NewGuid()
        );
        var second = await repository.CreateProject(
            new CreateRndProjectRequest { Title = "Project Two", Objective = "Make a better tablet" },
            Guid.NewGuid()
        );

        Assert.True(first.IsSuccess);
        Assert.True(second.IsSuccess);

        var firstProject = await context.RndProjects.FirstAsync(p => p.Id == first.Value);
        var secondProject = await context.RndProjects.FirstAsync(p => p.Id == second.Value);

        var year = DateTime.UtcNow.Year;
        Assert.Equal($"RND-{year}-0001", firstProject.Code);
        Assert.Equal($"RND-{year}-0002", secondProject.Code);
    }

    [Fact]
    public async Task A_new_product_has_no_product_yet_and_a_redevelopment_must_name_one()
    {
        await using var context = CreateContext();
        var product = new Product { Id = Guid.NewGuid(), Code = "FG-1", Name = "Tablet" };
        context.Products.Add(product);
        context.Approvals.Add(ConfiguredApproval(Guid.NewGuid()));
        await context.SaveChangesAsync();
        Task<Result<Guid>> Create(RndProjectPurpose purpose, Guid? productId) => CreateRepository(context).CreateProject(
            new CreateRndProjectRequest { Title = "Project", Objective = "Make a better tablet", Purpose = purpose, ProductId = productId }, Guid.NewGuid());

        Assert.Equal("RndProject.Product", (await Create(RndProjectPurpose.NewProduct, product.Id)).Errors[0].Code);
        Assert.Equal("RndProject.Product", (await Create(RndProjectPurpose.Redevelopment, null)).Errors[0].Code);
        var started = await Create(RndProjectPurpose.NewProduct, null);
        Assert.True(started.IsSuccess);
        Assert.True((await Create(RndProjectPurpose.Redevelopment, product.Id)).IsSuccess);
        var changed = await CreateRepository(context).UpdateProject(started.Value,
            new UpdateRndProjectRequest { Title = "Project", Objective = "Make a better tablet", ProductId = product.Id }, Guid.NewGuid());
        Assert.Equal("RndProject.Product", changed.Errors[0].Code);
    }

    [Theory]
    [InlineData(DepartmentType.Production, true)]
    [InlineData(DepartmentType.NonProduction, false)]
    [InlineData(DepartmentType.RnD, false)]
    public async Task Only_a_production_department_can_request_a_project(DepartmentType type, bool accepted)
    {
        await using var context = CreateContext();
        var department = new Department { Id = Guid.NewGuid(), Code = "D", Name = "Department", Type = type };
        context.Departments.Add(department);
        await context.SaveChangesAsync();

        var result = await CreateRepository(context).CreateProject(
            new CreateRndProjectRequest { Title = "Project", Objective = "Make a better tablet", RequestingDepartmentId = department.Id }, Guid.NewGuid());

        Assert.Equal(accepted, result.IsSuccess);
        if (!accepted) Assert.Equal("RndProject.RequestingDepartment", result.Errors[0].Code);
    }

    [Fact]
    public async Task CreateProject_rejects_nonexistent_product()
    {
        await using var context = CreateContext();
        await SeedDepartment(context);
        var repository = CreateRepository(context);

        var result = await repository.CreateProject(
            new CreateRndProjectRequest { Title = "Project", Objective = "Make a better tablet", ProductId = Guid.NewGuid() },
            Guid.NewGuid()
        );

        Assert.True(result.IsFailure);
    }

    [Fact]
    public async Task CreateProject_auto_approves_when_no_workflow_configured()
    {
        await using var context = CreateContext();
        await SeedDepartment(context);
        var repository = CreateRepository(context);

        var result = await repository.CreateProject(
            new CreateRndProjectRequest { Title = "Project", Objective = "Make a better tablet" },
            Guid.NewGuid()
        );

        Assert.True(result.IsSuccess);
        var project = await context.RndProjects.FirstAsync(p => p.Id == result.Value);
        Assert.True(project.Approved);
        Assert.Equal(RndProjectStatus.InDevelopment, project.Status);
        Assert.Empty(context.RndProjectApprovals);
    }

    [Fact]
    public async Task CreateProject_creates_pending_stage_when_workflow_configured()
    {
        await using var context = CreateContext();
        await SeedDepartment(context);
        var approverId = Guid.NewGuid();
        context.Approvals.Add(ConfiguredApproval(approverId));
        await context.SaveChangesAsync();
        var repository = CreateRepository(context);

        var result = await repository.CreateProject(
            new CreateRndProjectRequest { Title = "Project", Objective = "Make a better tablet" },
            Guid.NewGuid()
        );

        Assert.True(result.IsSuccess);
        var project = await context.RndProjects.FirstAsync(p => p.Id == result.Value);
        Assert.False(project.Approved);
        Assert.Equal(RndProjectStatus.Intake, project.Status);

        var stage = Assert.Single(context.RndProjectApprovals);
        Assert.Equal(ApprovalStatus.Pending, stage.Status);
        Assert.Equal(approverId, stage.UserId);
    }

    [Fact]
    public async Task ApproveItem_flips_project_to_approved_and_in_development()
    {
        await using var context = CreateContext();
        await SeedDepartment(context);
        var approverId = Guid.NewGuid();
        context.Approvals.Add(ConfiguredApproval(approverId));
        await context.SaveChangesAsync();
        var repository = CreateRepository(context);
        var approvalRepository = CreateApprovalRepository(context);

        var created = await repository.CreateProject(
            new CreateRndProjectRequest { Title = "Project", Objective = "Make a better tablet" },
            Guid.NewGuid()
        );

        var approveResult = await approvalRepository.ApproveItem(
            nameof(RndProject),
            created.Value,
            approverId,
            [Guid.NewGuid()],
            "Looks good"
        );

        Assert.True(approveResult.IsSuccess);
        var project = await context.RndProjects.FirstAsync(p => p.Id == created.Value);
        Assert.True(project.Approved);
        Assert.Equal(RndProjectStatus.InDevelopment, project.Status);
    }

    [Fact]
    public async Task DeleteProject_soft_deletes_and_excludes_from_listing()
    {
        await using var context = CreateContext();
        await SeedDepartment(context);
        var user = await SeedUser(context);
        // Keep the project in Intake (rather than auto-approving to InDevelopment)
        // so the delete-while-Intake guard has something to actually test.
        context.Approvals.Add(ConfiguredApproval(Guid.NewGuid()));
        await context.SaveChangesAsync();
        var repository = CreateRepository(context);
        var created = await repository.CreateProject(
            new CreateRndProjectRequest { Title = "Project", Objective = "Make a better tablet" },
            user.Id
        );

        var deleteResult = await repository.DeleteProject(created.Value, Guid.NewGuid());
        Assert.True(deleteResult.IsSuccess);

        var listing = await repository.GetProjects(1, 10, null, null);
        Assert.True(listing.IsSuccess);
        Assert.DoesNotContain(listing.Value.Data, p => p.Id == created.Value);
    }

    [Fact]
    public async Task UpdateStatus_rejects_transition_once_completed()
    {
        await using var context = CreateContext();
        await SeedDepartment(context);
        var repository = CreateRepository(context);
        var actor = await RndTestPeople.Add(context, PermissionKeys.CanUpdateRndProjectStatus);
        var created = await repository.CreateProject(
            new CreateRndProjectRequest { Title = "Project", Objective = "Make a better tablet" },
            actor
        );
        Task<Result> Move(RndProjectStatus status, string comments, Guid by) =>
            repository.UpdateStatus(created.Value, new UpdateRndProjectStatusRequest { Status = status, Comments = comments }, by);

        Assert.Equal("RndProject.Reason", (await Move(RndProjectStatus.Completed, null!, actor)).Errors.Single().Code);
        Assert.Equal("RndTrial.Permission", (await Move(RndProjectStatus.Completed, "No longer needed", Guid.NewGuid())).Errors.Single().Code);
        Assert.True((await Move(RndProjectStatus.Completed, "No longer needed", actor)).IsSuccess);
        Assert.Equal("RndProject.InvalidStatus", (await Move(RndProjectStatus.OnHold, "Wait", actor)).Errors.Single().Code);
    }

    [Fact]
    public async Task GetProjects_filters_by_search_and_status()
    {
        await using var context = CreateContext();
        await SeedDepartment(context);
        var user = await SeedUser(context);
        var repository = CreateRepository(context);

        var capsule = await repository.CreateProject(
            new CreateRndProjectRequest { Title = "Capsule reformulation", Objective = "Make a better tablet" },
            user.Id
        );
        var syrup = await repository.CreateProject(
            new CreateRndProjectRequest { Title = "Syrup stability study", Objective = "Make a better tablet" },
            user.Id
        );
        Assert.True(capsule.IsSuccess);
        Assert.True(syrup.IsSuccess);

        var actor = await RndTestPeople.Add(context, PermissionKeys.CanUpdateRndProjectStatus);
        Assert.True((await repository.UpdateStatus(
            capsule.Value,
            new UpdateRndProjectStatusRequest { Status = RndProjectStatus.OnHold, Comments = "Waiting for the supplier" },
            actor
        )).IsSuccess);

        var bySearch = await repository.GetProjects(1, 10, "Capsule", null);
        Assert.True(bySearch.IsSuccess);
        Assert.Single(bySearch.Value.Data);

        var byStatus = await repository.GetProjects(1, 10, null, RndProjectStatus.OnHold);
        Assert.True(byStatus.IsSuccess);
        Assert.Single(byStatus.Value.Data);
        Assert.Equal(capsule.Value, byStatus.Value.Data.First().Id);
    }
}
