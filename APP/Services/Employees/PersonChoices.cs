using DOMAIN.Entities.Employees;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Employees;

public static class PersonChoices
{
    /// <summary>Everyone who works here now except the signed-in person, who may not act on their own record.</summary>
    public static Task<List<PersonChoiceDto>> Others(ApplicationDbContext context, Guid? me) =>
        context.Employees.AsNoTracking().Where(item => item.Status == EmployeeStatus.Active && (item.UserId == null || item.UserId != me))
            .OrderBy(item => item.FirstName).ThenBy(item => item.LastName).Select(item => new PersonChoiceDto
            {
                Id = item.Id, Name = item.FirstName + " " + item.LastName, StaffNumber = item.StaffNumber, Department = item.Department.Name,
            }).ToListAsync();
}
