using APP.Services.Shifts;
using APP.Services.Training;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.OvertimeRequests;
using DOMAIN.Entities.Products.Production;
using DOMAIN.Entities.ShiftRosters;
using DOMAIN.Entities.ShiftSchedules;
using DOMAIN.Entities.StepSigning;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.Production;

/// <summary>What is wrong with one person signing one step now.</summary>
public sealed record SigningProblems(bool OffShift, bool Untrained, string Text)
{
    public bool None => !OffShift && !Untrained;
}

/// <summary>
/// Checks that whoever signs a batch step is rostered for that time and trained for that step. The reason or the approved
/// exception is saved with the step itself, so one is never kept without the other.
/// </summary>
public static class StepSigningCheck
{
    public const int LongestReason = 500;
    public static readonly TimeSpan ApprovalLasts = TimeSpan.FromHours(24);

    public static async Task<StepSigningRules> Rules(ApplicationDbContext context) =>
        await context.StepSigningRules.OrderBy(item => item.CreatedAt).FirstOrDefaultAsync() ?? new StepSigningRules();

    /// <summary>
    /// Null when the person may sign. Anything that must be kept is added to the context for the caller's save, so call it
    /// after every other check on the step has passed.
    /// </summary>
    public static async Task<Error> Check(ApplicationDbContext context, ProductionActivityStep step, StepSigningAction action, Guid userId, string reason, DateTime now)
    {
        var rules = await Rules(context);
        var mode = rules.ModeOn(now);
        if (mode == StepSigningMode.NotChecked) return null;
        var problems = await Problems(context, rules, step.OperationId, userId, now);
        if (problems.None) return null;

        if (mode == StepSigningMode.Warn)
        {
            if (string.IsNullOrWhiteSpace(reason))
                return Error.Conflict("ProductionStep.ReasonNeeded", $"{problems.Text} Give a reason to continue. It is kept with the batch.");
            if (TooLong(reason) is { } tooLong) return tooLong;
            context.StepExceptions.Add(New(step.Id, action, userId, problems, reason, StepExceptionStatus.Recorded));
            Log(context, step, userId, $"Step {step.Order} was signed with a warning. {problems.Text} Reason: {reason.Trim()}", now);
            return null;
        }

        var asked = await context.StepExceptions.Include(item => item.DecidedBy)
            .Where(item => item.ProductionActivityStepId == step.Id && item.UserId == userId && item.Action == action
                && item.Status != StepExceptionStatus.Recorded && item.Status != StepExceptionStatus.Used)
            .OrderByDescending(item => item.CreatedAt).ToListAsync();
        var allowed = asked.FirstOrDefault(item => item.Status == StepExceptionStatus.Approved && item.DecidedAt + ApprovalLasts >= now
            && Covers(item, problems));
        if (allowed is not null)
        {
            allowed.Status = StepExceptionStatus.Used;
            allowed.UsedAt = now;
            Log(context, step, userId, $"Step {step.Order} was signed with an exception approved by {NameOf(allowed)}. {problems.Text} Reason: {allowed.Reason}", now);
            return null;
        }
        if (asked.Any(item => item.Status == StepExceptionStatus.Waiting && Covers(item, problems)))
            return Error.Conflict("ProductionStep.ExceptionWaiting", $"{problems.Text} Your request for an exception is waiting for approval.");
        var refused = asked.FirstOrDefault() is { Status: StepExceptionStatus.Rejected } last ? $" Your last request was refused: {last.Comment}" : "";
        return Error.Conflict("ProductionStep.ExceptionNeeded", $"{problems.Text} Someone else must approve an exception before you can sign this step.{refused}");
    }

    public static async Task<SigningProblems> Problems(ApplicationDbContext context, StepSigningRules rules, Guid operationId, Guid userId, DateTime now)
    {
        var employee = await context.Employees.AsNoTracking().IgnoreAutoIncludes()
            .Where(item => item.UserId == userId && item.Status == EmployeeStatus.Active).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();
        if (employee is null)
            return new SigningProblems(rules.CheckShift, rules.CheckTraining, "Your login is not linked to an active employee, so your shift and training cannot be checked.");

        var offShift = rules.CheckShift && !await OnShift(context, employee.Value, rules.GraceMinutes, now);
        var missing = new List<string>();
        if (rules.CheckTraining)
        {
            var needed = await context.Skills.AsNoTracking().Where(item => item.Operations.Any(link => link.OperationId == operationId))
                .OrderBy(item => item.Name).Select(item => new { item.Id, item.Name }).ToListAsync();
            var training = await CurrentTraining.Load(context, [employee.Value], needed.Select(item => item.Id).ToList());
            missing = needed.Where(item => !training.Holds(employee.Value, item.Id, now)).Select(item => item.Name).ToList();
        }
        var text = string.Join(" ", new[]
        {
            offShift ? "You are not on a published shift now." : null,
            missing.Count > 0 ? $"You have no current training in {string.Join(", ", missing)}." : null,
        }.Where(item => item is not null));
        return new SigningProblems(offShift, missing.Count > 0, text);
    }

    /// <summary>
    /// On a published shift or approved overtime, give or take the minutes allowed for handover. The roster says who should be
    /// working; the clock-in readings arrive later and cannot answer this.
    /// </summary>
    private static async Task<bool> OnShift(ApplicationDbContext context, Guid employee, int graceMinutes, DateTime now)
    {
        var (first, last) = (ShiftRoster.Utc(now).AddDays(-2), ShiftRoster.Utc(now).AddDays(2));
        var grace = TimeSpan.FromMinutes(graceMinutes);
        bool Covers(DateTime from, DateTime to) => from - grace <= now && now <= to + grace;

        var shifts = await context.ShiftAssignments.AsNoTracking()
            .Where(item => item.EmployeeId == employee && item.ScheduleDate >= first && item.ScheduleDate < last
                && item.ShiftSchedules.RosterStatus == RosterStatus.Published && item.ShiftSchedules.ScheduleStatus != ScheduleStatus.Cancelled)
            .Select(item => new { item.ScheduleDate, item.ShiftType.StartTime, item.ShiftType.EndTime }).ToListAsync();
        if (shifts.Select(item => new RosteredShift(item.ScheduleDate, item.StartTime, item.EndTime)).Any(item => Covers(item.Starts, item.Ends))) return true;

        var overtime = await context.OvertimeRequests.AsNoTracking()
            .Where(item => item.Status == OvertimeStatus.Approved && item.OvertimeDate >= first && item.OvertimeDate < last && item.Employees.Any(person => person.Id == employee))
            .Select(item => new { item.OvertimeDate, item.StartTime, item.EndTime }).ToListAsync();
        return overtime.Select(item => OvertimeHours.Period(item.OvertimeDate, item.StartTime, item.EndTime))
            .Any(period => period is { } time && Covers(time.From, time.To));
    }

    public static StepException New(Guid stepId, StepSigningAction action, Guid userId, SigningProblems problems, string reason, StepExceptionStatus status) => new()
    {
        Id = Guid.NewGuid(), ProductionActivityStepId = stepId, Action = action, UserId = userId, OffShift = problems.OffShift, Untrained = problems.Untrained,
        Problems = Short(problems.Text, 2000), Reason = reason.Trim(), Status = status,
    };

    public static Error TooLong(string text) => text?.Trim().Length > LongestReason
        ? Error.Validation("ProductionStep.Reason", $"Keep it under {LongestReason} characters.") : null;

    /// <summary>An exception for being off shift does not also excuse missing training.</summary>
    public static bool Covers(StepException item, SigningProblems problems) => (item.OffShift || !problems.OffShift) && (item.Untrained || !problems.Untrained);

    private static string NameOf(StepException item) => item.DecidedById is null ? "the system" : item.DecidedBy is null ? "a supervisor" : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}";

    private static void Log(ApplicationDbContext context, ProductionActivityStep step, Guid userId, string message, DateTime now) =>
        context.Set<ProductionActivityLog>().Add(new ProductionActivityLog
        {
            ProductionActivityId = step.ProductionActivityId, UserId = userId, Timestamp = now, Message = Short(message, 1000),
        });

    private static string Short(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";
}
