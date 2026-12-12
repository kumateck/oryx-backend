using System.Text.RegularExpressions;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.EmploymentContracts;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Employees;

/// <summary>
/// Writes down what changed about somebody's job, by comparing the record with what is stored. Call it after the change and
/// before saving, so the history is saved with the change or not at all.
/// </summary>
public static partial class JobHistory
{
    public static async Task Record(ApplicationDbContext context, Employee employee, DateTime on)
    {
        var entry = context.Entry(employee);
        if (entry.State is EntityState.Added or EntityState.Detached) return;
        var day = DateTime.SpecifyKind(on.Date, DateTimeKind.Utc);
        T Was<T>(string name) => entry.Property<T>(name).OriginalValue;

        var status = Was<EmployeeStatus>(nameof(Employee.Status));
        if (status == EmployeeStatus.Active && employee.Status == EmployeeStatus.Inactive)
        {
            Add("Left", null, employee.InactiveStatus is { } reason ? Words(reason) : null, employee.ExitDate ?? day);
            foreach (var contract in await context.EmploymentContracts.Where(item => item.EmployeeId == employee.Id && item.ClosedOn == null).ToListAsync())
                contract.ClosedOn = employee.ExitDate ?? day;
        }
        var department = await Department(employee.DepartmentId);
        var designation = await Designation(employee.DesignationId);
        if (status != EmployeeStatus.Active && employee.Status == EmployeeStatus.Active)
        {
            Add(status == EmployeeStatus.New ? "Joined" : "Employed again", null,
                string.Join(", ", new[] { designation, department }.Where(name => !string.IsNullOrWhiteSpace(name))), day);
            return;
        }
        if (Was<Guid?>(nameof(Employee.DepartmentId)) is var oldDepartment && oldDepartment != employee.DepartmentId)
            Add("Department", await Department(oldDepartment), department, day);
        if (Was<Guid?>(nameof(Employee.DesignationId)) is var oldDesignation && oldDesignation != employee.DesignationId)
            Add("Position", await Designation(oldDesignation), designation, day);
        if (Was<EmployeeLevel?>(nameof(Employee.Level)) is var level && level != employee.Level)
            Add("Grade", level is { } before ? Words(before) : null, employee.Level is { } after ? Words(after) : null, day);
        if (Was<EmployeeType>(nameof(Employee.Type)) is var type && type != employee.Type)
            Add("Type of employment", Words(type), Words(employee.Type), day);

        void Add(string what, string from, string to, DateTime date) => context.JobHistory.Add(new JobHistoryEntry
        {
            Id = Guid.NewGuid(), EmployeeId = employee.Id, Date = date, What = what, From = Short(from), To = Short(to),
        });
        Task<string> Department(Guid? id) => context.Departments.IgnoreQueryFilters().Where(item => item.Id == id).Select(item => item.Name).FirstOrDefaultAsync();
        Task<string> Designation(Guid? id) => context.Designations.IgnoreQueryFilters().Where(item => item.Id == id).Select(item => item.Name).FirstOrDefaultAsync();
    }

    private static string Short(string text) => text is { Length: > 300 } ? text[..300] : text;

    /// <summary>SeniorStaff reads "Senior staff".</summary>
    private static string Words<T>(T value) where T : struct, Enum
    {
        var text = Capital().Replace(value.ToString(), " $1").Trim().ToLowerInvariant();
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    [GeneratedRegex("([A-Z])")] private static partial Regex Capital();
}
