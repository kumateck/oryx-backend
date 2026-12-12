using System.Globalization;
using APP.Extensions;
using APP.IRepository;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.ShiftTypes;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class ShiftTypeRepository(ApplicationDbContext context, IMapper mapper) : IShiftTypeRepository
{
    private static readonly Error SameTimes =
        Error.Validation("ShiftType.InvalidTime", "The shift cannot start and end at the same time.");

    public async Task<Result<Guid>> CreateShiftType(CreateShiftTypeRequest request)
    {
        var existingShiftType = await context.ShiftTypes
            .FirstOrDefaultAsync(s => s.ShiftName == request.ShiftName);

        if (existingShiftType != null)
        {
            return Error.Validation("ShiftType.Exists", "Shift type already exists.");
        }

        if (!DateTime.TryParseExact(request.StartTime, "hh:mm tt", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
            !DateTime.TryParseExact(request.EndTime, "hh:mm tt", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return Error.Validation("ShiftType.InvalidTime", "Start and End times must be in 12-hour format (e.g., 08:30 AM).");
        }


        if (request.StartTime == request.EndTime)
        {
            return SameTimes;
        }

        if (request.ApplicableDays.Count == 0)
        {
            return Error.Validation("ShiftType.InvalidDays", "At least one day must be selected.");
        }

        if (BreakProblem(request) is { } invalidBreak) return invalidBreak;

        var shiftType = mapper.Map<ShiftType>(request);

        await context.ShiftTypes.AddAsync(shiftType);
        await context.SaveChangesAsync();

        return shiftType.Id;
    }

    public async Task<Result<Paginateable<IEnumerable<ShiftTypeDto>>>> GetShiftTypes(int page, int pageSize, string searchQuery)
    {
        var query = context.ShiftTypes.AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            query = query.WhereSearch(searchQuery, q => q.ShiftName);
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            if (Enum.TryParse<RotationType>(searchQuery, true, out var parsedRotationType))
            {
                query = query.Where(sr => sr.RotationType == parsedRotationType);
            }
        }


        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            if (Enum.TryParse<DayOfWeek>(searchQuery, true, out var day))
            {
                query = query.Where(q => q.ApplicableDays.Contains(day));
            }
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<ShiftTypeDto>);
    }

    public async Task<Result<ShiftTypeDto>> GetShiftType(Guid id)
    {
        var shiftType = await context.ShiftTypes.FirstOrDefaultAsync(s => s.Id == id);
        if (shiftType is null)
        {
            return Error.NotFound("ShiftType.NotFound", "Shift type is not found");
        }
        var shiftTypeDto = mapper.Map<ShiftTypeDto>(shiftType);
        return Result.Success(shiftTypeDto);
    }

    public async Task<Result> UpdateShiftType(Guid id, CreateShiftTypeRequest request)
    {
        var shiftType = await context.ShiftTypes
            .FirstOrDefaultAsync(s => s.Id == id);

        if (shiftType is null)
        {
            return Error.NotFound("ShiftType.NotFound", "Shift type is not found");
        }

        if (!DateTime.TryParseExact(request.StartTime, "hh:mm tt", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
            !DateTime.TryParseExact(request.EndTime, "hh:mm tt", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            return Error.Validation("ShiftType.InvalidTime", "Start and End times must be in 12-hour format (e.g., 08:30 AM).");
        }

        if (request.StartTime == request.EndTime)
        {
            return SameTimes;
        }

        if (request.ApplicableDays.Count == 0)
        {
            return Error.Validation("ShiftType.InvalidDays", "At least one day must be selected.");
        }

        if (BreakProblem(request) is { } invalidBreak) return invalidBreak;

        // People were put on this shift for these hours and days, so they stay as they were checked.
        var changesHours = ShiftTimeHelper.Parse(request.StartTime) != shiftType.StartTime
            || ShiftTimeHelper.Parse(request.EndTime) != shiftType.EndTime
            || request.UnpaidBreakMinutes != shiftType.UnpaidBreakMinutes
            || request.RunsOnHolidays != shiftType.RunsOnHolidays
            || !request.ApplicableDays.ToHashSet().SetEquals(shiftType.ApplicableDays ?? []);
        if (changesHours && await context.ShiftAssignments.AnyAsync(sa => sa.ShiftTypeId == id))
        {
            return Error.Validation("ShiftType.Rostered",
                "People are rostered on this shift, so its times, break and days are fixed. Add a new shift type instead.");
        }

        mapper.Map(request, shiftType);

        context.ShiftTypes.Update(shiftType);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteShiftType(Guid id, Guid userId)
    {
        var shiftType = await context.ShiftTypes
            .FirstOrDefaultAsync(s => s.Id == id);

        if (shiftType is null)
        {
            return Error.NotFound("ShiftType.NotFound", "Shift type is not found");
        }

        var shiftSchedule = await context.ShiftSchedules.FirstOrDefaultAsync(sc => sc.ShiftTypes.Contains(shiftType));

        if (shiftSchedule is not null)
        {
            return Error.Validation("ShiftType.InUse", "Shift type is in use by a shift schedule.");
        }

        if (await context.ShiftPatterns.AnyAsync(pattern => pattern.Days.Any(day => day.ShiftTypeId == id)))
        {
            return Error.Validation("ShiftType.InUse", "Shift type is in use by a shift pattern.");
        }

        shiftType.LastDeletedById = userId;
        shiftType.DeletedAt = DateTime.UtcNow;

        context.ShiftTypes.Update(shiftType);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    /// <summary>The Labour Act counts a break shorter than an hour as working time (section 40), so it cannot be unpaid.</summary>
    private static Error BreakProblem(CreateShiftTypeRequest request)
    {
        if (request.UnpaidBreakMinutes == 0) return null;
        if (request.UnpaidBreakMinutes < 60)
            return Error.Validation("ShiftType.InvalidBreak", "An unpaid break is at least 60 minutes. A shorter break counts as working time, so leave it at 0.");
        var length = ShiftTimeHelper.Duration(ShiftTimeHelper.Parse(request.StartTime), ShiftTimeHelper.Parse(request.EndTime));
        return request.UnpaidBreakMinutes < length.TotalMinutes / 2
            ? null
            : Error.Validation("ShiftType.InvalidBreak", "The unpaid break must be shorter than half the shift.");
    }
}
