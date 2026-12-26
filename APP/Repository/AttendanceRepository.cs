using System.Text;
using APP.IRepository;
using APP.Services.Attendance;
using DOMAIN.Entities.AttendanceRecords;
using INFRASTRUCTURE.Context;
using OfficeOpenXml;
using SHARED;

namespace APP.Repository;

public partial class AttendanceRepository(ApplicationDbContext context) : IAttendanceRepository
{
    /// <summary>
    /// Where everybody was on a day, by department. Each person is counted once, so the columns add up to the staff.
    /// </summary>
    public async Task<Result<GeneralAttendanceReportResponse>> GeneralAttendanceReport(Guid? departmentId = null, DateTime? date = null)
    {
        var now = context.ReportAsOfUtc ?? DateTime.UtcNow;
        var day = (date ?? now).Date;
        if (day > now.Date) return Error.Validation("Attendance.Period", "Choose today or an earlier date.");
        var departments = (await AttendanceStandings.On(context, day, now, departmentId)).GroupBy(person => person.Department).OrderBy(group => group.Key).ToList();
        var statistics = departments.Select(group => Count(new SystemGeneralStaffCountDto { Department = group.Key }, group)).ToList();
        return new GeneralAttendanceReportResponse
        {
            Date = DateTime.SpecifyKind(day, DateTimeKind.Utc),
            DepartmentReports = departments.Select(Summary).ToList(),
            SystemStatistics = new GeneralSystemReport
            {
                Departments = statistics,
                Totals = Count(new SystemGeneralStats(), departments.SelectMany(group => group)),
            },
        };
    }

    private static GeneralAttendanceReportDto Summary(IGrouping<string, PersonStanding> group)
    {
        int People(Standing standing) => group.Count(person => person.Standing == standing);
        int Shift(bool casual, ShiftPart part) => group.Count(person => person.Casual == casual && person.Standing == Standing.Present && person.Part == part);
        return new GeneralAttendanceReportDto
        {
            DepartmentName = group.Key,
            PermanentStaff = group.Count(person => !person.Casual),
            CasualStaff = group.Count(person => person.Casual),
            PermanentPresent = group.Count(person => !person.Casual && person.Standing == Standing.Present),
            CasualPresent = group.Count(person => person.Casual && person.Standing == Standing.Present),
            PermanentEarlyMorning = Shift(false, ShiftPart.EarlyMorning), PermanentMorning = Shift(false, ShiftPart.Morning),
            PermanentAfternoon = Shift(false, ShiftPart.Afternoon), PermanentNight = Shift(false, ShiftPart.Night),
            CasualEarlyMorning = Shift(true, ShiftPart.EarlyMorning), CasualMorning = Shift(true, ShiftPart.Morning),
            CasualAfternoon = Shift(true, ShiftPart.Afternoon), CasualNight = Shift(true, ShiftPart.Night),
            PresentWithoutShift = Shift(false, ShiftPart.None) + Shift(true, ShiftPart.None),
            ApprovedLeaves = People(Standing.Leave), UnpaidLeaves = People(Standing.UnpaidLeave), SickLeaves = People(Standing.Sick),
            MaternityLeaves = People(Standing.Maternity), ApprovedAbsences = People(Standing.Permission), OfficialDuties = People(Standing.OfficialDuty),
            Suspensions = People(Standing.Suspended), Absences = People(Standing.Absent), NotRecorded = People(Standing.NotRecorded),
        };
    }

    private static T Count<T>(T row, IEnumerable<PersonStanding> people) where T : SystemGeneralStats
    {
        var counts = people.GroupBy(person => (person.Standing, person.Casual)).ToDictionary(group => group.Key, group => group.Count());
        (int Permanent, int Casual) Of(Standing standing) => (counts.GetValueOrDefault((standing, false)), counts.GetValueOrDefault((standing, true)));
        (row.NumberOfPermanentLeaves, row.NumberOfCasualLeaves) = Of(Standing.Leave);
        (row.NumberOfPermanentUnpaidLeaves, row.NumberOfCasualUnpaidLeaves) = Of(Standing.UnpaidLeave);
        (row.NumberOfPermanentSickLeaves, row.NumberOfCasualSickLeaves) = Of(Standing.Sick);
        (row.NumberOfPermanentMaternityLeave, row.NumberOfCasualMaternityLeave) = Of(Standing.Maternity);
        (row.NumberOfPermanentApprovedAbsences, row.NumberOfCasualApprovedAbsences) = Of(Standing.Permission);
        (row.NumberOfPermanentAbsentEmployees, row.NumberOfCasualAbsentEmployees) = Of(Standing.Absent);
        (row.NumberOfPermanentOfficialDuty, row.NumberOfCasualOfficialDuty) = Of(Standing.OfficialDuty);
        (row.NumberOfPermanentSuspensions, row.NumberOfCasualSuspensions) = Of(Standing.Suspended);
        return row;
    }

    private static readonly (string Heading, Func<GeneralAttendanceReportDto, int> Read)[] SummaryColumns =
    [
        ("Permanent Staff", row => row.PermanentStaff), ("Casual Staff", row => row.CasualStaff),
        ("Permanent Present", row => row.PermanentPresent), ("Casual Present", row => row.CasualPresent),
        ("Early Morning (P)", row => row.PermanentEarlyMorning), ("Morning (P)", row => row.PermanentMorning),
        ("Afternoon (P)", row => row.PermanentAfternoon), ("Night (P)", row => row.PermanentNight),
        ("Early Morning (C)", row => row.CasualEarlyMorning), ("Morning (C)", row => row.CasualMorning),
        ("Afternoon (C)", row => row.CasualAfternoon), ("Night (C)", row => row.CasualNight),
        ("Present Without A Shift", row => row.PresentWithoutShift), ("Absent", row => row.Absences), ("Permission", row => row.ApprovedAbsences),
        ("Leave", row => row.ApprovedLeaves), ("Unpaid Leave", row => row.UnpaidLeaves), ("Sick", row => row.SickLeaves),
        ("Maternity", row => row.MaternityLeaves), ("Official Duty", row => row.OfficialDuties), ("Suspended", row => row.Suspensions),
        ("Not Recorded", row => row.NotRecorded),
    ];

    private static readonly (string Heading, Func<SystemGeneralStats, int> Read)[] StatisticsColumns =
    [
        ("Permanent Leaves", row => row.NumberOfPermanentLeaves), ("Casual Leaves", row => row.NumberOfCasualLeaves),
        ("Permanent Unpaid Leave", row => row.NumberOfPermanentUnpaidLeaves), ("Casual Unpaid Leave", row => row.NumberOfCasualUnpaidLeaves),
        ("Permanent Sick", row => row.NumberOfPermanentSickLeaves), ("Casual Sick", row => row.NumberOfCasualSickLeaves),
        ("Permanent Maternity", row => row.NumberOfPermanentMaternityLeave), ("Casual Maternity", row => row.NumberOfCasualMaternityLeave),
        ("Permanent Permission", row => row.NumberOfPermanentApprovedAbsences), ("Casual Permission", row => row.NumberOfCasualApprovedAbsences),
        ("Permanent Absent", row => row.NumberOfPermanentAbsentEmployees), ("Casual Absent", row => row.NumberOfCasualAbsentEmployees),
        ("Permanent Official Duty", row => row.NumberOfPermanentOfficialDuty), ("Casual Official Duty", row => row.NumberOfCasualOfficialDuty),
        ("Permanent Suspended", row => row.NumberOfPermanentSuspensions), ("Casual Suspended", row => row.NumberOfCasualSuspensions),
    ];

    public async Task<Result<FileExportResult>> ExportAttendanceSummary(FileFormat format, DateTime? date = null)
    {
        var attendance = await GeneralAttendanceReport(date: date);
        if (attendance.IsFailure) return attendance.Error;
        var report = attendance.Value;
        object[][] summary =
        [
            ["Department", .. SummaryColumns.Select(column => column.Heading)],
            .. report.DepartmentReports.Select(row => (object[])[row.DepartmentName, .. SummaryColumns.Select(column => (object)column.Read(row))]),
        ];
        object[][] statistics =
        [
            ["Department", .. StatisticsColumns.Select(column => column.Heading)],
            .. report.SystemStatistics.Departments.Select(row => (object[])[row.Department, .. StatisticsColumns.Select(column => (object)column.Read(row))]),
            ["TOTALS", .. StatisticsColumns.Select(column => (object)column.Read(report.SystemStatistics.Totals))],
        ];
        var name = $"AttendanceSummary_{report.Date:yyyyMMdd}";

        if (format.FileType == "csv")
        {
            static string Cell(object value) => value is string text ? $"\"{text.Replace("\"", "\"\"")}\"" : $"{value}";
            var lines = summary.Append([]).Append(["System Wide Breakdown"]).Concat(statistics).Select(row => string.Join(",", row.Select(Cell)));
            return new FileExportResult
            {
                FileBytes = Encoding.UTF8.GetBytes(string.Join(Environment.NewLine, lines)), ContentType = "text/csv", FileName = $"{name}.csv",
            };
        }

        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        using var package = new ExcelPackage();
        foreach (var (title, rows) in new[] { ("Department Summary", summary), ("System Statistics", statistics) })
        {
            var sheet = package.Workbook.Worksheets.Add(title);
            for (var row = 0; row < rows.Length; row++)
                for (var column = 0; column < rows[row].Length; column++)
                    sheet.Cells[row + 1, column + 1].Value = rows[row][column];
            sheet.Cells.AutoFitColumns();
        }
        return new FileExportResult
        {
            FileBytes = await package.GetAsByteArrayAsync(),
            ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", FileName = $"{name}.xlsx",
        };
    }
}
