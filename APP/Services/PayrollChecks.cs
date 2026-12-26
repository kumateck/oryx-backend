using APP.Services.Leave;
using APP.Services.StaffLoans;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services;

/// <summary>
/// Things a run cannot settle by itself, for the preparer and the approver to look at: final pay, months already paid that no
/// longer match the records, and details the tax and pension returns need.
/// </summary>
public static class PayrollChecks
{
    /// <summary>How far back paid months are compared with today's records.</summary>
    private const int MonthsBack = 3;

    public static async Task<List<PayrollCheckDto>> ForRun(ApplicationDbContext context, PayrollRun run)
    {
        var people = await PayrollPeople.ForRun(context, run);
        var ids = people.Select(p => p.Id).ToList();
        var (_, end) = PayrollPeriod.Of(run);
        var checks = new List<PayrollCheckDto>();
        void Add(PayrollPerson person, string message) =>
            checks.Add(new PayrollCheckDto { EmployeeId = person.Id, EmployeeName = person.Name, StaffNumber = person.StaffNumber, Message = message });

        var leavers = people.Where(p => p.Left is not null).ToList();
        var leaving = leavers.Select(p => p.Id).ToList();
        var records = await context.Employees.AsNoTracking().Where(e => leaving.Contains(e.Id)).ToDictionaryAsync(e => e.Id);
        var loans = await StaffLoanBook.StillOwed(context, leaving);
        foreach (var person in leavers.Where(p => loans.ContainsKey(p.Id)))
            Add(person, $"Still owes {loans[person.Id]:N2} on a staff loan that this payroll does not take. Reject the payroll, move the rest of the loan to this month, then submit again.");
        foreach (var person in leavers)
            Add(person, person.Settlement
                ? $"Left on {person.Left:dd MMM yyyy} and is paid only what is still owed."
                : $"Left on {person.Left:dd MMM yyyy}, so this is their final pay. Add notice pay before submitting. "
                    + (records.TryGetValue(person.Id, out var record) ? LeaveOwed(await new LeaveLedger(context).OnLeaving(record, person.Left!.Value)) : LeaveOwed(null)));

        var slips = await context.Payslips.AsNoTracking().Where(p => p.PayrollRunId == run.Id).ToDictionaryAsync(p => p.EmployeeId);
        foreach (var person in people.Where(p => slips.TryGetValue(p.Id, out var slip) && slip.NetPay < 0))
            Add(person, "Deductions are larger than pay. Lower a deduction, then submit again.");

        await PaidMonths(context, run, Add);

        var details = await context.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).Select(e => new { e.Id, e.SsnitNumber, e.GhanaCardNumber }).ToDictionaryAsync(e => e.Id);
        var salaries = (await context.EmployeeCompensations.AsNoTracking().Where(c => ids.Contains(c.EmployeeId) && c.EffectiveFrom < end)
            .Select(c => new { c.EmployeeId, c.EffectiveFrom, c.CreatedAt, c.TinNumber, c.SsnitExempt }).ToListAsync())
            .GroupBy(c => c.EmployeeId).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.EffectiveFrom).ThenByDescending(c => c.CreatedAt).First());
        foreach (var person in people)
        {
            if (!salaries.TryGetValue(person.Id, out var salary) || !details.TryGetValue(person.Id, out var detail)) continue;
            List<string> missing = [];
            if (string.IsNullOrWhiteSpace(salary.TinNumber) && string.IsNullOrWhiteSpace(detail.GhanaCardNumber)) missing.Add("TIN or Ghana Card number");
            if (!salary.SsnitExempt && string.IsNullOrWhiteSpace(detail.SsnitNumber)) missing.Add("SSNIT number");
            if (missing.Count != 0) Add(person, $"Has no {string.Join(" and no ", missing)}, which the monthly returns need.");
        }
        return checks.OrderBy(c => c.EmployeeName).ToList();
    }

    private static string LeaveOwed(decimal? days) => days switch
    {
        null => "There is no leave record, so work out any leave pay by hand.",
        0 => "No leave days are owed.",
        > 0 => $"Add pay for {days:0.##} unused leave days.",
        _ => $"They took {-days:0.##} more leave days than they had earned.",
    };

    /// <summary>
    /// The people a submitted run no longer fits, because somebody joined, left or changed dates or unpaid leave since. Their
    /// payslips must be generated again.
    /// </summary>
    public static async Task<List<string>> Outdated(ApplicationDbContext context, PayrollRun run)
    {
        var (start, end) = PayrollPeriod.Of(run);
        var people = (await PayrollPeople.ForRun(context, run)).Where(p => !p.Settlement).ToDictionary(p => p.Id);
        var slips = await context.Payslips.AsNoTracking().Where(p => p.PayrollRunId == run.Id)
            .Select(p => new { p.EmployeeId, Name = p.Employee.FirstName + " " + p.Employee.LastName, p.PeriodDays, p.PaidDays }).ToListAsync();
        var calendar = await PayCalendar.Load(context, start, end);
        var paid = slips.Select(s => s.EmployeeId).ToHashSet();

        return people.Values.Where(p => !paid.Contains(p.Id)).Select(p => p.Label)
            .Concat(slips.Where(slip => people.TryGetValue(slip.EmployeeId, out var person)
                ? calendar.For(person, start, end).PaidDays != slip.PaidDays
                : slip.PaidDays > 0).Select(s => s.Name))
            .OrderBy(name => name).ToList();
    }

    /// <summary>Compares the months already paid with what the records say now. The correction is entered by hand.</summary>
    private static async Task PaidMonths(ApplicationDbContext context, PayrollRun run, Action<PayrollPerson, string> add)
    {
        var (start, _) = PayrollPeriod.Of(run);
        var from = start.AddMonths(-MonthsBack);
        var earlier = await context.PayrollRuns.AsNoTracking()
            .Where(r => r.Id != run.Id && r.PeriodStart >= from && r.PeriodStart < start && (r.Status == PayrollRunStatus.Approved || r.Status == PayrollRunStatus.Processed))
            .OrderBy(r => r.PeriodStart).ToListAsync();
        foreach (var paid in earlier)
        {
            var (first, last) = PayrollPeriod.Of(paid);
            var slips = await context.Payslips.AsNoTracking().Where(p => p.PayrollRunId == paid.Id && p.PaidDays > 0)
                .Select(p => new
                {
                    p.CreatedAt, p.PeriodDays, p.PaidDays,
                    Person = new { p.Employee.Id, p.Employee.FirstName, p.Employee.LastName, p.Employee.StaffNumber, p.Employee.Level, p.Employee.DateEmployed, p.Employee.Status, p.Employee.ExitDate },
                }).ToListAsync();
            var calendar = await PayCalendar.Load(context, first, last);
            var backdated = (await context.EmployeeCompensations.AsNoTracking().Where(c => c.EffectiveFrom < last && c.CreatedAt > paid.PeriodStart)
                .Select(c => new { c.EmployeeId, c.EffectiveFrom, c.CreatedAt }).ToListAsync()).ToLookup(c => c.EmployeeId);

            foreach (var slip in slips)
            {
                var person = new PayrollPerson(slip.Person.Id, $"{slip.Person.FirstName} {slip.Person.LastName}", slip.Person.StaffNumber, slip.Person.Level,
                    slip.Person.DateEmployed.Date, slip.Person.Status == EmployeeStatus.Inactive ? slip.Person.ExitDate?.Date : null);
                var days = calendar.For(person, first, last);
                // A different divisor means the company changed its part-month rule since, which does not reopen the month.
                if (days.PeriodDays == slip.PeriodDays && days.PaidDays != slip.PaidDays)
                    add(person, $"{first:MMMM yyyy} was paid for {slip.PaidDays} of {slip.PeriodDays} days, but the records now give {days.PaidDays}. " +
                        "An exit, employment date or unpaid leave was recorded late. Correct it with an addition or a deduction if that has not been done.");
                if (backdated[person.Id].Any(c => c.CreatedAt > slip.CreatedAt))
                    add(person, $"A salary that applies to {first:MMMM yyyy} was entered after that month was paid. Add the difference as arrears if that has not been done.");
            }
        }
    }
}
