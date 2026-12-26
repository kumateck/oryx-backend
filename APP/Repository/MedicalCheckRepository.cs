using APP.IRepository;
using APP.Services.Authorization;
using APP.Services.Employees;
using APP.Services.MedicalChecks;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.MedicalChecks;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>
/// Staff medical checks. They hold whether somebody can do their work and nothing about what the doctor found, and only the
/// keys of this page open them.
/// </summary>
public class MedicalCheckRepository(ApplicationDbContext context) : IMedicalCheckRepository
{
    private const int LongestRepeat = 120;

    public async Task<Result<Paginateable<IEnumerable<MedicalDueDto>>>> GetDue(MedicalDueState? state, string searchQuery, int page, int pageSize, Guid actorId)
    {
        var text = searchQuery?.Trim();
        var due = (await MedicalWatch.For(context, DateTime.UtcNow)).Where(item => state is null || item.State == state).Select(item => new MedicalDueDto
        {
            EmployeeId = item.Person.Id, EmployeeName = $"{item.Person.FirstName} {item.Person.LastName}".Trim(), StaffNumber = item.Person.StaffNumber, Department = item.Person.Department?.Name,
            MedicalCheckTypeId = item.Type.Id, CheckName = item.Type.Name, State = item.State, DueOn = item.Last?.NextDueOn, LastCheckedOn = item.Last?.CheckedOn, LastResult = item.Last?.Result,
            IsMine = item.Person.UserId == actorId,
        }).Where(item => string.IsNullOrEmpty(text) || new[] { item.EmployeeName, item.StaffNumber, item.Department, item.CheckName }.Any(value => value?.Contains(text, StringComparison.OrdinalIgnoreCase) == true))
            // Overdue first, then those due soon by date, then people never checked.
            .OrderBy(item => item.DueOn is null).ThenBy(item => item.DueOn).ThenBy(item => item.EmployeeName).ThenBy(item => item.CheckName).ToList();
        (page, pageSize) = (Math.Max(page, 1), Math.Clamp(pageSize, 1, 100));
        return new Paginateable<IEnumerable<MedicalDueDto>>
        {
            Data = due.Skip((page - 1) * pageSize).Take(pageSize), PageIndex = page, PageCount = (int)Math.Ceiling(due.Count / (double)pageSize), TotalRecordCount = due.Count,
        };
    }

    public async Task<Result<Paginateable<IEnumerable<MedicalCheckDto>>>> GetChecks(string searchQuery, Guid? employeeId, MedicalResult? result, int page, int pageSize, Guid actorId)
    {
        var query = context.MedicalChecks.AsNoTracking().Where(item => (employeeId == null || item.EmployeeId == employeeId) && (result == null || item.Result == result));
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var text = searchQuery.Trim().ToLower();
            query = query.Where(item => (item.Employee.FirstName + " " + item.Employee.LastName).ToLower().Contains(text) || item.Employee.StaffNumber.ToLower().Contains(text)
                || item.MedicalCheckType.Name.ToLower().Contains(text));
        }
        return await PaginationHelper.GetPaginatedResultAsync(query.OrderByDescending(item => item.CheckedOn).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new MedicalCheckDto
        {
            Id = item.Id, EmployeeId = item.EmployeeId, EmployeeName = item.Employee.FirstName + " " + item.Employee.LastName, StaffNumber = item.Employee.StaffNumber,
            Department = item.Employee.Department == null ? null : item.Employee.Department.Name, MedicalCheckTypeId = item.MedicalCheckTypeId, CheckName = item.MedicalCheckType.Name,
            CheckedOn = item.CheckedOn, Result = item.Result, Limits = item.Limits, Provider = item.Provider, Note = item.Note, NextDueOn = item.NextDueOn,
            RecordedBy = item.CreatedBy == null ? null : item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, IsMine = item.Employee.UserId == actorId,
        }), Math.Max(page, 1), Math.Clamp(pageSize, 1, 100), item => item);
    }

    public async Task<Result<MedicalCheckOptionsDto>> GetOptions(Guid actorId) => new MedicalCheckOptionsDto
    {
        People = await PersonChoices.Others(context, actorId), Types = (await Types()).Where(item => item.IsActive).ToList(),
    };

    public async Task<Result<Guid>> Record(CreateMedicalCheckRequest request, Guid actorId)
    {
        var person = await context.Employees.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.EmployeeId);
        if (person is null) return Error.NotFound("Employee.NotFound", "Employee not found.");
        var type = await context.MedicalCheckTypes.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.MedicalCheckTypeId && item.IsActive);
        if (type is null) return Error.Validation("MedicalCheck.Type", "Choose a medical check from the list.");
        if (Problem(request) is { } problem) return problem;
        if (await MayDo(PermissionKeys.CanRecordMedicalCheck, person, actorId) is { } refused) return refused;
        var check = new MedicalCheck { Id = Guid.NewGuid(), EmployeeId = person.Id, MedicalCheckTypeId = type.Id, CreatedById = actorId };
        Fill(check, request, type);
        context.MedicalChecks.Add(check);
        await context.SaveChangesAsync();
        return check.Id;
    }

    public async Task<Result> Update(Guid id, SaveMedicalCheckRequest request, Guid actorId)
    {
        if (await Find(id) is not { } check) return NotFound;
        if (Problem(request) is { } problem) return problem;
        if (await MayDo(PermissionKeys.CanEditMedicalCheck, check.Employee, actorId) is { } refused) return refused;
        Fill(check, request, check.MedicalCheckType);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> Delete(Guid id, Guid actorId)
    {
        if (await Find(id) is not { } check) return NotFound;
        if (await MayDo(PermissionKeys.CanDeleteMedicalCheck, check.Employee, actorId) is { } refused) return refused;
        (check.DeletedAt, check.LastDeletedById) = (DateTime.UtcNow, actorId);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<MedicalCheckTypesDto>> GetTypes() => new MedicalCheckTypesDto
    {
        Types = await Types(),
        Departments = await context.Departments.AsNoTracking().OrderBy(item => item.Name).Select(item => new MedicalChoiceDto { Id = item.Id, Name = item.Name }).ToListAsync(),
    };

    public async Task<Result<Guid>> CreateType(SaveMedicalCheckTypeRequest request, Guid actorId)
    {
        if (await Problem(request, null) is { } problem) return problem;
        if (await Lacks(PermissionKeys.CanCreateMedicalCheckType, actorId)) return Refused;
        var type = new MedicalCheckType { Id = Guid.NewGuid(), CreatedById = actorId };
        Fill(type, request);
        context.MedicalCheckTypes.Add(type);
        return await SaveType() is { } error ? error : type.Id;
    }

    /// <summary>Changes who needs it and how often. Dates already set for people stay as they are.</summary>
    public async Task<Result> UpdateType(Guid id, SaveMedicalCheckTypeRequest request, Guid actorId)
    {
        var type = await context.MedicalCheckTypes.Include(item => item.Departments).FirstOrDefaultAsync(item => item.Id == id);
        if (type is null) return NoType;
        if (await Problem(request, id) is { } problem) return problem;
        if (await Lacks(PermissionKeys.CanEditMedicalCheckType, actorId)) return Refused;
        Fill(type, request);
        return await SaveType() is { } error ? error : Result.Success();
    }

    public async Task<Result> DeleteType(Guid id, Guid actorId)
    {
        var type = await context.MedicalCheckTypes.FirstOrDefaultAsync(item => item.Id == id);
        if (type is null) return NoType;
        if (await Lacks(PermissionKeys.CanDeleteMedicalCheckType, actorId)) return Refused;
        if (await context.MedicalChecks.IgnoreQueryFilters().AnyAsync(item => item.MedicalCheckTypeId == id && item.DeletedAt == null))
            return Error.Conflict("MedicalCheckType.Used", "Checks of this kind are recorded. Switch it off instead.");
        (type.DeletedAt, type.LastDeletedById) = (DateTime.UtcNow, actorId);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private Task<MedicalCheck> Find(Guid id) =>
        context.MedicalChecks.Include(item => item.Employee).Include(item => item.MedicalCheckType).FirstOrDefaultAsync(item => item.Id == id);

    private Task<List<MedicalCheckTypeDto>> Types() => context.MedicalCheckTypes.AsNoTracking().OrderByDescending(item => item.IsActive).ThenBy(item => item.Name).Select(item => new MedicalCheckTypeDto
    {
        Id = item.Id, Name = item.Name, Description = item.Description, RepeatMonths = item.RepeatMonths, ReminderDays = item.ReminderDays, ForEveryone = item.ForEveryone, IsActive = item.IsActive,
        Departments = item.Departments.OrderBy(link => link.Department.Name).Select(link => new MedicalChoiceDto { Id = link.DepartmentId, Name = link.Department.Name }).ToList(),
        IsUsed = context.MedicalChecks.IgnoreQueryFilters().Any(check => check.MedicalCheckTypeId == item.Id && check.DeletedAt == null),
    }).ToListAsync();

    private async Task<Error> MayDo(string key, Employee person, Guid actorId) => await Lacks(key, actorId) ? Refused
        : person.UserId == actorId ? Error.Forbidden("MedicalCheck.Own", "Somebody else must record your own medical checks.") : null;

    private async Task<bool> Lacks(string key, Guid actorId) => !(await CurrentPermissionSet.Load(context, actorId)).Contains(key);

    private static Error Problem(SaveMedicalCheckRequest request)
    {
        if (!Enum.IsDefined(request.Result)) return Error.Validation("MedicalCheck.Result", "Choose the result.");
        if (request.CheckedOn.Date > DateTime.UtcNow.Date || request.CheckedOn.Year < 1950) return Error.Validation("MedicalCheck.CheckedOn", "The day of the check cannot be in the future.");
        if (request.NextDueOn is { } next && next.Date <= request.CheckedOn.Date) return Error.Validation("MedicalCheck.NextDueOn", "The next check is after this one.");
        var limits = Clean(request.Limits);
        if (request.Result == MedicalResult.FitWithLimits && limits is null) return Error.Validation("MedicalCheck.Limits", "Say what work they must not do.");
        if (limits?.Length > MedicalCheck.LongestLimits) return Error.Validation("MedicalCheck.Limits", $"Keep the limits under {MedicalCheck.LongestLimits + 1} characters.");
        if (Clean(request.Provider)?.Length > 200) return Error.Validation("MedicalCheck.Provider", "Keep the clinic under 201 characters.");
        return Clean(request.Note)?.Length > MedicalCheck.LongestNote ? Error.Validation("MedicalCheck.Note", $"Keep the note under {MedicalCheck.LongestNote + 1} characters.") : null;
    }

    private static void Fill(MedicalCheck check, SaveMedicalCheckRequest request, MedicalCheckType type)
    {
        (check.CheckedOn, check.Result) = (Day(request.CheckedOn), request.Result);
        // Somebody who is fit has no limits, so an old one is never left behind.
        check.Limits = request.Result == MedicalResult.Fit ? null : Clean(request.Limits);
        (check.Provider, check.Note) = (Clean(request.Provider), Clean(request.Note));
        check.NextDueOn = request.NextDueOn is { } next ? Day(next) : type.RepeatMonths is { } months ? check.CheckedOn.AddMonths(months) : null;
    }

    private async Task<Error> Problem(SaveMedicalCheckTypeRequest request, Guid? id)
    {
        var name = Clean(request.Name);
        if (name is null || name.Length > 100) return Error.Validation("MedicalCheckType.Name", "Name the check in up to 100 characters.");
        if (Clean(request.Description)?.Length > 500) return Error.Validation("MedicalCheckType.Description", "Keep the description under 501 characters.");
        if (request.RepeatMonths is < 1 or > LongestRepeat) return Error.Validation("MedicalCheckType.Repeat", $"Enter 1 to {LongestRepeat} months, or nothing when it is done once.");
        if (request.ReminderDays is < 0 or > 365) return Error.Validation("MedicalCheckType.Reminder", "Enter 0 to 365 days.");
        var departments = (request.DepartmentIds ?? []).Distinct().ToList();
        if (!request.ForEveryone && departments.Count == 0) return Error.Validation("MedicalCheckType.Departments", "Choose the departments that need it.");
        if (await context.Departments.CountAsync(item => departments.Contains(item.Id)) != departments.Count) return Error.Validation("MedicalCheckType.Departments", "One or more departments were not found.");
        return await context.MedicalCheckTypes.AnyAsync(item => item.Id != id && item.Name.ToLower() == name.ToLower()) ? SameName : null;
    }

    private static void Fill(MedicalCheckType type, SaveMedicalCheckTypeRequest request)
    {
        (type.Name, type.Description, type.RepeatMonths, type.ReminderDays) = (Clean(request.Name), Clean(request.Description), request.RepeatMonths, request.ReminderDays);
        (type.ForEveryone, type.IsActive) = (request.ForEveryone, request.IsActive);
        var wanted = request.ForEveryone ? [] : request.DepartmentIds.Distinct().ToList();
        type.Departments.RemoveAll(item => !wanted.Contains(item.DepartmentId));
        type.Departments.AddRange(wanted.Where(id => type.Departments.All(item => item.DepartmentId != id)).Select(id => new MedicalCheckTypeDepartment { MedicalCheckTypeId = type.Id, DepartmentId = id }));
    }

    private async Task<Error> SaveType()
    {
        try { await context.SaveChangesAsync(); return null; }
        catch (DbUpdateException error) when (error.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation }) { return SameName; }
    }

    private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    private static DateTime Day(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);

    private static readonly Error NotFound = Error.NotFound("MedicalCheck.NotFound", "Medical check not found.");
    private static readonly Error NoType = Error.NotFound("MedicalCheckType.NotFound", "This kind of medical check was not found.");
    private static readonly Error SameName = Error.Conflict("MedicalCheckType.Name", "There is already a medical check with this name.");
    private static readonly Error Refused = Error.Forbidden("MedicalCheck.Permission", "You do not have permission to do this.");
}
