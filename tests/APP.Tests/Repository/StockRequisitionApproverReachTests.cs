using APP.Repository;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;
using Xunit;

namespace APP.Tests.Repository;

/// <summary>A stock requisition is raised only when someone other than the requester can see and approve it.</summary>
public class StockRequisitionApproverReachTests
{
    private static readonly Guid Ointment = Guid.NewGuid(), Tablets = Guid.NewGuid(), Planning = Guid.NewGuid();
    private static readonly Guid Judith = Guid.NewGuid(), Kojo = Guid.NewGuid(), Akosua = Guid.NewGuid(), Esi = Guid.NewGuid();
    private static readonly Guid Manager = Guid.NewGuid();

    private static ApplicationDbContext Context()
    {
        var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new TestCurrentUser());
        context.Departments.AddRange(
            new Department { Id = Ointment, Name = "Ointment", Type = DepartmentType.Production },
            new Department { Id = Tablets, Name = "Tablets", Type = DepartmentType.Production },
            new Department { Id = Planning, Name = "Planning", Type = DepartmentType.NonProduction });
        context.Users.AddRange(
            new User { Id = Judith, FirstName = "Judith", Email = "judith@test", DepartmentId = Ointment },
            new User { Id = Kojo, FirstName = "Kojo", Email = "kojo@test", DepartmentId = Ointment },
            new User { Id = Akosua, FirstName = "Akosua", Email = "akosua@test", DepartmentId = Tablets },
            new User { Id = Esi, FirstName = "Esi", Email = "esi@test", DepartmentId = Planning });
        context.Roles.Add(new Role { Id = Manager, Name = "General Manager Production", NormalizedName = "GMP", DisplayName = "General Manager Production" });
        var approval = new Approval { Id = Guid.NewGuid(), ItemType = "StockRequisition" };
        context.Approvals.Add(approval);
        context.ApprovalStages.Add(new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = approval.Id, RoleId = Manager, Order = 1, Required = true });
        context.SaveChanges();
        return context;
    }

    private static void Hold(ApplicationDbContext context, params Guid[] users)
    {
        foreach (var user in users) context.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user, RoleId = Manager });
        context.SaveChanges();
    }

    private static async Task<string?> Raise(ApplicationDbContext context, Guid department = default)
    {
        var result = await StockRequisitionApproverReach.Check(context, "RawStockRequisition", "raw material requisition",
            department == default ? Ointment : department);
        return result.IsFailure ? result.Error.Description : null;
    }

    [Fact]
    public async Task Allows_the_requester_when_they_are_the_only_approver_in_their_department()
    {
        // They may approve their own stock requisition with that role.
        await using var context = Context();
        Hold(context, Judith, Akosua);
        Assert.Null(await Raise(context));
    }

    [Fact]
    public async Task Refuses_when_only_other_production_departments_hold_the_role()
    {
        await using var context = Context();
        Hold(context, Akosua);
        var refusal = await Raise(context);
        Assert.NotNull(refusal);
        Assert.Contains("nobody in Ointment has the General Manager Production role", refusal);
    }

    [Fact]
    public async Task Nonproduction_role_covers_a_requisition_from_another_production_department()
    {
        await using var context = Context();
        (await context.Roles.SingleAsync()).Type = DepartmentType.NonProduction;
        Hold(context, Akosua);
        Assert.Null(await Raise(context));
    }

    [Fact]
    public async Task Allows_an_approver_outside_production()
    {
        await using var context = Context();
        Hold(context, Esi);
        Assert.Null(await Raise(context));
    }

    [Fact]
    public async Task A_disabled_holder_does_not_count()
    {
        await using var context = Context();
        Hold(context, Kojo, Akosua);
        (await context.Users.SingleAsync(user => user.Id == Kojo)).IsDisabled = true;
        await context.SaveChangesAsync();
        Assert.NotNull(await Raise(context));
    }

    [Fact]
    public async Task Uses_the_department_workflow_first_and_allows_requisitions_without_one()
    {
        await using var context = Context();
        Hold(context, Akosua);
        var own = new Approval { Id = Guid.NewGuid(), ItemType = $"RawStockRequisition:{Ointment:D}" };
        context.Approvals.Add(own);
        context.ApprovalStages.Add(new ApprovalStage { Id = Guid.NewGuid(), ApprovalId = own.Id, UserId = Kojo, Order = 1, Required = true });
        await context.SaveChangesAsync();
        // Ointment's own workflow names Kojo, so the default workflow's missing role does not matter.
        Assert.Null(await Raise(context));
        // Tablets has no workflow of its own and Akosua holds the default role there.
        Assert.Null(await Raise(context, Tablets));

        await using var none = Context();
        none.Approvals.RemoveRange(none.Approvals);
        await none.SaveChangesAsync();
        Assert.Null(await Raise(none));
    }

    private sealed class TestCurrentUser : ICurrentUserService
    {
        public Guid? UserId => null;
        public Guid? DepartmentId => null;
        public string DepartmentType => string.Empty;
    }
}
