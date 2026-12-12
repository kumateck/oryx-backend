using APP.Services;
using APP.Utils;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Payroll;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class PayrollRepository
{
    public async Task<Result<Guid>> CreatePayrollRun(CreatePayrollRunRequest request, Guid userId)
    {
        (request.PeriodStart, request.PeriodEnd) = (PayrollPeriod.Day(request.PeriodStart), PayrollPeriod.Day(request.PeriodEnd));
        // Tax bands, reliefs and salaries are all worked out by the month.
        if (!PayrollPeriod.IsOneMonth(request.PeriodStart, request.PeriodEnd)) return NotOneMonth;

        var overlapping = await context.PayrollRuns.AnyAsync(r =>
            r.Status != PayrollRunStatus.Cancelled
            && r.PeriodStart <= request.PeriodEnd
            && r.PeriodEnd >= request.PeriodStart);

        if (overlapping)
        {
            return Error.Conflict("PayrollRun.Overlapping", "A payroll run already exists for an overlapping period");
        }

        var payrollRun = mapper.Map<PayrollRun>(request);
        payrollRun.CreatedById = userId;

        await context.PayrollRuns.AddAsync(payrollRun);
        await context.SaveChangesAsync();

        return payrollRun.Id;
    }

    private static readonly Error NotOneMonth =
        Error.Validation("PayrollRun.InvalidPeriod", "A payroll covers one month, for example 1 to 31 October or 26 October to 25 November.");

    public async Task<Result<Paginateable<IEnumerable<PayrollRunDto>>>> GetPayrollRuns(
        int page, int pageSize, PayrollRunStatus? status)
    {
        var query = context.PayrollRuns
            .Include(r => r.Payslips)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(r => r.Status == status.Value);
        }

        query = query.OrderByDescending(r => r.PeriodStart);

        return await PaginationHelper.GetPaginatedResultAsync(
            query, page, pageSize, mapper.Map<PayrollRunDto>);
    }

    public async Task<Result<PayrollRunDto>> GetPayrollRun(Guid id)
    {
        var payrollRun = await context.PayrollRuns.AsNoTracking()
            .Include(r => r.Payslips)
            .FirstOrDefaultAsync(r => r.Id == id);

        return payrollRun is null
            ? Error.NotFound("PayrollRun.NotFound", "Payroll run not found")
            : mapper.Map<PayrollRunDto>(payrollRun);
    }

    /// <summary>
    /// Generates the payslips and starts the approval. Submitting again after a rejection replaces the earlier payslips
    /// and approval stages. Nothing is submitted while an active employee cannot be paid: the answer names them.
    /// </summary>
    public async Task<Result> SubmitPayrollRunForApproval(Guid id, Guid userId)
    {
        if (await PayrollControls.MissingWorkflow(context) is { } noWorkflow) return noWorkflow;

        await using var transaction = context.Database.IsRelational() && context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync()
            : null;
        if (context.Database.IsRelational())
        {
            // One submission at a time: two for this run would each add payslips, and two runs could pay the same overtime.
            const string key = "payroll-submission";
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
        }

        var payrollRun = await context.PayrollRuns
            .Include(r => r.Payslips).ThenInclude(p => p.LineItems)
            .Include(r => r.Approvals)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (payrollRun is null) return Error.NotFound("PayrollRun.NotFound", "Payroll run not found");
        if (payrollRun.Status != PayrollRunStatus.Draft)
            return Error.Validation("PayrollRun.InvalidStatus", "Only a draft payroll run can be submitted for approval");

        if (!PayrollPeriod.IsOneMonth(payrollRun.PeriodStart, payrollRun.PeriodEnd)) return NotOneMonth;

        // Someone who joins after the period has no pay in it. Someone who left during it gets their final pay.
        var people = await PayrollPeople.ForRun(context, payrollRun);
        if (people.Count == 0)
            return Error.Validation("PayrollRun.NoEmployees", "There are no employees to generate payslips for");

        var (start, end) = PayrollPeriod.Of(payrollRun);
        var withSalary = await context.EmployeeCompensations.Where(c => c.EffectiveFrom < end).Select(c => c.EmployeeId).Distinct().ToListAsync();
        var withoutSalary = people.ExceptBy(withSalary, p => p.Id).ToList();
        if (withoutSalary.Count != 0)
            return Error.Validation("PayrollRun.MissingCompensation",
                $"{withoutSalary.Count} employee(s) have no salary record for this period: {NameList(withoutSalary.Select(p => p.Label))}. " +
                "Add their salaries, or make them inactive with the date they left, then submit again.");

        var overtime = await PayrollOvertime.ForRun(context, payrollRun, people.Select(p => p.Id).ToList());
        if (overtime.IsFailure) return overtime.Error;

        var calendar = await PayCalendar.Load(context, start, end);
        var payslips = new List<Payslip>();
        foreach (var person in people)
        {
            try
            {
                var payslip = await calculationService.CalculatePayslip(person, payrollRun, calendar, overtime.Value.GetValueOrDefault(person.Id));
                payslip.PayrollRunId = payrollRun.Id;
                payslips.Add(payslip);
            }
            catch (InvalidOperationException problem)
            {
                // Missing tax bands or pension rates stop the whole run, so nobody is left out quietly.
                return Error.Validation("PayrollRun.CannotCalculate", $"{person.Label}: {problem.Message}");
            }
        }

        context.PayslipLineItems.RemoveRange(payrollRun.Payslips.SelectMany(p => p.LineItems));
        context.Payslips.RemoveRange(payrollRun.Payslips);
        context.PayrollRunApprovals.RemoveRange(payrollRun.Approvals);
        await context.Payslips.AddRangeAsync(payslips);
        payrollRun.Approved = false;
        payrollRun.Status = PayrollRunStatus.PendingApproval;
        await context.SaveChangesAsync();

        await approvalRepository.CreateInitialApprovalsAsync(nameof(PayrollRun), payrollRun.Id, userId);
        if (transaction is not null) await transaction.CommitAsync();

        return Result.Success();
    }

    public async Task<Result<List<PayrollCheckDto>>> GetPayrollRunChecks(Guid id)
    {
        var run = await context.PayrollRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
        return run is null ? Error.NotFound("PayrollRun.NotFound", "Payroll run not found") : await PayrollChecks.ForRun(context, run);
    }

    /// <summary>The pay changes this run is the first to use, for the approver to check before deciding.</summary>
    public async Task<Result<List<PayrollPayChangeDto>>> GetPayrollRunPayChanges(Guid id)
    {
        var run = await context.PayrollRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
        if (run is null) return Error.NotFound("PayrollRun.NotFound", "Payroll run not found");

        var changes = await PayrollControls.PayChanges(context, run);
        var employeeIds = changes.Select(c => c.EmployeeId).Distinct().ToList();
        var userIds = changes.Where(c => c.ChangedById.HasValue).Select(c => c.ChangedById!.Value).Distinct().ToList();
        var employees = await context.Employees.IgnoreQueryFilters().AsNoTracking().Where(e => employeeIds.Contains(e.Id))
            .Select(e => new { e.Id, Name = e.FirstName + " " + e.LastName, e.StaffNumber }).ToDictionaryAsync(e => e.Id);
        var users = await context.Users.IgnoreQueryFilters().AsNoTracking().Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, Name = u.FirstName + " " + u.LastName }).ToDictionaryAsync(u => u.Id);
        var salaries = await context.EmployeeCompensations.AsNoTracking().Where(c => employeeIds.Contains(c.EmployeeId))
            .Select(c => new { c.EmployeeId, c.EffectiveFrom, c.CreatedAt, Amount = c.BasicSalary + c.Allowances.Sum(a => a.Amount) }).ToListAsync();

        foreach (var change in changes)
        {
            if (employees.TryGetValue(change.EmployeeId, out var employee))
                (change.EmployeeName, change.StaffNumber) = (employee.Name, employee.StaffNumber);
            if (change.ChangedById is { } by && users.TryGetValue(by, out var user)) change.ChangedBy = user.Name;
            if (change.Kind == PayChangeKind.Salary)
                change.PreviousAmount = salaries.Where(s => s.EmployeeId == change.EmployeeId && s.CreatedAt < change.ChangedAt)
                    .OrderByDescending(s => s.CreatedAt).FirstOrDefault()?.Amount;
        }

        return changes.OrderBy(c => c.EmployeeName).ThenBy(c => c.Kind).ThenByDescending(c => c.ChangedAt).ToList();
    }

    private static string Label(string name, string staffNumber) =>
        string.IsNullOrWhiteSpace(staffNumber) ? name : $"{name} ({staffNumber})";

    /// <summary>The first names in full and a count of the rest, so a long list still reads.</summary>
    private static string NameList(IEnumerable<string> names)
    {
        const int shown = 15;
        var all = names.ToList();
        return string.Join(", ", all.Take(shown)) + (all.Count > shown ? $" and {all.Count - shown} more" : "");
    }

    public async Task<Result> MarkPayrollRunProcessed(Guid id)
    {
        var payrollRun = await context.PayrollRuns.FirstOrDefaultAsync(r => r.Id == id);
        if (payrollRun is null)
        {
            return Error.NotFound("PayrollRun.NotFound", "Payroll run not found");
        }

        if (payrollRun.Status != PayrollRunStatus.Approved)
        {
            return Error.Validation("PayrollRun.InvalidStatus", "Only an approved payroll run can be marked as processed");
        }

        payrollRun.Status = PayrollRunStatus.Processed;
        context.PayrollRuns.Update(payrollRun);
        await context.SaveChangesAsync();

        return Result.Success();
    }

    public async Task<Result> CancelPayrollRun(Guid id, Guid userId)
    {
        var payrollRun = await context.PayrollRuns.Include(r => r.Approvals).FirstOrDefaultAsync(r => r.Id == id);
        if (payrollRun is null)
        {
            return Error.NotFound("PayrollRun.NotFound", "Payroll run not found");
        }

        if (payrollRun.Status is PayrollRunStatus.Processed)
        {
            return Error.Validation("PayrollRun.CannotCancel", "Cannot cancel a payroll run that has already been processed");
        }

        // Nobody should be asked to decide on a cancelled run. Decided stages stay as its history.
        context.PayrollRunApprovals.RemoveRange(payrollRun.Approvals.Where(a => a.Status == ApprovalStatus.Pending));
        payrollRun.Approved = false;
        payrollRun.Status = PayrollRunStatus.Cancelled;
        payrollRun.LastUpdatedById = userId;
        context.PayrollRuns.Update(payrollRun);
        await context.SaveChangesAsync();

        return Result.Success();
    }
}
