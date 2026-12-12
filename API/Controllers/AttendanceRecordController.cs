using API.Authorization;
using API.Filters;
using APP.Utils;
using APP.Extensions;
using APP.IRepository;
using DOMAIN.Entities.AttendanceRecords;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

[ApiController]
[Route("api/v{version:apiVersion}/attendance-records")]
[Authorize]
public class AttendanceRecordController(IAttendanceRepository repository) : ControllerBase
{

    /// <summary>
    /// Upload an attendance export. It may cover several days; good rows are saved and the others are listed with a reason.
    /// </summary>
    [HttpPost("upload")]
    [Authorize(PermissionKeys.CanSubmitAttendanceReportUpload)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(AttendanceUploadResultDto))]
    public async Task<IResult> UploadAttendanceExport([FromForm] CreateAttendanceRequest request)
    {
        var result = await repository.UploadAttendance(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Upload one day's attendance. Kept for clients that cannot show skipped rows: any bad row refuses the file.
    /// </summary>
    [HttpPost("upload/{date:datetime}")]
    [Authorize(PermissionKeys.CanSubmitAttendanceReportUpload)]
    public async Task<IResult> UploadAttendance([FromForm] CreateAttendanceRequest request, [FromQuery] DateTime date)
    {
        var result = await repository.UploadAttendance(request, date.Date);
        return result.IsSuccess ? TypedResults.Ok() : result.ToProblemDetails();
    }

    /// <summary>
    /// Get a daily attendance record summary based on a department and the date.
    /// </summary>
    [ReportDepartmentScope]
    [HttpGet("daily-summary")]
    [AnyPermission(PermissionKeys.CanViewDailyAttendanceReport, PermissionKeys.CanViewAttendanceReportUpload)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<AttendanceRecordDepartmentDto>))]
    public async Task<IResult> DepartmentDailySummaryAttendance([FromQuery] string departmentName,
        [FromQuery] DateTime date)
    {
        var result = await repository.DepartmentDailySummaryAttendance(departmentName, date);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Get a daily attendance record summary based on and the date.
    /// </summary>
    [ReportHistory(PermissionKeys.CanViewAttendanceReportUpload, PermissionKeys.CanViewDepartmentAttendanceReport)]
    [ReportDepartmentScope]
    [HttpGet("general-summary")]
    [AnyPermission(PermissionKeys.CanViewDepartmentAttendanceReport, PermissionKeys.CanViewAttendanceReportUpload)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(GeneralAttendanceReportResponse))]
    public async Task<IResult> GeneralDailySummary([FromQuery] Guid? departmentId = null)
    {
        var result = await repository.GeneralAttendanceReport(departmentId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Late arrivals, early departures, absence without approval, missing clock-ins and work outside the shift.
    /// </summary>
    [ReportDepartmentScope]
    [HttpGet("reports/exceptions")]
    [Authorize(PermissionKeys.CanViewAttendanceExceptionsReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(AttendanceExceptionsReportDto))]
    public async Task<IResult> AttendanceExceptions([FromQuery] AttendanceReportFilter filter)
    {
        var result = await repository.AttendanceExceptions(filter);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Planned and worked hours per person for each month, with the days behind them.
    /// </summary>
    [ReportDepartmentScope]
    [HttpGet("reports/hours")]
    [Authorize(PermissionKeys.CanViewAttendanceHoursReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(AttendanceHoursReportDto))]
    public async Task<IResult> AttendanceHours([FromQuery] AttendanceReportFilter filter)
    {
        var result = await repository.AttendanceHours(filter);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Attendance by department and month, and by day, with the days that were never uploaded.
    /// </summary>
    [ReportDepartmentScope]
    [HttpGet("reports/trend")]
    [Authorize(PermissionKeys.CanViewAttendanceTrendReport)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(AttendanceTrendReportDto))]
    public async Task<IResult> AttendanceTrend([FromQuery] AttendanceReportFilter filter)
    {
        var result = await repository.AttendanceTrend(filter);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Exports attendance summary as a CSV or Excel file (excel by default)
    /// </summary>
    [HttpGet("export")]
    [AnyPermission("CanViewAttendanceReportUpload", "CanViewHumanResourcesReport")]
    public async Task<IResult> ExportAttendanceSummary([FromQuery] FileFormat format)
    {
        var result = await repository.ExportAttendanceSummary(format);
        return result.IsSuccess ? TypedResults.File(result.Value.FileBytes, result.Value.ContentType, result.Value.FileName) : result.ToProblemDetails();
    }
}