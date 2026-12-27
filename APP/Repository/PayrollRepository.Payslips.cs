using System.Globalization;
using System.Text;
using APP.Utils;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Payroll;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using SHARED;

namespace APP.Repository;

public partial class PayrollRepository
{
    public async Task<Result<Paginateable<IEnumerable<PayslipDto>>>> GetPayslipsForRun(
        Guid payrollRunId, int page, int pageSize)
    {
        var query = context.Payslips
            .Include(p => p.PayrollRun)
            .Include(p => p.Employee).ThenInclude(e => e.Department)
            .Include(p => p.Employee).ThenInclude(e => e.Designation)
            .Include(p => p.LineItems)
            .Where(p => p.PayrollRunId == payrollRunId)
            .OrderBy(p => p.Employee.FirstName)
            .AsQueryable();

        return await PaginationHelper.GetPaginatedResultAsync(
            query, page, pageSize, mapper.Map<PayslipDto>);
    }

    public async Task<Result<PayslipDto>> GetPayslip(Guid id)
    {
        var payslip = await context.Payslips
            .Include(p => p.PayrollRun)
            .Include(p => p.Employee).ThenInclude(e => e.Department)
            .Include(p => p.Employee).ThenInclude(e => e.Designation)
            .Include(p => p.LineItems)
            .FirstOrDefaultAsync(p => p.Id == id);

        return payslip is null
            ? Error.NotFound("Payslip.NotFound", "Payslip not found")
            : mapper.Map<PayslipDto>(payslip);
    }

    public async Task<Result<Paginateable<IEnumerable<PayslipDto>>>> GetEmployeePayslips(
        Guid employeeId, Guid actorId, int page, int pageSize)
    {
        // Holding the own-payslip permission does not say whose payslip it is; the account link does.
        if (!await context.Employees.AnyAsync(e => e.Id == employeeId && e.UserId == actorId))
            return Error.Forbidden("Payslip.NotOwn", "You can only view your own payslips.");

        return await PaginationHelper.GetPaginatedResultAsync(
            PaidPayslips(actorId).Where(p => p.EmployeeId == employeeId).OrderByDescending(p => p.PayrollRun.PeriodStart), page, pageSize, mapper.Map<PayslipDto>);
    }

    public async Task<Result<Paginateable<IEnumerable<PayslipDto>>>> GetOwnPayslips(Guid actorId, int page, int pageSize)
    {
        if (!await context.Employees.AnyAsync(e => e.UserId == actorId))
            return Error.Validation("Payslip.NotEmployee", "Your login is not linked to an employee record. Ask HR to link it.");

        return await PaginationHelper.GetPaginatedResultAsync(
            PaidPayslips(actorId).OrderByDescending(p => p.PayrollRun.PeriodStart).ThenBy(p => p.Id), Math.Max(page, 1), Math.Clamp(pageSize, 1, 100), mapper.Map<PayslipDto>);
    }

    /// <summary>Somebody else's payslip, or one not paid yet, is reported as not found.</summary>
    public async Task<Result<PayslipDto>> GetOwnPayslip(Guid id, Guid actorId)
    {
        var payslip = await PaidPayslips(actorId).FirstOrDefaultAsync(p => p.Id == id);
        return payslip is null ? Error.NotFound("Payslip.NotFound", "Payslip not found") : mapper.Map<PayslipDto>(payslip);
    }

    /// <summary>The payslips of the employee this login belongs to, once their payroll is processed.</summary>
    private IQueryable<Payslip> PaidPayslips(Guid actorId) => context.Payslips
        .Include(p => p.PayrollRun)
        .Include(p => p.Employee).ThenInclude(e => e.Department)
        .Include(p => p.Employee).ThenInclude(e => e.Designation)
        .Include(p => p.LineItems)
        .Where(p => p.Employee.UserId == actorId && p.PayrollRun.Status == PayrollRunStatus.Processed);

    /// <summary>
    /// A bulk bank-transfer advice (staff number, bank, branch, account, net pay) for a
    /// approved payroll run - the standard hand-off a bank needs to execute salary payments. It is
    /// refused until the run is approved, and while anyone in it cannot be paid by bank.
    /// </summary>
    public async Task<Result<FileExportResult>> ExportBankAdvice(Guid payrollRunId, FileFormat format)
    {
        var payrollRun = await context.PayrollRuns.FirstOrDefaultAsync(r => r.Id == payrollRunId);
        if (payrollRun is null)
        {
            return Error.NotFound("PayrollRun.NotFound", "Payroll run not found");
        }

        if (payrollRun.Status is not (PayrollRunStatus.Approved or PayrollRunStatus.Processed))
            return Error.Validation("PayrollRun.NotApproved", "The bank payment file is available once the payroll run is approved.");

        var payslips = await context.Payslips
            .Include(p => p.Employee)
            .Where(p => p.PayrollRunId == payrollRunId)
            .OrderBy(p => p.Employee.FirstName)
            .ToListAsync();

        var employeeIds = payslips.Select(p => p.EmployeeId).ToList();
        var compensations = await context.EmployeeCompensations
            .Where(c => employeeIds.Contains(c.EmployeeId) && c.EffectiveTo == null)
            .OrderByDescending(c => c.EffectiveFrom)
            .ToListAsync();

        var notPayable = payslips.Where(p => p.NetPay < 0).ToList();
        if (notPayable.Count != 0)
            return Error.Validation("PayrollRun.NegativeNetPay",
                $"Deductions are larger than pay for: {NameList(notPayable.Select(PayslipLabel))}. Correct them before paying.");

        var noBank = payslips.Where(p => compensations.FirstOrDefault(c => c.EmployeeId == p.EmployeeId) is not { } c
            || string.IsNullOrWhiteSpace(c.BankName) || string.IsNullOrWhiteSpace(c.BankAccountNumber)).ToList();
        if (noBank.Count != 0)
            return Error.Validation("PayrollRun.MissingBankDetails",
                $"{noBank.Count} employee(s) have no bank name or account number: {NameList(noBank.Select(PayslipLabel))}. Add the details, then export again.");

        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");

        if (format.FileType == "csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine("Staff Number,Employee Name,Bank Name,Bank Branch,Account Number,Net Pay");

            foreach (var payslip in payslips)
            {
                var compensation = compensations.FirstOrDefault(c => c.EmployeeId == payslip.EmployeeId);
                sb.AppendLine(
                    $"{Csv(payslip.Employee.StaffNumber)},{Csv($"{payslip.Employee.FirstName} {payslip.Employee.LastName}")}," +
                    $"{Csv(compensation?.BankName)},{Csv(compensation?.BankBranch)},{Csv(compensation?.BankAccountNumber)}," +
                    $"{payslip.NetPay.ToString(CultureInfo.InvariantCulture)}");
            }

            return new FileExportResult
            {
                FileBytes = Encoding.UTF8.GetBytes(sb.ToString()),
                ContentType = "text/csv",
                FileName = $"BankAdvice_{timestamp}.csv"
            };
        }

        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        using var package = new ExcelPackage();
        var sheet = package.Workbook.Worksheets.Add("Bank Advice");
        string[] headers = ["Staff Number", "Employee Name", "Bank Name", "Bank Branch", "Account Number", "Net Pay"];
        for (var i = 0; i < headers.Length; i++)
        {
            sheet.Cells[1, i + 1].Value = headers[i];
        }

        var row = 2;
        foreach (var payslip in payslips)
        {
            var compensation = compensations.FirstOrDefault(c => c.EmployeeId == payslip.EmployeeId);
            sheet.Cells[row, 1].Value = payslip.Employee.StaffNumber;
            sheet.Cells[row, 2].Value = $"{payslip.Employee.FirstName} {payslip.Employee.LastName}";
            sheet.Cells[row, 3].Value = compensation?.BankName;
            sheet.Cells[row, 4].Value = compensation?.BankBranch;
            sheet.Cells[row, 5].Value = compensation?.BankAccountNumber;
            sheet.Cells[row, 6].Value = payslip.NetPay;
            row++;
        }

        return new FileExportResult
        {
            FileBytes = package.GetAsByteArray(),
            ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            FileName = $"BankAdvice_{timestamp}.xlsx"
        };
    }

    private static string PayslipLabel(Payslip payslip) =>
        Label($"{payslip.Employee.FirstName} {payslip.Employee.LastName}", payslip.Employee.StaffNumber);

    /// <summary>Quotes a value that would otherwise split into two columns, such as a branch written "Accra, Ring Road".</summary>
    private static string Csv(string value) =>
        value is not null && value.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;

    /// <summary>
    /// The full payroll register for a run - one row per employee with the statutory
    /// breakdown, for audit and GRA/SSNIT filing support.
    /// </summary>
    public async Task<Result<FileExportResult>> ExportPayrollRegister(Guid payrollRunId, FileFormat format)
    {
        var payrollRun = await context.PayrollRuns.FirstOrDefaultAsync(r => r.Id == payrollRunId);
        if (payrollRun is null)
        {
            return Error.NotFound("PayrollRun.NotFound", "Payroll run not found");
        }

        var payslips = await context.Payslips
            .Include(p => p.Employee).ThenInclude(e => e.Department)
            .Where(p => p.PayrollRunId == payrollRunId)
            .OrderBy(p => p.Employee.FirstName)
            .ToListAsync();

        string[] headers =
        [
            "Staff Number", "Employee Name", "Department", "Days Paid", "Days in Month", "Basic Salary", "Allowances", "Additions", "Gross Pay",
            "SSNIT (Employee)", "SSNIT (Employer)", "Tier 2", "Tier 3", "PAYE Tax", "Of Which Bonus Tax", "Of Which Overtime Tax", "Other Deductions", "Net Pay"
        ];
        return Table("Payroll Register", headers, payslips.Select(p => (object[])
        [
            p.Employee.StaffNumber, $"{p.Employee.FirstName} {p.Employee.LastName}", p.Employee.Department?.Name, p.PaidDays, p.PeriodDays, p.BasicSalary, p.TotalAllowances,
            p.TotalAdditions, p.GrossPay, p.SsnitEmployeeContribution, p.SsnitEmployerContribution, p.Tier2Contribution, p.Tier3Contribution, p.PayeTax, p.BonusTax, p.OvertimeTax,
            p.TotalDeductions - p.SsnitEmployeeContribution - p.Tier3Contribution - p.PayeTax, p.NetPay,
        ]).ToList(), format);
    }
}
