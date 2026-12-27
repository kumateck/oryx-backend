using DOMAIN.Entities.Employees;
using DOMAIN.Entities.StaffLoans;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.StaffLoans;

/// <summary>
/// The company's limits for one person. Messages never state the salary or an amount worked out from it, because whoever
/// enters a loan for somebody else may not be allowed to see their pay.
/// </summary>
public sealed record StaffLoanLimits(StaffLoanRules Rules, Employee Person, decimal? Salary, IReadOnlyList<StaffLoan> Open, decimal MonthlyNow)
{
    public decimal LargestLoan => Share(Rules.LoanMonthsOfSalary * 100);
    public decimal LargestAdvance => Share(Rules.AdvancePercent);
    public decimal LargestMonth => Math.Max(0, Share(Rules.MonthlyPercent) - MonthlyNow);

    private decimal Share(decimal percent) => Math.Floor((Salary ?? 0) * percent) / 100;

    /// <param name="besides">The loan being decided, so it does not count against itself.</param>
    public static async Task<StaffLoanLimits> For(ApplicationDbContext context, Employee person, Guid? besides = null)
    {
        var now = DateTime.UtcNow;
        var salary = await context.EmployeeCompensations.AsNoTracking().IgnoreAutoIncludes()
            .Where(item => item.EmployeeId == person.Id && item.EffectiveFrom <= now && (item.EffectiveTo == null || item.EffectiveTo > now))
            .OrderByDescending(item => item.EffectiveFrom).ThenByDescending(item => item.CreatedAt).Select(item => (decimal?)item.BasicSalary).FirstOrDefaultAsync();
        var loans = await context.StaffLoans.AsNoTracking().Include(item => item.Repayments).Where(item => item.EmployeeId == person.Id && item.Id != besides
            && (item.Status == StaffLoanStatus.Waiting || item.Status == StaffLoanStatus.Approved || item.Status == StaffLoanStatus.PaidOut)).ToListAsync();
        var positions = await StaffLoanBook.Positions(context, loans);
        var open = loans.Where(loan => loan.Status != StaffLoanStatus.PaidOut || positions[loan.Id].Balance > 0).ToList();
        return new StaffLoanLimits(await StaffLoanBook.Rules(context), person, salary, open,
            open.Sum(loan => loan.Status == StaffLoanStatus.PaidOut ? positions[loan.Id].LargestMonth : StaffLoanBook.Spread(loan.Amount, loan.Months)[^1]));
    }

    /// <summary>Why this person can have nothing at all.</summary>
    public string Blocked()
    {
        if (Person.Status != EmployeeStatus.Active) return "Only somebody who works here now can have a loan.";
        if (Person.DateEmployed.Date.AddMonths(Rules.ServiceMonths) > DateTime.UtcNow.Date) return $"A loan or advance needs {Rules.ServiceMonths} months of work here first.";
        return Salary is null or <= 0 ? "There is no salary record to repay it from." : null;
    }

    public Error Problem(StaffLoanKind kind, decimal amount, int months)
    {
        if (Blocked() is { } blocked) return Error.Validation("StaffLoan.Blocked", blocked);
        if (Open.Any(loan => loan.Kind == kind)) return Error.Conflict("StaffLoan.Open", $"There is already an open {Name(kind)}. It must be repaid or closed first.");
        if ((kind == StaffLoanKind.Loan ? Rules.LoanMonthsOfSalary : Rules.AdvancePercent) <= 0) return Error.Validation("StaffLoan.Stopped", $"The company does not give {(kind == StaffLoanKind.Loan ? "loans" : "advances")} at the moment.");
        if (kind == StaffLoanKind.Loan && amount > LargestLoan) return Error.Validation("StaffLoan.Amount", $"A loan is at most {Rules.LoanMonthsOfSalary:0.##} months of basic salary.");
        if (kind == StaffLoanKind.Advance && amount > LargestAdvance) return Error.Validation("StaffLoan.Amount", $"An advance is at most {Rules.AdvancePercent:0.##}% of a month's basic salary.");
        if (kind == StaffLoanKind.Loan && months > Rules.LongestMonths) return Error.Validation("StaffLoan.Months", $"A loan is repaid within {Rules.LongestMonths} months.");
        return TooMuch(StaffLoanBook.Spread(amount, months)[^1]);
    }

    public Error TooMuch(decimal month) => month <= LargestMonth ? null
        : Error.Validation("StaffLoan.Monthly", $"At most {Rules.MonthlyPercent:0.##}% of basic salary can be taken in a month for everything owed. Choose more months or a smaller amount.");

    public static string Name(StaffLoanKind kind) => kind == StaffLoanKind.Loan ? "loan" : "advance";
}
