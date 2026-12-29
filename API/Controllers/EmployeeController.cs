using API.Authorization;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using DOMAIN.Entities.Employees;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SHARED;
using SHARED.Requests;

namespace API.Controllers;
[Route("api/v{version:apiVersion}/employee")]
[ApiController]
[Authorize]
public class EmployeeController(IEmployeeRepository repository, INFRASTRUCTURE.Context.ApplicationDbContext context) : ControllerBase
{
    /// <summary>
    /// Sends emails to employees to fill in their details.
    /// </summary>
    [HttpPost("register")]
    [Authorize(PermissionKeys.CanRegisterEmployee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(List<EmployeeInvitationResult>))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> OnboardEmployee([FromBody] OnboardEmployeeDto request)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        var result = await repository.OnboardEmployees(request, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a new employee.
    /// </summary>
    [HttpPost]
    [Authorize(PermissionKeys.CanRegisterEmployee)]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> CreateEmployee([FromBody] CreateEmployeeRequest request)
    {
        var result = await repository.CreateEmployee(request);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Creates a user from an employee.
    /// </summary>
    [HttpPost("user")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Guid))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [Authorize(PermissionKeys.CanCreateUser)]
    public async Task<IResult> CreateUserFromEmployee([FromBody] EmployeeUserDto employeeUserDto)
    {
        var result = await repository.CreateEmployeeUser(employeeUserDto);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }


    /// <summary>
    /// Uploads an avatar image for a specific employee by their unique identifier.
    /// </summary>
    [HttpPost("avatar/{id:guid}")]
    [Authorize(PermissionKeys.CanUpdateEmployeeInfo)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UploadAnImage([FromBody] UploadFileRequest request, [FromRoute] Guid id)
    {
        var keys = await APP.Services.Authorization.CurrentPermissionSet.Load(context, Actor());
        if (!keys.Contains(PermissionKeys.CanRegisterEmployee) && !keys.Contains(PermissionKeys.CanUpdateEmployeeInfo)) return TypedResults.Forbid();
        await repository.UploadAvatar(request, id);
        return TypedResults.NoContent();
    }

    /// <summary>
    /// Retrieves a paginated list of employees based on search criteria.
    /// </summary>
    [HttpGet]
    [AnyPermission("CanCreateUser", "CanSubmitManagerReview", "CanSubmitSelfAssessment", "CanViewActiveEmployee", "CanViewActiveUser", "CanViewCompensation", "CanViewDepartmentEmployee", "CanViewEmployeeDetails", "CanViewInactiveEmployee", "CanViewInactiveUser", "CanViewJobOrders", "CanViewJobRequests", "CanViewLeaveRequests", "CanViewNewEmployee", "CanViewOvertimeManagement", "CanViewOwnGoals", "CanViewPayrollConfiguration", "CanViewPayrollRuns", "CanViewPayslip", "CanViewPerformanceReviews", "CanViewTeamGoals")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(Paginateable<IEnumerable<EmployeeDto>>))]
    public async Task<IResult> GetEmployees([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] EmployeeStatus? status = null, 
        [FromQuery] string searchQuery = null, [FromQuery] string designation = null, [FromQuery] string department = null,
        [FromQuery] bool? isNotUser = null, [FromQuery] EmployeeSortBy? sortBy = EmployeeSortBy.CreatedAt,
        [FromQuery] SortDirection sortDirection = SortDirection.None, [FromQuery] EmployeeType? employeeType = null
        )
    {
        var result = await repository.GetEmployees(page, pageSize, status,  searchQuery, designation, 
            department, isNotUser, sortBy, sortDirection, employeeType);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Retrieves a list of employees based on their department.
    /// </summary>
    [HttpGet("departments/{id:guid}")]
    [AnyPermission("CanViewDepartmentEmployee", "CanViewOvertimeManagement", "CanViewShiftCategories", "CanViewShiftSchedule", "CanViewShiftScheduleReportUpload", "CanViewWorkingHoursPolicy")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<EmployeeDto>))]
    public async Task<IResult> GetEmployeesByDepartment([FromRoute] Guid id)
    {

        var result = await repository.GetEmployeesByDepartment(id);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    /// Returns the department's active employees; with a date, only those free on that day
    /// </summary>
    [HttpGet("{shiftScheduleId:guid}/available")]
    [AnyPermission("CanViewEmployeeDetails", "CanViewShiftCategories", "CanViewShiftSchedule", "CanViewWorkingHoursPolicy")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(IEnumerable<MinimalEmployeeInfoDto>))]
    public async Task<IResult> GetAvailableEmployees([FromRoute] Guid shiftScheduleId, [FromQuery] DateTime? date)
    {
        var result = await repository.GetAvailableEmployeesByDepartment(shiftScheduleId, date);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }
    /// <summary>
    /// Retrieves the details of a specific employee by its ID.
    /// </summary>
    [HttpGet("{id:guid}")]
    [AnyPermission("CanSubmitManagerReview", "CanSubmitSelfAssessment", "CanViewActiveEmployee", "CanViewCompensation", "CanViewDepartmentEmployee", "CanViewEmployeeDetails", "CanViewInactiveEmployee", "CanViewLeaveRequests", "CanViewNewEmployee", "CanViewOwnGoals", "CanViewPayrollConfiguration", "CanViewPerformanceCycles", "CanViewPerformanceReviews", "CanViewShiftCategories", "CanViewShiftSchedule", "CanViewTeamGoals", "CanViewWorkingHoursPolicy")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EmployeeDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetEmployee([FromRoute] Guid id)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        var result = await repository.GetEmployee(id, actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    /// <summary>
    ///  Updates the details of an existing employee.
    /// </summary>
    [HttpPut("{id:guid}")]
    [Authorize(PermissionKeys.CanUpdateEmployeeInfo)]
    [ProducesResponseType(StatusCodes.Status204NoContent, Type = typeof(EmployeeDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateEmployee([FromRoute] Guid id, [FromBody] UpdateEmployeeRequest request)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actorId)) return TypedResults.Unauthorized();

        var result = await repository.UpdateEmployee(id, request, actorId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Changes an employee's bank account number.
    /// </summary>
    [HttpPut("{id:guid}/bank-details")]
    [Authorize(PermissionKeys.CanEditEmployeeBankDetails)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> UpdateEmployeeBankDetails([FromRoute] Guid id, [FromBody] UpdateEmployeeBankDetailsRequest request)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        var result = await repository.UpdateEmployeeBankDetails(id, request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Changes an employee's SSNIT and Ghana Card numbers.
    /// </summary>
    [HttpPut("{id:guid}/identity-numbers")]
    [Authorize(PermissionKeys.CanEditEmployeeIdentityNumbers)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IResult> UpdateEmployeeIdentityNumbers([FromRoute] Guid id, [FromBody] UpdateEmployeeIdentityNumbersRequest request)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        var result = await repository.UpdateEmployeeIdentityNumbers(id, request, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates the department and designation of an existing employee.
    /// </summary>
    [HttpPut("{id:guid}/assign")]
    [Authorize(PermissionKeys.CanUpdateEmployeeInfo)]
    [ProducesResponseType(StatusCodes.Status204NoContent, Type = typeof(EmployeeDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> AssignEmployee([FromRoute] Guid id, AssignEmployeeDto employeeDto)
    {
        var result = await repository.AssignEmployee(id, employeeDto);
        return result.IsSuccess ? TypedResults.Ok() : result.ToProblemDetails();
    }

    /// <summary>
    /// Changes the employee type 
    /// </summary>
    /// <param name="id"></param>
    /// <param name="employeeType"></param>
    /// <returns></returns>
    [HttpPut("{id:guid}/change-type")]
    [Authorize(PermissionKeys.CanUpdateEmployeeInfo)]
    [ProducesResponseType(StatusCodes.Status204NoContent, Type = typeof(EmployeeDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ChangeEmployeeType([FromRoute] Guid id, [FromQuery] EmployeeType employeeType)
    {
        var result = await repository.ChangeEmployeeType(id, employeeType);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Changes the employee type 
    /// </summary>
    /// <param name="id"></param>
    /// <param name="status">The states of the employee to be chanegd</param>
    /// <returns></returns>
    [HttpPut("{id:guid}/status")]
    [Authorize(PermissionKeys.CanUpdateEmployeeInfo)]
    [ProducesResponseType(StatusCodes.Status204NoContent, Type = typeof(EmployeeDto))]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> ChangeEmployeeType([FromRoute] Guid id, [FromBody] UpdateEmployeeStatus status)
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        var result = await repository.UpdateEmployeeStatus(id, status, actor);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Deletes a specific employee by its ID.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(PermissionKeys.CanDeleteEmployee)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> DeleteEmployee([FromRoute] Guid id)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.DeleteEmployee(id, Guid.Parse(userId));
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Updates the email of an employee and their linked user account.
    /// </summary>
    [HttpPut("email/{id:guid}")]
    [Authorize(PermissionKeys.CanUpdateEmployeeEmail)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> UpdateEmployeeEmail([FromRoute] Guid id, [FromQuery] string email)
    {
        if (!Guid.TryParse(HttpContext.Items["Sub"] as string, out var actorId)) return TypedResults.Unauthorized();

        var result = await repository.UpdateEmployeeEmail(id, email, actorId);
        return result.IsSuccess ? TypedResults.NoContent() : result.ToProblemDetails();
    }

    /// <summary>
    /// Imports employee from an Excel file.
    /// </summary>
    /// <param name="file">The uploaded Excel file containing employee data.</param>
    /// <returns>Returns a success or failure result.</returns>
    [HttpPost("upload")]
    [Authorize(PermissionKeys.CanRegisterEmployee)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IResult> UploadEmployees(IFormFile file)
    {
        var userId = (string)HttpContext.Items["Sub"];
        if (userId == null) return TypedResults.Unauthorized();

        var result = await repository.ImportEmployeesFromExcel(file);
        return result.IsSuccess
            ? TypedResults.NoContent()
            : result.ToProblemDetails();
    }

    /// <summary>
    /// The employee record linked to the signed-in account, if any.
    /// </summary>
    [HttpGet("me")]
    [SignedInUser("Returns the caller's own employee record.")]
    [ProducesResponseType(StatusCodes.Status200OK, Type = typeof(EmployeeDto))]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IResult> GetMyEmployee()
    {
        if (Actor() is not { } actor) return TypedResults.Unauthorized();
        var result = await repository.GetEmployeeForUser(actor);
        return result.IsSuccess ? TypedResults.Ok(result.Value) : result.ToProblemDetails();
    }

    private Guid? Actor() => Guid.TryParse(HttpContext.Items["Sub"] as string, out var id) ? id : null;
}
