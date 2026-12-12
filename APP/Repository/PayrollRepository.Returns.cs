using System.Globalization;
using System.Text;
using APP.Services;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Payroll;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using SHARED;

namespace APP.Repository;

/// <summary>The files Finance uses to file PAYE, SSNIT and Tier 2. They exist once the payroll is approved and everyone has the number the return needs.</summary>
public partial class PayrollRepository
{
    private sealed record Filed(Payslip Slip, string FirstName, string LastName, string Staff, string Position, string Ssnit, string Tin)
    {
        public string Label => PayrollRepository.Label($"{FirstName} {LastName}", Staff);
    }

    public async Task<Result<FileExportResult>> ExportPayeReturn(Guid payrollRunId, FileFormat format)
    {
        var filed = await FiledFor(payrollRunId);
        if (filed.IsFailure) return filed.Error;
        if (Missing(filed.Value, f => f.Tin, "TIN or Ghana Card number") is { } missing) return missing;
        return Table("PAYE return", PayeHeaders, filed.Value.Select((f, i) => PayeRow(i + 1, f, [f.Slip])).ToList(), format);
    }

    /// <summary>Everyone paid in the year, with their approved payslips added together.</summary>
    public async Task<Result<FileExportResult>> ExportAnnualPayeReturn(int year, FileFormat format)
    {
        if (year is < 2000 or > 2100) return Error.Validation("PayeReturn.Year", "Enter a year, such as 2026.");
        var from = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = from.AddYears(1);
        var slips = await context.Payslips.AsNoTracking()
            .Where(p => (p.PayrollRun.Status == PayrollRunStatus.Approved || p.PayrollRun.Status == PayrollRunStatus.Processed) && p.PayrollRun.PeriodEnd >= from && p.PayrollRun.PeriodEnd < to)
            .OrderBy(p => p.PayrollRun.PeriodEnd).ToListAsync();
        if (slips.Count == 0) return Error.NotFound("PayeReturn.Empty", $"No approved payroll ends in {year}.");

        var filed = await Describe(slips, to);
        var people = filed.GroupBy(f => f.Slip.EmployeeId).Select(g => (Last: g.Last(), Slips: g.Select(f => f.Slip).ToList())).OrderBy(p => p.Last.LastName).ThenBy(p => p.Last.FirstName).ToList();
        if (Missing(people.Select(p => p.Last), f => f.Tin, "TIN or Ghana Card number") is { } missing) return missing;
        return Table($"Annual PAYE return {year}", PayeHeaders, people.Select((p, i) => PayeRow(i + 1, p.Last, p.Slips)).ToList(), format);
    }

    public async Task<Result<FileExportResult>> ExportSsnitReturn(Guid payrollRunId, FileFormat format)
    {
        var filed = await Contributors(payrollRunId);
        if (filed.IsFailure) return filed.Error;
        return Table("SSNIT return", ["No.", "SSNIT Number", "Surname", "First Name", "Staff Number", "Basic Salary", "Employee Contribution", "Employer Contribution", "Less Tier 2", "Due to SSNIT"],
            filed.Value.Select((f, i) => (object[])
            [
                i + 1, f.Ssnit, f.LastName, f.FirstName, f.Staff, f.Slip.PensionablePay, f.Slip.SsnitEmployeeContribution, f.Slip.SsnitEmployerContribution, f.Slip.Tier2Contribution,
                f.Slip.SsnitEmployeeContribution + f.Slip.SsnitEmployerContribution - f.Slip.Tier2Contribution,
            ]).ToList(), format);
    }

    public async Task<Result<FileExportResult>> ExportTier2Return(Guid payrollRunId, FileFormat format)
    {
        var filed = await Contributors(payrollRunId);
        if (filed.IsFailure) return filed.Error;
        return Table("Tier 2 and 3 return", ["No.", "SSNIT Number", "Surname", "First Name", "Staff Number", "Basic Salary", "Tier 2 Contribution", "Tier 3 Contribution"],
            filed.Value.Select((f, i) => (object[])[i + 1, f.Ssnit, f.LastName, f.FirstName, f.Staff, f.Slip.BasicSalary, f.Slip.Tier2Contribution, f.Slip.Tier3Contribution]).ToList(), format);
    }

    // The columns of GRA's DT 107A and DT 108A that this system can fill in.
    private static readonly string[] PayeHeaders =
    [
        "No.", "TIN", "Name of Employee", "Position", "Non-Resident (Y/N)", "Basic Salary", "Social Security", "Third Tier", "Cash Allowances",
        "Bonus Taxed at Special Rate", "Final Tax on Bonus", "Excess Bonus", "Total Cash Emolument", "Deductible Reliefs", "Chargeable Income", "Tax Deductible",
        "Overtime Income", "Overtime Tax", "Total Tax Payable to GRA", "Remarks",
    ];

    private static object[] PayeRow(int number, Filed person, List<Payslip> slips)
    {
        decimal Sum(Func<Payslip, decimal> value) => slips.Sum(value);
        var excess = Sum(p => p.Bonus - p.BonusAtSpecialRate);
        return
        [
            number, person.Tin, $"{person.LastName} {person.FirstName}", person.Position, person.Slip.TaxStatus == PayTaxStatus.NonResident ? "Y" : "N",
            Sum(p => p.BasicSalary), Sum(p => p.SsnitEmployeeContribution), Sum(p => p.Tier3Contribution), Sum(p => p.OtherTaxablePay),
            Sum(p => p.BonusAtSpecialRate), Sum(p => p.BonusTax), excess, Sum(p => p.BasicSalary + p.OtherTaxablePay) + excess, Sum(p => p.TotalReliefs), Sum(p => p.TaxableIncome),
            Sum(p => p.PayeTax - p.BonusTax - p.OvertimeTax), Sum(p => p.OvertimeAtSpecialRate), Sum(p => p.OvertimeTax), Sum(p => p.PayeTax),
            person.Slip.TaxStatus == PayTaxStatus.Casual ? "Casual worker" : "",
        ];
    }

    private async Task<Result<List<Filed>>> FiledFor(Guid payrollRunId)
    {
        var run = await context.PayrollRuns.AsNoTracking().FirstOrDefaultAsync(r => r.Id == payrollRunId);
        if (run is null) return Error.NotFound("PayrollRun.NotFound", "Payroll run not found");
        if (run.Status is not (PayrollRunStatus.Approved or PayrollRunStatus.Processed))
            return Error.Validation("PayrollRun.NotApproved", "The returns are available once the payroll run is approved.");
        return (await Describe(await context.Payslips.AsNoTracking().Where(p => p.PayrollRunId == payrollRunId).ToListAsync(), PayrollPeriod.Of(run).End))
            .OrderBy(f => f.LastName).ThenBy(f => f.FirstName).ToList();
    }

    private async Task<Result<List<Filed>>> Contributors(Guid payrollRunId)
    {
        var filed = await FiledFor(payrollRunId);
        if (filed.IsFailure) return filed.Error;
        var people = filed.Value.Where(f => f.Slip.PensionablePay > 0 || f.Slip.Tier3Contribution > 0).ToList();
        return Missing(people, f => f.Ssnit, "SSNIT number") is { } missing ? missing : people;
    }

    private async Task<List<Filed>> Describe(List<Payslip> slips, DateTime before)
    {
        var ids = slips.Select(p => p.EmployeeId).Distinct().ToList();
        // Somebody whose record was deleted later was still paid, so the return keeps them.
        var people = await context.Employees.IgnoreQueryFilters().AsNoTracking().Where(e => ids.Contains(e.Id))
            .Select(e => new { e.Id, e.FirstName, e.LastName, e.StaffNumber, Position = e.Designation == null ? null : e.Designation.Name, e.SsnitNumber, e.GhanaCardNumber }).ToDictionaryAsync(e => e.Id);
        var tins = (await context.EmployeeCompensations.AsNoTracking().Where(c => ids.Contains(c.EmployeeId) && c.EffectiveFrom < before)
            .Select(c => new { c.EmployeeId, c.EffectiveFrom, c.CreatedAt, c.TinNumber }).ToListAsync())
            .Where(c => !string.IsNullOrWhiteSpace(c.TinNumber)).GroupBy(c => c.EmployeeId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.EffectiveFrom).ThenByDescending(c => c.CreatedAt).First().TinNumber);
        return slips.Where(p => people.ContainsKey(p.EmployeeId)).Select(p =>
        {
            var person = people[p.EmployeeId];
            return new Filed(p, person.FirstName, person.LastName, person.StaffNumber, person.Position, person.SsnitNumber, tins.GetValueOrDefault(p.EmployeeId, person.GhanaCardNumber));
        }).ToList();
    }

    private static Error Missing(IEnumerable<Filed> people, Func<Filed, string> number, string what)
    {
        var without = people.Where(p => string.IsNullOrWhiteSpace(number(p))).ToList();
        return without.Count == 0 ? null : Error.Validation("PayrollReturn.MissingNumber",
            $"{without.Count} employee(s) have no {what}: {NameList(without.Select(p => p.Label))}. Add it, then export again.");
    }

    /// <summary>One sheet or CSV with a heading row, the rows, and a total under every column of amounts.</summary>
    private static FileExportResult Table(string title, string[] headers, List<object[]> rows, FileFormat format)
    {
        object Total(int column) => rows.Count != 0 && rows.All(r => r[column] is decimal) ? rows.Sum(r => (decimal)r[column]) : column == 0 ? "TOTAL" : "";
        var all = rows.Append(headers.Select((_, column) => Total(column)).ToArray()).ToList();
        var file = $"{title.Replace(" ", "")}_{DateTime.UtcNow:yyyyMMdd_HHmmss}";
        if (format.FileType == "csv")
        {
            static string Cell(object value) => value is string text ? Csv(Plain(text)) : value is decimal money ? money.ToString("0.00", CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture);
            var text = new StringBuilder().AppendLine(string.Join(',', headers.Select(Csv)));
            foreach (var row in all) text.AppendLine(string.Join(',', row.Select(Cell)));
            return new FileExportResult { FileBytes = Encoding.UTF8.GetBytes(text.ToString()), ContentType = "text/csv", FileName = $"{file}.csv" };
        }

        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        using var package = new ExcelPackage();
        var sheet = package.Workbook.Worksheets.Add(title);
        for (var column = 0; column < headers.Length; column++)
        {
            sheet.Cells[1, column + 1].Value = headers[column];
            for (var row = 0; row < all.Count; row++)
            {
                var cell = sheet.Cells[row + 2, column + 1];
                cell.Value = all[row][column];
                if (all[row][column] is decimal) cell.Style.Numberformat.Format = "#,##0.00";
            }
        }
        sheet.Row(1).Style.Font.Bold = true;
        sheet.Row(all.Count + 1).Style.Font.Bold = true;
        return new FileExportResult
        {
            FileBytes = package.GetAsByteArray(), ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", FileName = $"{file}.xlsx",
        };
    }

    /// <summary>Keeps a spreadsheet from reading a name as a formula.</summary>
    private static string Plain(string text) => text.Length > 0 && "=+-@".Contains(text[0]) ? $"'{text}" : text;
}
