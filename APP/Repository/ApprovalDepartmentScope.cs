using System.Linq.Expressions;
using DOMAIN.Entities.Base;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Production users may act only on work owned by their own department, and nobody is asked to approve what they raised.
/// </summary>
internal sealed record ApprovalDepartmentScope(Guid? DepartmentId = null, bool Denied = false)
{
    /// <summary>The approver, and whoever is looking at the queue for them.</summary>
    private Guid[] People { get; init; } = [];

    internal static async Task<ApprovalDepartmentScope> For(ApplicationDbContext context, Guid assigneeId, Guid? viewerId = null)
    {
        var departments = await context.Users.AsNoTracking()
            .Where(user => user.Id == assigneeId || user.Id == viewerId)
            .Where(user => context.Departments.IgnoreQueryFilters().Any(department =>
                department.Id == user.DepartmentId && department.Type == DepartmentType.Production))
            .Select(user => user.DepartmentId).Distinct().ToListAsync();
        // A delegated approval must be within both people's scope.
        return new(departments.Count > 1 ? null : departments.FirstOrDefault(), departments.Count > 1)
            { People = viewerId is { } viewer && viewer != assigneeId ? [assigneeId, viewer] : [assigneeId] };
    }

    internal IQueryable<T> Apply<T>(IQueryable<T> query, Expression<Func<T, Guid?>> department)
    {
        if (Denied) return query.Where(_ => false);
        if (DepartmentId is not { } home) return query;

        Expression<Func<Guid?, bool>> matches = owner => owner == home;
        var body = new Replace(matches.Parameters[0], department.Body).Visit(matches.Body);
        return query.Where(Expression.Lambda<Func<T, bool>>(body, department.Parameters));
    }

    /// <summary>The same rule for one record that is already loaded.</summary>
    internal bool Covers(Guid? department) => !Denied && (DepartmentId is not { } home || department == home);

    /// <summary>Leaves out what these people raised. The decision itself checks this again, with everyone who raised the document.</summary>
    internal IQueryable<T> NotOwn<T>(IQueryable<T> query) where T : BaseEntity =>
        People.Length == 0 ? query : query.Where(item => item.CreatedById == null || !People.Contains(item.CreatedById.Value));

    private sealed class Replace(Expression from, Expression to) : ExpressionVisitor
    {
        public override Expression Visit(Expression node) => node == from ? to : base.Visit(node);
    }
}
