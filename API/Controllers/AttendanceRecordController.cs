using API.Authorization;
using API.Filters;
using APP.Utils;
using APP.Extensions;
using APP.IRepository;
using DOMAIN.Entities.AttendanceRecords;
using DOMAIN.Entities.Employees;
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
    /// Where everybody was on a day, by department. Today when no date is given.
    /// </summary>
    [ReportHistory(PermissionKeys.CanViewAttendanceReportUpload, PermissionKeys.CanViewDepartmentAttendanceReport)]
    [ReportDepartmentScope]
    [HttpGet("general-summary")]
    [AnyPermission(PermissionKeys.CanViewDepartmentAttendanceReport, PermissionKeys.CanViewAttendanceReportUpload)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(GeneralAttendanceReportResponse))]
    public async Task<IResult> GeneralDailySummary([FromQuery] Guid? departmentId = null, [FromQuery] DateTime? date = null)
    {
        var result = await repository.GeneralAttendanceReport(departmentId, date);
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
    /// Clock-ins and clock-outs HR entered in a period, with those withdrawn.
    /// </summary>
    [ReportDepartmentScope]
    [HttpGet("corrections")]
    [Authorize(PermissionKeys.CanViewAttendanceCorrections)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<AttendanceCorrectionDto>))]
    public async Task<IResult> GetAttendanceCorrections([FromQuery] AttendanceReportFilter filter)
    {
        var result = await repository.GetAttendanceCorrections(filter);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// The staff whose attendance the caller may correct.
    /// </summary>
    [HttpGet("corrections/people")]
    [Authorize(PermissionKeys.CanCreateAttendanceCorrection)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<PersonChoiceDto>))]
    public async Task<IResult> GetAttendanceCorrectionPeople()
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.GetAttendanceCorrectionPeople(actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Enters a clock-in or clock-out the attendance system missed. The uploaded records stay as they are.
    /// </summary>
    [HttpPost("corrections")]
    [Authorize(PermissionKeys.CanCreateAttendanceCorrection)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    public async Task<IResult> CreateAttendanceCorrection([FromBody] CreateAttendanceCorrectionRequest request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.CreateAttendanceCorrection(request, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Withdraws a correction, so it no longer counts. The line and the reason are kept.
    /// </summary>
    [HttpPut("corrections/{id:guid}/withdraw")]
    [Authorize(PermissionKeys.CanWithdrawAttendanceCorrection)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> WithdrawAttendanceCorrection([FromRoute] Guid id, [FromBody] WithdrawAttendanceCorrectionRequest request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.WithdrawAttendanceCorrection(id, request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// When staff count as late, as leaving early or as working outside their shift.
    /// </summary>
    [HttpGet("settings")]
    [Authorize(PermissionKeys.CanViewAttendanceSettings)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(AttendanceSettingsDto))]
    public async Task<IResult> GetAttendanceSettings()
    {
        var result = await repository.GetAttendanceSettings();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Changes when staff count as late, as leaving early or as working outside their shift. Every report uses it at once.
    /// </summary>
    [HttpPut("settings")]
    [Authorize(PermissionKeys.CanManageAttendanceSettings)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> UpdateAttendanceSettings([FromBody] AttendanceSettingsDto request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actor)) return TypedResults.Unauthorized();
        var result = await repository.UpdateAttendanceSettings(request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Exports attendance summary as a CSV or Excel file (excel by default)
    /// </summary>
    [HttpGet("export")]
    [AnyPermission("CanViewAttendanceReportUpload", "CanViewHumanResourcesReport")]
    public async Task<IResult> ExportAttendanceSummary([FromQuery] FileFormat format, [FromQuery] DateTime? date = null)
    {
        var result = await repository.ExportAttendanceSummary(format, date);
        return result.IsSuccess ? TypedResults.File(result.Value.FileBytes, result.Value.ContentType, result.Value.FileName) : result.ToProblemDetails();
    }
}