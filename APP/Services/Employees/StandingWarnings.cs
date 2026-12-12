using DOMAIN.Entities.Employees;
using DOMAIN.Entities.StaffCases;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Employees;

/// <summary>Keeps the warning or suspension on the employee record the same as the decisions that still count.</summary>
public static class StandingWarnings
{
    public static EmployeeActiveStatus? Status(StaffCaseOutcome? outcome) => outcome switch
    {
        StaffCaseOutcome.WrittenWarning => EmployeeActiveStatus.Warning,
        StaffCaseOutcome.FinalWarning => EmployeeActiveStatus.FinalWarning,
        StaffCaseOutcome.Suspension => EmployeeActiveStatus.Suspension,
        _ => null,
    };

    /// <summary>
    /// Sets the strongest decision that still counts. When none does, clears the record only if it still shows
    /// <paramref name="ended"/>, so a status HR set by hand stays. The caller saves.
    /// </summary>
    public static async Task<Error> Settle(ApplicationDbContext context, Employee person, EmployeeActiveStatus? ended, DateTime now, CancellationToken token = default)
    {
        if (person.Status != EmployeeStatus.Active) return null;
        // Local includes the decision being made, which is not saved yet.
        await context.StaffCases.Where(item => item.EmployeeId == person.Id && item.Outcome != null).LoadAsync(token);
        var strongest = context.StaffCases.Local
            .Where(item => item.EmployeeId == person.Id && item.DeletedAt is null && item.OutcomeEndedAt is null && item.OutcomeUntil >= now.Date && Status(item.Outcome) is not null)
            .OrderByDescending(item => Status(item.Outcome)).ThenByDescending(item => item.OutcomeUntil).FirstOrDefault();
        if (strongest is null && (ended is null || person.ActiveStatus != ended)) return null;
        var status = Status(strongest?.Outcome);
        if (status is not null && status != EmployeeActiveStatus.Suspension && person.ActiveStatus > status && person.ActiveStatus != ended) return null;
        return EmploymentStatus.Apply(person, new UpdateEmployeeStatus
        {
            Status = EmployeeStatus.Active, ActiveStatus = status, SuspensionStartDate = strongest?.OutcomeFrom, SuspensionEndDate = strongest?.OutcomeUntil,
        }, now);
    }
}
