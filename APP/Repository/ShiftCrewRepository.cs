using APP.IRepository;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.ShiftCrews;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class ShiftCrewRepository(ApplicationDbContext context) : IShiftCrewRepository
{
    private static readonly Error NotFound = Error.NotFound("ShiftCrew.NotFound", "Shift crew not found.");

    public async Task<Result<Guid>> CreateShiftCrew(CreateShiftCrewRequest request)
    {
        if (await Problem(request, null) is { } problem) return problem;
        var crew = new ShiftCrew { Id = Guid.NewGuid(), Name = request.Name.Trim(), DepartmentId = request.DepartmentId };
        context.ShiftCrews.Add(crew);
        context.ShiftCrewMembers.AddRange(request.EmployeeIds.Distinct().Select(id => Member(crew.Id, id)));
        return await Save() is { } conflict ? conflict : crew.Id;
    }

    public async Task<Result<List<ShiftCrewDto>>> GetShiftCrews(Guid? departmentId) =>
        await context.ShiftCrews.AsNoTracking()
            .Where(crew => departmentId == null || crew.DepartmentId == departmentId)
            .OrderBy(crew => crew.Department.Name).ThenBy(crew => crew.Name)
            .Select(crew => new ShiftCrewDto
            {
                Id = crew.Id,
                Name = crew.Name,
                DepartmentId = crew.DepartmentId,
                DepartmentName = crew.Department.Name,
                Members = crew.Members.OrderBy(member => member.Employee.FirstName).ThenBy(member => member.Employee.LastName)
                    .Select(member => new ShiftCrewMemberDto
                    {
                        EmployeeId = member.EmployeeId,
                        Name = member.Employee.FirstName + " " + member.Employee.LastName,
                        StaffNumber = member.Employee.StaffNumber,
                        CanBeRostered = member.Employee.Status == EmployeeStatus.Active && member.Employee.DepartmentId == crew.DepartmentId,
                    }).ToList(),
            }).ToListAsync();

    public async Task<Result<List<ShiftCrewCandidateDto>>> GetCandidates(Guid departmentId) =>
        await (from employee in context.Employees.AsNoTracking().IgnoreAutoIncludes()
               where employee.DepartmentId == departmentId && employee.Status == EmployeeStatus.Active
               join member in context.ShiftCrewMembers on employee.Id equals member.EmployeeId into memberships
               from membership in memberships.DefaultIfEmpty()
               join team in context.ShiftCrews on (membership == null ? null : (Guid?)membership.ShiftCrewId) equals team.Id into teams
               from crew in teams.DefaultIfEmpty()
               orderby employee.FirstName, employee.LastName
               select new ShiftCrewCandidateDto
               {
                   EmployeeId = employee.Id,
                   Name = employee.FirstName + " " + employee.LastName,
                   StaffNumber = employee.StaffNumber,
                   ShiftCrewId = membership == null ? null : membership.ShiftCrewId,
                   ShiftCrewName = crew == null ? null : crew.Name,
               }).ToListAsync();

    public async Task<Result> UpdateShiftCrew(Guid id, CreateShiftCrewRequest request)
    {
        var crew = await context.ShiftCrews.FirstOrDefaultAsync(item => item.Id == id);
        if (crew is null) return NotFound;
        if (await Problem(request, id) is { } problem) return problem;

        crew.Name = request.Name.Trim();
        crew.DepartmentId = request.DepartmentId;
        var members = await Members(id);
        var wanted = request.EmployeeIds.ToHashSet();
        context.ShiftCrewMembers.RemoveRange(members.Where(member => !wanted.Contains(member.EmployeeId)));
        context.ShiftCrewMembers.AddRange(wanted.Except(members.Select(member => member.EmployeeId)).Select(employee => Member(id, employee)));
        return await Save() is { } conflict ? conflict : Result.Success();
    }

    public async Task<Result> DeleteShiftCrew(Guid id, Guid userId)
    {
        var crew = await context.ShiftCrews.FirstOrDefaultAsync(item => item.Id == id);
        if (crew is null) return NotFound;
        crew.DeletedAt = DateTime.UtcNow;
        crew.LastDeletedById = userId;
        // The people are free to join another crew. Their rostered shifts stay.
        context.ShiftCrewMembers.RemoveRange(await Members(id));
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private async Task<Error> Problem(CreateShiftCrewRequest request, Guid? id)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return Error.Validation("ShiftCrew.Name", "Enter a name for the crew.");
        if (!await context.Departments.AnyAsync(department => department.Id == request.DepartmentId))
            return Error.Validation("Department.NotFound", "Department not found.");
        if (await context.ShiftCrews.AnyAsync(crew => crew.Name == name && crew.DepartmentId == request.DepartmentId && crew.Id != id))
            return Error.Conflict("ShiftCrew.Exists", "The department already has a crew with this name.");

        request.EmployeeIds ??= [];
        var wanted = request.EmployeeIds.Distinct().ToList();
        var people = await context.Employees.AsNoTracking().IgnoreAutoIncludes().Where(employee => wanted.Contains(employee.Id))
            .Select(employee => new { employee.Id, Name = employee.FirstName + " " + employee.LastName, employee.Status, employee.DepartmentId }).ToListAsync();
        if (people.Count != wanted.Count) return Error.Validation("ShiftCrew.Employee", "One or more of the people no longer exist.");
        var outside = people.Where(person => person.Status != EmployeeStatus.Active || person.DepartmentId != request.DepartmentId).Select(person => person.Name).ToList();
        if (outside.Count > 0)
            return Error.Validation("ShiftCrew.Employee", $"Not active in this department: {string.Join(", ", outside)}. Take them out of the crew.");

        var taken = await context.ShiftCrewMembers.AsNoTracking().Where(member => wanted.Contains(member.EmployeeId) && member.ShiftCrewId != id)
            .Select(member => member.Employee.FirstName + " " + member.Employee.LastName + " (" + member.ShiftCrew.Name + ")").ToListAsync();
        return taken.Count == 0 ? null
            : Error.Conflict("ShiftCrew.AlreadyInCrew", $"Already in another crew: {string.Join(", ", taken)}. Take them out of it first.");
    }

    private static ShiftCrewMember Member(Guid crew, Guid employee) => new() { Id = Guid.NewGuid(), ShiftCrewId = crew, EmployeeId = employee };

    /// <summary>Includes people whose record was deleted, which the normal filter hides.</summary>
    private Task<List<ShiftCrewMember>> Members(Guid crew) =>
        context.ShiftCrewMembers.IgnoreQueryFilters().Where(member => member.ShiftCrewId == crew).ToListAsync();

    private async Task<Error> Save()
    {
        try
        {
            await context.SaveChangesAsync();
            return null;
        }
        catch (DbUpdateException error) when (error.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            return Error.Conflict("ShiftCrew.AlreadyInCrew", "Someone was added to another crew at the same time. Reload the crews and try again.");
        }
    }
}
