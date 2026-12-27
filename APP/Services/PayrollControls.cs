using APP.Services.Approvals;
using APP.Utils;
using DOMAIN.Entities.EmployeeDetailChanges;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services;

/// <summary>
/// Keeps pay in two pairs of hands: nobody sets their own pay, and nobody approves a payroll whose pay they changed.
/// Whoever prepared the run may approve it when the workflow names them. Every salary change is therefore seen by a second person before it is paid.
/// </summary>
public static class PayrollControls
{
    /// <summary>Held while payslips are worked out, until the transaction ends. Postgres only.</summary>
    public static Task LockSubmission(ApplicationDbContext context)
    {
        const string key = "payroll-submission";
        return context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))");
    }

    /// <summary>A payroll needs at least one stage that somebody must approve; it is never approved automatically.</summary>
    public static Task<Error> MissingWorkflow(ApplicationDbContext context) =>
        RequiredApprovals.Missing(context, nameof(PayrollRun), "PayrollRun.NoWorkflow");

    /// <summary>The company's payroll choices, or the defaults until somebody saves them.</summary>
    public static async Task<PayrollRules> Rules(ApplicationDbContext context) =>
        await context.PayrollRules.AsNoTracking().FirstOrDefaultAsync() ?? new PayrollRules();

    public static Error OwnPay(Employee employee, Guid actorId) =>
        employee.UserId == actorId
            ? Error.Forbidden("Payroll.OwnPay", "You cannot change your own pay. Ask another person to do it.")
            : null;

    public static async Task<Error> MayNotApprove(ApplicationDbContext context, PayrollRun run, Guid actorId)
    {
        if (run.Status != PayrollRunStatus.PendingApproval)
            return Error.Conflict("PayrollRun.InvalidStatus", "Only a payroll run waiting for approval can be approved.");

        if ((await PayChanges(context, run)).Any(change => change.ChangedById == actorId))
            return Error.Forbidden("PayrollRun.OwnPayChange", "You changed pay that this payroll uses, so another person must approve it.");

        var outdated = await PayrollChecks.Outdated(context, run);
        return outdated.Count == 0 ? null : Error.Conflict("PayrollRun.Outdated",
            $"These people joined, left, or had their dates or unpaid leave changed after the payslips were made: {string.Join(", ", outdated.Take(15))}" +
            (outdated.Count > 15 ? $" and {outdated.Count - 15} more" : "") + ". Reject the payroll and submit it again.");
    }

    /// <summary>
    /// Salaries, additions, deductions and tax reliefs entered or removed, and accounts changed, since the last approved payroll was generated,
    /// for the employees in this run and effective in its period.
    /// </summary>
    public static async Task<List<PayrollPayChangeDto>> PayChanges(ApplicationDbContext context, PayrollRun run)
    {
        var since = await context.Payslips
            .Where(p => p.PayrollRunId != run.Id && p.PayrollRun.PeriodStart < run.PeriodStart
                && (p.PayrollRun.Status == PayrollRunStatus.Approved || p.PayrollRun.Status == PayrollRunStatus.Processed))
            .MaxAsync(p => (DateTime?)p.CreatedAt) ?? DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
        var paid = context.Payslips.Where(p => p.PayrollRunId == run.Id && p.DeletedAt == null).Select(p => p.EmployeeId);
        var (start, end) = (run.PeriodStart, run.PeriodEnd);

        var salaries = await context.EmployeeCompensations.AsNoTracking()
            .Where(c => paid.Contains(c.EmployeeId) && c.CreatedAt > since && c.EffectiveFrom <= end && (c.EffectiveTo == null || c.EffectiveTo > start))
            .Select(c => new PayrollPayChangeDto
            {
                EmployeeId = c.EmployeeId, Kind = PayChangeKind.Salary, Amount = c.BasicSalary + c.Allowances.Sum(a => a.Amount),
                EffectiveFrom = c.EffectiveFrom, ChangedById = c.CreatedById, ChangedAt = c.CreatedAt,
            }).ToListAsync();
        var additions = await context.PayrollAdditions.IgnoreQueryFilters().AsNoTracking()
            .Where(a => paid.Contains(a.EmployeeId) && a.EffectiveFrom <= end && (!a.IsRecurring || a.EffectiveTo == null || a.EffectiveTo > start)
                && (a.DeletedAt == null ? a.CreatedAt > since : a.DeletedAt > since && a.CreatedAt <= since))
            .Select(a => new PayrollPayChangeDto
            {
                EmployeeId = a.EmployeeId, Kind = PayChangeKind.Addition, Description = a.Description, Amount = a.Amount,
                EffectiveFrom = a.EffectiveFrom, Removed = a.DeletedAt != null,
                ChangedById = a.DeletedAt == null ? a.CreatedById : a.LastDeletedById, ChangedAt = a.DeletedAt ?? a.CreatedAt,
            }).ToListAsync();
        var deductions = await context.PayrollDeductions.IgnoreQueryFilters().AsNoTracking()
            .Where(d => paid.Contains(d.EmployeeId) && d.EffectiveFrom <= end && (!d.IsRecurring || d.EffectiveTo == null || d.EffectiveTo > start)
                && (d.DeletedAt == null ? d.CreatedAt > since : d.DeletedAt > since && d.CreatedAt <= since))
            .Select(d => new PayrollPayChangeDto
            {
                EmployeeId = d.EmployeeId, Kind = PayChangeKind.Deduction, Description = d.Description, Amount = d.Amount,
                EffectiveFrom = d.EffectiveFrom, Removed = d.DeletedAt != null,
                ChangedById = d.DeletedAt == null ? d.CreatedById : d.LastDeletedById, ChangedAt = d.DeletedAt ?? d.CreatedAt,
            }).ToListAsync();
        var reliefs = await context.EmployeeTaxReliefs.IgnoreQueryFilters().AsNoTracking()
            .Where(r => paid.Contains(r.EmployeeId) && r.EffectiveFrom <= end && (r.EffectiveTo == null || r.EffectiveTo > start)
                && (r.DeletedAt == null ? r.CreatedAt > since : r.DeletedAt > since && r.CreatedAt <= since))
            .Select(r => new PayrollPayChangeDto
            {
                EmployeeId = r.EmployeeId, Kind = PayChangeKind.TaxRelief, Description = r.Type.ToString(), Amount = r.AnnualAmount,
                EffectiveFrom = r.EffectiveFrom, Removed = r.DeletedAt != null,
                ChangedById = r.DeletedAt == null ? r.CreatedById : r.LastDeletedById, ChangedAt = r.DeletedAt ?? r.CreatedAt,
            }).ToListAsync();

        var accounts = await context.EmployeeDetailChanges.AsNoTracking()
            .Where(c => paid.Contains(c.EmployeeId) && c.Kind == DetailChangeKind.Bank && c.Status == DetailChangeStatus.Approved && c.DecidedAt > since)
            .Select(c => new PayrollPayChangeDto
            {
                EmployeeId = c.EmployeeId, Kind = PayChangeKind.BankAccount, EffectiveFrom = c.DecidedAt.Value, ChangedById = c.DecidedById, ChangedAt = c.DecidedAt.Value,
            }).ToListAsync();

        return [.. salaries, .. additions, .. deductions, .. reliefs, .. accounts];
    }
}
