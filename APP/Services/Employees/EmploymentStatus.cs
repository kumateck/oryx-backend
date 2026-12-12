using DOMAIN.Entities.Employees;
using SHARED;

namespace APP.Services.Employees;

/// <summary>
/// The one place an employee becomes active, suspended or inactive, so the reason and dates always agree with the status.
/// Turnover and exit reports count leavers by the exit date set here.
/// </summary>
public static class EmploymentStatus
{
    public static Error Apply(Employee employee, UpdateEmployeeStatus change, DateTime today)
    {
        if (change.Status == EmployeeStatus.Inactive) return Leave(employee, change, today.Date);

        if (change.ActiveStatus == EmployeeActiveStatus.Suspension)
        {
            if (change.SuspensionStartDate is not { } from || change.SuspensionEndDate is not { } to)
                return Error.Validation("Employee.SuspensionDates", "A suspension needs a start date and an end date.");
            if (to.Date < from.Date)
                return Error.Validation("Employee.SuspensionDates", "The suspension must end on or after its start date.");
        }

        Rejoin(employee);
        var suspended = change.ActiveStatus == EmployeeActiveStatus.Suspension;
        employee.Status = change.Status;
        employee.ActiveStatus = change.ActiveStatus;
        employee.SuspensionStartDate = suspended ? Day(change.SuspensionStartDate!.Value) : null;
        employee.SuspensionEndDate = suspended ? Day(change.SuspensionEndDate!.Value) : null;
        return null;
    }

    /// <summary>The status part of a full employee update.</summary>
    public static Error Apply(Employee employee, UpdateEmployeeRequest profile, DateTime today) =>
        Apply(employee, new UpdateEmployeeStatus
        {
            Status = profile.Status,
            ActiveStatus = profile.ActiveStatus,
            InactiveStatus = profile.InactiveStatus,
            SuspensionStartDate = profile.SuspensionStartDate,
            SuspensionEndDate = profile.SuspensionEndDate,
            ExitDate = profile.ExitDate,
        }, today);

    /// <summary>Clears the exit when somebody who left is employed again.</summary>
    public static void Rejoin(Employee employee)
    {
        employee.InactiveStatus = null;
        employee.ExitDate = null;
    }

    private static Error Leave(Employee employee, UpdateEmployeeStatus change, DateTime today)
    {
        // Saving other details of somebody who already left keeps the exit that was recorded.
        var left = employee.Status == EmployeeStatus.Inactive;
        var reason = change.InactiveStatus ?? (left ? employee.InactiveStatus : null);
        if (reason is null && !left) return Error.Validation("Employee.ExitReason", "Choose why the employee is leaving.");

        var exit = change.ExitDate?.Date ?? (left ? employee.ExitDate?.Date : today);
        if (exit > today)
            return Error.Validation("Employee.ExitDate", "The exit date cannot be in the future. Make the employee inactive on or after their last day.");
        if (exit < employee.DateEmployed.Date)
            return Error.Validation("Employee.ExitDate", $"The exit date cannot be before the employment date, {employee.DateEmployed:dd MMM yyyy}.");

        employee.Status = EmployeeStatus.Inactive;
        employee.InactiveStatus = reason;
        employee.ExitDate = exit is { } day ? Day(day) : null;
        employee.ActiveStatus = null;
        employee.SuspensionStartDate = null;
        employee.SuspensionEndDate = null;
        return null;
    }

    private static DateTime Day(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);
}
