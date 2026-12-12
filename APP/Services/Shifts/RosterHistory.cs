using DOMAIN.Entities.ShiftAssignments;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Shifts;

/// <summary>Writes each step of a roster to its history, in the same save as the step itself.</summary>
public static class RosterHistory
{
    public static async Task<ShiftRosterRules> Rules(ApplicationDbContext context, CancellationToken token = default) =>
        await context.ShiftRosterRules.OrderBy(item => item.CreatedAt).FirstOrDefaultAsync(token) ?? new ShiftRosterRules();

    /// <summary>
    /// Records the step together with the shifts about to be saved, read from what the context has changed. Call it after
    /// the changes and before saving. Returns the people whose shifts differ.
    /// </summary>
    public static HashSet<Guid> Record(ApplicationDbContext context, ShiftSchedule schedule, RosterEventKind kind, string reason = null)
    {
        var changes = new Dictionary<(Guid Employee, DateTime Day, Guid Type), int>();
        void Count(Guid employee, DateTime day, Guid type, int by) => changes[(employee, day, type)] = changes.GetValueOrDefault((employee, day, type)) + by;

        foreach (var entry in context.ChangeTracker.Entries<ShiftAssignment>().Where(entry => entry.Entity.ShiftScheduleId == schedule.Id))
        {
            var before = entry.OriginalValues;
            if (entry.State is EntityState.Deleted or EntityState.Modified)
                Count(before.GetValue<Guid>(nameof(ShiftAssignment.EmployeeId)), before.GetValue<DateTime>(nameof(ShiftAssignment.ScheduleDate)),
                    before.GetValue<Guid>(nameof(ShiftAssignment.ShiftTypeId)), -1);
            if (entry.State is EntityState.Added or EntityState.Modified)
                Count(entry.Entity.EmployeeId, entry.Entity.ScheduleDate, entry.Entity.ShiftTypeId, 1);
        }

        // A shift taken off and given back in the same step is no change.
        var different = changes.Where(item => item.Value != 0).ToList();
        if (kind is RosterEventKind.Published or RosterEventKind.Changed or RosterEventKind.Swapped) schedule.RosterVersion++;
        var step = new ShiftRosterEvent
        {
            Id = Guid.NewGuid(), ShiftScheduleId = schedule.Id, Kind = kind, Version = schedule.RosterVersion,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            ShiftsAdded = different.Count(item => item.Value > 0), ShiftsRemoved = different.Count(item => item.Value < 0),
        };
        context.ShiftRosterEvents.Add(step);
        // The details are kept once people rely on the roster. Until then the counts are enough.
        if (kind is RosterEventKind.Changed or RosterEventKind.Swapped)
            context.ShiftRosterChanges.AddRange(different.Select(item => new ShiftRosterChange
            {
                Id = Guid.NewGuid(), ShiftRosterEventId = step.Id, EmployeeId = item.Key.Employee, ScheduleDate = item.Key.Day,
                ShiftTypeId = item.Key.Type, Added = item.Value > 0,
            }));
        return different.Select(item => item.Key.Employee).ToHashSet();
    }
}
