using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.StaffLoans;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.StaffLoans;

/// <summary>One month of a plan, with the payroll deduction that takes it.</summary>
public sealed record StaffLoanMonth(PayrollDeduction Deduction, StaffLoanMonthState State)
{
    public DateTime Month => Deduction.EffectiveFrom;
    public decimal Amount => Deduction.Amount;
}

/// <summary>
/// Where a loan stands. A month is taken when its payroll is approved, and held while that payroll waits for approval.
/// A cancelled payroll gives the month back.
/// </summary>
public sealed record StaffLoanPosition(decimal Amount, IReadOnlyList<StaffLoanMonth> Plan, decimal ByHand)
{
    public decimal Repaid => Sum(StaffLoanMonthState.Taken) + ByHand;
    public decimal InPayroll => Sum(StaffLoanMonthState.InPayroll);
    public decimal Balance => Amount - Repaid;
    /// <summary>What can still be paid by hand, moved to other months or written off.</summary>
    public decimal Open => Balance - InPayroll;
    public List<PayrollDeduction> Planned => Plan.Where(month => month.State == StaffLoanMonthState.Planned).Select(month => month.Deduction).ToList();
    /// <summary>The largest single month still to come.</summary>
    public decimal LargestMonth => Plan.Where(month => month.State != StaffLoanMonthState.Taken).Select(month => month.Amount).DefaultIfEmpty().Max();

    private decimal Sum(StaffLoanMonthState state) => Plan.Where(month => month.State == state).Sum(month => month.Amount);
}

public static class StaffLoanBook
{
    public static async Task<StaffLoanRules> Rules(ApplicationDbContext context) =>
        await context.StaffLoanRules.OrderBy(item => item.CreatedAt).FirstOrDefaultAsync() ?? new StaffLoanRules();

    /// <summary>The loans need their repayments loaded. Deductions are tracked, so a plan can be changed.</summary>
    public static async Task<Dictionary<Guid, StaffLoanPosition>> Positions(ApplicationDbContext context, IReadOnlyCollection<StaffLoan> loans)
    {
        var ids = loans.Select(loan => loan.Id).ToList();
        var deductions = await context.PayrollDeductions.Where(item => item.StaffLoanId != null && ids.Contains(item.StaffLoanId.Value))
            .OrderBy(item => item.EffectiveFrom).ToListAsync();
        var keys = deductions.Select(item => item.Id).ToList();
        var used = (await context.PayslipLineItems.AsNoTracking()
                .Where(line => line.PayrollDeductionId != null && keys.Contains(line.PayrollDeductionId.Value) && line.Payslip.PayrollRun.Status != PayrollRunStatus.Cancelled)
                .Select(line => new { Id = line.PayrollDeductionId.Value, line.Payslip.PayrollRun.Status }).ToListAsync())
            .GroupBy(line => line.Id).ToDictionary(group => group.Key, group => group.Any(line => line.Status is PayrollRunStatus.Approved or PayrollRunStatus.Processed));
        return loans.ToDictionary(loan => loan.Id, loan => new StaffLoanPosition(loan.Status == StaffLoanStatus.PaidOut || loan.PaidOutOn is not null ? loan.Amount : 0,
            deductions.Where(item => item.StaffLoanId == loan.Id).Select(item => new StaffLoanMonth(item,
                !used.TryGetValue(item.Id, out var taken) ? StaffLoanMonthState.Planned : taken ? StaffLoanMonthState.Taken : StaffLoanMonthState.InPayroll)).ToList(),
            loan.Repayments.Where(item => item.DeletedAt is null).Sum(item => item.Amount)));
    }

    /// <summary>Equal months in whole pesewas. The last one takes what is left over.</summary>
    public static List<decimal> Spread(decimal amount, int months)
    {
        var each = Math.Floor(amount * 100 / months) / 100;
        return [.. Enumerable.Repeat(each, months - 1), amount - each * (months - 1)];
    }

    public static DateTime MonthOf(DateTime day) => new(day.Year, day.Month, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// What people still owe after a payroll takes its part, for those who are leaving. Final pay is the last that can be taken from.
    /// </summary>
    public static async Task<Dictionary<Guid, decimal>> StillOwed(ApplicationDbContext context, IReadOnlyCollection<Guid> people)
    {
        if (people.Count == 0) return [];
        var loans = await context.StaffLoans.AsNoTracking().Include(item => item.Repayments)
            .Where(item => people.Contains(item.EmployeeId) && item.Status == StaffLoanStatus.PaidOut).ToListAsync();
        if (loans.Count == 0) return [];
        var positions = await Positions(context, loans);
        return loans.GroupBy(loan => loan.EmployeeId).Select(group => (group.Key, Owed: group.Sum(loan => positions[loan.Id].Open)))
            .Where(item => item.Owed > 0).ToDictionary(item => item.Key, item => item.Owed);
    }
}
