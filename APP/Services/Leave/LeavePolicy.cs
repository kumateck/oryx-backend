using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveBalances;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Leave;

/// <summary>What the company's leave rules give one person.</summary>
public sealed class LeavePolicy
{
    private readonly LeaveRules rules;
    private readonly Dictionary<EmployeeLevel, LeaveGradeRule> grades;
    private readonly Dictionary<Guid, int> designations;
    private readonly Dictionary<(Guid Employee, int Year), int> personal;

    private LeavePolicy(LeaveRules rules, Dictionary<Guid, int> designations, Dictionary<(Guid, int), int> personal)
    {
        this.rules = rules;
        this.designations = designations;
        this.personal = personal;
        grades = rules.Grades.ToDictionary(g => g.Level);
    }

    public bool Saved => rules.Id != Guid.Empty;
    public int StartMonth => rules.YearStartMonth;
    public bool Monthly => rules.Grant == LeaveGrantMethod.MonthlyShare;

    public static async Task<LeaveRules> Rules(ApplicationDbContext context, CancellationToken token = default) =>
        await context.LeaveRules.Include(r => r.Grades).OrderBy(r => r.CreatedAt).FirstOrDefaultAsync(token) ?? new LeaveRules();

    public static async Task<LeavePolicy> Load(ApplicationDbContext context, CancellationToken token = default)
    {
        var rules = await Rules(context, token);
        var designations = await context.Designations.IgnoreQueryFilters().AsNoTracking().Select(d => new { d.Id, d.MaximumLeaveDays }).ToDictionaryAsync(d => d.Id, d => d.MaximumLeaveDays, token);
        var personal = (await context.LeaveEntitlements.AsNoTracking().Where(e => e.DeletedAt == null && e.LastDeletedById == null)
                .Select(e => new { e.EmployeeId, e.Year, e.DaysAllowed, e.CreatedAt }).ToListAsync(token))
            .GroupBy(e => (e.EmployeeId, e.Year)).ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.CreatedAt).First().DaysAllowed);
        return new LeavePolicy(rules, designations, personal);
    }

    /// <summary>The person's own figure for the year, then their grade's, then their designation's, and never under the minimum.</summary>
    public int DaysPerYear(Employee person, int year)
    {
        if (personal.TryGetValue((person.Id, year), out var own)) return own;
        var days = Grade(person)?.DaysPerYear ?? DesignationDays(person) ?? 0;
        return Math.Max(days, rules.MinimumDays);
    }

    public int? DesignationDays(Employee person) =>
        person.DesignationId is { } id && designations.TryGetValue(id, out var days) ? days : null;

    /// <summary>The most days that move to the next year, or null for all of them, and the months they stay usable.</summary>
    public (int? Days, int? Months) CarryOver(Employee person) =>
        Grade(person) is { } grade ? (grade.CarryOverDays, grade.CarryOverMonths) : (rules.CarryOverDays, rules.CarryOverMonths);

    private LeaveGradeRule Grade(Employee person) => person.Level is { } level ? grades.GetValueOrDefault(level) : null;
}
