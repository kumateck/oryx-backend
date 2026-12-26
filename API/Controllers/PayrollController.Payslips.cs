using APP.Extensions;
using DOMAIN.Entities.Payroll;
using APP.Utils;
using DOMAIN.Entities.AttendanceRecords;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

public partial class PayrollController
{
    [HttpGet("runs/{payrollRunId:guid}/payslips")]
    [Authorize(PermissionKeys.CanViewPayslip)]
    public async Task<IResult> GetPayslipsForRun(
        [FromRoute] Guid payrollRunId, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        var result = await repository.GetPayslipsForRun(payrollRunId, page, pageSize);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("payslips/{id:guid}")]
    [Authorize(PermissionKeys.CanViewPayslip)]
    public async Task<IResult> GetPayslip([FromRoute] Guid id)
    {
        var result = await repository.GetPayslip(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Self-service: the caller's own payslip history (processed runs only). Another employee's id is refused.
    /// </summary>
    [HttpGet("employees/{employeeId:guid}/payslips")]
    [Authorize(PermissionKeys.CanViewOwnPayslip)]
    public async Task<IResult> GetEmployeePayslips(
        [FromRoute] Guid employeeId, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actorId)) return TypedResults.Unauthorized();
        var result = await repository.GetEmployeePayslips(employeeId, actorId, page, pageSize);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>The signed-in person's own payslips, newest first, from payrolls that are processed.</summary>
    [HttpGet("my-payslips")]
    [Authorize(PermissionKeys.CanViewOwnPayslip)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<PayslipDto>>))]
    public async Task<IResult> GetMyPayslips([FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        if (!TryGetUserId(out var actorId)) return TypedResults.Unauthorized();
        var result = await repository.GetOwnPayslips(actorId, page, pageSize);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>One of the signed-in person's own payslips. Anyone else's is not found.</summary>
    [HttpGet("my-payslips/{id:guid}")]
    [Authorize(PermissionKeys.CanViewOwnPayslip)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(PayslipDto))]
    public async Task<IResult> GetMyPayslip([FromRoute] Guid id)
    {
        if (!TryGetUserId(out var actorId)) return TypedResults.Unauthorized();
        var result = await repository.GetOwnPayslip(id, actorId);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Exports a bulk bank-transfer advice for a payroll run (csv or xlsx via ?fileType=).
    /// </summary>
    [HttpGet("runs/{payrollRunId:guid}/bank-advice")]
    [Authorize(PermissionKeys.CanExportBankAdvice)]
    public async Task<IResult> ExportBankAdvice([FromRoute] Guid payrollRunId, [FromQuery] FileFormat format)
    {
        var result = await repository.ExportBankAdvice(payrollRunId, format);
        return result.IsSuccess
            ? TypedResults.File(result.Value.FileBytes, result.Value.ContentType, result.Value.FileName)
            : result.ToProblemDetails();
    }

    /// <summary>
    /// Exports the full payroll register for a run (csv or xlsx via ?fileType=).
    /// </summary>
    [HttpGet("runs/{payrollRunId:guid}/register")]
    [Authorize(PermissionKeys.CanExportPayrollRegister)]
    public async Task<IResult> ExportPayrollRegister([FromRoute] Guid payrollRunId, [FromQuery] FileFormat format)
    {
        var result = await repository.ExportPayrollRegister(payrollRunId, format);
        return result.IsSuccess
            ? TypedResults.File(result.Value.FileBytes, result.Value.ContentType, result.Value.FileName)
            : result.ToProblemDetails();
    }

    /// <summary>The month's PAYE schedule for GRA.</summary>
    [HttpGet("runs/{payrollRunId:guid}/paye-return")]
    [Authorize(PermissionKeys.CanExportPayeReturn)]
    public async Task<IResult> ExportPayeReturn([FromRoute] Guid payrollRunId, [FromQuery] FileFormat format)
    {
        var result = await repository.ExportPayeReturn(payrollRunId, format);
        return result.IsSuccess
            ? TypedResults.File(result.Value.FileBytes, result.Value.ContentType, result.Value.FileName)
            : result.ToProblemDetails();
    }

    /// <summary>The month's SSNIT contributions.</summary>
    [HttpGet("runs/{payrollRunId:guid}/ssnit-return")]
    [Authorize(PermissionKeys.CanExportSsnitReturn)]
    public async Task<IResult> ExportSsnitReturn([FromRoute] Guid payrollRunId, [FromQuery] FileFormat format)
    {
        var result = await repository.ExportSsnitReturn(payrollRunId, format);
        return result.IsSuccess
            ? TypedResults.File(result.Value.FileBytes, result.Value.ContentType, result.Value.FileName)
            : result.ToProblemDetails();
    }

    /// <summary>The month's Tier 2 and Tier 3 contributions for the pension trustee.</summary>
    [HttpGet("runs/{payrollRunId:guid}/tier2-return")]
    [Authorize(PermissionKeys.CanExportTier2Return)]
    public async Task<IResult> ExportTier2Return([FromRoute] Guid payrollRunId, [FromQuery] FileFormat format)
    {
        var result = await repository.ExportTier2Return(payrollRunId, format);
        return result.IsSuccess
            ? TypedResults.File(result.Value.FileBytes, result.Value.ContentType, result.Value.FileName)
            : result.ToProblemDetails();
    }

    /// <summary>The year's PAYE schedule for GRA.</summary>
    [HttpGet("paye-returns/{year:int}")]
    [Authorize(PermissionKeys.CanExportAnnualPayeReturn)]
    public async Task<IResult> ExportAnnualPayeReturn([FromRoute] int year, [FromQuery] FileFormat format)
    {
        var result = await repository.ExportAnnualPayeReturn(year, format);
        return result.IsSuccess
            ? TypedResults.File(result.Value.FileBytes, result.Value.ContentType, result.Value.FileName)
            : result.ToProblemDetails();
    }
}
