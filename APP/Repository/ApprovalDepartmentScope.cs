using System.Linq.Expressions;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Products;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Production users normally act on work owned by their own department.
/// Certificates assigned directly to non-production roles follow the role across departments.
/// Finished goods follow the division instead (<see cref="FinishedGoodsDivision"/>).
/// </summary>
internal sealed record ApprovalDepartmentScope(Guid? DepartmentId = null, bool Denied = false)
{
    /// <summary>The approver, and whoever is looking at the queue for them.</summary>
    private Guid[] People { get; init; } = [];
    internal bool IsDelegated => People.Length > 1;

    internal static async Task<ApprovalDepartmentScope> For(ApplicationDbContext context, Guid assigneeId, Guid? viewerId = null)
    {
        var departments = await context.Users.AsNoTracking()
            .Where(user => user.Id == assigneeId || user.Id == viewerId)
            .SelectMany(user => context.Departments.IgnoreQueryFilters().Where(department =>
                department.Id == user.DepartmentId && department.Type == DepartmentType.Production))
            .Select(department => new { department.Id, department.Division }).Distinct().ToListAsync();
        var divisions = departments.Select(department => department.Division).Distinct().ToList();
        // A delegated approval must be within both people's scope.
        return new(departments.Count > 1 ? null : departments.FirstOrDefault()?.Id, departments.Count > 1)
        {
            People = viewerId is { } viewer && viewer != assigneeId ? [assigneeId, viewer] : [assigneeId],
            Division = divisions.Count == 1 ? divisions[0] : null,
            DivisionDenied = divisions.Count > 1,
        };
    }

    /// <summary>The production division finished goods are limited to; null outside production.</summary>
    internal Division? Division { get; init; }

    /// <summary>A delegation between people of different divisions reaches no finished goods.</summary>
    internal bool DivisionDenied { get; init; }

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

    /// <summary>The same, except for documents whose raiser may decide them (<see cref="ApprovalDocument.RaiserMayDecide"/>).</summary>
    internal IQueryable<T> NotOwn<T>(IQueryable<T> query, Expression<Func<T, bool>> raiserMayDecide) where T : BaseEntity
    {
        if (People.Length == 0) return query;
        Expression<Func<T, bool>> notOwn = item => item.CreatedById == null || !People.Contains(item.CreatedById.Value);
        var exempt = new Replace(raiserMayDecide.Parameters[0], notOwn.Parameters[0]).Visit(raiserMayDecide.Body);
        return query.Where(Expression.Lambda<Func<T, bool>>(Expression.OrElse(exempt, notOwn.Body), notOwn.Parameters));
    }

    /// <summary>Allows a submitter's own assignment while keeping delegated approvals independent of the submitter.</summary>
    internal IQueryable<T> DirectAssignmentMayBeOwn<T>(IQueryable<T> query) where T : BaseEntity =>
        IsDelegated ? NotOwn(query) : query;

    private sealed class Replace(Expression from, Expression to) : ExpressionVisitor
    {
        public override Expression Visit(Expression node) => node == from ? to : base.Visit(node);
    }
}
