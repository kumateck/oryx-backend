using System.Globalization;
using APP.Extensions;
using APP.IRepository;
using APP.Services.Background;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.OvertimeRequests;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class OvertimeRequestRepository(
    ApplicationDbContext context,
    IMapper mapper,
    IBackgroundWorkerService backgroundWorkerService,
    IApprovalRepository approvalRepository
) : IOvertimeRequestRepository
{
    public async Task<Result<Guid>> CreateOvertimeRequest(CreateOvertimeRequest request)
    {
        var check = await Check(request, null);
        if (check.IsFailure) return check.Error;

        var overtimeRequestEntity = mapper.Map<OvertimeRequest>(request);
        overtimeRequestEntity.Employees = check.Value;

        await context.OvertimeRequests.AddAsync(overtimeRequestEntity);
        await context.SaveChangesAsync();

        await approvalRepository.CreateInitialApprovalsAsync(
            nameof(OvertimeRequest),
            overtimeRequestEntity.Id
        );

        backgroundWorkerService.EnqueueNotification(
            "New overtime request created",
            NotificationType.OvertimeRequest,
            relatedEntityType: nameof(OvertimeRequest), relatedEntityId: overtimeRequestEntity.Id, relatedEntityCode: overtimeRequestEntity.Code, relatedEntityStatus: overtimeRequestEntity.Status.ToString()
        );

        return overtimeRequestEntity.Id;
    }

    /// <summary>The checks a request must pass whether it is new or edited. Returns the employees it covers.</summary>
    private async Task<Result<List<Employee>>> Check(CreateOvertimeRequest request, Guid? editedId)
    {
        if (!IsValidTime(request.StartTime) || !IsValidTime(request.EndTime))
            return Error.Validation("OvertimeRequest.InvalidTimeFormat", "Start time and end time must be in 12-hour format.");

        var hours = OvertimeHours.Between(request.StartTime, request.EndTime);
        if (hours == 0)
            return Error.Validation("OvertimeRequest.NoDuration", "The end time must be different from the start time.");
        if (hours > OvertimeHours.LongestRequest)
            return Error.Validation("OvertimeRequest.TooLong",
                $"{request.StartTime} to {request.EndTime} is {hours:0.##} hours. One request can cover at most {OvertimeHours.LongestRequest:0} hours. Check AM and PM.");

        if (!await context.Departments.AnyAsync(d => d.Id == request.DepartmentId))
            return Error.Validation("Department.Invalid", "Invalid department.");

        var ids = (request.EmployeeIds ?? []).Distinct().ToList();
        if (ids.Count == 0) return Error.Validation("OvertimeRequest.NoEmployees", "Choose at least one employee.");

        var employees = await context.Employees.Where(e => ids.Contains(e.Id)).ToListAsync();
        if (employees.Count != ids.Count)
            return Error.Validation("OvertimeRequest.UnknownEmployee", "One or more of the chosen employees no longer exist.");
        var notActive = employees.Where(e => e.Status != EmployeeStatus.Active).ToList();
        if (notActive.Count != 0)
            return Error.Validation("OvertimeRequest.InactiveEmployee", $"These employees are not active: {Names(notActive)}");

        // Rejected and expired requests were never worked, so they leave the date free.
        var day = request.OvertimeDate.Date;
        var (before, after) = (day.AddDays(-1), day.AddDays(2));
        var others = await context.OvertimeRequests
            .AsNoTracking()
            .Where(o => o.Id != editedId && o.OvertimeDate >= before && o.OvertimeDate < after
                && (o.Status == OvertimeStatus.Pending || o.Status == OvertimeStatus.Approved)
                && o.Employees.Any(e => ids.Contains(e.Id)))
            .Select(o => new { o.OvertimeDate, o.StartTime, o.EndTime, Ids = o.Employees.Select(e => e.Id).ToList() })
            .ToListAsync();

        // One request a person a day, and work that runs past midnight may not run into the next day's request.
        var wanted = OvertimeHours.Period(day, request.StartTime, request.EndTime);
        var taken = others
            .Where(o => o.OvertimeDate.Date == day
                || (wanted is { } w && OvertimeHours.Period(o.OvertimeDate, o.StartTime, o.EndTime) is { } p && p.From < w.To && w.From < p.To))
            .SelectMany(o => o.Ids).ToHashSet();
        var clashing = employees.Where(e => taken.Contains(e.Id)).ToList();
        if (clashing.Count != 0)
            return Error.Validation("OvertimeRequest.DuplicateEntries",
                $"Overtime request already exists for the following employees on {day:yyyy-MM-dd}: {Names(clashing)}");

        return employees;
    }

    private static string Names(IEnumerable<Employee> employees) =>
        string.Join(", ", employees.Select(e => $"{e.FirstName} {e.LastName}"));

    private static bool IsValidTime(string input) =>
        DateTime.TryParseExact(input, "h:mm tt", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    public async Task<Result<Paginateable<IEnumerable<OvertimeRequestDto>>>> GetOvertimeRequests(
        int page,
        int pageSize,
        string searchQuery,
        OvertimeStatus? overtimeStatus = null,
        Guid? departmentId = null
    )
    {
        var query = context
            .OvertimeRequests.AsSplitQuery()
            .Include(o => o.Employees)
            .Include(o => o.Department)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            query = query.WhereSearch(searchQuery, ot => ot.StartTime);
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            if (Enum.TryParse<OvertimeStatus>(searchQuery, true, out var status))
            {
                query = query.Where(ot => ot.Status == status);
            }
        }

        if (departmentId.HasValue)
        {
            query = query.Where(ot => ot.DepartmentId == departmentId.Value);
        }

        if (overtimeStatus.HasValue)
        {
            query = query.Where(ot => ot.Status == overtimeStatus.Value);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<OvertimeRequestDto>
        );
    }

    public async Task<Result<OvertimeRequestDto>> GetOvertimeRequest(Guid id)
    {
        var overtimeRequest = await context
            .OvertimeRequests.AsSplitQuery()
            .Include(o => o.Department)
            .Include(o => o.Employees)
                .ThenInclude(o => o.Designation)
            .Include(o => o.CreatedBy)
            .FirstOrDefaultAsync(ot => ot.Id == id);

        return overtimeRequest is null
            ? Error.NotFound("OvertimeRequest.NotFound", "Overtime request is not found")
            : Result.Success(mapper.Map<OvertimeRequestDto>(overtimeRequest));
    }

    public async Task<Result> UpdateOvertimeRequest(Guid id, CreateOvertimeRequest request, Guid? actorId = null)
    {
        var overtimeRequest = await context
            .OvertimeRequests.AsSplitQuery()
            .Include(ot => ot.Employees)
            .Include(ot => ot.Approvals)
            .FirstOrDefaultAsync(ot => ot.Id == id);

        if (overtimeRequest is null)
        {
            return Error.NotFound("OvertimeRequest.NotFound", "Overtime request is not found");
        }

        if (overtimeRequest.Status != OvertimeStatus.Pending)
            return Error.Conflict("OvertimeRequest.InvalidStatus", "Only a pending overtime request can be edited.");
        if (overtimeRequest.Approvals.Any(a => a.Status == ApprovalStatus.Approved))
            return Error.Conflict("OvertimeRequest.PartlyApproved",
                "Someone has already approved this request, so it can no longer be edited. Delete it and submit a new one.");

        var check = await Check(request, id);
        if (check.IsFailure) return check.Error;

        mapper.Map(request, overtimeRequest);
        overtimeRequest.Employees = check.Value;

        context.OvertimeRequests.Update(overtimeRequest);
        await context.SaveChangesAsync();
        await APP.Services.Reviews.DocumentReviewGate.NoteEditAsync(context, "OvertimeRequest", id, actorId);
        return Result.Success();
    }

    public async Task<Result> DeleteOvertimeRequest(Guid id, Guid userId)
    {
        var overtimeRequest = await context.OvertimeRequests.FirstOrDefaultAsync(ot => ot.Id == id);
        if (overtimeRequest is null)
        {
            return Error.NotFound("OvertimeRequest.NotFound", "Overtime request is not found");
        }

        if (
            overtimeRequest.Status
            is OvertimeStatus.Approved
                or OvertimeStatus.Rejected
                or OvertimeStatus.Expired
        )
        {
            return Error.Validation(
                "OvertimeRequest.InvalidStatus",
                "Cannot delete an overtime request that has already been approved or rejected."
            );
        }

        overtimeRequest.DeletedAt = DateTime.UtcNow;
        overtimeRequest.LastDeletedById = userId;

        context.OvertimeRequests.Update(overtimeRequest);
        await context.SaveChangesAsync();
        return Result.Success();
    }
}
