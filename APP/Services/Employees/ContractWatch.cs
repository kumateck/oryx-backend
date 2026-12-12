using DOMAIN.Entities.Employees;
using DOMAIN.Entities.EmploymentContracts;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Employees;

/// <summary>What needs doing about somebody's contract: the same answer on the list, on their page and in the reminders.</summary>
public static class ContractWatch
{
    public static async Task<EmploymentRules> Rules(ApplicationDbContext context, CancellationToken token = default) =>
        await context.EmploymentRules.OrderBy(item => item.CreatedAt).FirstOrDefaultAsync(token) ?? new EmploymentRules();

    public static EmploymentContract Current(IEnumerable<EmploymentContract> contracts) =>
        contracts.Where(item => item.ClosedOn is null).MaxBy(item => item.StartDate);

    /// <summary>The most pressing matter first. The contracts are all those of this person.</summary>
    public static (ContractAttention Attention, DateTime? Date) Look(Employee person, IReadOnlyCollection<EmploymentContract> contracts,
        EmploymentRules rules, DateTime now)
    {
        var today = now.Date;
        var soon = today.AddDays(rules.ReminderDays);
        var current = Current(contracts);
        if (current?.EndDate is { } over && over.Date < today) return (ContractAttention.ContractOver, over);
        if (TemporarySince(person, contracts) is { } since && since.AddMonths(rules.TemporaryLimitMonths) is var limit && limit.Date <= soon)
            return (ContractAttention.TemporaryLimit, limit);
        if (current is null) return (ContractAttention.NoContract, null);
        if (current.EndDate is { } end && end.Date <= soon) return (ContractAttention.ContractEnding, end);
        if (current is { ConfirmedOn: null, ProbationEndDate: { } probation } && probation.Date <= soon)
            return (probation.Date < today ? ContractAttention.ProbationOver : ContractAttention.ProbationEnding, probation);
        return (ContractAttention.None, null);
    }

    /// <summary>
    /// The day unbroken temporary work began, or null for other staff. Contracts that follow each other without a day between
    /// count as one. Somebody marked casual with no contract yet counts from their employment date.
    /// </summary>
    public static DateTime? TemporarySince(Employee person, IReadOnlyCollection<EmploymentContract> contracts)
    {
        var current = Current(contracts);
        if (current is null) return person.Type == EmployeeType.Casual ? person.DateEmployed.Date : null;
        if (current.Kind != ContractKind.Temporary) return null;
        var since = current.StartDate.Date;
        foreach (var earlier in contracts.Where(item => item.ClosedOn is not null && item.Kind == ContractKind.Temporary).OrderByDescending(item => item.StartDate))
        {
            var worked = earlier.EndDate is { } end && end < earlier.ClosedOn ? end.Date : earlier.ClosedOn!.Value.Date;
            if (earlier.StartDate.Date >= since) continue;
            if (worked.AddDays(1) < since) break;
            since = earlier.StartDate.Date;
        }
        return since;
    }
}
