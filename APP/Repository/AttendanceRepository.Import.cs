using APP.Services.Attendance;
using DOMAIN.Entities.AttendanceRecords;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class AttendanceRepository
{
    /// <summary>
    /// Saves the good rows of an export that may cover several days and reports the rest. Records Oryx already holds
    /// are left as they are, so sending the same file again changes nothing.
    /// </summary>
    /// <param name="onlyDate">
    /// The single day an older client asked for. It cannot show rows that were left out, so any bad row refuses the file.
    /// </param>
    public async Task<Result<AttendanceUploadResultDto>> UploadAttendance(CreateAttendanceRequest request, DateTime? onlyDate = null)
    {
        var extension = Path.GetExtension(request.Attendance.FileName);
        if (!string.Equals(extension, ".xlsx", StringComparison.OrdinalIgnoreCase))
            return Error.Validation("Attendance.InvalidFileType", "Upload an Excel workbook saved as .xlsx.");

        using var stream = new MemoryStream();
        await request.Attendance.CopyToAsync(stream);
        stream.Position = 0;
        var read = AttendanceWorkbook.Read(stream);
        if (read.IsFailure) return read.Errors;

        var staffNumbers = (await context.Employees.AsNoTracking()
                .Where(employee => employee.StaffNumber != null && employee.StaffNumber != "")
                .Select(employee => employee.StaffNumber).ToListAsync())
            .GroupBy(number => number.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        var result = new AttendanceUploadResultDto();
        var good = new List<AttendanceRecords>();
        var latest = DateTime.UtcNow.AddMinutes(5);
        foreach (var row in read.Value)
        {
            var problem = row.Problem
                ?? (!staffNumbers.ContainsKey(row.StaffNumber) ? $"No employee has the staff number '{row.StaffNumber}'."
                    : row.Time > latest ? $"{row.Time:dd/MM/yyyy HH:mm} is in the future."
                    : onlyDate is { } day && row.Time.Date != day.Date ? $"{row.Time:dd/MM/yyyy} is not the date chosen for this upload."
                    : null);
            if (problem is null)
                good.Add(new AttendanceRecords { EmployeeId = staffNumbers[row.StaffNumber], TimeStamp = row.Time, WorkState = row.State });
            else
                result.Skipped.Add(new AttendanceUploadSkippedDto { Row = row.Row, StaffNumber = row.StaffNumber, Reason = problem });
        }
        if (onlyDate is not null && result.Skipped.Count > 0)
            return Error.Validation("Attendance.InvalidRow", $"Row {result.Skipped[0].Row}: {result.Skipped[0].Reason}");
        if (good.Count == 0) return result;

        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        // Two people sending the same file at once must not save it twice.
        if (transaction is not null)
            await context.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtextextended('attendance-upload', 0))");

        var from = good.Min(record => record.TimeStamp);
        var to = good.Max(record => record.TimeStamp);
        var known = (await context.AttendanceRecords.AsNoTracking()
                .Where(record => record.TimeStamp >= from && record.TimeStamp <= to)
                .Select(record => new { record.EmployeeId, record.TimeStamp, record.WorkState }).ToListAsync())
            .Select(record => (record.EmployeeId, record.TimeStamp, record.WorkState)).ToHashSet();

        var saved = good.Where(record => known.Add((record.EmployeeId, record.TimeStamp, record.WorkState))).ToList();
        context.AttendanceRecords.AddRange(saved);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();

        result.Saved = saved.Count;
        result.AlreadySaved = good.Count - saved.Count;
        var savedOn = saved.GroupBy(record => record.TimeStamp.Date).ToDictionary(group => group.Key, group => group.Count());
        result.Days = good.GroupBy(record => record.TimeStamp.Date).OrderBy(group => group.Key)
            .Select(group => new AttendanceUploadDayDto
            {
                Date = group.Key,
                Saved = savedOn.GetValueOrDefault(group.Key),
                AlreadySaved = group.Count() - savedOn.GetValueOrDefault(group.Key),
            }).ToList();
        return result;
    }
}
