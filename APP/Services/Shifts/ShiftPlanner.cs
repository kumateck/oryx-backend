using APP.Services.Authorization;
using APP.Services.NotificationService;
using APP.Utils;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Shifts;

/// <summary>
/// The signed-in person and the departments whose rosters they work on: their own and its sub-departments, or every
/// department with <c>CanPlanAllDepartmentShifts</c>. Read from the database, never from the token.
/// </summary>
public sealed class ShiftPlanner
{
    private readonly HashSet<string> _keys;
    private readonly HashSet<Guid> _departments;

    private ShiftPlanner(Guid? userId, HashSet<string> keys, HashSet<Guid> departments) =>
        (UserId, _keys, _departments) = (userId, keys, departments);

    public Guid? UserId { get; }
    public bool AllDepartments => _keys.Contains(PermissionKeys.CanPlanAllDepartmentShifts);
    public IReadOnlyCollection<Guid> Departments => _departments;

    public static async Task<ShiftPlanner> Load(ApplicationDbContext context, Guid? userId)
    {
        var keys = await CurrentPermissionSet.Load(context, userId);
        var own = await context.Users.Where(user => user.Id == userId).Select(user => user.DepartmentId).FirstOrDefaultAsync();
        var departments = own is null ? []
            : await context.Departments.Where(item => item.Id == own || item.ParentDepartmentId == own).Select(item => item.Id).ToListAsync();
        return new ShiftPlanner(userId, keys, departments.ToHashSet());
    }

    public bool Holds(string key) => _keys.Contains(key);
    public bool Covers(Guid departmentId) => AllDepartments || _departments.Contains(departmentId);

    public Error Outside(Guid departmentId) => Covers(departmentId) ? null
        : Error.Forbidden("ShiftSchedule.OtherDepartment", "You can plan shifts only for your own department.");

    /// <summary>
    /// Who to tell that a department's roster needs them: people with the key in that department, or in its parent. Only
    /// when there is nobody there, the people who plan for every department, except those in another production department.
    /// </summary>
    public static async Task<List<User>> Holders(ApplicationDbContext context, string key, Guid departmentId, CancellationToken token = default)
    {
        var parent = await context.Departments.Where(item => item.Id == departmentId).Select(item => item.ParentDepartmentId).FirstOrDefaultAsync(token);
        var near = await PermissionHolders.Query(context, [key])
            .Where(user => user.DepartmentId == departmentId || (parent != null && user.DepartmentId == parent)).ToListAsync(token);
        if (near.Count > 0) return near;
        var everywhere = PermissionHolders.Query(context, [PermissionKeys.CanPlanAllDepartmentShifts]).Select(user => user.Id);
        var mayTell = await new AlertDepartments(context).MayTell(token);
        return (await PermissionHolders.Query(context, [key]).Where(user => everywhere.Contains(user.Id)).ToListAsync(token))
            .Where(user => mayTell(user, departmentId)).ToList();
    }
}
