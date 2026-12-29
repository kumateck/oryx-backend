using APP.Utils;
using DOMAIN.Entities.Employees;
using Microsoft.AspNetCore.Http;
using SHARED;
using SHARED.Requests;

namespace APP.IRepository;

public interface IEmployeeRepository
{
    Task<Result<List<EmployeeInvitationResult>>> OnboardEmployees(OnboardEmployeeDto request, Guid actor);
    Task<Result<OnboardingInvitationDto>> GetOnboardingInvitation(string token);
    Task<Result<Guid>> CompleteOnboarding(CompleteOnboardingRequest request);
    Task<Result> UploadOnboardingAvatar(OnboardingAvatarRequest request);
    Task<Result<EmployeeDto>> GetEmployeeForUser(Guid userId);
    Task<Result<Guid>> CreateEmployee(CreateEmployeeRequest request);
    Task<Result<Guid>> CreateEmployeeUser(EmployeeUserDto employeeUserDto);
    Task<Result> UploadAvatar(UploadFileRequest request, Guid employeeId);
    Task<Result<Paginateable<IEnumerable<EmployeeDto>>>> GetEmployees(int page, int pageSize, EmployeeStatus? status,
        string searchQuery = null, string designation = null, string department = null, bool? isNotUser = null,
        EmployeeSortBy? sortBy = 0, SortDirection sortDirection = SortDirection.None, EmployeeType? employeeType = null);
    Task<Result<IEnumerable<EmployeeDto>>> GetEmployeesByDepartment(Guid departmentId);
    Task<Result<IEnumerable<MinimalEmployeeInfoDto>>> GetAvailableEmployeesByDepartment(Guid shiftScheduleId, DateTime? date);
    Task<Result<EmployeeDto>> GetEmployee(Guid id, Guid actorId);
    Task<Result> UpdateEmployee(Guid id, UpdateEmployeeRequest request, Guid actorId);
    Task<Result> UpdateEmployeeStatus(Guid employeeId, UpdateEmployeeStatus status, Guid actorId);
    Task<Result> AssignEmployee(Guid id, AssignEmployeeDto employeeDto);
    Task<Result> ChangeEmployeeType(Guid id, EmployeeType employeeType);
    Task<Result> DeleteEmployee(Guid id, Guid userId);
    Task<Result> UpdateEmployeeEmail(Guid id, string email, Guid actorId);
    Task<Result> UpdateEmployeeBankDetails(Guid id, UpdateEmployeeBankDetailsRequest request, Guid actorId);
    Task<Result> UpdateEmployeeIdentityNumbers(Guid id, UpdateEmployeeIdentityNumbersRequest request, Guid actorId);
    Task<Result> ImportEmployeesFromExcel(IFormFile file);
}