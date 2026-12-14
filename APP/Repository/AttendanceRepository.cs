using System.Text;
using APP.IRepository;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using SHARED;

namespace APP.Repository;

public partial class AttendanceRepository(ApplicationDbContext context) : IAttendanceRepository
{
    public async Task<Result<GeneralAttendanceReportResponse>> GeneralAttendanceReport(Guid? departmentId = null)
    {
        var today = (context.ReportAsOfUtc ?? DateTime.UtcNow).Date;

        // Only these fields: whole employee records bring family details, which past-date reports have no history of.
        var allEmployees = await context.Employees
            .Where(employee => !departmentId.HasValue || employee.DepartmentId == departmentId.Value)
            .Select(e => new { e.Id, e.StaffNumber, e.Type, Department = e.Department == null ? null : new { e.Department.Name } })
            .ToListAsync();

        var employeeIds = allEmployees.Select(e => e.Id).ToHashSet();

        var dailyAttendance = await context.AttendanceRecords
            .Where(a => a.TimeStamp.Date == today && a.WorkState == WorkState.CheckIn)
            .ToListAsync();

        var shiftAssignments = await context.ShiftAssignments
            .IgnoreAutoIncludes().AsSplitQuery()
            .Include(sa => sa.ShiftType)
            .Where(sa =>
                sa.DeletedAt == null &&
                sa.ShiftSchedules.RosterStatus == RosterStatus.Published &&
                sa.ScheduleDate.Date == today &&
                employeeIds.Contains(sa.EmployeeId))
            .ToListAsync();

        var leaveRequests = await context.LeaveRequests
            .Where(l => l.StartDate <= today && l.EndDate >= today && l.Approved)
            .Select(l => new
            {
                l.EmployeeId, l.RequestCategory, LeaveType = l.LeaveType == null ? null : new { l.LeaveType.Name },
                Employee = new { l.Employee.Type, Department = l.Employee.Department == null ? null : new { l.Employee.Department.Name } },
            })
            .ToListAsync();

        var suspendedEmployees = await context.Employees
            .Where(s =>
                s.ActiveStatus == EmployeeActiveStatus.Suspension &&
                s.SuspensionStartDate <= today &&
                s.SuspensionEndDate >= today)
            .Select(s => new { s.Id, s.Type, Department = s.Department == null ? null : new { s.Department.Name } })
            .ToListAsync();

        // ===== DATA MAPS =====

        var attendanceMap = dailyAttendance
            .Where(a => !string.IsNullOrWhiteSpace(a.EmployeeId))
            .GroupBy(a => a.EmployeeId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(a => a.TimeStamp).First()
            );

        var shiftMap = shiftAssignments
            .GroupBy(s => s.EmployeeId)
            .ToDictionary(g => g.Key, g => g.First());

        // Leave groups. Official duty and absence requests usually have no leave type.
        var approvedLeaves = leaveRequests.Where(l =>
            l.RequestCategory == RequestCategory.LeaveRequest &&
            l.LeaveType?.Name != "Maternity Leave" &&
            l.LeaveType?.Name != "Sick Leave").ToList();

        var sickLeaves = leaveRequests
            .Where(l => l.LeaveType?.Name == "Sick Leave").ToList();
        var maternityLeaves = leaveRequests
            .Where(l => l.LeaveType?.Name == "Maternity Leave").ToList();
        var absences = leaveRequests
            .Where(l => l.RequestCategory == RequestCategory.AbsenceRequest).ToList();
        var officialDuties = leaveRequests
            .Where(l => l.RequestCategory == RequestCategory.OfficialDuty).ToList();

        var suspendedIds = suspendedEmployees.Select(s => s.Id).ToHashSet();

        // ===== GROUP BY DEPARTMENT =====

        var departmentReports = new List<GeneralAttendanceReportDto>();
        var deptGroups = allEmployees.GroupBy(e => e.Department?.Name ?? "Unassigned").ToList();

        foreach (var deptGroup in deptGroups)
        {
            var summary = new GeneralAttendanceReportDto
            {
                DepartmentName = deptGroup.Key
            };

            foreach (var emp in deptGroup)
            {
                if (string.IsNullOrWhiteSpace(emp.StaffNumber))
                    continue;

                var isCasual = emp.Type == EmployeeType.Casual;

                // 1. PRESENT EMPLOYEES
                if (attendanceMap.TryGetValue(emp.StaffNumber, out var attendance))
                {
                    if (isCasual) summary.CasualStaff++;
                    else summary.PermanentStaff++;

                    // Present without a planned shift: counted as staff, but in none of the shift columns.
                    if (!shiftMap.TryGetValue(emp.Id, out var shift) || shift.ShiftType == null)
                        continue;

                    var shiftStart = shift.ShiftType.StartTime.ToTimeSpan();

                    // MORNING SHIFT
                    if (shiftStart >= TimeSpan.FromHours(5) && shiftStart < TimeSpan.FromHours(12))
                    {
                        if (isCasual) summary.CasualMorning++; else summary.PermanentMorning++;
                        continue;
                    }

                    // AFTERNOON SHIFT
                    if (shiftStart >= TimeSpan.FromHours(12) && shiftStart < TimeSpan.FromHours(17))
                    {
                        if (isCasual) summary.CasualAfternoon++; else summary.PermanentAfternoon++;
                        continue;
                    }

                    // NIGHT SHIFT
                    if (shiftStart >= TimeSpan.FromHours(17) || shiftStart < TimeSpan.FromHours(5))
                    {
                        if (isCasual) summary.CasualNight++; else summary.PermanentNight++;
                        continue;
                    }
                }

                // 2. SUSPENSIONS
                if (suspendedIds.Contains(emp.Id))
                {
                    summary.Suspensions++;
                    continue;
                }

                // 3. ABSENCES
                if (absences.Any(a => a.EmployeeId == emp.Id))
                {
                    summary.Absences++;
                }
            }

            // Leave totals for department
            summary.ApprovedLeaves = approvedLeaves.Count(l => l.Employee.Department?.Name == deptGroup.Key);
            summary.SickLeaves = sickLeaves.Count(l => l.Employee.Department?.Name == deptGroup.Key);
            summary.MaternityLeaves = maternityLeaves.Count(l => l.Employee.Department?.Name == deptGroup.Key);

            departmentReports.Add(summary);
        }

        // ===== DEPARTMENT & SYSTEM STATS =====

        var departmentStats = deptGroups.Select(group =>
        {
            var deptName = group.Key;

            return new SystemGeneralStaffCountDto
            {
                Department = deptName,

                NumberOfPermanentLeaves = approvedLeaves
                    .Count(l
                        => l.Employee.Department?.Name == deptName && l.Employee.Type == EmployeeType.Permanent),
                NumberOfCasualLeaves = approvedLeaves
                    .Count(l
                        => l.Employee.Department?.Name == deptName && l.Employee.Type == EmployeeType.Casual),

                NumberOfPermanentSickLeaves = sickLeaves
                    .Count(l
                        => l.Employee.Department?.Name == deptName && l.Employee.Type == EmployeeType.Permanent),
                NumberOfCasualSickLeaves = sickLeaves
                    .Count(l
                        => l.Employee.Department?.Name == deptName && l.Employee.Type == EmployeeType.Casual),

                NumberOfPermanentMaternityLeave = maternityLeaves
                    .Count(l
                        => l.Employee.Department?.Name == deptName && l.Employee.Type == EmployeeType.Permanent),
                NumberOfCasualMaternityLeave = maternityLeaves
                    .Count(l
                        => l.Employee.Department?.Name == deptName && l.Employee.Type == EmployeeType.Casual),

                NumberOfPermanentAbsentEmployees = absences
                    .Count(a
                        => a.Employee.Department?.Name == deptName && a.Employee.Type == EmployeeType.Permanent),
                NumberOfCasualAbsentEmployees = absences
                    .Count(a
                        => a.Employee.Department?.Name == deptName && a.Employee.Type == EmployeeType.Casual),

                NumberOfPermanentOfficialDuty = officialDuties
                    .Count(o
                        => o.Employee.Department?.Name == deptName && o.Employee.Type == EmployeeType.Permanent),
                NumberOfCasualOfficialDuty = officialDuties
                    .Count(o
                        => o.Employee.Department?.Name == deptName && o.Employee.Type == EmployeeType.Casual),

                NumberOfPermanentSuspensions = suspendedEmployees
                    .Count(s => s.Department?.Name == deptName && s.Type == EmployeeType.Permanent),
                NumberOfCasualSuspensions = suspendedEmployees
                    .Count(s => s.Department?.Name == deptName && s.Type == EmployeeType.Casual),
            };
        }).ToList();

        var systemStats = new SystemGeneralStats
        {
            NumberOfPermanentLeaves = departmentStats.Sum(s => s.NumberOfPermanentLeaves),
            NumberOfCasualLeaves = departmentStats.Sum(s => s.NumberOfCasualLeaves),

            NumberOfPermanentSickLeaves = departmentStats.Sum(s => s.NumberOfPermanentSickLeaves),
            NumberOfCasualSickLeaves = departmentStats.Sum(s => s.NumberOfCasualSickLeaves),

            NumberOfPermanentMaternityLeave = departmentStats.Sum(s => s.NumberOfPermanentMaternityLeave),
            NumberOfCasualMaternityLeave = departmentStats.Sum(s => s.NumberOfCasualMaternityLeave),

            NumberOfPermanentAbsentEmployees = departmentStats.Sum(s => s.NumberOfPermanentAbsentEmployees),
            NumberOfCasualAbsentEmployees = departmentStats.Sum(s => s.NumberOfCasualAbsentEmployees),

            NumberOfPermanentOfficialDuty = departmentStats.Sum(s => s.NumberOfPermanentOfficialDuty),
            NumberOfCasualOfficialDuty = departmentStats.Sum(s => s.NumberOfCasualOfficialDuty),

            NumberOfPermanentSuspensions = departmentStats.Sum(s => s.NumberOfPermanentSuspensions),
            NumberOfCasualSuspensions = departmentStats.Sum(s => s.NumberOfCasualSuspensions)
        };

        // FINAL RETURN — OUTSIDE THE LOOP
        return Result.Success(new GeneralAttendanceReportResponse
        {
            DepartmentReports = departmentReports,
            SystemStatistics = new GeneralSystemReport
            {
                Departments = departmentStats,
                Totals = systemStats
            }
        });
    }

    public async Task<Result<FileExportResult>> ExportAttendanceSummary(FileFormat format)
    {
        var attendanceResult = await GeneralAttendanceReport();
        if (!attendanceResult.IsSuccess)
            return Error.Failure("Export.Failed", "Failed to generate attendance report.");

        var report = attendanceResult.Value; // now contains DepartmentReports + SystemStatistics
        var timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");

        if (format.FileType == "csv")
        {
            var sb = new StringBuilder();
            sb.AppendLine(
                "Department,Permanent,Casual,Early Morning (P),Morning(P),Afternoon(P),Night(P),Early Morning (P),Morning(C),Afternoon(C),Night(C),Absent,Suspended,Sick,Maternity,Leave");

            foreach (var item in report.DepartmentReports)
            {
                sb.AppendLine($"{item.DepartmentName},{item.PermanentStaff},{item.CasualStaff}," +
                              $"{item.PermanentEarlyMorning}, {item.PermanentMorning},{item.PermanentAfternoon},{item.PermanentNight}," +
                              $"{item.CasualEarlyMorning},{item.CasualMorning},{item.CasualAfternoon},{item.CasualNight}," +
                              $"{item.Absences}," +
                              $"{item.Suspensions}," +
                              $"{item.SickLeaves}," +
                              $"{item.MaternityLeaves}," +
                              $"{item.ApprovedLeaves}");
            }

            // Add a separator for system statistics
            sb.AppendLine();
            sb.AppendLine("===== System Wide Breakdown =====");
            sb.AppendLine(
                "Department,Perm.Leaves,Cas.Leaves,Perm.Sick,Cas.Sick,Perm.Maternity,Cas.Maternity,Perm.Absent,Cas.Absent,Perm.OfficialDuty,Cas.OfficialDuty,Perm.Suspended,Cas.Suspended");

            foreach (var dept in report.SystemStatistics.Departments)
            {
                sb.AppendLine($"{dept.Department}," +
                              $"{dept.NumberOfPermanentLeaves},{dept.NumberOfCasualLeaves}," +
                              $"{dept.NumberOfPermanentSickLeaves},{dept.NumberOfCasualSickLeaves}," +
                              $"{dept.NumberOfPermanentMaternityLeave},{dept.NumberOfCasualMaternityLeave}," +
                              $"{dept.NumberOfPermanentAbsentEmployees},{dept.NumberOfCasualAbsentEmployees}," +
                              $"{dept.NumberOfPermanentOfficialDuty},{dept.NumberOfCasualOfficialDuty}," +
                              $"{dept.NumberOfPermanentSuspensions},{dept.NumberOfCasualSuspensions}");
            }

            // Add totals
            var totals = report.SystemStatistics.Totals;
            sb.AppendLine();
            sb.AppendLine("TOTALS," +
                          $"{totals.NumberOfPermanentLeaves},{totals.NumberOfCasualLeaves}," +
                          $"{totals.NumberOfPermanentSickLeaves},{totals.NumberOfCasualSickLeaves}," +
                          $"{totals.NumberOfPermanentMaternityLeave},{totals.NumberOfCasualMaternityLeave}," +
                          $"{totals.NumberOfPermanentAbsentEmployees},{totals.NumberOfCasualAbsentEmployees}," +
                          $"{totals.NumberOfPermanentOfficialDuty},{totals.NumberOfCasualOfficialDuty}," +
                          $"{totals.NumberOfPermanentSuspensions},{totals.NumberOfCasualSuspensions}");

            var bytes = Encoding.UTF8.GetBytes(sb.ToString());
            return Result.Success(new FileExportResult
            {
                FileBytes = bytes,
                ContentType = "text/csv",
                FileName = $"AttendanceSummary_{timestamp}.csv"
            });
        }


        // ---------- EXCEL ----------
        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        using var package = new ExcelPackage();

        // Department Report
        var deptSheet = package.Workbook.Worksheets.Add("Department Summary");
        deptSheet.Cells[1, 1].Value = "Department";
        deptSheet.Cells[1, 2].Value = "Permanent Staff";
        deptSheet.Cells[1, 3].Value = "Casual Staff";
        deptSheet.Cells[1, 4].Value = "Early Morning (P)";
        deptSheet.Cells[1, 5].Value = "Morning (P)";
        deptSheet.Cells[1, 6].Value = "Afternoon (P)";
        deptSheet.Cells[1, 7].Value = "Night (P)";
        deptSheet.Cells[1, 8].Value = "Early Morning (C)";
        deptSheet.Cells[1, 9].Value = "Morning (C)";
        deptSheet.Cells[1, 10].Value = "Afternoon (C)";
        deptSheet.Cells[1, 11].Value = "Night (C)";
        deptSheet.Cells[1, 12].Value = "Absences";
        deptSheet.Cells[1, 13].Value = "Suspensions";
        deptSheet.Cells[1, 14].Value = "Sick Leaves";
        deptSheet.Cells[1, 15].Value = "Maternity Leaves";
        deptSheet.Cells[1, 16].Value = "Approved Leaves";

        var row = 2;
        foreach (var item in report.DepartmentReports)
        {
            deptSheet.Cells[row, 1].Value = item.DepartmentName;
            deptSheet.Cells[row, 2].Value = item.PermanentStaff;
            deptSheet.Cells[row, 3].Value = item.CasualStaff;
            deptSheet.Cells[row, 4].Value = item.PermanentEarlyMorning;
            deptSheet.Cells[row, 5].Value = item.PermanentMorning;
            deptSheet.Cells[row, 6].Value = item.PermanentAfternoon;
            deptSheet.Cells[row, 7].Value = item.PermanentNight;
            deptSheet.Cells[row, 8].Value = item.CasualEarlyMorning;
            deptSheet.Cells[row, 9].Value = item.CasualMorning;
            deptSheet.Cells[row, 10].Value = item.CasualAfternoon;
            deptSheet.Cells[row, 11].Value = item.CasualNight;
            deptSheet.Cells[row, 12].Value = item.Absences;
            deptSheet.Cells[row, 13].Value = item.Suspensions;
            deptSheet.Cells[row, 14].Value = item.SickLeaves;
            deptSheet.Cells[row, 15].Value = item.MaternityLeaves;
            deptSheet.Cells[row, 16].Value = item.ApprovedLeaves;
            row++;
        }
        deptSheet.Cells.AutoFitColumns();

        // System-wide report
        var sysSheet = package.Workbook.Worksheets.Add("System Statistics");
        sysSheet.Cells[1, 1].Value = "Department";
        sysSheet.Cells[1, 2].Value = "Permanent Leaves";
        sysSheet.Cells[1, 3].Value = "Casual Leaves";
        sysSheet.Cells[1, 4].Value = "Permanent Sick";
        sysSheet.Cells[1, 5].Value = "Casual Sick";
        sysSheet.Cells[1, 6].Value = "Permanent Maternity";
        sysSheet.Cells[1, 7].Value = "Casual Maternity";
        sysSheet.Cells[1, 8].Value = "Permanent Absent";
        sysSheet.Cells[1, 9].Value = "Casual Absent";
        sysSheet.Cells[1, 10].Value = "Permanent OfficialDuty";
        sysSheet.Cells[1, 11].Value = "Casual OfficialDuty";
        sysSheet.Cells[1, 12].Value = "Permanent Suspended";
        sysSheet.Cells[1, 13].Value = "Casual Suspended";

        var sysRow = 2;
        foreach (var dept in report.SystemStatistics.Departments)
        {
            sysSheet.Cells[sysRow, 1].Value = dept.Department;
            sysSheet.Cells[sysRow, 2].Value = dept.NumberOfPermanentLeaves;
            sysSheet.Cells[sysRow, 3].Value = dept.NumberOfCasualLeaves;
            sysSheet.Cells[sysRow, 4].Value = dept.NumberOfPermanentSickLeaves;
            sysSheet.Cells[sysRow, 5].Value = dept.NumberOfCasualSickLeaves;
            sysSheet.Cells[sysRow, 6].Value = dept.NumberOfPermanentMaternityLeave;
            sysSheet.Cells[sysRow, 7].Value = dept.NumberOfCasualMaternityLeave;
            sysSheet.Cells[sysRow, 8].Value = dept.NumberOfPermanentAbsentEmployees;
            sysSheet.Cells[sysRow, 9].Value = dept.NumberOfCasualAbsentEmployees;
            sysSheet.Cells[sysRow, 10].Value = dept.NumberOfPermanentOfficialDuty;
            sysSheet.Cells[sysRow, 11].Value = dept.NumberOfCasualOfficialDuty;
            sysSheet.Cells[sysRow, 12].Value = dept.NumberOfPermanentSuspensions;
            sysSheet.Cells[sysRow, 13].Value = dept.NumberOfCasualSuspensions;
            sysRow++;
        }

        // Add totals row
        var systemTotals = report.SystemStatistics.Totals;
        sysSheet.Cells[sysRow, 1].Value = "TOTALS";
        sysSheet.Cells[sysRow, 2].Value = systemTotals.NumberOfPermanentLeaves;
        sysSheet.Cells[sysRow, 3].Value = systemTotals.NumberOfCasualLeaves;
        sysSheet.Cells[sysRow, 4].Value = systemTotals.NumberOfPermanentSickLeaves;
        sysSheet.Cells[sysRow, 5].Value = systemTotals.NumberOfCasualSickLeaves;
        sysSheet.Cells[sysRow, 6].Value = systemTotals.NumberOfPermanentMaternityLeave;
        sysSheet.Cells[sysRow, 7].Value = systemTotals.NumberOfCasualMaternityLeave;
        sysSheet.Cells[sysRow, 8].Value = systemTotals.NumberOfPermanentAbsentEmployees;
        sysSheet.Cells[sysRow, 9].Value = systemTotals.NumberOfCasualAbsentEmployees;
        sysSheet.Cells[sysRow, 10].Value = systemTotals.NumberOfPermanentOfficialDuty;
        sysSheet.Cells[sysRow, 11].Value = systemTotals.NumberOfCasualOfficialDuty;
        sysSheet.Cells[sysRow, 12].Value = systemTotals.NumberOfPermanentSuspensions;
        sysSheet.Cells[sysRow, 13].Value = systemTotals.NumberOfCasualSuspensions;

        sysSheet.Cells.AutoFitColumns();

        return Result.Success(new FileExportResult
        {
            FileBytes = await package.GetAsByteArrayAsync(),
            ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            FileName = $"AttendanceSummary_{timestamp}.xlsx"
        });
    }
}