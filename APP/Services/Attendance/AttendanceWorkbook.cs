using System.Globalization;
using DOMAIN.Entities.AttendanceRecords;
using OfficeOpenXml;
using SHARED;

namespace APP.Services.Attendance;

/// <summary>One row of an attendance export: a clock-in or clock-out, or why the row cannot be read.</summary>
public sealed record AttendanceRow(int Row, string StaffNumber, DateTime Time, WorkState State, string Problem);

/// <summary>
/// Reads the export of the customer's attendance system. Columns are found by their heading; without known headings
/// they are staff number first, time third and state fourth. Times are the wall clock of the site, which is UTC in Ghana.
/// </summary>
public static class AttendanceWorkbook
{
    private static readonly string[] StaffHeadings = ["staffnumber", "staffno", "staffid", "empid", "employeeid", "employeenumber"];
    private static readonly string[] TimeHeadings = ["time", "datetime", "timestamp"];
    private static readonly string[] StateHeadings = ["workstate", "state", "status", "attendancestate"];
    private static readonly string[] TimeFormats = ["dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm"];

    public static Result<List<AttendanceRow>> Read(Stream file)
    {
        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        ExcelPackage package;
        try { package = new ExcelPackage(file); }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return Error.Validation("Attendance.Unreadable", "The file could not be opened. Save it as an Excel workbook (.xlsx) and try again.");
        }

        using (package)
        {
            var sheet = package.Workbook.Worksheets.FirstOrDefault();
            if (sheet?.Dimension == null || sheet.Dimension.End.Row < 2)
                return Error.Validation("Attendance.Empty", "The uploaded Excel file is empty or does not contain any records.");

            var (staff, time, state) = Columns(sheet);
            var rows = new List<AttendanceRow>();
            for (var row = 2; row <= sheet.Dimension.End.Row; row++)
            {
                var staffNumber = sheet.Cells[row, staff].Text?.Trim() ?? "";
                var timeCell = sheet.Cells[row, time];
                var stateText = sheet.Cells[row, state].Text?.Trim() ?? "";
                if (staffNumber == "" && string.IsNullOrWhiteSpace(timeCell.Text) && stateText == "") continue;
                rows.Add(Parse(row, staffNumber, timeCell, stateText));
            }
            return rows.Count == 0
                ? Error.Validation("Attendance.Empty", "The uploaded Excel file is empty or does not contain any records.")
                : rows;
        }
    }

    private static AttendanceRow Parse(int row, string staffNumber, ExcelRange timeCell, string stateText)
    {
        AttendanceRow Refuse(string problem) => new(row, staffNumber, default, default, problem);
        if (staffNumber == "") return Refuse("The staff number is missing.");
        if (string.IsNullOrWhiteSpace(timeCell.Text)) return Refuse("The time is missing.");
        if (stateText == "") return Refuse("The clock-in or clock-out state is missing.");
        if (Time(timeCell) is not { } time) return Refuse($"The time '{timeCell.Text.Trim()}' is not written as dd/MM/yyyy HH:mm:ss.");
        if (State(stateText) is not { } state) return Refuse($"The state '{stateText}' is not Check In or Check Out.");
        return new AttendanceRow(row, staffNumber, time, state, null);
    }

    private static DateTime? Time(ExcelRange cell)
    {
        DateTime? read = cell.Value switch
        {
            DateTime date => date,
            // A date Excel stored as a number without a date format. The range covers 1982 to 2119.
            double serial when serial is > 30000 and < 80000 => DateTime.FromOADate(serial),
            _ => DateTime.TryParseExact(cell.Text.Trim(), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var text) ? text : null,
        };
        if (read is not { } value) return null;
        // Excel keeps times as fractions of a day, so a whole second can come back a fraction short.
        var seconds = (long)Math.Round(value.Ticks / (double)TimeSpan.TicksPerSecond);
        return new DateTime(seconds * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }

    private static WorkState? State(string text) => Normal(text) switch
    {
        "checkin" or "clockin" or "in" or "cin" or "0" => WorkState.CheckIn,
        "checkout" or "clockout" or "out" or "cout" or "1" => WorkState.CheckOut,
        _ => null,
    };

    private static (int Staff, int Time, int State) Columns(ExcelWorksheet sheet)
    {
        var headings = Enumerable.Range(1, sheet.Dimension.End.Column)
            .Select(column => (Column: column, Name: Normal(sheet.Cells[1, column].Text ?? ""))).ToList();
        int? Find(string[] names) => headings.Where(heading => names.Contains(heading.Name))
            .Select(heading => (int?)heading.Column).FirstOrDefault();
        return Find(StaffHeadings) is { } staff && Find(TimeHeadings) is { } time && Find(StateHeadings) is { } state
            ? (staff, time, state) : (1, 3, 4);
    }

    private static string Normal(string text) => new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
