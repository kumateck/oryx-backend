using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services;

/// <summary>
/// Somebody a run pays. <see cref="Settlement"/> is for a person who left before the period and is still owed something:
/// they get their unpaid overtime and one-off items, but no salary.
/// </summary>
public sealed record PayrollPerson(Guid Id, string Name, string StaffNumber, EmployeeLevel? Level, DateTime Joined, DateTime? Left, bool Settlement = false)
{
    public string Label => string.IsNullOrWhiteSpace(StaffNumber) ? Name : $"{Name} ({StaffNumber})";
}

public static class PayrollPeople
{
    /// <summary>
    /// Everyone employed at any time in the period, including those who have left since it began, and earlier leavers who are still
    /// owed overtime or a one-off addition.
    /// </summary>
    public static async Task<List<PayrollPerson>> ForRun(ApplicationDbContext context, PayrollRun run)
    {
        var (start, end) = PayrollPeriod.Of(run);
        var people = (await context.Employees.AsNoTracking()
                .Where(e => e.DateEmployed < end && (e.Status == EmployeeStatus.Active || (e.Status == EmployeeStatus.Inactive && e.ExitDate != null)))
                .Select(e => new { e.Id, Name = e.FirstName + " " + e.LastName, e.StaffNumber, e.Level, e.DateEmployed, e.Status, e.ExitDate }).ToListAsync())
            .Select(e => new PayrollPerson(e.Id, e.Name, e.StaffNumber, e.Level, e.DateEmployed.Date,
                // Someone who left after the period worked all of it, so this run is not their final pay.
                e.Status == EmployeeStatus.Inactive && e.ExitDate < end ? e.ExitDate!.Value.Date : null))
            .ToList();

        var gone = people.Where(p => p.Left < start).Select(p => p.Id).ToList();
        var owed = gone.Count == 0 ? [] : await StillOwed(context, run, gone);
        return people.Where(p => !(p.Left < start)).Concat(people.Where(p => owed.Contains(p.Id)).Select(p => p with { Settlement = true }))
            .OrderBy(p => p.Name).ToList();
    }

    private static async Task<HashSet<Guid>> StillOwed(ApplicationDbContext context, PayrollRun run, List<Guid> gone)
    {
        var (_, end) = PayrollPeriod.Of(run);
        var owed = (await PayrollItems.Additions(context, run).Where(a => !a.IsRecurring && gone.Contains(a.EmployeeId)).Select(a => a.EmployeeId).ToListAsync()).ToHashSet();

        var rates = await context.OvertimeRates.AsNoTracking().Select(r => r.EffectiveFrom).ToListAsync();
        if (rates.Count == 0) return owed;
        var first = rates.Min();
        var worked = (await context.OvertimeRequests.AsNoTracking()
                .Where(o => o.Status == OvertimeStatus.Approved && o.OvertimeDate >= first && o.OvertimeDate < end && o.Employees.Any(e => gone.Contains(e.Id)))
                .Select(o => new { o.Id, People = o.Employees.Select(e => e.Id).ToList() }).ToListAsync())
            .SelectMany(o => o.People.Where(gone.Contains).Select(person => (Request: o.Id, Person: person))).ToList();
        var paid = await PayrollItems.PaidOvertime(context, run, worked.Select(o => o.Request).Distinct().ToList());
        owed.UnionWith(worked.Where(o => !paid.Contains(o)).Select(o => o.Person));
        return owed;
    }
}

/// <summary>A payroll covers one month. The last day is stored as a date, so it is counted whole.</summary>
public static class PayrollPeriod
{
    /// <summary>The first day, and the day after the last.</summary>
    public static (DateTime Start, DateTime End) Of(PayrollRun run) => (Day(run.PeriodStart), Day(run.PeriodEnd).AddDays(1));

    public static bool IsOneMonth(DateTime start, DateTime end) => end.Date == start.Date.AddMonths(1).AddDays(-1);

    public static DateTime Day(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);
}

/// <summary>
/// The additions, deductions and overtime a run must settle. A recurring item counts in every period it covers. A one-off
/// item counts once, in the first run that can take it, and the payslip line keeps its id.
/// </summary>
public static class PayrollItems
{
    public static IQueryable<PayrollAddition> Additions(ApplicationDbContext context, PayrollRun run)
    {
        var (runId, (start, end)) = (run.Id, PayrollPeriod.Of(run));
        return context.PayrollAdditions.Where(a => a.EffectiveFrom < end
            && ((a.IsRecurring && (a.EffectiveTo == null || a.EffectiveTo > start))
                || (!a.IsRecurring && !context.PayslipLineItems.Any(l => l.PayrollAdditionId == a.Id && l.Payslip.PayrollRunId != runId
                    && l.Payslip.PayrollRun.Status != PayrollRunStatus.Cancelled))));
    }

    public static IQueryable<PayrollDeduction> Deductions(ApplicationDbContext context, PayrollRun run)
    {
        var (runId, (start, end)) = (run.Id, PayrollPeriod.Of(run));
        return context.PayrollDeductions.Where(d => d.EffectiveFrom < end
            && ((d.IsRecurring && (d.EffectiveTo == null || d.EffectiveTo > start))
                || (!d.IsRecurring && !context.PayslipLineItems.Any(l => l.PayrollDeductionId == d.Id && l.Payslip.PayrollRunId != runId
                    && l.Payslip.PayrollRun.Status != PayrollRunStatus.Cancelled))));
    }

    public static async Task<HashSet<(Guid Request, Guid Person)>> PaidOvertime(ApplicationDbContext context, PayrollRun run, List<Guid> requestIds) =>
        (await context.PayslipLineItems.AsNoTracking()
            .Where(l => l.OvertimeRequestId != null && requestIds.Contains(l.OvertimeRequestId.Value)
                && l.Payslip.PayrollRunId != run.Id && l.Payslip.PayrollRun.Status != PayrollRunStatus.Cancelled)
            .Select(l => new { Request = l.OvertimeRequestId!.Value, l.Payslip.EmployeeId }).ToListAsync())
        .Select(l => (l.Request, l.EmployeeId)).ToHashSet();
}

/// <summary>The days a month is divided by, and those a person was employed on and paid for.</summary>
public sealed record PayDays(IReadOnlyList<DateTime> Month, IReadOnlyList<DateTime> Employed, IReadOnlyList<DateTime> Paid)
{
    /// <summary>Set when a month's pay is always divided by the same number of days.</summary>
    public int? Fixed { get; init; }

    /// <summary>The number a month's pay is divided by.</summary>
    public int PeriodDays => Fixed ?? Month.Count;

    /// <summary>
    /// With a fixed number of days, a whole month is full pay however many working days it has; part of a month pays the days
    /// employed, up to full pay; and each day of unpaid leave takes one day off.
    /// </summary>
    public int PaidDays => Fixed is not { } days ? Paid.Count
        : Paid.Count == 0 ? 0
        : Math.Max(0, (Employed.Count == Month.Count ? days : Math.Min(days, Employed.Count)) - UnpaidLeave);

    public int UnpaidLeave => Employed.Count - Paid.Count;
}

/// <summary>
/// Counts the days to pay. Unpaid leave always lowers pay; joining or leaving part way does unless the company pays the full
/// month, in which case unpaid leave is counted in working days.
/// </summary>
public sealed class PayCalendar
{
    private static readonly DayOfWeek[] Weekdays = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    private readonly HashSet<DayOfWeek> working;
    private readonly ILookup<Guid, (DateTime From, DateTime To)> unpaidLeave;
    private readonly int fixedDays;

    public PayCalendar(PartMonthRule rule, IEnumerable<DayOfWeek> workingDays, IEnumerable<(Guid Person, DateTime From, DateTime To)> unpaid,
        int fixedDays = 22)
    {
        this.fixedDays = fixedDays;
        Rule = rule;
        working = workingDays.ToHashSet();
        if (working.Count == 0) working.UnionWith(Weekdays);
        unpaidLeave = unpaid.ToLookup(l => l.Person, l => (l.From.Date, l.To.Date));
    }

    public PartMonthRule Rule { get; }

    public static async Task<PayCalendar> Load(ApplicationDbContext context, DateTime start, DateTime end)
    {
        var rules = await PayrollControls.Rules(context);
        var workingDays = await context.CompanyWorkingDays.AsNoTracking().Where(d => d.IsWorkingDay).Select(d => d.Day).ToListAsync();
        var leave = await context.LeaveRequests.AsNoTracking()
            .Where(l => l.UnpaidDays > 0 && l.StartDate < end && l.EndDate >= start
                && (l.RequestCategory == RequestCategory.LeaveRequest || l.RequestCategory == RequestCategory.AbsenceRequest)
                && (l.LeaveStatus == LeaveStatus.Approved || (l.LeaveStatus == LeaveStatus.Expired && l.Approved)
                    || (l.LeaveStatus == LeaveStatus.Recalled && l.RecallDate != null)))
            .Select(l => new { l.EmployeeId, l.StartDate, l.EndDate, l.LeaveStatus, l.RecallDate }).ToListAsync();
        return new PayCalendar(rules.PartMonth, workingDays, leave.Select(l =>
            (l.EmployeeId, l.StartDate, l.LeaveStatus == LeaveStatus.Recalled ? l.RecallDate!.Value.Date.AddDays(-1) : l.EndDate)), rules.PartMonthDays);
    }

    /// <summary><paramref name="end"/> is the day after the period.</summary>
    public PayDays For(PayrollPerson person, DateTime start, DateTime end)
    {
        var month = Enumerable.Range(0, (end.Date - start.Date).Days).Select(day => start.Date.AddDays(day))
            .Where(day => Rule == PartMonthRule.CalendarDays || working.Contains(day.DayOfWeek)).ToList();
        int? divisor = Rule == PartMonthRule.FixedDays ? fixedDays : null;
        var left = person.Left;
        if (person.Settlement || person.Joined >= end || left < start.Date) return new PayDays(month, [], []) { Fixed = divisor };

        var employed = Rule == PartMonthRule.FullMonth ? month : month.Where(day => day >= person.Joined && !(day > left)).ToList();
        var away = unpaidLeave[person.Id].ToList();
        return new PayDays(month, employed, away.Count == 0 ? employed : employed.Where(day => !away.Any(l => day >= l.From && day <= l.To)).ToList()) { Fixed = divisor };
    }
}
