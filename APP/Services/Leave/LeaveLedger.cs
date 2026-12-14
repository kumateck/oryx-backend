using System.Globalization;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveBalances;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.LeaveTypes;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Leave;

/// <summary>
/// The only place leave balances change. Every change adds a line; <see cref="Employee.AnnualLeaveDays"/> is the sum of the
/// current year's lines, kept for lists. Call the methods inside a transaction that holds <see cref="Lock"/> when the result
/// depends on what is left.
/// </summary>
public sealed class LeaveLedger(ApplicationDbContext context)
{
    /// <summary>Makes two changes to one person's leave wait for each other, so the same days cannot be spent twice.</summary>
    public async Task Lock(Guid employeeId)
    {
        if (context.Database.IsNpgsql())
            await context.Database.ExecuteSqlAsync($"""SELECT 1 FROM "Employees" WHERE "Id" = {employeeId} FOR UPDATE""");
    }

    /// <summary>
    /// Says why this leave cannot be requested, or null. <paramref name="requestId"/> is the request being changed, whose days
    /// count as free. Days that will be given before the leave ends count; carried days that expire before then do not.
    /// </summary>
    public async Task<Error> Check(Employee person, LeaveType type, DateTime from, DateTime to, Guid? requestId, DateTime now)
    {
        var policy = await LeavePolicy.Load(context);
        var calendar = await LeaveCalendar.Load(context);
        var asked = calendar.Days(from, to).GroupBy(day => LeaveYear.Of(day, policy.StartMonth)).OrderBy(g => g.Key).ToList();
        if (asked.Count == 0) return null;

        var current = LeaveYear.Of(now, policy.StartMonth);
        var first = Math.Min(asked[0].Key, current);
        var others = (await LeaveBook.Standing(context, [person.Id], LeaveYear.Start(first, policy.StartMonth), LeaveYear.End(asked[^1].Key, policy.StartMonth)))
            .Where(span => span.Id != requestId).ToList();
        var lines = await Lines([person.Id], policy.Saved ? first : int.MinValue);

        foreach (var part in asked)
        {
            var (year, days) = (part.Key, part.ToList());
            var label = LeaveYear.Name(year, policy.StartMonth);
            var ofYear = lines.Where(line => line.Year == year).ToList();
            if (TypeLimit(person, type, policy, ofYear) is { } limit)
            {
                var used = others.Where(span => span.TypeId == type.Id)
                    .DaysBetween(calendar, LeaveYear.Start(year, policy.StartMonth), LeaveYear.End(year, policy.StartMonth));
                if (used + days.Count > limit)
                    return Error.Validation("LeaveType.LimitReached",
                        $"{type.Name} allows {limit:0.##} days in a leave year. {used} are already requested for {label}, so {days.Count} more cannot be added.");
            }
            if (!type.DeductFromBalance) continue;

            var extra = days.Count + lines.Where(line => requestId != null && line.LeaveRequestId == requestId && line.Year == year).Sum(line => line.Days);
            if (extra <= 0) continue;
            var left = Available(person, policy, calendar, year, current, days, lines, others, now);
            if (left < extra)
                return Error.Validation("LeaveRequest.InsufficientBalance",
                    $"This request needs {Text(extra)} days of leave from {label}, and {Text(Math.Max(0, left))} are left."
                    + (policy.Saved ? "" : " HR has not saved the leave rules yet, so no days have been given for the year."));
        }
        return null;
    }

    /// <summary>
    /// Brings the record in line with the request: takes the days it holds and gives back what it no longer does. It compares
    /// with the lines already there, so it is safe to call after any change, and twice changes nothing.
    /// </summary>
    public async Task<bool> Settle(LeaveRequest request, string reason, DateTime now, CancellationToken token = default)
    {
        var policy = await LeavePolicy.Load(context, token);
        var calendar = await LeaveCalendar.Load(context, token);
        return await Settle(request, reason, policy, calendar, now, token);
    }

    public async Task<bool> Settle(LeaveRequest request, string reason, LeavePolicy policy, LeaveCalendar calendar, DateTime now, CancellationToken token = default)
    {
        var type = await context.LeaveTypes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == request.LeaveTypeId, token);
        var stands = LeaveBook.Stands(request) && LeaveBook.Counts(request.RequestCategory) && type is not null;
        var days = stands ? calendar.Days(request.StartDate, LeaveBook.LastDay(request)).ToList() : [];
        if (stands) (request.PaidDays, request.UnpaidDays) = type!.IsPaid ? (days.Count, 0) : (0, days.Count);

        var held = type?.DeductFromBalance == true
            ? days.GroupBy(day => LeaveYear.Of(day, policy.StartMonth)).ToDictionary(g => g.Key, g => g.ToList()) : [];
        var posted = (await context.LeaveEntries.AsNoTracking().Where(e => e.LeaveRequestId == request.Id).Select(e => new { e.Year, e.Days }).ToListAsync(token))
            .GroupBy(e => e.Year).ToDictionary(g => g.Key, g => -g.Sum(e => e.Days));

        var changed = false;
        var current = LeaveYear.Of(now, policy.StartMonth);
        var reopened = false;
        foreach (var year in held.Keys.Union(posted.Keys).Order().ToList())
        {
            var due = held.GetValueOrDefault(year)?.Count ?? 0;
            var difference = due - posted.GetValueOrDefault(year);
            if (difference == 0) continue;
            Add(request.EmployeeId, year, held.GetValueOrDefault(year)?[0] ?? request.StartDate, difference > 0 ? LeaveEntryKind.Taken : LeaveEntryKind.Returned,
                -difference, $"{type?.Name ?? "Leave"}, {Text(request.StartDate)} to {Text(request.EndDate)}. {reason}".Trim(), request.Id);
            changed = true;
            reopened |= year < current;
        }
        await context.SaveChangesAsync(token);
        if (!changed) return false;

        var person = await context.Employees.IgnoreQueryFilters().FirstAsync(e => e.Id == request.EmployeeId, token);
        // A change to a year that has ended moves on to this year with the rest of the balance.
        if (reopened && policy.Saved && person.Status == EmployeeStatus.Active) await Give([person], now, token);
        else await Refresh([person], policy, now, token);
        return true;
    }

    /// <summary>
    /// Closes the leave year that ended, gives the days that are due and removes carried days whose time is up. Does nothing
    /// before the rules are saved, and nothing the second time.
    /// </summary>
    public async Task<int> Give(IReadOnlyCollection<Employee> people, DateTime now, CancellationToken token = default)
    {
        if (people.Count == 0) return 0;
        var policy = await LeavePolicy.Load(context, token);
        if (!policy.Saved)
        {
            await Refresh(people, policy, now, token);
            return 0;
        }

        var (year, month, start) = (LeaveYear.Of(now, policy.StartMonth), LeaveYear.Month(now, policy.StartMonth), policy.StartMonth);
        var lines = (await Lines(people.Select(p => p.Id).ToList(), year - 1, token)).ToLookup(line => line.EmployeeId);
        var calendar = await LeaveCalendar.Load(context, token);
        var carrying = people.Where(p => policy.CarryOver(p).Months <= month).Select(p => p.Id).ToList();
        var spans = (await LeaveBook.Standing(context, carrying, LeaveYear.Start(year, start), LeaveYear.End(year, start), token)).ToLookup(span => span.EmployeeId);

        var added = 0;
        foreach (var person in people)
        {
            var mine = lines[person.Id].ToList();
            void Post(int of, DateTime date, LeaveEntryKind kind, decimal days, string note, string key = null)
            {
                mine.Add(Add(person.Id, of, date, kind, days, note, null, key));
                added++;
            }

            var unused = mine.Where(line => line.Year == year - 1).Sum(line => line.Days);
            if (unused != 0)
            {
                var most = policy.CarryOver(person).Days - mine.Where(line => line.Year == year && line.Kind == LeaveEntryKind.CarriedIn).Sum(line => line.Days);
                var moved = unused < 0 || most is null ? unused : Math.Clamp(most.Value, 0, unused);
                var (from, to) = (LeaveYear.Name(year - 1, start), LeaveYear.Name(year, start));
                if (moved != 0)
                {
                    Post(year - 1, LeaveYear.End(year - 1, start), LeaveEntryKind.CarriedOut, -moved, $"Moved to {to}");
                    Post(year, LeaveYear.Start(year, start), LeaveEntryKind.CarriedIn, moved, moved < 0 ? $"Taken in advance in {from}" : $"Left from {from}");
                }
                if (unused != moved)
                    Post(year - 1, LeaveYear.End(year - 1, start), LeaveEntryKind.Lapsed, moved - unused, "Unused and over the days that can be carried");
            }

            foreach (var grant in Due(person, year, month, mine.Where(line => line.Year == year).ToList(), policy))
                Post(year, grant.Date, LeaveEntryKind.Given, grant.Days, grant.Note, grant.Key);

            if (policy.CarryOver(person).Months is { } months && months <= month)
            {
                var ofYear = mine.Where(line => line.Year == year).ToList();
                var late = Math.Min(Expiring(person, year, ofYear, spans[person.Id], [], calendar, policy), Math.Max(0, ofYear.Sum(line => line.Days)));
                if (late > 0) Post(year, LeaveYear.Start(year, start).AddMonths(months), LeaveEntryKind.Lapsed, -late, "Carried days not used in time");
            }
        }
        await context.SaveChangesAsync(token);
        await Refresh(people, policy, now, token);
        return added;
    }

    /// <summary>Adds or removes days by hand, with the reason.</summary>
    public async Task Adjust(Employee person, decimal days, string reason, DateTime now)
    {
        var policy = await LeavePolicy.Load(context);
        Add(person.Id, LeaveYear.Of(now, policy.StartMonth), now, LeaveEntryKind.Adjusted, days, reason);
        await context.SaveChangesAsync();
        await Refresh([person], policy, now);
    }

    /// <summary>
    /// Makes the balance the figure HR confirmed for today. It replaces whatever was there, including anything left in an earlier
    /// year, and stands for the days already given this year.
    /// </summary>
    public async Task Open(Employee person, decimal days, DateTime now)
    {
        await Give([person], now);
        var policy = await LeavePolicy.Load(context);
        var year = LeaveYear.Of(now, policy.StartMonth);
        var lines = await Lines([person.Id], int.MinValue);
        foreach (var earlier in lines.Where(line => line.Year < year).GroupBy(line => line.Year).Select(g => (Year: g.Key, Left: g.Sum(line => line.Days))).Where(g => g.Left != 0))
            Add(person.Id, earlier.Year, LeaveYear.End(earlier.Year, policy.StartMonth), LeaveEntryKind.CarriedOut, -earlier.Left, "Replaced by the opening balance HR confirmed");
        Add(person.Id, year, now, LeaveEntryKind.Opening, days - lines.Where(line => line.Year == year).Sum(line => line.Days), $"HR confirmed {Text(days)} days left");
        await context.SaveChangesAsync();
        await Refresh([person], policy, now);
    }

    /// <summary>
    /// The days to pay somebody who left, or, when negative, the days they took before earning them. Leave is earned in
    /// proportion to service, and leave booked for after the last day was never taken. Null when there is no record.
    /// </summary>
    public async Task<decimal?> OnLeaving(Employee person, DateTime lastDay)
    {
        var policy = await LeavePolicy.Load(context);
        var year = LeaveYear.Of(lastDay, policy.StartMonth);
        var lines = (await Lines([person.Id], int.MinValue)).Where(line => !policy.Saved || line.Year == year).ToList();
        if (lines.Count == 0) return null;

        var (start, end) = (LeaveYear.Start(year, policy.StartMonth), LeaveYear.End(year, policy.StartMonth));
        var calendar = await LeaveCalendar.Load(context);
        var after = (await LeaveBook.Standing(context, [person.Id], lastDay.Date.AddDays(1), end)).Where(span => span.Deducts)
            .DaysBetween(calendar, lastDay.Date.AddDays(1), end);
        var unearned = policy.Saved && !policy.Monthly
            ? policy.DaysPerYear(person, year) * (decimal)(end - lastDay.Date).Days / ((end - start).Days + 1) : 0;
        return Round(lines.Sum(line => line.Days) + after - unearned);
    }

    /// <summary>Carried days that will expire if nothing more is booked, and the last day they can be used.</summary>
    public static (decimal Days, DateTime? Until) CarriedLeft(Employee person, int year, IReadOnlyCollection<LeaveEntry> lines, IEnumerable<LeaveSpan> spans,
        LeaveCalendar calendar, LeavePolicy policy) =>
        policy.CarryOver(person).Months is { } months && Expiring(person, year, lines, spans, [], calendar, policy) is > 0 and var days
            ? (days, LeaveYear.Start(year, policy.StartMonth).AddMonths(months).AddDays(-1)) : (0, null);

    /// <summary>The most of one leave type a person can take in the year, or null when only the balance limits it.</summary>
    private static decimal? TypeLimit(Employee person, LeaveType type, LeavePolicy policy, List<LeaveEntry> lines)
    {
        if (type.NumberOfDays <= 0) return null;
        if (!type.DeductFromBalance) return type.NumberOfDays;
        // A type that covers the designation's whole allowance is the annual leave itself.
        if (policy.DesignationDays(person) is not { } whole || type.NumberOfDays >= whole) return null;
        return type.NumberOfDays + Math.Max(0, lines.Where(line => line.Kind == LeaveEntryKind.CarriedIn).Sum(line => line.Days));
    }

    private static decimal Available(Employee person, LeavePolicy policy, LeaveCalendar calendar, int year, int current, List<DateTime> days,
        List<LeaveEntry> lines, List<LeaveSpan> others, DateTime now)
    {
        if (!policy.Saved) return lines.Sum(line => line.Days);
        var ofYear = lines.Where(line => line.Year == year).ToList();
        var left = ofYear.Sum(line => line.Days);
        // Leave recorded late for a year that has ended is paid from this year.
        if (year < current) return left + lines.Where(line => line.Year == current).Sum(line => line.Days);

        var month = LeaveYear.Month(days[^1], policy.StartMonth);
        if (year == current) month = Math.Max(month, LeaveYear.Month(now, policy.StartMonth));
        return left + Due(person, year, month, ofYear, policy).Sum(grant => grant.Days)
            - Expiring(person, year, ofYear, others, days, calendar, policy);
    }

    private sealed record Grant(DateTime Date, decimal Days, string Note, string Key);

    /// <summary>What the rules still owe the person for the year, up to a month of it.</summary>
    private static IEnumerable<Grant> Due(Employee person, int year, int through, List<LeaveEntry> lines, LeavePolicy policy)
    {
        if (!policy.Saved || person.Status != EmployeeStatus.Active) yield break;
        var start = LeaveYear.Start(year, policy.StartMonth);
        var joined = DateTime.SpecifyKind(person.DateEmployed.Date, DateTimeKind.Utc);
        if (joined > LeaveYear.End(year, policy.StartMonth)) yield break;

        var first = joined <= start ? 0 : LeaveYear.Month(joined, policy.StartMonth);
        var opened = lines.Where(line => line.Kind == LeaveEntryKind.Opening).Select(line => (DateTime?)line.Date).Max();
        var days = policy.DaysPerYear(person, year);
        var given = lines.Where(line => line.Kind == LeaveEntryKind.Given).Sum(line => line.Days);
        var total = opened is null ? days - Round(days * first / 12m) : days;

        if (!policy.Monthly)
        {
            // A confirmed opening figure already holds this year's days.
            if (opened is not null || first > through || total <= given) yield break;
            var note = given > 0 ? $"Raised to {days} days a year" : first == 0 ? $"{days} days a year" : $"{days} days a year, from the month of joining";
            yield return new Grant(first == 0 ? start : joined, total - given, note, $"given:{year}:{Text(total)}");
            yield break;
        }

        if (opened is { } day) first = Math.Max(first, LeaveYear.Month(day, policy.StartMonth) + 1);
        for (var month = first; month <= through; month++)
        {
            var key = $"share:{year}:{month}";
            if (lines.Any(line => line.Key == key)) continue;
            var share = Math.Min(Round(days * (month + 1) / 12m) - Round(days * month / 12m), total - given);
            if (share <= 0) continue;
            given += share;
            yield return new Grant(start.AddMonths(month), share, $"Share for {start.AddMonths(month).ToString("MMMM yyyy", CultureInfo.InvariantCulture)}", key);
        }
    }

    /// <summary>
    /// Carried days that nobody uses before they expire. Carried days are used first, so any leave inside the time allowed counts
    /// against them.
    /// </summary>
    private static decimal Expiring(Employee person, int year, IReadOnlyCollection<LeaveEntry> lines, IEnumerable<LeaveSpan> spans, List<DateTime> asked,
        LeaveCalendar calendar, LeavePolicy policy)
    {
        if (policy.CarryOver(person).Months is not { } months) return 0;
        var carried = lines.Where(line => line.Kind == LeaveEntryKind.CarriedIn).Sum(line => line.Days)
            + lines.Where(line => line.Kind == LeaveEntryKind.Lapsed).Sum(line => line.Days);
        if (carried <= 0) return 0;
        var start = LeaveYear.Start(year, policy.StartMonth);
        var until = start.AddMonths(months).AddDays(-1);
        var used = spans.Where(span => span.Deducts).DaysBetween(calendar, start, until) + asked.Count(day => day <= until);
        return Math.Max(0, carried - used);
    }

    private Task<List<LeaveEntry>> Lines(ICollection<Guid> people, int fromYear, CancellationToken token = default) =>
        context.LeaveEntries.AsNoTracking().Where(e => people.Contains(e.EmployeeId) && e.Year >= fromYear).ToListAsync(token);

    private LeaveEntry Add(Guid employeeId, int year, DateTime date, LeaveEntryKind kind, decimal days, string note, Guid? requestId = null, string key = null)
    {
        var entry = new LeaveEntry
        {
            Id = Guid.NewGuid(), EmployeeId = employeeId, Year = year, Date = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc), Kind = kind, Days = days,
            Note = note.Length > 500 ? note[..500] : note, LeaveRequestId = requestId, Key = key,
        };
        context.LeaveEntries.Add(entry);
        return entry;
    }

    /// <summary>Copies the current year's balance to the employee record, which lists and older reports read.</summary>
    private async Task Refresh(IReadOnlyCollection<Employee> people, LeavePolicy policy, DateTime now, CancellationToken token = default)
    {
        var totals = await LeaveBook.Totals(context, policy, people.Select(p => p.Id).ToList(), LeaveYear.Of(now, policy.StartMonth), token);
        foreach (var person in people) person.AnnualLeaveDays = totals.GetValueOrDefault(person.Id, LeaveTotals.None).Balance;
        await context.SaveChangesAsync(token);
    }

    private static decimal Round(decimal days) => Math.Round(days, 2, MidpointRounding.AwayFromZero);

    private static string Text(decimal days) => days.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Text(DateTime day) => day.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
