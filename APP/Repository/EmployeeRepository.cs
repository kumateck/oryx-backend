using System.ComponentModel.DataAnnotations;
using APP.Services.Authorization;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Email;
using APP.Services.Employees;
using APP.Services.Leave;
using APP.Services.Storage;
using APP.Services.Shifts;
using APP.Utils;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using DOMAIN.Entities.Auth;
using DOMAIN.Entities.Departments;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.Users;
using DOMAIN.Entities.Warehouses;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using OfficeOpenXml;
using SHARED;
using SHARED.Requests;


namespace APP.Repository;

public partial class EmployeeRepository(ApplicationDbContext context,
    ILogger<EmployeeRepository> logger, IEmailService emailService, IMapper mapper,
    IConfiguration configuration, UserManager<User> userManager, IBlobStorageService blobStorage,
    IHttpContextAccessor httpContextAccessor) : IEmployeeRepository
{

    public async Task<Result> UploadAvatar(UploadFileRequest request, Guid employeeId)
    {
        var avatar = request.File.ConvertFromBase64();
        var employee = await context.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);
        if (employee == null) return Error.NotFound("Employee.NotFound", "Employee Not Found");
        var reference = $"{employeeId}.{avatar.FileName.Split(".").Last()}";

        var result = await blobStorage.UploadBlobAsync("avatar", avatar, reference, employee.Avatar);
        if (result.IsSuccess)
        {
            employee.Avatar = reference;
            context.Employees.Update(employee);
            await context.SaveChangesAsync();
        }

        return result;
    }

    public async Task<Result<Guid>> CreateEmployee(CreateEmployeeRequest request)
    {
        var existingEmployee = await context.Employees
            .FirstOrDefaultAsync(e => e.Email == request.Email 
                && !string.IsNullOrWhiteSpace(request.Email) || e.PhoneNumber == request.PhoneNumber 
                && !string.IsNullOrWhiteSpace(request.PhoneNumber)
            || e.StaffNumber == request.StaffNumber 
                && !string.IsNullOrWhiteSpace(request.StaffNumber));

        if (existingEmployee != null)
        {
            logger.LogWarning("Employee already exists with email: {Email}", request.Email);
            return Error.Validation("Employee.Exists", "Employee already exists.");
        }

        // Nationality is optional; when given it is a country id, stored as the country's name.
        if (string.IsNullOrWhiteSpace(request.Nationality))
        {
            request.Nationality = null;
        }
        else
        {
            var country = Guid.TryParse(request.Nationality, out var countryId)
                ? await context.Countries.FirstOrDefaultAsync(c => c.Id == countryId)
                : null;

            if (country == null)
            {
                logger.LogWarning("Nationality ID {Id} not found in countries table.", request.Nationality);
                return Error.Validation("Nationality.Invalid", "Invalid Nationality.");
            }

            request.Nationality = country.Name;
        }

        var employee = mapper.Map<Employee>(request);

        await context.Employees.AddAsync(employee);

        await context.SaveChangesAsync();

        return employee.Id;
    }

    public async Task<Result<Guid>> CreateEmployeeUser(EmployeeUserDto employeeUserDto)
    {
        var employee = await context.Employees
            .Include(e => e.Department)
            .FirstOrDefaultAsync(e => e.Id == employeeUserDto.EmployeeId);

        if (employee is null)
            return Error.NotFound("Employee.NotFound", "Employee not found");

        var email = employee.Email?.Trim();
        if (string.IsNullOrWhiteSpace(email))
            return Error.Validation("Employee.EmailRequired", "Add an email address to this employee before creating a user account.");

        var existingUser = await context.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email == email);

        var role = await context.Roles.FirstOrDefaultAsync(r => r.Id == employeeUserDto.RoleId);

        if (role is null) return Error.NotFound("Role.NotFound", "Role not found");

        if (existingUser is not null && !existingUser.DeletedAt.HasValue)
        {
            return Error.Conflict("User.Exists", "A user with this email already exists.");
        }

        // Restore soft-deleted user
        if (existingUser?.DeletedAt != null)
        {
            existingUser.DeletedAt = null;
            existingUser.LastDeletedById = null;
            context.Users.Update(existingUser);

            var existingRoles = await userManager.GetRolesAsync(existingUser);
            await userManager.RemoveFromRolesAsync(existingUser, existingRoles);
            await userManager.AddToRoleAsync(existingUser, role.Name ?? string.Empty);
            employee.UserId = existingUser.Id;
            await context.SaveChangesAsync();

            logger.LogInformation("Restored deleted user {UserId} and assigned role {Role}", existingUser.Id, role);
            return Result.Success(existingUser.Id);
        }

        // Create new user
        await using var transaction = await context.Database.BeginTransactionAsync();
        try
        {
            logger.LogInformation("Creating new user for email: {Email}", employee.Email);

            var newUser = mapper.Map<User>(employee);
            newUser.Email = newUser.UserName = email;

            // No fixed password: the account is unusable until its owner sets one from the emailed link.
            var createResult = await userManager.CreateAsync(newUser, password: APP.Services.Employees.OnboardingTokens.TemporaryPassword());
            if (!createResult.Succeeded)
            {
                var errors = string.Join(", ", createResult.Errors.Select(e => e.Description));
                logger.LogError("Failed to create user {Email}: {Errors}", newUser.Email, errors);
                return Error.Failure("User.CreationFailed", errors);
            }

            await userManager.AddToRoleAsync(newUser, role.Name ?? string.Empty);
            logger.LogInformation("Assigned role {Role} to user {UserId}", role, newUser.Id);
            employee.UserId = newUser.Id;

            await context.SaveChangesAsync();
            await transaction.CommitAsync();
            logger.LogInformation("User {UserId} successfully created and saved", newUser.Id);

            // Password setup email
            const string templatePath = "wwwroot/email/PasswordSetup.html";
            if (!File.Exists(templatePath))
            {
                logger.LogError("Password setup email template not found at: {Path}", templatePath);
                return Error.Failure("Template.Missing", "Email template not found.");
            }

            var emailTemplate = await File.ReadAllTextAsync(templatePath);
            var key = Guid.NewGuid().ToString();
            var partialUrl = httpContextAccessor.HttpContext?.Request.Headers.Origin;
            var token = await userManager.GeneratePasswordResetTokenAsync(newUser);

            await context.PasswordResets.AddAsync(new PasswordReset
            {
                UserId = newUser.Id,
                Token = token,
                KeyName = key,
                CreatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();

            var verificationLink = $"{partialUrl}/reset-password?key={key}";
            var emailBody = emailTemplate
                .Replace("{Name}", $"{employee.FirstName} {employee.LastName}")
                .Replace("{Email}", employee.Email)
                .Replace("{VerificationLink}", verificationLink);

            // Retry logic for email
            const int maxRetries = 3;
            var sent = false;
            for (int attempt = 1; attempt <= maxRetries && !sent; attempt++)
            {
                try
                {
                    emailService.SendMail(newUser.FirstName, newUser.Email, "Password Setup", emailBody, []);
                    sent = true;
                    logger.LogInformation("Password setup email sent to {Email}", newUser.Email);
                }
                catch (Exception ex)
                {
                    logger.LogWarning("Attempt {Attempt}: Failed to send email to {Email}: {Message}", attempt, newUser.Email, ex.Message);
                    if (attempt == maxRetries)
                    {
                        logger.LogError("Giving up after {MaxAttempts} attempts to send email to {Email}", maxRetries, newUser.Email);
                    }
                }
            }

            return Result.Success(newUser.Id);
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync();
            logger.LogError(ex, "Failed to create employee user");
            return Error.Failure("User.CreationFailed", "An unexpected error occurred while creating the user.");
        }
    }

    public async Task<Result<IEnumerable<EmployeeDto>>> GetEmployeesByDepartment(Guid departmentId)
    {
        var employees = await context.Employees
            .AsNoTracking()
            .AsSplitQuery()
            .Include(e => e.Department)
            .Include(e => e.Designation)
            .Where(e => e.DepartmentId == departmentId || e.Department.ParentDepartmentId == departmentId)
            .ToListAsync();

        IEnumerable<EmployeeDto> employeeDtos = employees.Select(e => mapper.Map<EmployeeDto>(e,
            opts => { opts.Items[AppConstants.ModelType] = nameof(Employee); })).ToList();

        return Result.Success(employeeDtos);
    }


    public async Task<Result<IEnumerable<MinimalEmployeeInfoDto>>> GetAvailableEmployeesByDepartment(Guid shiftScheduleId, DateTime? date)
    {
        var shiftSchedule = await context.ShiftSchedules.FirstOrDefaultAsync(ss => ss.Id == shiftScheduleId);

        if (shiftSchedule == null)
        {
            return Error.NotFound("ShiftSchedule.NotFound", "ShiftSchedule not found");
        }

        var employees = context.Employees
            .Where(e => e.DepartmentId == shiftSchedule.DepartmentId && e.Status == EmployeeStatus.Active);

        // For one day, leave out people who are away or already on a shift. The full check happens when the roster is saved.
        if (date is { } value && value != default)
        {
            var day = ShiftRoster.Utc(value);
            var away = ShiftRoster.Away(context.LeaveRequests, day, day).Select(l => l.EmployeeId);
            var working = context.ShiftAssignments
                .Where(s => s.ScheduleDate >= day && s.ScheduleDate < day.AddDays(1)).Select(s => s.EmployeeId);
            employees = employees.Where(e => !away.Contains(e.Id) && !working.Contains(e.Id));
        }

        return Result.Success((await employees
            .ProjectTo<MinimalEmployeeInfoDto>(mapper.ConfigurationProvider)
            .ToListAsync()).AsEnumerable());
    }

    public async Task<Result<EmployeeDto>> GetEmployee(Guid id, Guid actorId)
    {
        var employee = await context.Employees.AsSplitQuery()
            .Include(e => e.Department)
            .Include(e => e.Designation)
            .FirstOrDefaultAsync(e => e.Id == id);

        if (employee is null) return Error.NotFound("Employee.NotFound", "Employee not found");

        var shown = employee.UserId == actorId ? PrivateDetails.All : EmployeePrivacy.Visible(await CurrentPermissionSet.Load(context, actorId));
        return mapper.Map<EmployeeDto>(employee, opts =>
        {
            opts.Items[AppConstants.ModelType] = nameof(Employee);
            opts.IncludePrivateDetails(shown);
        });
    }
    public async Task<Result<Paginateable<IEnumerable<EmployeeDto>>>> GetEmployees(int page, int pageSize,
        EmployeeStatus? activeStatus,
        string searchQuery = null,
        string designation = null,
        string department = null,
        bool? isNotUser = null,
        EmployeeSortBy? sortBy = EmployeeSortBy.CreatedAt,
        SortDirection sortDirection = SortDirection.None, EmployeeType? employeeType = null)
    {
        var query = context.Employees
            .AsSplitQuery()
            .Include(e => e.Department)
            .Include(e => e.Designation)
            .Include(e => e.ReportingManager)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            query = query.WhereSearch(searchQuery,
                q => q.FirstName,
                q => q.LastName,
                q => q.Email,
                q => q.FirstName + " " + q.LastName,
                q => q.StaffNumber,
                q => q.PhoneNumber);
        }

        if (!string.IsNullOrEmpty(designation))
        {
            query = query.WhereSearch(designation, q => q.Designation.Name);
        }

        if (!string.IsNullOrEmpty(department))
        {
            query = Guid.TryParse(department, out var departmentId)
                ? query.Where(person => person.DepartmentId == departmentId)
                : query.WhereSearch(department, q => q.Department.Name);
        }

        if (employeeType.HasValue) query = query.Where(e => e.Type == employeeType.Value);

        if (activeStatus.HasValue)
        {
            query = query.Where(e => e.Status == activeStatus);
        }

        if (isNotUser.HasValue && isNotUser.Value)
        {
            query = query.Where(e => !context.Users.Any(u => u.Email == e.Email));
        }

        if (sortBy.HasValue)
        {
            query = ApplySorting(query, sortBy.Value, sortDirection);
        }

        return await PaginationHelper.GetPaginatedResultAsync(query,
            page,
            pageSize,
            mapper.Map<EmployeeDto>
        );
    }

    private static IQueryable<Employee> ApplySorting(
        IQueryable<Employee> query,
        EmployeeSortBy sortBy,
        SortDirection direction)
    {
        return sortBy switch
        {
            EmployeeSortBy.FirstName =>
                direction == SortDirection.Ascending
                    ? query.OrderBy(e => e.FirstName)
                    : query.OrderByDescending(e => e.FirstName),

            EmployeeSortBy.LastName =>
                direction == SortDirection.Ascending
                    ? query.OrderBy(e => e.LastName)
                    : query.OrderByDescending(e => e.LastName),

            EmployeeSortBy.StaffId =>
                direction == SortDirection.Ascending
                    ? query.OrderBy(e => e.StaffNumber)
                    : query.OrderByDescending(e => e.StaffNumber),
           
            EmployeeSortBy.EmployeeType =>
                direction == SortDirection.Ascending
                    ? query.OrderBy(e => e.Type)
                    : query.OrderByDescending(e => e.Type),

            EmployeeSortBy.Department =>
                direction == SortDirection.Ascending
                    ? query.OrderBy(e => e.Department.Name)
                    : query.OrderByDescending(e => e.Department.Name),

            EmployeeSortBy.Designation =>
                direction == SortDirection.Ascending
                    ? query.OrderBy(e => e.Designation.Name)
                    : query.OrderByDescending(e => e.Designation.Name),

            _ =>
                direction == SortDirection.Ascending
                    ? query.OrderBy(e => e.CreatedAt)
                    : query.OrderByDescending(e => e.CreatedAt)
        };
    }
    
    public Task<Result> UpdateEmployee(Guid id, UpdateEmployeeRequest request, Guid actorId)
    {
        if (request.ActiveStatus is EmployeeActiveStatus.Suspension
            && (!request.SuspensionStartDate.HasValue || !request.SuspensionEndDate.HasValue))
            return Task.FromResult(Result.Failure(Error.Validation("Employee.Status", "Employee suspension requires start and end dates")));

        return SaveEmployeeUpdate(id, request.Email, actorId, request);
    }

    public async Task<Result> AssignEmployee(Guid id, AssignEmployeeDto employeeDto)
    {
        var employee = await context.Employees
            .FirstOrDefaultAsync(e => e.Id == id);

        if (employee == null)
        {
            return Error.NotFound("Employee.NotFound", "Employee not found");
        }

        var staffNumberExists = await context.Employees
            .AnyAsync(e => e.StaffNumber == employeeDto.StaffNumber && e.Id != employee.Id);
        if (staffNumberExists) return Error.Conflict("Employee.StaffNumber", "Staff number already assigned to employee");

        var designation = await context.Designations.FirstOrDefaultAsync(d => d.Id == employeeDto.DesignationId);

        if (designation == null)
        {
            return Error.NotFound("Designation.NotFound", "Designation not found");
        }

        var department = await context.Departments.FirstOrDefaultAsync(d => d.Id == employeeDto.DepartmentId);

        if (department == null)
        {
            return Error.NotFound("Department.NotFound", "Department not found");
        }

        if (employee.Type == EmployeeType.Permanent && !employeeDto.Level.HasValue)
        {
            return Error.Validation("Employee.Level", "Permanent employees must have a level assigned");
        }

        var reportingManagerId = employeeDto.ReportingManagerId == Guid.Empty
            ? null
            : employeeDto.ReportingManagerId;
        if (reportingManagerId.HasValue)
        {
            if (reportingManagerId == employee.UserId)
                return Error.Validation("Employee.ReportingManager", "An employee cannot be their own reporting manager.");
            if (!await context.Users.AnyAsync(user => user.Id == reportingManagerId.Value && !user.IsDisabled))
                return Error.Validation("Employee.ReportingManager", "Reporting manager must be an active user.");
        }

        if (employeeDto.WarehouseIds.Count != 0)
        {
            var distinctWarehouseIds = employeeDto.WarehouseIds
                .Distinct()
                .ToList();

            if (distinctWarehouseIds.Count != employeeDto.WarehouseIds.Count)
            {
                return Error.Validation(
                    "Warehouse.Duplicate",
                    "Duplicate warehouses selected");
            }
            
            var warehouses = await context.Warehouses
                .IgnoreQueryFilters()
                .Where(w => distinctWarehouseIds.Contains(w.Id) && !w.DeletedAt.HasValue)
                .ToListAsync();
            
            if (warehouses.Count != distinctWarehouseIds.Count)
            {
                return Error.NotFound(
                    "Warehouse.NotFound",
                    "One or more warehouses were not found");
            }
            
            if (warehouses.Any(w =>
                    (w.Type == WarehouseType.FinishedGoodsStorage && w.Division != department.Division) ||
                    (w.Type != WarehouseType.FinishedGoodsStorage && w.DepartmentId != employeeDto.DepartmentId)))
            {
                return Error.Validation(
                    "Warehouse.DepartmentMismatch",
                    "One or more warehouses do not belong to the selected department or division");
            }
            
            employee.Warehouses = warehouses;
        }

        mapper.Map(employeeDto, employee);
        employee.ReportingManagerId = reportingManagerId;
        employee.DepartmentId = employeeDto.DepartmentId;
        employee.DesignationId = employeeDto.DesignationId;
      
        employee.Status = EmployeeStatus.Active;
        EmploymentStatus.Rejoin(employee);

        await JobHistory.Record(context, employee, DateTime.UtcNow);
        await PayrollRepository.InheritPay(context, employee, employeeDto.StartDate);
        context.Employees.Update(employee);
        await context.SaveChangesAsync();
        // Gives a new person their days. Somebody who only moves keeps their balance and gets any days the new post adds.
        await new LeaveLedger(context).Give([employee], DateTime.UtcNow);

        var user = await userManager.FindByEmailAsync(employee.Email);
        if (user == null) return Result.Success();

        user.DepartmentId = employee.DepartmentId;
        user.Department = department;

        await userManager.UpdateAsync(user);
        await context.SaveChangesAsync();

        const string templatePath = "wwwroot/email/EmployeeAcceptance.html";
        Console.WriteLine(templatePath);
        if (!File.Exists(templatePath))
            throw new FileNotFoundException("Email template not found", templatePath);

        var emailTemplate = await File.ReadAllTextAsync(templatePath);

        var body = emailTemplate
            .Replace("{Name}", $"{employee.FirstName} {employee.LastName}")
            .Replace("{Email}", employee.Email)
            .Replace("{DesignationName}", designation.Name)
            .Replace("{DepartmentName}", department.Name);

        const int maxRetries = 3;
        var attempts = 0;
        var sent = false;

        while (attempts < maxRetries && !sent)
        {
            try
            {
                emailService.SendMail(employee.FirstName, employee.Email, "Welcome to the Company", body, []);
                logger.LogInformation("Email sent to {EmployeeEmail}", employee.Email);
                sent = true;
            }
            catch (Exception ex)
            {
                attempts++;
                logger.LogWarning("Failed attempt {Attempts} for {EmployeeEmail}: {ExMessage}",
                    attempts, employee.Email, ex.Message);

                if (attempts == maxRetries)
                    logger.LogError("Giving up on {EmployeeEmail} after {MaxRetries} attempts.",
                        employee.Email, maxRetries);
            }
        }

        return Result.Success();
    }

    public async Task<Result> ChangeEmployeeType(Guid id, EmployeeType employeeType)
    {
        var employee = await context.Employees.FirstOrDefaultAsync(e => e.Id == id);
        if (employee == null) return Error.NotFound("Employee.NotFound", "Employee not found");

        employee.Type = employeeType;
        await JobHistory.Record(context, employee, DateTime.UtcNow);
        context.Employees.Update(employee);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public Task<Result> UpdateEmployeeEmail(Guid id, string newEmail, Guid actorId) =>
        SaveEmployeeUpdate(id, newEmail, actorId, profile: null);

    public Task<Result> UpdateEmployeeBankDetails(Guid id, UpdateEmployeeBankDetailsRequest request, Guid actorId) =>
        SavePrivateDetails(id, actorId, PermissionKeys.CanEditEmployeeBankDetails,
            employee => employee.BankAccountNumber = Clean(request.BankAccountNumber));

    public Task<Result> UpdateEmployeeIdentityNumbers(Guid id, UpdateEmployeeIdentityNumbersRequest request, Guid actorId) =>
        SavePrivateDetails(id, actorId, PermissionKeys.CanEditEmployeeIdentityNumbers,
            employee => (employee.SsnitNumber, employee.GhanaCardNumber) = (Clean(request.SsnitNumber), Clean(request.GhanaCardNumber)));

    private static string Clean(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>Changes one group of private details and nothing else, so it needs no right to edit the rest of the record.</summary>
    private async Task<Result> SavePrivateDetails(Guid id, Guid actorId, string permission, Action<Employee> change)
    {
        await using var transaction = context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(permission))
            return Error.Forbidden("Employee.Permission", "You do not have permission to make this employee update.");
        var employee = await context.Employees.FirstOrDefaultAsync(row => row.Id == id);
        if (employee is null) return Error.NotFound("Employee.NotFound", "Employee not found");
        change(employee);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    private async Task<Result> SaveEmployeeUpdate(Guid id, string requestedEmail, Guid actorId, UpdateEmployeeRequest profile)
    {
        try
        {
            await using var transaction = context.Database.IsRelational()
                ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable)
                : null;

            var employee = await context.Employees.AsSplitQuery().FirstOrDefaultAsync(row => row.Id == id);
            if (employee is null)
                return Error.NotFound("Employee.NotFound", "Employee not found");

            var grants = await CurrentPermissionSet.Load(context, actorId);
            var permission = profile is null ? PermissionKeys.CanUpdateEmployeeEmail : PermissionKeys.CanUpdateEmployeeInfo;
            if (!grants.Contains(permission))
                return Error.Forbidden("Employee.Permission", "You do not have permission to make this employee update.");

            var savedEmail = employee.Email;
            var newEmail = string.IsNullOrWhiteSpace(requestedEmail) ? null : requestedEmail.Trim();
            var changeEmail = profile is null || !string.Equals(savedEmail?.Trim(), newEmail, StringComparison.Ordinal);
            var user = employee.UserId is Guid userId
                ? await context.Users.FirstOrDefaultAsync(row => row.Id == userId)
                : null;

            if (changeEmail)
            {
                if (employee.UserId.HasValue && !grants.Contains(PermissionKeys.CanUpdateEmployeeEmail))
                    return Error.Forbidden("Employee.EmailPermission", "Updating a linked account email requires the employee email permission.");
                if (employee.UserId.HasValue && user is null)
                    return Error.Conflict("Employee.AccountUnavailable", "The linked user account is unavailable.");
                if (newEmail is null ? profile is null || user is not null
                    : newEmail.Length > 100 || !new EmailAddressAttribute().IsValid(newEmail))
                    return Error.Validation("Employee.Email", "Enter a valid email address of at most 100 characters.");

                if (user is not null && await context.Employees.AnyAsync(row => row.Id != id && row.UserId == user.Id))
                    return Error.Conflict("Employee.AccountShared", "More than one employee is linked to this account. Resolve the account links before changing its email.");

                if (newEmail is not null)
                {
                    var address = newEmail.ToLowerInvariant();
                    var normalized = userManager.NormalizeEmail(newEmail);
                    if (await context.Employees.AnyAsync(row => row.Id != id && row.Email != null && row.Email.Trim().ToLower() == address)
                        || await context.Users.AnyAsync(row => row.Id != employee.UserId
                            && (row.NormalizedEmail == normalized || (row.Email != null && row.Email.Trim().ToLower() == address))))
                        return Error.Validation("Employee.Email", "Email already exists.");
                }
            }

            if (profile is not null)
            {
                if (profile.Status == EmployeeStatus.Inactive && EndingOwnEmployment(employee, actorId) is { } self) return self;
                EmployeePrivacy.KeepStored(profile, employee, mapper, EmployeePrivacy.Editable(grants));
                mapper.Map(profile, employee);
                if (EmploymentStatus.Apply(employee, profile, DateTime.UtcNow) is { } invalid) return invalid;
            }
            employee.Email = changeEmail ? newEmail : savedEmail;

            if (user is not null)
            {
                var accountEmailChanged = changeEmail && user.Email != newEmail;
                if (accountEmailChanged)
                {
                    if (string.IsNullOrWhiteSpace(user.UserName)
                        || string.Equals(user.UserName, user.Email, StringComparison.OrdinalIgnoreCase))
                        user.UserName = newEmail;

                    user.Email = newEmail;
                    user.EmailConfirmed = false;
                }

                if (profile is not null)
                {
                    user.FirstName = employee.FirstName;
                    user.LastName = employee.LastName;
                    user.DateOfBirth = employee.DateOfBirth;
                    user.DepartmentId = employee.DepartmentId;
                }

                if (accountEmailChanged || profile is not null)
                {
                    var updated = accountEmailChanged
                        ? await userManager.UpdateSecurityStampAsync(user)
                        : await userManager.UpdateAsync(user);
                    if (!updated.Succeeded)
                    {
                        context.ChangeTracker.Clear();
                        return Error.Validation("User.Update", string.Join("; ", updated.Errors.Select(error => error.Description)));
                    }
                }
            }

            if (profile is not null && employee.Status == EmployeeStatus.Inactive) await SignInClosure.Close(context, employee);
            if (profile is not null) await JobHistory.Record(context, employee, DateTime.UtcNow);
            await context.SaveChangesAsync();
            if (transaction is not null) await transaction.CommitAsync();
            return Result.Success();
        }
        catch (Exception error) when ((error is DbUpdateException ? error.InnerException : error) is Npgsql.PostgresException
            { SqlState: Npgsql.PostgresErrorCodes.SerializationFailure or Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            context.ChangeTracker.Clear();
            return Error.Conflict("Employee.UpdateConflict", "The employee or user account changed during this update. Reload the employee and try again.");
        }
    }

    public async Task<Result> ImportEmployeesFromExcel(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return UploadErrors.EmptyFile;

        var employees = new List<Employee>();

        using var stream = new MemoryStream();
        await file.CopyToAsync(stream);
        stream.Position = 0;

        ExcelPackage.License.SetNonCommercialPersonal("Oryx");
        using var package = new ExcelPackage(stream);
        var worksheet = package.Workbook.Worksheets.FirstOrDefault();
        if (worksheet == null)
            return UploadErrors.WorksheetNotFound;

        var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var col = 1; col <= worksheet.Dimension.End.Column; col++)
        {
            var header = worksheet.Cells[1, col].Text.Trim();
            if (!string.IsNullOrEmpty(header))
                headers[header] = col;
        }

        var requiredHeaders = new[]
        {
            "First Name", "Last Name", "Department Code", "Department", "Employee Type", "Email"
        };

        foreach (var header in requiredHeaders)
        {
            if (!headers.ContainsKey(header))
                return UploadErrors.MissingRequiredHeader(header);
        }

        var departments = await context.Departments
            .AsNoTracking()
            .IgnoreAutoIncludes()
            .ToListAsync();

        var departmentLookup = departments
            .SelectMany(d => new[]
            {
                new { Key = d.Code?.Trim().ToLower(), Value = d },
                new { Key = d.Name?.Trim().ToLower(), Value = d }
            })
            .Where(x => !string.IsNullOrEmpty(x.Key))
            .GroupBy(x => x.Key)
            .ToDictionary(g => g.Key, g => g.First().Value);

        for (var row = 2; row <= worksheet.Dimension.End.Row; row++)
        {
            string GetCell(string header) => worksheet.Cells[row, headers[header]].Text.Trim();

            var isRowEmpty = requiredHeaders.All(header => string.IsNullOrWhiteSpace(GetCell(header)));
            if (isRowEmpty)
                continue;

            var departmentCode = GetCell("Department Code")?.ToLower();
            var departmentName = GetCell("Department")?.ToLower();

            Department department = null;
            if (!string.IsNullOrEmpty(departmentCode) && departmentLookup.TryGetValue(departmentCode, out var depByCode))
                department = depByCode;
            else if (!string.IsNullOrEmpty(departmentName) && departmentLookup.TryGetValue(departmentName, out var depByName))
                department = depByName;

            EmployeeType employeeType = EmployeeType.Casual;
            var employeeTypeText = GetCell("Employee Type");
            if (!string.IsNullOrEmpty(employeeTypeText) &&
                Enum.TryParse<EmployeeType>(employeeTypeText, true, out var parsedType))
            {
                employeeType = parsedType;
            }

            var employee = new Employee
            {
                FirstName = GetCell("First Name"),
                LastName = GetCell("Last Name"),
                Email = GetCell("Email"),
                DepartmentId = department?.Id,
                Type = employeeType,
                Status = EmployeeStatus.New,
            };

            employees.Add(employee);
        }

        await context.Employees.AddRangeAsync(employees);
        await context.SaveChangesAsync();

        return Result.Success();
    }

}
