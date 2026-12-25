using System.Globalization;
using DOMAIN.Entities.FinanceLedger;
using OfficeOpenXml;

namespace APP.Services.FinanceLedger;

/// <summary>The sheet of payroll totals: its template, and reading it. The file is never saved and an error never repeats what a cell says.</summary>
internal static class FinancePayrollSheet
{
    public const long LargestFile = 1_000_000;
    private const int MostRows = 2_000;
    private static readonly string[] Columns = ["Department", "Pay item", "People", "Amount"];
    private const string CodesTab = "Codes";

    /// <summary>The template with the company's own departments and item codes, and no amounts.</summary>
    public static byte[] Template(IEnumerable<FinancePayDepartment> departments, IEnumerable<FinancePayItem> items)
    {
        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        using var package = new ExcelPackage();
        var totals = package.Workbook.Worksheets.Add("Totals");
        for (var i = 0; i < Columns.Length; i++) totals.Cells[1, i + 1].Value = Columns[i];
        totals.Row(1).Style.Font.Bold = true;
        var codes = package.Workbook.Worksheets.Add(CodesTab);
        string[] titles = ["Departments", "Pay item codes", "Name", "Kind"];
        for (var i = 0; i < titles.Length; i++) codes.Cells[1, i + 1].Value = titles[i];
        codes.Row(1).Style.Font.Bold = true;
        var row = 2;
        foreach (var department in departments) codes.Cells[row++, 1].Value = Text(department.Name);
        row = 2;
        foreach (var item in items)
        {
            (codes.Cells[row, 2].Value, codes.Cells[row, 3].Value) = (Text(item.Code), Text(item.Name));
            codes.Cells[row++, 4].Value = item.Kind switch { FinancePayItemKind.Pay => "Pay", FinancePayItemKind.Deduction => "Deduction", _ => "Employer cost" };
        }
        codes.Cells[row + 1, 2].Value = "One row for each department and item. Write totals only: never a name, a staff number or one row for each person.";
        (totals.Column(1).Width, totals.Column(2).Width, codes.Column(1).Width, codes.Column(2).Width, codes.Column(3).Width) = (32, 24, 32, 24, 32);
        return package.GetAsByteArray();
    }

    /// <summary>Text that looks like a formula opens as text.</summary>
    private static string Text(string value) => value.Length > 0 && "=+-@".Contains(value[0]) ? "'" + value : value;

    public static (List<FinancePayrollCell> Cells, List<FinancePayrollRowErrorDto> Errors) Read(Stream file, IReadOnlyCollection<FinancePayDepartment> departments, IReadOnlyCollection<FinancePayItem> items)
    {
        var cells = new List<FinancePayrollCell>();
        var errors = new List<FinancePayrollRowErrorDto>();
        void Wrong(int row, string column, string problem) { if (errors.Count < 200) errors.Add(new() { Row = row, Column = column, Problem = problem }); }
        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        ExcelPackage package;
        try { package = new ExcelPackage(file); }
        catch (Exception error) when (error is not OutOfMemoryException) { Wrong(0, null, "This is not an Excel workbook (.xlsx). Use the template."); return (cells, errors); }
        using (package)
        {
            var sheet = package.Workbook.Worksheets.FirstOrDefault();
            if (sheet?.Dimension is null) { Wrong(0, null, "The first tab is empty. Use the template."); return (cells, errors); }
            if (package.Workbook.Worksheets.Skip(1).Any(other => other.Name != CodesTab)) Wrong(0, null, "Remove the other tabs. The file holds totals only.");
            // Any other column is refused, because it is most likely a name or a staff number.
            var extra = sheet.Dimension.End.Column > Columns.Length && Enumerable.Range(Columns.Length + 1, Math.Min(sheet.Dimension.End.Column, 200) - Columns.Length)
                .Any(column => Enumerable.Range(1, Math.Min(sheet.Dimension.End.Row, MostRows + 1)).Any(row => sheet.Cells[row, column].Value is not null));
            if (extra || sheet.Dimension.End.Column > 200) Wrong(1, null, "Remove every other column. Names, staff numbers and single pay never belong in this file.");
            for (var i = 0; i < Columns.Length; i++)
                if (!string.Equals(sheet.Cells[1, i + 1].Text.Trim(), Columns[i], StringComparison.OrdinalIgnoreCase)) Wrong(1, Columns[i], $"Column {i + 1} must be \"{Columns[i]}\". Use the template.");
            if (sheet.Dimension.End.Row > MostRows + 1) Wrong(0, null, $"The sheet has more than {MostRows} rows. Write one row for each department and item, not one for each person.");
            if (errors.Count > 0) return (cells, errors);

            var seen = new HashSet<(Guid?, Guid)>();
            for (var row = 2; row <= sheet.Dimension.End.Row; row++)
            {
                if (Enumerable.Range(1, Columns.Length).All(column => string.IsNullOrWhiteSpace(sheet.Cells[row, column].Text))) continue;
                var (department, code) = (sheet.Cells[row, 1].Text.Trim(), sheet.Cells[row, 2].Text.Trim());
                var where = departments.FirstOrDefault(item => string.Equals(item.Name, department, StringComparison.OrdinalIgnoreCase));
                var what = items.FirstOrDefault(item => string.Equals(item.Code, code, StringComparison.OrdinalIgnoreCase));
                var fits = true;
                void Bad(string column, string problem) { fits = false; Wrong(row, column, problem); }
                if (what is null) Bad(Columns[1], "This pay item code is not set up. Use a code from the Codes tab.");
                if (where is null && department.Length > 0) Bad(Columns[0], "This department is not set up. Use a name from the Codes tab.");
                else if (where is null && what is { Kind: not FinancePayItemKind.Deduction }) Bad(Columns[0], "Pay and employer costs need a department.");
                if (Number(sheet.Cells[row, 3].Value) is not { } people || people < 1 || people > 1_000_000 || people != Math.Floor(people)) { Bad(Columns[2], "Enter how many people the total is for, as a whole number above zero."); people = 0; }
                if (Number(sheet.Cells[row, 4].Value) is not { } amount || amount == 0 || Math.Abs(amount) > 1_000_000_000_000m || decimal.Round(amount, 2) != amount) { Bad(Columns[3], "Enter an amount with at most 2 decimals."); amount = 0; }
                if (!fits) continue;
                if (!seen.Add((where?.Id, what!.Id))) { Wrong(row, null, "This department and item already have a row. Add the people together in one row."); continue; }
                cells.Add(new(where, what, (int)people, amount));
            }
            if (cells.Count == 0 && errors.Count == 0) Wrong(0, null, "The sheet has no rows.");
        }
        return (cells, errors);
    }

    /// <summary>Excel keeps numbers as doubles, so an amount is read back to the ten decimals a person can have typed.</summary>
    private static decimal? Number(object value) => value switch
    {
        double number when double.IsFinite(number) && Math.Abs(number) < 1e15 => Math.Round((decimal)number, 8),
        decimal number => number, int number => number, long number => number,
        string text when decimal.TryParse(text.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var number) => number,
        _ => null,
    };
}
