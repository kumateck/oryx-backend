using APP.Extensions;
using APP.Utils;
using DOMAIN.Entities.Payroll;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Controllers;

public partial class PayrollController
{
    [HttpPost("pay-grades")]
    [Authorize(PermissionKeys.CanManagePayrollConfiguration)]
    public async Task<IResult> CreatePayGrade([FromBody] CreatePayGradeRequest request)
    {
        var result = await repository.CreatePayGrade(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("pay-grades")]
    [Authorize(PermissionKeys.CanViewPayrollConfiguration)]
    public async Task<IResult> GetPayGrades()
    {
        var result = await repository.GetPayGrades();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPut("pay-grades/{id:guid}")]
    [Authorize(PermissionKeys.CanManagePayrollConfiguration)]
    public async Task<IResult> UpdatePayGrade([FromRoute] Guid id, [FromBody] CreatePayGradeRequest request)
    {
        var result = await repository.UpdatePayGrade(id, request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    [HttpDelete("pay-grades/{id:guid}")]
    [Authorize(PermissionKeys.CanManagePayrollConfiguration)]
    public async Task<IResult> DeletePayGrade([FromRoute] Guid id)
    {
        if (!TryGetUserId(out var userId)) return TypedResults.Unauthorized();

        var result = await repository.DeletePayGrade(id, userId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Adds a complete set of PAYE bands that applies from a date onwards.</summary>
    [HttpPost("tax-schedules")]
    [Authorize(PermissionKeys.CanManagePayrollConfiguration)]
    public async Task<IResult> CreateTaxSchedule([FromBody] CreatePayeTaxScheduleRequest request)
    {
        var result = await repository.CreateTaxSchedule(request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    [HttpGet("tax-schedules")]
    [Authorize(PermissionKeys.CanViewPayrollConfiguration)]
    public async Task<IResult> GetTaxSchedules()
    {
        var result = await repository.GetTaxSchedules();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpDelete("tax-schedules/{effectiveFrom:datetime}")]
    [Authorize(PermissionKeys.CanManagePayrollConfiguration)]
    public async Task<IResult> DeleteTaxSchedule([FromRoute] DateTime effectiveFrom)
    {
        if (!TryGetUserId(out var userId)) return TypedResults.Unauthorized();

        var result = await repository.DeleteTaxSchedule(effectiveFrom, userId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>How part of a month is paid, and the tax rates that sit outside the bands.</summary>
    [HttpGet("rules")]
    [Authorize(PermissionKeys.CanViewPayrollConfiguration)]
    public async Task<IResult> GetPayrollRules()
    {
        var result = await repository.GetPayrollRules();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpPut("rules")]
    [Authorize(PermissionKeys.CanManagePayrollConfiguration)]
    public async Task<IResult> UpdatePayrollRules([FromBody] PayrollRulesDto request)
    {
        var result = await repository.UpdatePayrollRules(request);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    [HttpPost("ssnit-rates")]
    [Authorize(PermissionKeys.CanManagePayrollConfiguration)]
    public async Task<IResult> CreateSsnitRate([FromBody] CreateSsnitRateRequest request)
    {
        var result = await repository.CreateSsnitRate(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("ssnit-rates")]
    [Authorize(PermissionKeys.CanViewPayrollConfiguration)]
    public async Task<IResult> GetSsnitRates()
    {
        var result = await repository.GetSsnitRates();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpDelete("ssnit-rates/{id:guid}")]
    [Authorize(PermissionKeys.CanManagePayrollConfiguration)]
    public async Task<IResult> DeleteSsnitRate([FromRoute] Guid id)
    {
        if (!TryGetUserId(out var userId)) return TypedResults.Unauthorized();

        var result = await repository.DeleteSsnitRate(id, userId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Adds the rates approved overtime is paid at from a date onwards.</summary>
    [HttpPost("overtime-rates")]
    [Authorize(PermissionKeys.CanManagePayrollConfiguration)]
    public async Task<IResult> CreateOvertimeRate([FromBody] CreateOvertimeRateRequest request)
    {
        var result = await repository.CreateOvertimeRate(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpGet("overtime-rates")]
    [Authorize(PermissionKeys.CanViewPayrollConfiguration)]
    public async Task<IResult> GetOvertimeRates()
    {
        var result = await repository.GetOvertimeRates();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    [HttpDelete("overtime-rates/{id:guid}")]
    [Authorize(PermissionKeys.CanManagePayrollConfiguration)]
    public async Task<IResult> DeleteOvertimeRate([FromRoute] Guid id)
    {
        if (!TryGetUserId(out var userId)) return TypedResults.Unauthorized();

        var result = await repository.DeleteOvertimeRate(id, userId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
