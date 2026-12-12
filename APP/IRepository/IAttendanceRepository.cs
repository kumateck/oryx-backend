using DOMAIN.Entities.AttendanceRecords;
using SHARED;

namespace APP.IRepository;

public interface IAttendanceRepository
{
    Task<Result<AttendanceUploadResultDto>> UploadAttendance(CreateAttendanceRequest request, DateTime? onlyDate = null);

    Task<Result<List<AttendanceRecordDepartmentDto>>> DepartmentDailySummaryAttendance(string departmentName, DateTime date);

    Task<Result<GeneralAttendanceReportResponse>> GeneralAttendanceReport(Guid? departmentId = null);

    Task<Result<AttendanceExceptionsReportDto>> AttendanceExceptions(AttendanceReportFilter filter);

    Task<Result<AttendanceHoursReportDto>> AttendanceHours(AttendanceReportFilter filter);

    Task<Result<AttendanceTrendReportDto>> AttendanceTrend(AttendanceReportFilter filter);

    Task<Result<FileExportResult>> ExportAttendanceSummary(FileFormat format);

}