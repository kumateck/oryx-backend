using APP.Repository;
using DOMAIN.Entities.Formulas;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Formulas;

public static class FormulaApprovalAssignment
{
    public static async Task<bool> AllowsAsync(ApplicationDbContext context,
        Guid actorId, bool approve, CancellationToken cancellationToken) =>
        (await ResolveAsync(context, actorId, approve, cancellationToken)).Allowed;

    internal static async Task<IQueryable<FormulaRevision>> ForApproval(ApplicationDbContext context, Guid actorId,
        IQueryable<FormulaRevision> revisions, bool requireWorkflow, CancellationToken token)
    {
        var assignment = await ResolveAsync(context, actorId, true, token);
        if (!assignment.Configured && !requireWorkflow) return revisions;
        if (!assignment.Allowed) return revisions.Where(_ => false);
        if (assignment.Shared) return revisions;
        var scope = await ApprovalDepartmentScope.For(context, actorId);
        return scope.Apply(revisions, revision => revision.CreatedBy.DepartmentId);
    }

    private static async Task<(bool Configured, bool Allowed, bool Shared)> ResolveAsync(ApplicationDbContext context,
        Guid actorId, bool approve, CancellationToken cancellationToken)
    {
        var stages = await context.ApprovalStages.AsNoTracking()
            .Where(item => item.Approval.ItemType == "FormulaRevision")
            .OrderBy(item => item.Order).ToListAsync(cancellationToken);
        if (stages.Count != 2) return (stages.Count > 0, false, false);
        var stage = approve ? stages[^1] : stages[0];
        if (stage.UserId is { } person) return (true, person == actorId, false);
        if (stage.RoleId is not { } role) return (true, false, false);
        var roles = await ApprovalRoles.Load(context, actorId, [role]);
        return (true, roles.Current.Contains(role), roles.AcrossDepartments(stage));
    }
}
