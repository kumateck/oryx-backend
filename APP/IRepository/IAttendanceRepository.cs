using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Employees;
using SHARED;

namespace APP.IRepository;

public interface IAttendanceRepository
{
    Task<Result<AttendanceUploadResultDto>> UploadAttendance(CreateAttendanceRequest request, DateTime? onlyDate = null);

    Task<Result<List<AttendanceRecordDepartmentDto>>> DepartmentDailySummaryAttendance(string departmentName, DateTime date);

    Task<Result<GeneralAttendanceReportResponse>> GeneralAttendanceReport(Guid? departmentId = null, DateTime? date = null);

    Task<Result<AttendanceExceptionsReportDto>> AttendanceExceptions(AttendanceReportFilter filter);

    Task<Result<AttendanceHoursReportDto>> AttendanceHours(AttendanceReportFilter filter);

    Task<Result<AttendanceTrendReportDto>> AttendanceTrend(AttendanceReportFilter filter);

    Task<Result<FileExportResult>> ExportAttendanceSummary(FileFormat format, DateTime? date = null);

    Task<Result<AttendanceSettingsDto>> GetAttendanceSettings();

    Task<Result> UpdateAttendanceSettings(AttendanceSettingsDto request, Guid actorId);

    Task<Result<List<AttendanceCorrectionDto>>> GetAttendanceCorrections(AttendanceReportFilter filter);

    Task<Result<List<PersonChoiceDto>>> GetAttendanceCorrectionPeople(Guid actorId);

    Task<Result<Guid>> CreateAttendanceCorrection(CreateAttendanceCorrectionRequest request, Guid actorId);

    Task<Result> WithdrawAttendanceCorrection(Guid id, WithdrawAttendanceCorrectionRequest request, Guid actorId);

}