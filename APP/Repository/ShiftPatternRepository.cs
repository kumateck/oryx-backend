using APP.IRepository;
using APP.Services.Shifts;
using DOMAIN.Entities.ShiftPatterns;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

/// <summary>Patterns are copied onto the roster, so changing one later does not move anyone already rostered.</summary>
public class ShiftPatternRepository(ApplicationDbContext context) : IShiftPatternRepository
{
    private static readonly Error NotFound = Error.NotFound("ShiftPattern.NotFound", "Shift pattern not found.");

    public async Task<Result<Guid>> CreateShiftPattern(CreateShiftPatternRequest request)
    {
        if (await Problem(request, null) is { } problem) return problem;
        var pattern = new ShiftPattern { Id = Guid.NewGuid(), Name = request.Name.Trim() };
        pattern.Days = Days(request, pattern.Id);
        context.ShiftPatterns.Add(pattern);
        await context.SaveChangesAsync();
        return pattern.Id;
    }

    public async Task<Result<List<ShiftPatternDto>>> GetShiftPatterns()
    {
        var patterns = await context.ShiftPatterns.AsNoTracking().AsSplitQuery()
            .Include(pattern => pattern.Days).ThenInclude(day => day.ShiftType)
            .OrderBy(pattern => pattern.Name).ToListAsync();
        var policies = await context.WorkingHoursPolicies.AsNoTracking().ToListAsync();
        var today = ShiftRoster.Utc(DateTime.UtcNow);
        var monday = today.AddDays((8 - (int)today.DayOfWeek) % 7);

        return patterns.Select(pattern =>
        {
            var days = pattern.Days.OrderBy(day => day.Position).ToList();
            var cycle = days.Select(day => day.ShiftType).ToList();
            return new ShiftPatternDto
            {
                Id = pattern.Id,
                Name = pattern.Name,
                Days = days.Select(day => new ShiftPatternDayDto { Position = day.Position, ShiftTypeId = day.ShiftTypeId, ShiftName = day.ShiftType?.ShiftName }).ToList(),
                AverageWeeklyHours = ShiftPatternRules.AverageWeeklyHours(cycle),
                Problem = cycle.Count == 0 ? null : ShiftPatternRules.Problem(cycle, monday, policies),
                Warnings = ShiftPatternRules.Warnings(cycle),
            };
        }).ToList();
    }

    public async Task<Result> UpdateShiftPattern(Guid id, CreateShiftPatternRequest request)
    {
        var pattern = await context.ShiftPatterns.Include(item => item.Days).FirstOrDefaultAsync(item => item.Id == id);
        if (pattern is null) return NotFound;
        if (await Problem(request, id) is { } problem) return problem;

        pattern.Name = request.Name.Trim();
        context.ShiftPatternDays.RemoveRange(pattern.Days.ToList());
        context.ShiftPatternDays.AddRange(Days(request, id));
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteShiftPattern(Guid id, Guid userId)
    {
        var pattern = await context.ShiftPatterns.Include(item => item.Days).FirstOrDefaultAsync(item => item.Id == id);
        if (pattern is null) return NotFound;
        pattern.DeletedAt = DateTime.UtcNow;
        pattern.LastDeletedById = userId;
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private async Task<Error> Problem(CreateShiftPatternRequest request, Guid? id)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return Error.Validation("ShiftPattern.Name", "Enter a name for the pattern.");
        if (request.Days is not { Count: >= 1 and <= ShiftPatternRules.LongestCycle })
            return Error.Validation("ShiftPattern.Length", $"A pattern has 1 to {ShiftPatternRules.LongestCycle} days.");
        var types = request.Days.Where(day => day.HasValue).Select(day => day.Value).Distinct().ToList();
        if (types.Count == 0) return Error.Validation("ShiftPattern.NoShifts", "Put a shift on at least one day.");
        if (await context.ShiftTypes.CountAsync(type => types.Contains(type.Id)) != types.Count)
            return Error.Validation("ShiftPattern.ShiftType", "One or more of the shift types no longer exist.");
        return await context.ShiftPatterns.AnyAsync(pattern => pattern.Name == name && pattern.Id != id)
            ? Error.Conflict("ShiftPattern.Exists", "A shift pattern with this name already exists.")
            : null;
    }

    private static List<ShiftPatternDay> Days(CreateShiftPatternRequest request, Guid id) => request.Days
        .Select((type, index) => new ShiftPatternDay { Id = Guid.NewGuid(), ShiftPatternId = id, Position = index + 1, ShiftTypeId = type }).ToList();
}
