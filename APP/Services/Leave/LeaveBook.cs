using DOMAIN.Entities.LeaveBalances;
using DOMAIN.Entities.LeaveRequests;
using INFRASTRUCTURE.Context;
using INFRASTRUCTURE.Reporting;
using Microsoft.EntityFrameworkCore;

namespace APP.Services.Leave;

/// <summary>Leave that still holds its dates. A recalled request ends the day before the recall.</summary>
public sealed record LeaveSpan(Guid Id, Guid EmployeeId, Guid? TypeId, DateTime From, DateTime To, bool Deducts, bool Approved);

/// <summary>One leave year of one person. <see cref="Balance"/> is the sum of every line, so the others always add up to it.</summary>
public sealed record LeaveTotals(decimal Allowed, decimal Used, decimal Waiting, decimal Closed, bool Confirmed)
{
    public static readonly LeaveTotals None = new(0, 0, 0, 0, false);

    public decimal Balance => Allowed - Used - Waiting - Closed;
}

/// <summary>Reads the leave record. Reports, screens and payroll all take their figures from here.</summary>
public static class LeaveBook
{
    public static bool Counts(RequestCategory category) => category is RequestCategory.LeaveRequest or RequestCategory.AbsenceRequest;

    public static bool Stands(LeaveRequest request) => request.DeletedAt is null && request.LeaveStatus switch
    {
        LeaveStatus.Pending or LeaveStatus.Reapplied or LeaveStatus.Approved or LeaveStatus.Recalled => true,
        LeaveStatus.Expired => request.Approved,
        _ => false,
    };

    public static DateTime LastDay(LeaveRequest request) =>
        request is { LeaveStatus: LeaveStatus.Recalled, RecallDate: { } recalled } ? recalled.Date.AddDays(-1) : request.EndDate.Date;

    /// <summary>Leave and absence requests of these people that hold a day in the period, approved or waiting.</summary>
    public static async Task<List<LeaveSpan>> Standing(ApplicationDbContext context, ICollection<Guid> people, DateTime from, DateTime to,
        CancellationToken token = default)
    {
        if (people.Count == 0) return [];
        (from, to) = (DateTime.SpecifyKind(from, DateTimeKind.Utc), DateTime.SpecifyKind(to, DateTimeKind.Utc));
        return (await context.LeaveRequests.AsNoTracking()
                .Where(l => people.Contains(l.EmployeeId) && l.StartDate <= to && l.EndDate >= from
                    && (l.RequestCategory == RequestCategory.LeaveRequest || l.RequestCategory == RequestCategory.AbsenceRequest)
                    && (l.LeaveStatus == LeaveStatus.Pending || l.LeaveStatus == LeaveStatus.Reapplied || l.LeaveStatus == LeaveStatus.Approved
                        || l.LeaveStatus == LeaveStatus.Recalled || (l.LeaveStatus == LeaveStatus.Expired && l.Approved)))
                .Select(l => new
                {
                    l.Id, l.EmployeeId, l.LeaveTypeId, l.StartDate, l.EndDate, l.RecallDate, l.LeaveStatus,
                    Deducts = l.LeaveType != null && l.LeaveType.DeductFromBalance,
                }).ToListAsync(token))
            .Select(l => new LeaveSpan(l.Id, l.EmployeeId, l.LeaveTypeId, l.StartDate.Date,
                l.LeaveStatus == LeaveStatus.Recalled && l.RecallDate is { } recalled ? recalled.Date.AddDays(-1) : l.EndDate.Date,
                l.Deducts, l.LeaveStatus is not (LeaveStatus.Pending or LeaveStatus.Reapplied)))
            .Where(span => span.To >= from.Date).ToList();
    }

    /// <summary>Counts the leave days these requests take between two dates, both included.</summary>
    public static int DaysBetween(this IEnumerable<LeaveSpan> spans, LeaveCalendar calendar, DateTime from, DateTime to) =>
        spans.Sum(span => calendar.Days(span.From > from ? span.From : from, span.To < to ? span.To : to).Count());

    /// <summary>The totals of one leave year. Before the leave rules are saved there are no years yet, so every line counts.</summary>
    public static async Task<Dictionary<Guid, LeaveTotals>> Totals(ApplicationDbContext context, LeavePolicy policy, ICollection<Guid> people, int year,
        CancellationToken token = default)
    {
        if (people.Count == 0) return [];
        if (context.ReportAsOfUtc is not null && !await context.LeaveEntries.AnyAsync(token))
            throw new ReportHistoryUnavailableException("The leave record began after the selected date.");
        var every = !policy.Saved;
        var lines = await context.LeaveEntries.AsNoTracking().Where(e => people.Contains(e.EmployeeId) && (every || e.Year == year))
            .Select(e => new
            {
                e.EmployeeId, e.Kind, e.Days, ByHr = e.CreatedById != null,
                Waiting = e.LeaveRequest != null && (e.LeaveRequest.LeaveStatus == LeaveStatus.Pending || e.LeaveRequest.LeaveStatus == LeaveStatus.Reapplied),
            }).ToListAsync(token);
        return lines.GroupBy(line => line.EmployeeId).ToDictionary(group => group.Key, group =>
        {
            decimal Sum(bool? waiting, params LeaveEntryKind[] kinds) =>
                group.Where(line => kinds.Contains(line.Kind) && (waiting is null || line.Waiting == waiting)).Sum(line => line.Days);
            var openings = group.Where(line => line.Kind == LeaveEntryKind.Opening).ToList();
            return new LeaveTotals(
                Sum(null, LeaveEntryKind.Opening, LeaveEntryKind.Given, LeaveEntryKind.CarriedIn, LeaveEntryKind.Adjusted),
                -Sum(false, LeaveEntryKind.Taken, LeaveEntryKind.Returned),
                -Sum(true, LeaveEntryKind.Taken, LeaveEntryKind.Returned),
                -Sum(null, LeaveEntryKind.CarriedOut, LeaveEntryKind.Lapsed),
                openings.Count == 0 || openings.Any(line => line.ByHr));
        });
    }
}
