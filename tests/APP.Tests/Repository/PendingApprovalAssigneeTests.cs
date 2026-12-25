using APP.Repository;
using APP.Services.Approvals;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Permissions;
using DOMAIN.Entities.PurchaseOrders;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>Changing the approver on a workflow changes who must decide the documents already waiting.</summary>
public class PendingApprovalAssigneeTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), D = Guid.NewGuid();

    [Fact]
    public void Every_stage_table_is_covered()
    {
        var stages = typeof(ResponsibleApprovalStage).Assembly.GetTypes().Where(type => type.IsSubclassOf(typeof(ResponsibleApprovalStage)));
        Assert.Equal(stages.Select(type => type.Name).Order(), PendingApprovalAssignees.Tables.Select(table => table.Row.Name).Order());
    }

    [Theory]
    [InlineData("AB", 0, "CB", "CB")] // The first approver is replaced.
    [InlineData("AB", 1, "CB", "AB")] // A signed stage keeps who held it.
    [InlineData("AB", 1, "AC", "AC")] // The stage still to come is replaced.
    [InlineData("AB", 0, "BA", "BA")] // Reordered before anybody signed.
    [InlineData("AB", 1, "BA", "AB")] // Reordered after A signed: B still has to.
    [InlineData("AB", 1, "BC", "AC")]
    [InlineData("AB", 1, "AA", "AA")] // B left, and A was chosen for both stages.
    [InlineData("AB", 0, "CAB", "AB")] // A stage was added: nobody left, so nothing changes.
    [InlineData("AB", 0, "CBD", "CB")]
    [InlineData("ABC", 0, "AC", "ABC")] // A stage was removed: C is not asked twice.
    public void Unsigned_stages_follow_the_workflow(string before, int signed, string workflow, string after)
    {
        var round = before.Select((name, index) => new RequisitionStage
        {
            Order = index + 1, Required = true, RoleId = Id(name), Status = index < signed ? ApprovalStatus.Approved : ApprovalStatus.Pending,
        }).ToList();
        var changed = PendingApprovalAssignees.Reassign(round, Workflow(workflow));
        Assert.Equal(after, string.Concat(round.Select(stage => Name(stage.RoleId))));
        Assert.Equal(before != after, changed);
    }

    [Fact]
    public void A_role_can_be_replaced_by_a_person_and_alternatives_keep_the_roles_that_stay()
    {
        var one = new RequisitionStage { Order = 1, Required = true, RoleId = A };
        Assert.True(PendingApprovalAssignees.Reassign([one], [new() { Order = 1, Required = true, UserId = B }]));
        Assert.Equal((B, null), (one.UserId, one.RoleId));

        RequisitionStage first = new() { Order = 1, Required = true, RoleId = A }, second = new() { Order = 1, Required = true, RoleId = B };
        PendingApprovalAssignees.Reassign([first, second], [new() { Order = 1, RoleId = C }, new() { Order = 1, RoleId = A }]);
        Assert.Equal((A, C), (first.RoleId, second.RoleId));
    }

    [Fact]
    public async Task Saving_the_workflow_moves_waiting_documents_only()
    {
        await using var context = Context();
        await Scenario(context);
    }

    /// <summary>Runs the query of every stage table on PostgreSQL, which the in-memory database cannot check.</summary>
    [AssigneePostgresFact]
    public async Task Saving_the_workflow_works_on_PostgreSQL()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(AssigneePostgresFactAttribute.Variable))
            { Database = $"approval_assignees_{Guid.NewGuid():N}" }.ConnectionString;
        await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection).Options, new NoUser());
        await context.Database.EnsureCreatedAsync();
        try
        {
            await context.Database.OpenConnectionAsync();
            // The suppliers and requisitions behind the purchase orders are not needed.
            await context.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            await Scenario(context);
        }
        finally { await context.Database.EnsureDeletedAsync(); }
    }

    [Fact]
    public async Task Without_the_current_permission_nothing_changes()
    {
        await using var context = Context();
        var actor = Guid.NewGuid();
        var approval = await Setup(context, actor, PermissionKeys.CanViewPendingApprovals);
        var result = await Repository(context).UpdateApproval(Request("CD"), approval, actor);
        Assert.Equal("Approval.Permission", result.Error.Code);
        context.ChangeTracker.Clear();
        Assert.Equal([A, B], await context.ApprovalStages.OrderBy(stage => stage.Order).Select(stage => stage.RoleId!.Value).ToListAsync());
    }

    private static async Task Scenario(ApplicationDbContext context)
    {
        var actor = Guid.NewGuid();
        var approval = await Setup(context, actor, PermissionKeys.CanEditApprovalWorkflow);
        Guid waiting = Guid.NewGuid(), half = Guid.NewGuid(), approved = Guid.NewGuid(), rejected = Guid.NewGuid(), other = Guid.NewGuid();
        var otherApproval = new Approval { Id = Guid.NewGuid(), ItemType = "Other" };
        context.Approvals.Add(otherApproval);
        Add(waiting, approval, ApprovalStatus.Pending, ApprovalStatus.Pending);
        Add(half, approval, ApprovalStatus.Approved, ApprovalStatus.Pending);
        Add(approved, approval, ApprovalStatus.Approved, ApprovalStatus.Approved);
        Add(rejected, approval, ApprovalStatus.Rejected, ApprovalStatus.Pending);
        Add(other, otherApproval.Id, ApprovalStatus.Pending, ApprovalStatus.Pending);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        Assert.True((await Repository(context).UpdateApproval(Request("CD"), approval, actor)).IsSuccess);
        context.ChangeTracker.Clear();
        Assert.Equal("CD", await Approvers(waiting));
        Assert.Equal("AD", await Approvers(half));
        Assert.Equal("AB", await Approvers(approved));
        Assert.Equal("AB", await Approvers(rejected));
        Assert.Equal("AB", await Approvers(other));
        var open = await context.PurchaseOrderApprovals.IgnoreAutoIncludes().SingleAsync(row => row.PurchaseOrderId == waiting && row.Order == 1);
        Assert.NotNull(open.ActivatedAt);
        Assert.NotNull(ApprovalSteps.Current([open], Guid.NewGuid(), [C]));
        Assert.Null(ApprovalSteps.Current([open], Guid.NewGuid(), [A]));

        void Add(Guid order, Guid workflow, params ApprovalStatus[] statuses)
        {
            context.PurchaseOrders.Add(new PurchaseOrder { Id = order, Code = order.ToString() });
            for (var index = 0; index < statuses.Length; index++)
                context.PurchaseOrderApprovals.Add(new PurchaseOrderApproval
                {
                    Id = Guid.NewGuid(), PurchaseOrderId = order, ApprovalId = workflow, Order = index + 1, Required = true,
                    RoleId = index == 0 ? A : B, Status = statuses[index],
                    ActivatedAt = index == 0 || statuses[0] == ApprovalStatus.Approved ? DateTime.UtcNow : null,
                });
        }
        async Task<string> Approvers(Guid order) => string.Concat((await context.PurchaseOrderApprovals.IgnoreQueryFilters().IgnoreAutoIncludes()
            .Where(row => row.PurchaseOrderId == order).OrderBy(row => row.Order).ToListAsync()).Select(row => Name(row.RoleId)));
    }

    private static async Task<Guid> Setup(ApplicationDbContext context, Guid actor, string key)
    {
        context.Users.Add(new User { Id = actor, FirstName = "Ama", LastName = "Admin" });
        foreach (var id in new[] { A, B, C, D }) context.Roles.Add(new Role { Id = id, Name = Name(id), DisplayName = Name(id) });
        var role = new Role { Id = Guid.NewGuid(), Name = key, DisplayName = key };
        var claim = new IdentityRoleClaim<Guid> { Id = 1, RoleId = role.Id, ClaimType = AppConstants.Permission, ClaimValue = key };
        context.AddRange(role, claim, new PermissionType { Id = Guid.NewGuid(), Key = key, RoleClaimId = claim.Id, Type = "Access" },
            new IdentityUserRole<Guid> { UserId = actor, RoleId = role.Id });
        var approval = new Approval
        {
            Id = Guid.NewGuid(), ItemType = nameof(PurchaseOrder),
            ApprovalStages = [new() { Id = Guid.NewGuid(), Order = 1, Required = true, RoleId = A }, new() { Id = Guid.NewGuid(), Order = 2, Required = true, RoleId = B }],
        };
        context.Approvals.Add(approval);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
        return approval.Id;
    }

    private static Guid Id(char name) => name switch { 'A' => A, 'B' => B, 'C' => C, _ => D };
    private static string Name(Guid? id) => id == A ? "A" : id == B ? "B" : id == C ? "C" : id == D ? "D" : "?";
    private static List<CreateApprovalStageRequest> Workflow(string names) =>
        names.Select((name, index) => new CreateApprovalStageRequest { Order = index + 1, Required = true, RoleId = Id(name) }).ToList();
    private static CreateApprovalRequest Request(string names) => new() { ItemType = nameof(PurchaseOrder), ApprovalStages = Workflow(names) };

    private static ApplicationDbContext Context() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new NoUser());

    private static ApprovalRepository Repository(ApplicationDbContext context) => new(context, new MapperConfiguration(mapping =>
    {
        mapping.CreateMap<CreateApprovalRequest, Approval>(); mapping.CreateMap<CreateApprovalStageRequest, ApprovalStage>();
    }).CreateMapper(), null!, null!, NullLogger<ApprovalRepository>.Instance, null!, new NoOpProductionActivityStepEventPublisher());

    private sealed class RequisitionStage : ResponsibleApprovalStage;

    private sealed class NoUser : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }
}

public sealed class AssigneePostgresFactAttribute : FactAttribute
{
    internal const string Variable = "ORYX_APPROVAL_ASSIGNEE_TEST_CONNECTION";

    public AssigneePostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable} to a disposable local PostgreSQL server; the test creates and drops its own database.";
    }
}
