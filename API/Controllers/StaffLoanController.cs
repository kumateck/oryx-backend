using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using Asp.Versioning;
using DOMAIN.Entities.StaffLoans;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED.Services.Identity;

namespace API.Controllers;

/// <summary>The signed-in person's own loans. No route takes an employee, so nobody else's can be asked for.</summary>
[ApiController]
[ApiVersion(1)]
[Route("api/v{version:apiVersion}/my-loans")]
[Authorize]
public class MyLoansController(IStaffLoanRepository repository, ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>Returns the signed-in person's own loans and what they may ask for.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewOwnLoans)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(MyStaffLoansDto))]
    public async Task<IResult> GetMyLoans()
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.GetMine(me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Asks for a loan or an advance for the signed-in person.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanRequestOwnLoan)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> AskForMyLoan([FromBody] AskStaffLoanRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Ask(request, me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Takes back the signed-in person's own request while it is still waiting.</summary>
    [HttpPut("{id:guid}/withdraw")]
    [Authorize(PermissionKeys.CanRequestOwnLoan)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> WithdrawMyLoan([FromRoute] Guid id)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Withdraw(id, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}

[ApiController]
[ApiVersion(1)]
[Route("api/v{version:apiVersion}/staff-loans")]
[Authorize]
public class StaffLoanController(IStaffLoanRepository repository, ICurrentUserService currentUser) : ControllerBase
{
    /// <summary>Lists staff loans and advances with what is still owed.</summary>
    [HttpGet]
    [Authorize(PermissionKeys.CanViewStaffLoans)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<StaffLoanListDto>>))]
    public async Task<IResult> GetStaffLoans([FromQuery] StaffLoanStage? stage = null, [FromQuery] string searchQuery = null, [FromQuery] int page = 1, [FromQuery] int pageSize = 10)
    {
        var result = await repository.GetLoans(stage, searchQuery, page, pageSize);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Returns one loan with its plan and repayments.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(PermissionKeys.CanViewStaffLoans)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(StaffLoanDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetStaffLoan([FromRoute] Guid id)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.GetLoan(id, me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Returns the people and the limits for the form.</summary>
    [HttpGet("options")]
    [Authorize(PermissionKeys.CanCreateStaffLoan)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(StaffLoanOptionsDto))]
    public async Task<IResult> GetStaffLoanOptions()
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.GetOptions(me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Enters a request for another employee.</summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanCreateStaffLoan)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CreateStaffLoan([FromBody] CreateStaffLoanRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Create(request, me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Approves a request. Another person pays it out.</summary>
    [HttpPut("{id:guid}/approve")]
    [Authorize(PermissionKeys.CanApproveStaffLoan)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ApproveStaffLoan([FromRoute] Guid id, [FromBody] DecideStaffLoanRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Approve(id, request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Rejects a request with a reason.</summary>
    [HttpPut("{id:guid}/reject")]
    [Authorize(PermissionKeys.CanRejectStaffLoan)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RejectStaffLoan([FromRoute] Guid id, [FromBody] DecideStaffLoanRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Reject(id, request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Cancels a loan that is not paid out yet.</summary>
    [HttpPut("{id:guid}/cancel")]
    [Authorize(PermissionKeys.CanCancelStaffLoan)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> CancelStaffLoan([FromRoute] Guid id, [FromBody] DecideStaffLoanRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.Cancel(id, request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Records that the money was paid and plans the deductions from pay.</summary>
    [HttpPut("{id:guid}/pay-out")]
    [Authorize(PermissionKeys.CanPayOutStaffLoan)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> PayOutStaffLoan([FromRoute] Guid id, [FromBody] PayOutStaffLoanRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.PayOut(id, request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Moves what is still owed to other months.</summary>
    [HttpPut("{id:guid}/plan")]
    [Authorize(PermissionKeys.CanChangeStaffLoanPlan)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> ChangeStaffLoanPlan([FromRoute] Guid id, [FromBody] ChangeStaffLoanPlanRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.ChangePlan(id, request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Records money paid back outside payroll.</summary>
    [HttpPost("{id:guid}/repayments")]
    [Authorize(PermissionKeys.CanRecordStaffLoanRepayment)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> RecordStaffLoanRepayment([FromRoute] Guid id, [FromBody] RecordStaffLoanRepaymentRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.RecordRepayment(id, request, me);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Removes a repayment entered by mistake.</summary>
    [HttpDelete("{id:guid}/repayments/{repaymentId:guid}")]
    [Authorize(PermissionKeys.CanDeleteStaffLoanRepayment)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> DeleteStaffLoanRepayment([FromRoute] Guid id, [FromRoute] Guid repaymentId)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.RemoveRepayment(id, repaymentId, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Closes a loan the company will not get back.</summary>
    [HttpPut("{id:guid}/write-off")]
    [Authorize(PermissionKeys.CanWriteOffStaffLoan)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> WriteOffStaffLoan([FromRoute] Guid id, [FromBody] DecideStaffLoanRequest request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.WriteOff(id, request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>Returns the company's limits for loans and advances.</summary>
    [HttpGet("rules")]
    [Authorize(PermissionKeys.CanViewStaffLoanRules)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(StaffLoanRulesDto))]
    public async Task<IResult> GetStaffLoanRules()
    {
        var result = await repository.GetRules();
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>Changes the limits. Loans already approved keep their plan.</summary>
    [HttpPut("rules")]
    [Authorize(PermissionKeys.CanManageStaffLoanRules)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IResult> UpdateStaffLoanRules([FromBody] StaffLoanRulesDto request)
    {
        if (currentUser.UserId is not { } me) return TypedResults.Unauthorized();
        var result = await repository.SaveRules(request, me);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }
}
