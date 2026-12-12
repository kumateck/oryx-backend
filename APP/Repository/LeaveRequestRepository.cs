using APP.Extensions;
using APP.IRepository;
using APP.Services.Background;
using APP.Services.Leave;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.Approvals;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveRequests;
using DOMAIN.Entities.LeaveTypes;
using DOMAIN.Entities.Notifications;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class LeaveRequestRepository(ApplicationDbContext context, IMapper mapper, IApprovalRepository approvalRepository, IBackgroundWorkerService backgroundWorkerService) : ILeaveRequestRepository

{
    private readonly LeaveLedger ledger = new(context);

    public async Task<Result<Guid>> CreateLeaveOrAbsenceRequest(CreateLeaveRequest request)
    {
        if (request.StartDate > request.EndDate)
            return Error.Validation("Request.InvalidDates", "Start date must be before end date.");

        var employee = await context.Employees
            .FirstOrDefaultAsync(e => e.Id == request.EmployeeId);

        if (employee is null)
            return Error.NotFound("Employee.NotFound", "Employee not found.");
        if (employee.Status == EmployeeStatus.Inactive)
            return Error.Validation("Employee.Inactive", "This employee has left, so leave cannot be requested for them.");

        var leaveType = await context.LeaveTypes.Include(l => l.Designations)
            .FirstOrDefaultAsync(l => l.Id == request.LeaveTypeId);

        if (leaveType is null &&
            request.RequestCategory is not (RequestCategory.OfficialDuty or RequestCategory.ExitPassRequest))
        {
            return Error.NotFound("LeaveType.NotFound", "Leave type not found.");
        }

        // ------------------------------------------------------------------
        // CATEGORY-SPECIFIC RULES
        // ------------------------------------------------------------------
        switch (request.RequestCategory)
        {
            case RequestCategory.AbsenceRequest:
            {
                if (string.IsNullOrWhiteSpace(request.ContactPerson) ||
                    string.IsNullOrWhiteSpace(request.ContactPersonNumber))
                {
                    return Error.Validation(
                        "AbsenceRequest.InvalidContactPerson",
                        "Contact person and contact person number are required."
                    );
                }

                break;
            }

            case RequestCategory.LeaveRequest:
            {
                if (string.IsNullOrWhiteSpace(request.ContactPerson) ||
                    string.IsNullOrWhiteSpace(request.ContactPersonNumber))
                {
                    return Error.Validation(
                        "LeaveRequest.InvalidContactPerson",
                        "Contact person and contact person number are required."
                    );
                }

                break;
            }

            case RequestCategory.ExitPassRequest:
                break;

            case RequestCategory.OfficialDuty:
            {
                if (employee.Type != EmployeeType.Permanent)
                {
                    return Error.Validation(
                        "OfficialDuty.InvalidEmployeeType",
                        "Only permanent staff can request official duty."
                    );
                }

                if (string.IsNullOrWhiteSpace(request.Destination))
                {
                    return Error.Validation(
                        "OfficialDuty.MissingDestination",
                        "Destination is required for official duty."
                    );
                }

                request.Justification ??= string.Empty;
                break;
            }

            default:
                return Error.Validation(
                    "RequestCategory.Invalid",
                    "Unknown request category."
                );
        }

        var entity = mapper.Map<LeaveRequest>(request);
        entity.Id = Guid.NewGuid();
        entity.RecallDate = null;
        entity.PaidDays = entity.UnpaidDays = 0;

        var saved = await Locked(employee.Id, async () =>
        {
            if (await CheckDates(request.RequestCategory, leaveType, employee, request.StartDate, request.EndDate, null) is { } problem) return problem;
            await context.LeaveRequests.AddAsync(entity);
            await ledger.Settle(entity, "Requested", DateTime.UtcNow);
            await approvalRepository.CreateInitialApprovalsAsync(nameof(LeaveRequest), entity.Id);
            return Result.Success();
        });
        if (saved.IsFailure) return saved.Error;

        backgroundWorkerService.EnqueueNotification(
            "New leave request created",
            NotificationType.LeaveRequest,
            relatedEntityType: nameof(LeaveRequest), relatedEntityId: entity.Id, relatedEntityStatus: entity.LeaveStatus.ToString()
        );

        return entity.Id;
    }
    
    /// <summary>
    /// Looks for another request that still holds any of these dates for the employee. Rejected, cancelled and expired
    /// requests free their dates, and a recall frees the days from the recall date. Leave already taken stays held, even
    /// after the daily job has marked it expired.
    /// </summary>
    private async Task<Error> FindClash(Guid employeeId, DateTime start, DateTime end, Guid? exceptId)
    {
        var category = await context.LeaveRequests
            .Where(l => l.EmployeeId == employeeId && l.Id != exceptId && l.StartDate <= end && l.EndDate >= start
                && (l.LeaveStatus == LeaveStatus.Pending
                    || l.LeaveStatus == LeaveStatus.Reapplied
                    || l.LeaveStatus == LeaveStatus.Approved
                    || (l.LeaveStatus == LeaveStatus.Expired && l.Approved)
                    || (l.LeaveStatus == LeaveStatus.Recalled && (l.RecallDate == null || l.RecallDate > start))))
            .OrderBy(l => l.RequestCategory)
            .Select(l => (RequestCategory?)l.RequestCategory)
            .FirstOrDefaultAsync();

        return category switch
        {
            null => null,
            RequestCategory.LeaveRequest => Error.Validation("Request.OverlapsLeave",
                "This employee already has leave, approved or waiting for approval, in the selected date range."),
            _ => Error.Validation("Request.Exists",
                "A request already exists for this employee within the selected date range."),
        };
    }

    /// <summary>
    /// The checks every new date passes, whether the request is created, changed or sent again: the length its category allows, no
    /// other request on the dates, a leave type the person may use and enough days left.
    /// </summary>
    private async Task<Error> CheckDates(RequestCategory category, LeaveType leaveType, Employee employee, DateTime start, DateTime end, Guid? requestId)
    {
        if (start > end) return Error.Validation("Request.InvalidDates", "Start date must be before end date.");
        if (await FindClash(employee.Id, start, end, requestId) is { } clash) return clash;
        if (category == RequestCategory.ExitPassRequest && start.Date != end.Date)
            return Error.Validation("ExitPassRequest.InvalidDates", "Exit pass must be for a single day.");
        if (!LeaveBook.Counts(category)) return null;

        var length = (await LeaveCalendar.Load(context)).Length(start, end);
        if (category == RequestCategory.AbsenceRequest && length > 2)
            return Error.Validation("AbsenceRequest.InvalidDuration", "Absence requests must be at most 2 days.");
        if (category == RequestCategory.LeaveRequest && length < 3)
            return Error.Validation("LeaveRequest.InvalidDuration", "Leave request must be at least 3 days long.");

        if (leaveType is null) return Error.NotFound("LeaveType.NotFound", "Leave type not found.");
        if (!leaveType.IsActive) return Error.Validation("LeaveType.Inactive", $"{leaveType.Name} is no longer in use.");
        if (leaveType.Designations is { Count: > 0 } designations && designations.All(d => d.Id != employee.DesignationId))
            return Error.Validation("LeaveType.Designation", $"{leaveType.Name} is not available to this employee's designation.");
        return await ledger.Check(employee, leaveType, start, end, requestId, DateTime.UtcNow);
    }

    /// <summary>Runs a change to somebody's leave in one transaction, while no other change to their leave can run.</summary>
    private async Task<Result> Locked(Guid employeeId, Func<Task<Result>> change)
    {
        await using var transaction = context.Database.IsRelational() && context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync()
            : null;
        await ledger.Lock(employeeId);
        var result = await change();
        if (result.IsSuccess && transaction is not null) await transaction.CommitAsync();
        return result;
    }

    public async Task<Result<Paginateable<IEnumerable<LeaveRequestDto>>>> GetLeaveRequests(int page, int pageSize, string searchQuery,
        LeaveStatus? status, RequestCategory? leaveCategory, Guid? departmentId)
    {
        var query = context.LeaveRequests
            .AsSplitQuery()
            .Include(l => l.LeaveType)
                .ThenInclude(l => l.Designations)
            .Include(l => l.Employee)
                .ThenInclude(l => l.Designation)
                .ThenInclude(l => l.Departments)
            .OrderByDescending(s => s.CreatedAt)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            query = query.WhereSearch(searchQuery,
                q => q.Employee.FirstName,
                q => q.Employee.LastName,
                q => q.Employee.FirstName + " " + q.Employee.LastName,
                q => q.Employee.Department.Name,
                q => q.LeaveType.Name);
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            if (Enum.TryParse<RequestCategory>(searchQuery, true, out var requestCategory))
            {
                query = query.Where(q => q.RequestCategory == requestCategory);
            }
        }

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            if (Enum.TryParse<LeaveStatus>(searchQuery, true, out var leaveStatus))
            {
                query = query.Where(q => q.LeaveStatus == leaveStatus);
            }
        }

        if (departmentId.HasValue)
        {
            query = query.Where(q => q.Employee.DepartmentId == departmentId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(s => s.LeaveStatus == status.Value);
        }

        if (leaveCategory.HasValue)
        {
            query = query.Where(q => q.RequestCategory == leaveCategory.Value);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<LeaveRequestDto>
        );
    }

    public async Task<Result<LeaveRequestDto>> GetLeaveRequest(Guid leaveRequestId)
    {
        var leaveRequest = await context.LeaveRequests
            .AsSplitQuery()
            .Include(l => l.LeaveType)
            .Include(l => l.Employee)
                .ThenInclude(l => l.Department)
            .Include(l => l.Employee)
                .ThenInclude(l => l.Designation)
            .FirstOrDefaultAsync(l => l.Id == leaveRequestId);

        if (leaveRequest is null) return Error.NotFound("LeaveRequest.NotFound", "Leave request not found");

        var dto = mapper.Map<LeaveRequestDto>(leaveRequest, opts => opts.Items[AppConstants.ModelType] = nameof(LeaveRequest));
        var policy = await LeavePolicy.Load(context);
        var totals = (await LeaveBook.Totals(context, policy, [leaveRequest.EmployeeId], LeaveYear.Of(leaveRequest.StartDate, policy.StartMonth)))
            .GetValueOrDefault(leaveRequest.EmployeeId, LeaveTotals.None);
        (dto.NumberOfDaysUsed, dto.LeaveBalance) = (totals.Used, totals.Balance);
        return dto;
    }

    public async Task<Result> UpdateLeaveRequest(Guid leaveRequestId, CreateLeaveRequest leaveRequest, Guid? actorId = null)
    {
        var existing = await context.LeaveRequests
            .Include(l => l.Employee).Include(l => l.Approvals)
            .FirstOrDefaultAsync(l => l.Id == leaveRequestId);

        if (existing is null) return Error.NotFound("LeaveRequest.NotFound", "Leave request not found");
        if (existing.LeaveStatus is not (LeaveStatus.Pending or LeaveStatus.Reapplied or LeaveStatus.Rejected))
            return Error.Validation("LeaveRequest.InvalidStatus", "Only a request that is waiting for approval or was rejected can be changed.");
        var waiting = existing.LeaveStatus != LeaveStatus.Rejected;
        if (waiting && existing.Approvals.Any(a => a.Status == ApprovalStatus.Approved))
            return Error.Validation("LeaveRequest.PartlyApproved", "Somebody has already approved this request. Reject it and apply again to change it.");
        if (leaveRequest.EmployeeId != existing.EmployeeId || leaveRequest.RequestCategory != existing.RequestCategory)
            return Error.Validation("LeaveRequest.Identity", "The employee and the kind of request cannot be changed. Make a new request instead.");

        var leaveType = leaveRequest.LeaveTypeId is null ? null
            : await context.LeaveTypes.Include(l => l.Designations).FirstOrDefaultAsync(l => l.Id == leaveRequest.LeaveTypeId);
        if (leaveType is null && (leaveRequest.LeaveTypeId is not null || LeaveBook.Counts(leaveRequest.RequestCategory)))
            return Error.NotFound("LeaveType.NotFound", "Leave type not found.");
        if (leaveRequest.StartDate > leaveRequest.EndDate)
            return Error.Validation("LeaveRequest.InvalidDates", "Start date must be before end date.");

        var saved = await Locked(existing.EmployeeId, async () =>
        {
            // A rejected request holds no days. Its dates are checked when it is sent again.
            if (waiting && await CheckDates(existing.RequestCategory, leaveType, existing.Employee, leaveRequest.StartDate, leaveRequest.EndDate, existing.Id) is { } problem)
                return problem;
            mapper.Map(leaveRequest, existing);
            await ledger.Settle(existing, "Request changed", DateTime.UtcNow);
            return Result.Success();
        });
        if (saved.IsFailure) return saved;
        await APP.Services.Reviews.DocumentReviewGate.NoteEditAsync(context, "LeaveRequest", leaveRequestId, actorId);
        return Result.Success();
    }

    /// <summary>
    /// Sends a rejected request back for approval with new dates. It passes the same checks as a new request and goes
    /// through every approval stage again.
    /// </summary>
    public async Task<Result> ReapplyLeaveRequest(Guid leaveRequestId, ReapplyLeaveRequest reapplyLeaveRequest, Guid? actorId = null)
    {
        var existing = await context.LeaveRequests
            .Include(l => l.Approvals)
            .Include(l => l.Employee)
            .Include(l => l.LeaveType).ThenInclude(l => l.Designations)
            .FirstOrDefaultAsync(l => l.Id == leaveRequestId
                                      && l.LeaveStatus == LeaveStatus.Rejected);

        if (existing == null)
            return Error.NotFound("Leave.Invalid", "Only rejected leave requests can be processed.");

        var (start, end) = (reapplyLeaveRequest.NewStartDate, reapplyLeaveRequest.NewEndDate);
        var saved = await Locked(existing.EmployeeId, async () =>
        {
            if (await CheckDates(existing.RequestCategory, existing.LeaveType, existing.Employee, start, end, existing.Id) is { } problem) return problem;

            existing.StartDate = start;
            existing.EndDate = end;
            existing.Justification = reapplyLeaveRequest.Justification;
            existing.LeaveStatus = LeaveStatus.Reapplied;
            existing.Approved = false;

            // The old stages end with the rejection. The decisions themselves stay in the approval log.
            context.LeaveRequestApprovals.RemoveRange(existing.Approvals);
            existing.Approvals = [];
            // The rejection gave the days back, so they are taken again for the new dates.
            await ledger.Settle(existing, "Applied again", DateTime.UtcNow);
            await approvalRepository.CreateInitialApprovalsAsync(nameof(LeaveRequest), existing.Id, actorId);
            return Result.Success();
        });
        if (saved.IsFailure) return saved;

        backgroundWorkerService.EnqueueNotification(
            "Rejected leave request submitted again",
            NotificationType.LeaveRequest,
            relatedEntityType: nameof(LeaveRequest), relatedEntityId: existing.Id, relatedEntityStatus: existing.LeaveStatus.ToString()
        );
        return Result.Success();
    }

    /// <summary>Ends leave that is under way. The recall date is the first day back at work, and the days from it are given back.</summary>
    public async Task<Result> SubmitLeaveRecallRequest(CreateLeaveRecallRequest request)
    {
        var today = DateTime.UtcNow.Date;
        var leave = await context.LeaveRequests
            .Where(l => l.EmployeeId == request.EmployeeId && l.LeaveStatus == LeaveStatus.Approved && l.StartDate < today.AddDays(1) && l.EndDate >= today
                && l.RequestCategory != RequestCategory.ExitPassRequest && (request.LeaveRequestId == null || l.Id == request.LeaveRequestId))
            .OrderBy(l => l.StartDate).FirstOrDefaultAsync();

        if (leave is null)
            return Error.Validation("LeaveRecall.Invalid", "You can only recall an approved leave that is currently ongoing.");
        var recalled = DateTime.SpecifyKind(request.RecallDate.Date, DateTimeKind.Utc);
        if (recalled < leave.StartDate.Date || recalled > leave.EndDate.Date)
            return Error.Validation("LeaveRecall.Invalid", "Recall date must fall within the leave period.");

        return await Locked(leave.EmployeeId, async () =>
        {
            leave.LeaveStatus = LeaveStatus.Recalled;
            leave.RecallDate = recalled;
            leave.RecallReason = request.RecallReason;
            await ledger.Settle(leave, $"Recalled to work on {recalled:d MMM yyyy}", DateTime.UtcNow);
            return Result.Success();
        });
    }

    public async Task<Result> DeleteLeaveRequest(Guid leaveRequestId, Guid userId)
    {
        var leave = await context.LeaveRequests.FirstOrDefaultAsync(l => l.Id == leaveRequestId);
        if (leave is null) return Error.NotFound("LeaveRequest.NotFound", "Leave request not found");
        if (leave.StartDate.Date <= DateTime.UtcNow.Date && LeaveBook.Stands(leave) && leave.Approved)
            return Error.Validation("LeaveRequest.Taken", "Approved leave that has started stays on record. Recall the employee instead.");

        return await Locked(leave.EmployeeId, async () =>
        {
            leave.DeletedAt = DateTime.UtcNow;
            leave.LastDeletedById = userId;
            await ledger.Settle(leave, "Request deleted", DateTime.UtcNow);
            return Result.Success();
        });
    }

    public async Task<Result> CancelLeaveRequest(Guid leaveRequestId)
    {
        var missing = Error.NotFound("LeaveRequest.NotFound", "Leave request not found.");
        var employeeId = await context.LeaveRequests.Where(l => l.Id == leaveRequestId).Select(l => (Guid?)l.EmployeeId).FirstOrDefaultAsync();
        if (employeeId is null) return missing;

        return await Locked(employeeId.Value, async () =>
        {
            var leave = await context.LeaveRequests.Include(l => l.Approvals).FirstOrDefaultAsync(l => l.Id == leaveRequestId);
            if (leave is null) return missing;
            if (Waiting(leave)) return await TakeBack(leave, "Request cancelled by HR");
            if (leave.LeaveStatus != LeaveStatus.Approved)
                return Error.Conflict("LeaveRequest.Decided", "Only a waiting or approved request can be cancelled.");
            if (leave.StartDate.Date <= DateTime.UtcNow.Date)
                return Error.Validation("LeaveRequest.CannotCancel", "Approved leave can be cancelled only before it starts. Recall the employee instead.");

            leave.LeaveStatus = LeaveStatus.Cancelled;
            await ledger.Settle(leave, "Leave cancelled", DateTime.UtcNow);
            return Result.Success();
        });
    }

    private static bool Waiting(LeaveRequest leave) => leave.LeaveStatus is LeaveStatus.Pending or LeaveStatus.Reapplied;

    /// <summary>Ends a request nobody has finished deciding: its days go back and nobody is asked to decide it any more.</summary>
    private async Task<Result> TakeBack(LeaveRequest leave, string reason)
    {
        leave.LeaveStatus = LeaveStatus.Cancelled;
        context.LeaveRequestApprovals.RemoveRange(leave.Approvals.Where(stage => stage.Status == ApprovalStatus.Pending));
        await ledger.Settle(leave, reason, DateTime.UtcNow);
        return Result.Success();
    }
}
