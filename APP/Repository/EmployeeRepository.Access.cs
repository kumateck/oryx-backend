using APP.Services.Authorization;
using APP.Services.Employees;
using APP.Utils;
using DOMAIN.Entities.Employees;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class EmployeeRepository
{
    public async Task<Result> UpdateEmployeeStatus(Guid employeeId, UpdateEmployeeStatus status, Guid actorId)
    {
        var employee = await context.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);
        if (employee == null) return Error.NotFound("Employee.NotFound", "Employee not found");

        var grants = await CurrentPermissionSet.Load(context, actorId);
        if (AccessGuard.Missing(grants, PermissionKeys.CanUpdateEmployeeInfo, "change an employee's status") is { } refused) return refused;
        if (status.Status == EmployeeStatus.Inactive && EndingOwnEmployment(employee, actorId) is { } self) return self;

        if (EmploymentStatus.Apply(employee, status, DateTime.UtcNow) is { } invalid) return invalid;
        if (employee.Status == EmployeeStatus.Inactive) await SignInClosure.Close(context, employee);
        await JobHistory.Record(context, employee, DateTime.UtcNow);

        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteEmployee(Guid id, Guid userId)
    {
        var employee = await context.Employees.FirstOrDefaultAsync(e => e.Id == id);
        if (employee == null) return Error.NotFound("Employee.NotFound", "Employee not found");

        var grants = await CurrentPermissionSet.Load(context, userId);
        if (AccessGuard.Missing(grants, PermissionKeys.CanDeleteEmployee, "delete employees") is { } refused) return refused;
        if (EndingOwnEmployment(employee, userId) is { } self) return self;

        employee.DeletedAt = DateTime.UtcNow;
        employee.LastDeletedById = userId;
        await SignInClosure.Close(context, employee);

        await context.SaveChangesAsync();
        return Result.Success();
    }

    private static Error EndingOwnEmployment(Employee employee, Guid actorId) =>
        employee.UserId is { } account ? AccessGuard.Self(actorId, account, "end employment") : null;
}
