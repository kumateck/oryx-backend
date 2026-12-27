using DOMAIN.Entities.Products;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Authorization;

/// <summary>
/// The role type and division that narrow what a caller may see. Always today's: roles are never recorded in report history,
/// so a report for a past date reads this before its history scope opens.
/// </summary>
public sealed record LiveReader(DepartmentType RoleType, Division? Division)
{
    public static readonly object Key = new();

    public static async Task<Result<LiveReader>> Load(ApplicationDbContext context, Guid roleId, Guid departmentId)
    {
        var role = await context.Roles.Where(r => r.Id == roleId).Select(r => new { r.Type }).FirstOrDefaultAsync();
        if (role is null)
            return Error.NotFound("Role.NotFound", "Role not found");

        var department = await context.Departments.Where(d => d.Id == departmentId).Select(d => new { d.Division }).FirstOrDefaultAsync();
        if (department is null)
            return Error.NotFound("Department.NotFound", "Department not found");

        return new LiveReader(role.Type, department.Division);
    }
}
