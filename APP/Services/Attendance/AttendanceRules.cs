using DOMAIN.Entities.AttendanceRecords;

namespace APP.Services.Attendance;

public sealed record Punch(DateTime Time, WorkState State);

/// <summary>A rostered shift. One that ends at or before its start ends the next day.</summary>
public sealed record PlannedShift(DateTime Date, string Name, TimeOnly StartTime, TimeOnly EndTime, int UnpaidBreakMinutes = 0, bool RunsOnHolidays = false)
{
    public DateTime Start { get; } = Date.Date + StartTime.ToTimeSpan();
    public DateTime End { get; } = Date.Date.AddDays(EndTime <= StartTime ? 1 : 0) + EndTime.ToTimeSpan();
    public double Hours => (End - Start).TotalHours - UnpaidBreakMinutes / 60d;
}

/// <summary>A stretch of work. One side is empty when the person did not clock it.</summary>
public sealed record WorkSpell(DateTime? In, DateTime? Out)
{
    public DateTime From => In ?? Out!.Value;
    public DateTime To => Out ?? In!.Value;
    public double Hours => In is { } start && Out is { } end ? (end - start).TotalHours : 0;
}

/// <summary>What one person worked against one shift, or on a day without one.</summary>
public sealed record WorkedShift(DateTime Date, PlannedShift Shift, IReadOnlyList<WorkSpell> Spells)
{
    public DateTime? ClockIn => Spells.Count == 0 ? null : Spells[0].In;
    public DateTime? ClockOut => Spells.Count == 0 ? null : Spells[^1].Out;
    public bool MissingIn => Spells.Any(spell => spell.In is null);
    public bool MissingOut => Spells.Any(spell => spell.Out is null);
    public double Hours => Math.Max(0, Spells.Sum(spell => spell.Hours) - BreakNotClocked);
    public int LateMinutes => Shift is null ? 0 : Minutes(ClockIn - Shift.Start);
    public int EarlyMinutes => Shift is null ? 0 : Minutes(Shift.End - ClockOut);
    public int MinutesBefore => Shift is null ? 0 : Minutes(Shift.Start - ClockIn);
    public int MinutesAfter => Shift is null ? 0 : Minutes(ClockOut - Shift.End);

    /// <summary>
    /// The unpaid break, less any time already clocked out between spells. Someone who worked less than half the shift
    /// is not taken to have had it.
    /// </summary>
    private double BreakNotClocked
    {
        get
        {
            if (Shift is not { UnpaidBreakMinutes: > 0 } || Spells.Sum(spell => spell.Hours) <= (Shift.End - Shift.Start).TotalHours / 2) return 0;
            var clocked = Spells.Zip(Spells.Skip(1), (before, after) => before.Out is { } left && after.In is { } back ? (back - left).TotalHours : 0).Sum();
            return Math.Max(0, Shift.UnpaidBreakMinutes / 60d - clocked);
        }
    }

    private static int Minutes(TimeSpan? gap) => gap is { } value && value > TimeSpan.Zero ? (int)Math.Floor(value.TotalMinutes) : 0;
}

/// <summary>
/// Turns one person's clock-ins and clock-outs into worked shifts. Work belongs to the rostered shift it covers, so a
/// night shift stays on the day it started instead of being cut at midnight.
/// </summary>
public static class AttendanceRules
{
    /// <summary>The same state again this soon is the same person pressing twice.</summary>
    public static readonly TimeSpan Repeat = TimeSpan.FromMinutes(5);
    /// <summary>A clock-out later than this after a clock-in belongs to other work.</summary>
    public static readonly TimeSpan LongestSpell = TimeSpan.FromHours(20);
    /// <summary>How far from a shift a single clock-in or clock-out can be and still belong to it.</summary>
    public static readonly TimeSpan Reach = TimeSpan.FromHours(6);
    /// <summary>Unplanned work after a shorter gap than this continues the same working day.</summary>
    public static readonly TimeSpan DayGap = TimeSpan.FromHours(4);

    public static List<WorkedShift> Match(IEnumerable<Punch> punches, IReadOnlyCollection<PlannedShift> shifts)
    {
        var planned = shifts.Distinct().OrderBy(shift => shift.Start).ToList();
        var matched = planned.ToDictionary(shift => shift, _ => new List<WorkSpell>());
        var unplanned = new List<List<WorkSpell>>();
        foreach (var spell in Spells(punches))
        {
            if (ShiftFor(spell, planned) is { } shift) matched[shift].Add(spell);
            else if (unplanned.Count > 0 && spell.From - unplanned[^1][^1].To < DayGap) unplanned[^1].Add(spell);
            else unplanned.Add([spell]);
        }
        return planned.Select(shift => new WorkedShift(shift.Date.Date, shift, matched[shift]))
            .Concat(unplanned.Select(spells => new WorkedShift(spells[0].From.Date, null, spells)))
            .OrderBy(worked => worked.Shift?.Start ?? worked.Spells[0].From).ToList();
    }

    /// <summary>Pairs each clock-in with the clock-out that follows it.</summary>
    public static List<WorkSpell> Spells(IEnumerable<Punch> punches)
    {
        var spells = new List<WorkSpell>();
        DateTime? open = null;
        Punch last = null;
        foreach (var punch in punches.OrderBy(punch => punch.Time).ThenBy(punch => punch.State))
        {
            var repeated = last is not null && last.State == punch.State && punch.Time - last.Time <= Repeat;
            last = punch;
            if (repeated) continue;
            if (punch.State == WorkState.CheckIn)
            {
                if (open is not null) spells.Add(new WorkSpell(open, null));
                open = punch.Time;
            }
            else if (open is { } start && punch.Time - start <= LongestSpell)
            {
                spells.Add(new WorkSpell(start, punch.Time));
                open = null;
            }
            else
            {
                if (open is not null) spells.Add(new WorkSpell(open, null));
                spells.Add(new WorkSpell(null, punch.Time));
                open = null;
            }
        }
        if (open is not null) spells.Add(new WorkSpell(open, null));
        return spells;
    }

    private static PlannedShift ShiftFor(WorkSpell spell, List<PlannedShift> shifts)
    {
        if (spell is { In: { } start, Out: { } end })
            return shifts.Select(shift => (Shift: shift, Shared: Earlier(end, shift.End) - Later(start, shift.Start)))
                .Where(item => item.Shared > TimeSpan.Zero).OrderByDescending(item => item.Shared)
                .Select(item => item.Shift).FirstOrDefault();
        return spell.In is { } clockIn
            ? shifts.Where(shift => clockIn >= shift.Start - Reach && clockIn < shift.End)
                .OrderBy(shift => (clockIn - shift.Start).Duration()).FirstOrDefault()
            : shifts.Where(shift => spell.Out > shift.Start && spell.Out <= shift.End + Reach)
                .OrderBy(shift => (spell.Out!.Value - shift.End).Duration()).FirstOrDefault();
    }

    private static DateTime Earlier(DateTime one, DateTime other) => one < other ? one : other;
    private static DateTime Later(DateTime one, DateTime other) => one > other ? one : other;
}
