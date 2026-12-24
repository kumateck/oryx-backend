using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Reads an ORYX payroll run as totals by department and item. What it reads of one person never leaves this class.</summary>
internal static class FinancePayrollRuns
{
    public const string Basic = "BASIC", Allowances = "ALLOWANCES", Overtime = "OVERTIME", Bonus = "BONUS", OtherPay = "OTHER-PAY", IncomeTax = "PAYE", SocialStaff = "SSNIT-STAFF", SocialEmployer = "SSNIT-EMPLOYER",
        SecondPension = "TIER-2", ThirdPension = "TIER-3", Loan = "LOAN-REPAYMENT", Advance = "SALARY-ADVANCE", Union = "UNION-DUES", OtherDeductions = "OTHER-DEDUCTIONS";
    private const string NoDepartment = "No department";

    /// <param name="departments">Null reads the run as a whole, only to see whether it changed.</param>
    public static async Task<Result<(List<FinancePayrollCell> Cells, int People)>> Read(ApplicationDbContext db, PayrollRun run, IReadOnlyCollection<FinancePayDepartment> departments, IReadOnlyCollection<FinancePayItem> items, Guid staffCosts)
    {
        // Former staff are still in the run, so the filter that hides deleted people must not drop their pay.
        var slips = await db.Payslips.IgnoreQueryFilters().AsNoTracking().Where(item => item.PayrollRunId == run.Id && item.DeletedAt == null).Select(item => new
        {
            item.EmployeeId, item.Employee.DepartmentId, item.BasicSalary, item.TotalAllowances, item.TotalAdditions, item.GrossPay, item.Bonus, item.PayeTax, item.SsnitEmployeeContribution, item.SsnitEmployerContribution,
            item.Tier2Contribution, item.Tier3Contribution, item.TotalDeductions, item.NetPay,
            Overtime = item.LineItems.Where(line => line.OvertimeRequestId != null).Sum(line => line.Amount),
            Taken = item.LineItems.Where(line => line.Type == PayslipLineItemType.OtherDeduction).Select(line => new { line.PayrollDeductionId, line.Description, line.Amount }).ToList(),
        }).ToListAsync();
        if (slips.Count == 0) return Error.Conflict("FinanceLedger.PayrollRun", "This payroll run has no payslips.");

        var staff = slips.Select(item => item.EmployeeId).ToList();
        var deductions = await db.PayrollDeductions.IgnoreQueryFilters().AsNoTracking().Where(item => staff.Contains(item.EmployeeId)).Select(item => new { item.Id, item.EmployeeId, item.Type, item.Amount, item.Description }).ToListAsync();
        var none = new FinancePayDepartment { Id = Guid.Empty, Name = NoDepartment, Parts = [new() { AccountId = staffCosts, Percent = 100 }] };
        List<Guid> unmapped = departments is null ? [] : slips.Select(item => item.DepartmentId).OfType<Guid>().Distinct().Where(id => departments.All(item => item.DepartmentId != id)).ToList();
        if (unmapped.Count > 0)
        {
            var names = await db.Departments.IgnoreQueryFilters().Where(item => unmapped.Contains(item.Id)).OrderBy(item => item.Name).Select(item => item.Name).ToListAsync();
            return Error.Conflict("FinanceLedger.PayrollDepartments", $"Choose where the cost goes for: {string.Join(", ", names.Take(10))}{(names.Count > 10 ? $" and {names.Count - 10} more" : "")}.");
        }

        var figures = new List<(FinancePayDepartment Department, string Code, Guid Person, decimal Amount)>();
        foreach (var slip in slips)
        {
            var department = departments is not null && slip.DepartmentId is { } id ? departments.First(item => item.DepartmentId == id) : none;
            void Add(string code, decimal amount) { if (amount != 0) figures.Add((department, code, slip.EmployeeId, amount)); }
            Add(Basic, slip.BasicSalary); Add(Allowances, slip.TotalAllowances); Add(Overtime, slip.Overtime); Add(Bonus, slip.Bonus); Add(OtherPay, slip.TotalAdditions - slip.Overtime - slip.Bonus);
            // The second tier is paid out of the employer's part, to another body.
            Add(SocialStaff, slip.SsnitEmployeeContribution); Add(SocialEmployer, slip.SsnitEmployerContribution - slip.Tier2Contribution); Add(SecondPension, slip.Tier2Contribution);
            Add(ThirdPension, slip.Tier3Contribution); Add(IncomeTax, slip.PayeTax);
            foreach (var line in slip.Taken)
            {
                // A recurring deduction keeps no id on the payslip, so it is found again by its amount and words.
                var type = (line.PayrollDeductionId is { } known ? deductions.FirstOrDefault(item => item.Id == known)
                    : deductions.FirstOrDefault(item => item.EmployeeId == slip.EmployeeId && item.Amount == line.Amount && (item.Description == line.Description || string.IsNullOrWhiteSpace(item.Description) && item.Type.ToString() == line.Description)))?.Type;
                Add(type switch { PayrollDeductionType.LoanRepayment => Loan, PayrollDeductionType.SalaryAdvance => Advance, PayrollDeductionType.UnionDues => Union, _ => OtherDeductions }, line.Amount);
            }
            if (slip.BasicSalary + slip.TotalAllowances + slip.TotalAdditions != slip.GrossPay || slip.GrossPay - slip.TotalDeductions != slip.NetPay
                || slip.PayeTax + slip.SsnitEmployeeContribution + slip.Tier3Contribution + slip.Taken.Sum(line => line.Amount) != slip.TotalDeductions)
                return Error.Conflict("FinanceLedger.PayrollRun", "The parts of this payroll run do not add up to its net pay. Ask HR to check the run.");
        }
        var codes = figures.Select(item => item.Code).Distinct().ToList();
        var missing = codes.Where(code => items.All(item => item.Code != code)).Order().ToList();
        if (missing.Count > 0) return Error.Conflict("FinanceLedger.PayrollItems", $"Set up these pay items first: {string.Join(", ", missing)}.");
        return (figures.GroupBy(item => (item.Department, item.Code)).Select(group => new FinancePayrollCell(group.Key.Department, items.First(item => item.Code == group.Key.Code),
            group.Select(item => item.Person).Distinct().Count(), group.Sum(item => item.Amount))).Where(cell => cell.Amount != 0).ToList(), slips.Select(item => item.EmployeeId).Distinct().Count());
    }
}
