using System.Linq.Expressions;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>Production users may act only on work owned by their own department.</summary>
internal sealed record ApprovalDepartmentScope(Guid? DepartmentId = null, bool Denied = false)
{
    internal static async Task<ApprovalDepartmentScope> For(ApplicationDbContext context, Guid assigneeId, Guid? viewerId = null)
    {
        var departments = await context.Users.AsNoTracking()
            .Where(user => user.Id == assigneeId || user.Id == viewerId)
            .Where(user => context.Departments.IgnoreQueryFilters().Any(department =>
                department.Id == user.DepartmentId && department.Type == DepartmentType.Production))
            .Select(user => user.DepartmentId).Distinct().ToListAsync();
        // A delegated approval must be within both people's scope.
        return departments.Count > 1 ? new(Denied: true) : new(departments.FirstOrDefault());
    }

    internal IQueryable<T> Apply<T>(IQueryable<T> query, Expression<Func<T, Guid?>> department)
    {
        if (Denied) return query.Where(_ => false);
        if (DepartmentId is not { } home) return query;

        Expression<Func<Guid?, bool>> matches = owner => owner == home;
        var body = new Replace(matches.Parameters[0], department.Body).Visit(matches.Body);
        return query.Where(Expression.Lambda<Func<T, bool>>(body, department.Parameters));
    }

    private sealed class Replace(Expression from, Expression to) : ExpressionVisitor
    {
        public override Expression Visit(Expression node) => node == from ? to : base.Visit(node);
    }
}
