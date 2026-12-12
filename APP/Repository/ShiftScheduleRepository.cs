using APP.Extensions;
using APP.IRepository;
using APP.Services.Background;
using APP.Services.Shifts;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.ShiftTypes;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Repository;

public partial class ShiftScheduleRepository(
    ApplicationDbContext context,
    IMapper mapper,
    IBackgroundWorkerService backgroundWorkerService,
    ICurrentUserService currentUser
) : IShiftScheduleRepository
{
    public async Task<Result<Guid>> CreateShiftSchedule(CreateShiftScheduleRequest request)
    {
        var shiftSchedule = await context.ShiftSchedules.FirstOrDefaultAsync(s =>
            s.ScheduleName == request.ScheduleName
            && s.DepartmentId == request.DepartmentId
            && s.StartDate == request.StartDate
        );
        if (shiftSchedule is not null)
        {
            return Error.Validation("ShiftSchedule.Exists", "Shift schedule already exists.");
        }

        if (request.StartDate.Date <= DateTime.UtcNow.Date)
        {
            return StartTooEarly;
        }

        var shiftTypes = await context
            .ShiftTypes.Where(shift => request.ShiftTypeIds.Contains(shift.Id))
            .ToListAsync();

        if (shiftTypes.Count != request.ShiftTypeIds.Count)
        {
            return Error.Validation(
                "ShiftSchedule.InvalidShiftTypes",
                "One or more shift type IDs are invalid."
            );
        }

        var department = await context.Departments.FirstOrDefaultAsync(d =>
            d.Id == request.DepartmentId
        );
        if (department is null)
        {
            return Error.Validation("Department.NotFound", "Department not found.");
        }
        if ((await Planner()).Outside(department.Id) is { } outside) return outside;

        var shiftScheduleEntity = mapper.Map<ShiftSchedule>(request);

        shiftScheduleEntity.ShiftTypes = shiftTypes;
        shiftScheduleEntity.ScheduleStatus = ScheduleStatus.New;

        shiftScheduleEntity.EndDate = ComputeEndDate(
            request.StartDate,
            shiftScheduleEntity.Frequency
        );

        await context.ShiftSchedules.AddAsync(shiftScheduleEntity);
        await context.SaveChangesAsync();

        return shiftScheduleEntity.Id;
    }

    private static readonly Error StartTooEarly = Error.Validation(
        "ShiftSchedule.StartTooEarly", "The schedule must start tomorrow or later.");

    private static DateTime ComputeEndDate(DateTime startDate, ScheduleFrequency frequency)
    {
        return frequency switch
        {
            ScheduleFrequency.Week => startDate.AddDays(6),
            ScheduleFrequency.Biweek => startDate.AddDays(13),
            ScheduleFrequency.Month => startDate.AddMonths(1).AddDays(-1),
            ScheduleFrequency.Quarter => startDate.AddMonths(3).AddDays(-1),
            ScheduleFrequency.Half => startDate.AddMonths(6).AddDays(-1),
            ScheduleFrequency.Year => startDate.AddYears(1).AddDays(-1),
            _ => startDate,
        };
    }

    public async Task<Result<Paginateable<IEnumerable<ShiftScheduleDto>>>> GetShiftSchedules(
        int page,
        int pageSize,
        string searchQuery,
        ScheduleStatus? status = null,
        ScheduleFrequency? frequency = null
    )
    {
        var query = context
            .ShiftSchedules.Include(schedule => schedule.Department)
            .Include(schedule => schedule.ShiftTypes)
            .AsQueryable();

        var planner = await Planner();
        if (!planner.AllDepartments) query = query.Where(s => planner.Departments.Contains(s.DepartmentId));

        if (status.HasValue)
        {
            query = query.Where(s => s.ScheduleStatus == status.Value);
        }

        if (frequency.HasValue)
        {
            query = query.Where(s => s.Frequency == frequency.Value);
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            query = query.WhereSearch(searchQuery, q => q.Department.Name);
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            if (Enum.TryParse<ScheduleFrequency>(searchQuery, true, out var parsedFrequency))
            {
                query = query.Where(q => q.Frequency == parsedFrequency);
            }
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            if (Enum.TryParse<ScheduleStatus>(searchQuery, true, out var parsedStatus))
            {
                query = query.Where(q => q.ScheduleStatus == parsedStatus);
            }
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<ShiftScheduleDto>
        );
    }

    public async Task<Result<ShiftScheduleDto>> GetShiftSchedule(Guid id)
    {
        var shiftSchedule = await context
            .ShiftSchedules.AsSplitQuery()
            .Include(schedule => schedule.Department)
            .Include(schedule => schedule.ShiftTypes)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (shiftSchedule is null) return ScheduleNotFound;
        if ((await Planner()).Outside(shiftSchedule.DepartmentId) is { } outside) return outside;
        return mapper.Map<ShiftScheduleDto>(shiftSchedule);
    }

    public async Task<Result<List<ShiftScheduleDto>>> GetShiftScheduleByDepartment(
        Guid departmentId
    )
    {
        if ((await Planner()).Outside(departmentId) is { } outside) return outside;
        var shiftSchedule = await context
            .ShiftSchedules.AsSplitQuery()
            .Include(schedule => schedule.Department)
            .Include(schedule => schedule.ShiftTypes)
            .Where(s => s.DepartmentId == departmentId)
            .ToListAsync();

        return mapper.Map<List<ShiftScheduleDto>>(shiftSchedule);
    }

    public async Task<Result<IEnumerable<ShiftAssignmentDto>>> GetShiftScheduleRangeView(
        Guid shiftScheduleId,
        DateTime startDate,
        DateTime endDate
    )
    {
        if (await OutsideSchedule(shiftScheduleId) is { } outside) return outside;
        var schedule = await context
            .ShiftAssignments.AsSplitQuery()
            .Where(s => s.ShiftScheduleId == shiftScheduleId)
            .Include(s => s.Employee)
                .ThenInclude(e => e.Designation)
            .Include(s => s.Employee)
                .ThenInclude(e => e.Department)
            .Include(sa => sa.ShiftType)
            .Include(sa => sa.ShiftCategory)
            .Include(sa => sa.ShiftSchedules)
            .ToListAsync();

        var grouped = schedule
            .GroupBy(s => new
            {
                s.ShiftCategoryId,
                s.ShiftTypeId,
                s.ShiftScheduleId,
                s.ScheduleDate,
            })
            .Select(g => new ShiftAssignmentDto
            {
                ScheduleDate = g.Key.ScheduleDate,
                ShiftCategory = g.Select(s => new ShiftCategoryDto
                    {
                        Id = s.ShiftCategoryId,
                        Name = s.ShiftCategory?.Name,
                    })
                    .FirstOrDefault(),

                ShiftType = g.Select(s => new MinimalShiftTypeDto
                    {
                        ShiftTypeId = s.ShiftTypeId,
                        ShiftName = s.ShiftType?.ShiftName,
                    })
                    .FirstOrDefault(),

                ShiftSchedule = g.Select(s => new MinimalShiftScheduleDto
                    {
                        ScheduleId = s.ShiftScheduleId,
                        ScheduleName = s.ShiftSchedules.ScheduleName,
                        StartDate = s.ShiftSchedules.StartDate,
                        EndDate = s.ShiftSchedules.EndDate,
                    })
                    .FirstOrDefault(),

                Employees = g.Select(s => new MinimalEmployeeInfoDto
                    {
                        EmployeeId = s.Employee.Id,
                        FirstName = s.Employee.FirstName,
                        LastName = s.Employee.LastName,
                        StaffNumber = s.Employee.StaffNumber,
                        Type = s.Employee.Type.ToString(),
                        Department = s.Employee.Department?.Name,
                        Designation = s.Employee.Designation?.Name,
                    })
                    .Distinct()
                    .ToList(),
            })
            .ToList();

        return Result.Success(grouped.AsEnumerable());
    }

    public async Task<Result<IEnumerable<ShiftAssignmentDto>>> GetShiftScheduleDayView(
        Guid shiftScheduleId,
        DateTime date
    )
    {
        if (await OutsideSchedule(shiftScheduleId) is { } outside) return outside;
        var schedule = await context
            .ShiftAssignments.AsSplitQuery()
            .Where(s => s.ShiftScheduleId == shiftScheduleId)
            .Include(s => s.Employee)
                .ThenInclude(e => e.Designation)
            .Include(s => s.Employee)
                .ThenInclude(e => e.Department)
            .Include(sa => sa.ShiftType)
            .Include(sa => sa.ShiftCategory)
            .Include(sa => sa.ShiftSchedules)
            .ToListAsync();

        var grouped = schedule
            .GroupBy(s => new
            {
                s.ShiftScheduleId,
                s.ShiftCategoryId,
                s.ShiftTypeId,
                s.ScheduleDate,
            })
            .Select(g => new ShiftAssignmentDto
            {
                ScheduleDate = g.Key.ScheduleDate,
                ShiftCategory = g.Select(s => new ShiftCategoryDto
                    {
                        Id = s.ShiftCategoryId,
                        Name = s.ShiftCategory?.Name,
                    })
                    .FirstOrDefault(),

                ShiftType = g.Select(s => new MinimalShiftTypeDto
                    {
                        ShiftTypeId = s.ShiftTypeId,
                        ShiftName = s.ShiftType?.ShiftName,
                    })
                    .FirstOrDefault(),

                ShiftSchedule = g.Select(s => new MinimalShiftScheduleDto
                    {
                        ScheduleId = s.ShiftScheduleId,
                        ScheduleName = s.ShiftSchedules.ScheduleName,
                        StartDate = s.ShiftSchedules.StartDate,
                        EndDate = s.ShiftSchedules.EndDate,
                    })
                    .FirstOrDefault(),

                Employees = g.Select(s => new MinimalEmployeeInfoDto
                    {
                        EmployeeId = s.Employee.Id,
                        FirstName = s.Employee.FirstName,
                        LastName = s.Employee.LastName,
                        StaffNumber = s.Employee.StaffNumber,
                        Type = s.Employee.Type.ToString(),
                        Department = s.Employee.Department?.Name,
                        Designation = s.Employee.Designation?.Name,
                    })
                    .Distinct()
                    .ToList(),
            })
            .ToList();

        return Result.Success(grouped.AsEnumerable());
    }

    private async Task<Error> OutsideSchedule(Guid id)
    {
        var department = await context.ShiftSchedules.Where(item => item.Id == id).Select(item => (Guid?)item.DepartmentId).FirstOrDefaultAsync();
        return department is null ? null : (await Planner()).Outside(department.Value);
    }

    /// <summary>Cancels a schedule and the shifts on it. One that staff are working to takes the same key and reason as any change to it.</summary>
    public async Task<Result> DeleteShiftSchedule(Guid id, Guid userId, string reason = null)
    {
        await using var transaction = await context.Database.BeginTransactionAsync();
        var schedule = await LockSchedule(id);
        if (schedule is null) return ScheduleNotFound;
        if ((await Planner()).Outside(schedule.DepartmentId) is { } outside) return outside;
        if (Closed(schedule) is null && await Locked(schedule, reason) is { } locked) return locked;

        var told = schedule.RosterStatus == RosterStatus.Published && Closed(schedule) is null
            ? await context.ShiftAssignments.Where(item => item.ShiftScheduleId == id && item.ScheduleDate >= Today).Select(item => item.EmployeeId).Distinct().ToListAsync()
            : [];
        RosterHistory.Record(context, schedule, RosterEventKind.Cancelled, reason);
        schedule.LastDeletedById = userId;
        schedule.DeletedAt = DateTime.UtcNow;
        schedule.ScheduleStatus = ScheduleStatus.Cancelled;
        await context.SaveChangesAsync();
        await transaction.CommitAsync();
        await TellStaff(schedule, told, $"{schedule.ScheduleName} was cancelled, so your shifts on it are off.");
        return Result.Success();
    }
}
