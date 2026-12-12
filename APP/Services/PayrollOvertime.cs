using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.ShiftSchedules;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services;

/// <summary>One person's share of an approved overtime request, ready to be priced from their salary.</summary>
public sealed record OvertimeToPay(Guid RequestId, string Code, DateTime Date, decimal Hours, string Day, decimal Rate, decimal MonthlyHours, bool Qualifies)
{
    public PayslipLineItem Line(decimal basicSalary) => new()
    {
        OvertimeRequestId = RequestId,
        Type = PayslipLineItemType.Addition,
        Description = $"Overtime {Code}, {Date:dd MMM yyyy}: {Hours:0.##} h " + (Qualifies ? $"x {Rate:0.##} ({Day})" : "(grade does not qualify)"),
        Amount = Qualifies ? Math.Round(basicSalary / MonthlyHours * Rate * Hours, 2) : 0,
    };
}

/// <summary>
/// Finds the approved overtime a payroll run must pay. A request approved too late for its own month is paid by the next
/// run, and the payslip line keeps the request's id so nobody is paid for it twice.
/// </summary>
public static class PayrollOvertime
{
    public static async Task<Result<Dictionary<Guid, List<OvertimeToPay>>>> ForRun(ApplicationDbContext context, PayrollRun run,
        IReadOnlyCollection<Guid> employeeIds)
    {
        var rates = await context.OvertimeRates.AsNoTracking().OrderByDescending(r => r.EffectiveFrom).ToListAsync();
        var (start, end) = (run.PeriodStart.Date, run.PeriodEnd.Date.AddDays(1));

        var requests = (await context.OvertimeRequests.AsNoTracking()
                .Where(o => o.Status == OvertimeStatus.Approved && o.OvertimeDate < end && o.Employees.Any(e => employeeIds.Contains(e.Id)))
                .Select(o => new
                {
                    o.Id, o.Code, o.OvertimeDate, o.StartTime, o.EndTime,
                    People = o.Employees.Select(e => new { e.Id, e.FirstName, e.LastName, e.Level }).ToList(),
                })
                .ToListAsync())
            .Select(o => new { Request = o, Rate = rates.FirstOrDefault(r => r.EffectiveFrom.Date <= o.OvertimeDate.Date) })
            // Overtime from before the first rate and before this period was settled before Oryx paid overtime.
            .Where(o => o.Rate is not null || o.Request.OvertimeDate >= start)
            .ToList();
        if (requests.Count == 0) return new Dictionary<Guid, List<OvertimeToPay>>();

        if (requests.FirstOrDefault(o => o.Rate is null) is { } unpriced)
            return Error.Validation("PayrollRun.NoOvertimeRate",
                $"Overtime {unpriced.Request.Code} on {unpriced.Request.OvertimeDate:dd MMM yyyy} is approved, but no overtime rate covers that date. " +
                "Add one under payroll configuration, then submit again.");

        var requestIds = requests.Select(o => o.Request.Id).ToList();
        var paid = await PayrollItems.PaidOvertime(context, run, requestIds);

        var dates = requests.Select(o => o.Request.OvertimeDate.Date).ToList();
        var (first, last) = (DateTime.SpecifyKind(dates.Min(), DateTimeKind.Utc), DateTime.SpecifyKind(dates.Max(), DateTimeKind.Utc).AddDays(1));
        var holidays = (await context.Holidays.AsNoTracking().Where(h => h.Date >= first && h.Date < last).Select(h => h.Date).ToListAsync())
            .Select(d => d.Date).ToHashSet();
        var (rosterFrom, rosterTo) = (first.AddDays(-6), last.AddDays(6));
        var rostered = (await context.ShiftAssignments.AsNoTracking()
                .Where(a => employeeIds.Contains(a.EmployeeId) && a.ScheduleDate >= rosterFrom && a.ScheduleDate < rosterTo
                    && context.ShiftSchedules.Any(s => s.Id == a.ShiftScheduleId && s.ScheduleStatus != ScheduleStatus.Cancelled && s.RosterStatus == RosterStatus.Published))
                .Select(a => new { a.EmployeeId, a.ScheduleDate }).ToListAsync())
            .Select(a => (a.EmployeeId, a.ScheduleDate.Date)).ToHashSet();

        var included = employeeIds.ToHashSet();
        var result = new Dictionary<Guid, List<OvertimeToPay>>();
        foreach (var item in requests.OrderBy(o => o.Request.OvertimeDate))
        foreach (var person in item.Request.People.Where(p => included.Contains(p.Id) && !paid.Contains((item.Request.Id, p.Id))))
        {
            var rate = item.Rate!;
            if (Qualifies(rate, person.Level) is not { } qualifies)
                return Error.Validation("PayrollRun.NoGrade",
                    $"{person.FirstName} {person.LastName} has approved overtime but no staff grade, so it is not known whether overtime is paid. Set the grade, then submit again.");

            var date = item.Request.OvertimeDate.Date;
            var (day, times) = holidays.Contains(date) ? ("public holiday", rate.HolidayRate)
                : IsRestDay(date, d => rostered.Contains((person.Id, d))) ? ("rest day", rate.RestDayRate)
                : ("working day", rate.WorkingDayRate);
            if (!result.TryGetValue(person.Id, out var lines)) result[person.Id] = lines = [];
            lines.Add(new OvertimeToPay(item.Request.Id, item.Request.Code, date, OvertimeHours.Between(item.Request.StartTime, item.Request.EndTime),
                day, times, rate.MonthlyHours, qualifies));
        }

        return await EnteredByHand(context, run, result) is { } doubled ? doubled : result;
    }

    /// <summary>In a week a person is rostered, the days without a shift are their rest days. Otherwise it is the weekend.</summary>
    public static bool IsRestDay(DateTime date, Func<DateTime, bool> rostered)
    {
        var monday = date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
        return Enumerable.Range(0, 7).Any(day => rostered(monday.AddDays(day)))
            ? !rostered(date)
            : date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    }

    /// <summary>Null when it depends on a grade the employee does not have.</summary>
    private static bool? Qualifies(OvertimeRate rate, EmployeeLevel? level) => level switch
    {
        EmployeeLevel.JuniorStaff => rate.JuniorStaff,
        EmployeeLevel.SeniorStaff => rate.SeniorStaff,
        EmployeeLevel.SeniorManagement => rate.SeniorManagement,
        _ => rate is { JuniorStaff: true, SeniorStaff: true, SeniorManagement: true } ? true : null,
    };

    /// <summary>Overtime typed in as an addition as well would be paid twice.</summary>
    private static async Task<Error> EnteredByHand(ApplicationDbContext context, PayrollRun run, Dictionary<Guid, List<OvertimeToPay>> overtime)
    {
        var ids = overtime.Where(o => o.Value.Any(line => line.Qualifies)).Select(o => o.Key).ToList();
        var names = await PayrollItems.Additions(context, run).AsNoTracking()
            .Where(a => a.Type == PayrollAdditionType.Overtime && ids.Contains(a.EmployeeId))
            .Select(a => a.Employee.FirstName + " " + a.Employee.LastName).Distinct().ToListAsync();
        return names.Count == 0 ? null : Error.Validation("PayrollRun.OvertimeTwice",
            $"Overtime would be paid twice for: {string.Join(", ", names)}. They have approved overtime requests and an overtime addition entered by hand. Remove the addition, then submit again.");
    }
}
