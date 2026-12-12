using APP.IRepository;
using APP.Services.Background;
using APP.Services.Shifts;
using APP.Utils;
using DOMAIN.Entities.Base;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.ShiftHandovers;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Repository;

/// <summary>
/// What each shift leaves for the next. People work on the handovers of their own department; one person signs it over and
/// a different person receives it.
/// </summary>
public class ShiftHandoverRepository(ApplicationDbContext context, IBackgroundWorkerService backgroundWorkerService, ICurrentUserService currentUser)
    : IShiftHandoverRepository
{
    private const int LongestNote = 4000;

    private static readonly Error NotFound = Error.NotFound("ShiftHandover.NotFound", "Shift handover not found.");
    private static readonly Error Signed = Error.Conflict("ShiftHandover.Signed", "This handover is already signed, so it can no longer be changed.");

    public async Task<Result<Paginateable<IEnumerable<ShiftHandoverListDto>>>> GetHandovers(int page, int pageSize, ShiftHandoverStatus? status)
    {
        var planner = await Planner();
        // A handover stays readable when its line, shift or product is later deleted.
        var query = context.ShiftHandovers.IgnoreQueryFilters().AsNoTracking().Where(item => item.DeletedAt == null);
        if (!planner.AllDepartments) query = query.Where(item => planner.Departments.Contains(item.DepartmentId));
        if (status is { } wanted) query = query.Where(item => item.Status == wanted);
        return await PaginationHelper.GetPaginatedResultAsync(
            query.OrderByDescending(item => item.Date).ThenByDescending(item => item.OutgoingShiftType.StartTime).ThenBy(item => item.ShiftCategory.Name)
                .Select(item => new ShiftHandoverListDto
                {
                    Id = item.Id, DepartmentName = item.Department.Name, LineName = item.ShiftCategory.Name, Date = item.Date,
                    OutgoingShift = item.OutgoingShiftType.ShiftName, IncomingShift = item.IncomingShiftType.ShiftName, Status = item.Status,
                    HandedOverBy = item.HandedOverBy == null ? null : item.HandedOverBy.FirstName + " " + item.HandedOverBy.LastName,
                    ReceivedBy = item.ReceivedBy == null ? null : item.ReceivedBy.FirstName + " " + item.ReceivedBy.LastName,
                    OpenBatches = item.Batches.Count,
                }), page, pageSize, item => item);
    }

    public async Task<Result<ShiftHandoverDto>> GetHandover(Guid id)
    {
        var me = currentUser.UserId;
        var handover = await context.ShiftHandovers.IgnoreQueryFilters().AsNoTracking().AsSplitQuery()
            .Where(item => item.Id == id && item.DeletedAt == null).Select(item => new ShiftHandoverDto
        {
            Id = item.Id, DepartmentId = item.DepartmentId, DepartmentName = item.Department.Name, ShiftCategoryId = item.ShiftCategoryId,
            LineName = item.ShiftCategory.Name, Date = item.Date, OutgoingShiftTypeId = item.OutgoingShiftTypeId, OutgoingShift = item.OutgoingShiftType.ShiftName,
            IncomingShiftTypeId = item.IncomingShiftTypeId, IncomingShift = item.IncomingShiftType.ShiftName, Status = item.Status,
            WorkDone = item.WorkDone, Problems = item.Problems, Equipment = item.Equipment, Safety = item.Safety,
            HandedOverBy = item.HandedOverBy == null ? null : item.HandedOverBy.FirstName + " " + item.HandedOverBy.LastName, HandedOverAt = item.HandedOverAt,
            ReceivedBy = item.ReceivedBy == null ? null : item.ReceivedBy.FirstName + " " + item.ReceivedBy.LastName, ReceivedAt = item.ReceivedAt,
            ReceivedComment = item.ReceivedComment, OpenBatches = item.Batches.Count, IsOwn = item.HandedOverById != null && item.HandedOverById == me,
            Batches = item.Batches.OrderBy(batch => batch.ProductionActivity.ProductionScheduleProduct.BatchNumber).Select(batch => new ShiftHandoverBatchDto
            {
                ProductionActivityId = batch.ProductionActivityId, BatchNumber = batch.ProductionActivity.ProductionScheduleProduct.BatchNumber,
                ProductName = batch.ProductionActivity.ProductionScheduleProduct.Product.Name, StepName = batch.StepName, Note = batch.Note,
            }).ToList(),
        }).FirstOrDefaultAsync();
        if (handover is null || !(await Planner()).Covers(handover.DepartmentId)) return NotFound;
        return handover;
    }

    /// <summary>Everything the form needs, so a supervisor does not also need the keys for shift settings and batches.</summary>
    public async Task<Result<HandoverOptionsDto>> GetOptions()
    {
        var planner = await Planner();
        var departments = await context.Departments.AsNoTracking().Where(item => planner.AllDepartments || planner.Departments.Contains(item.Id))
            .OrderBy(item => item.Name).Select(item => new HandoverDepartmentDto { Id = item.Id, Name = item.Name }).ToListAsync();
        var ids = departments.Select(item => item.Id).ToList();
        var open = await context.ProductionActivities.AsNoTracking()
            .Where(item => item.Status == ProductionStatus.InProgress && !item.ProductionScheduleProduct.Cancelled
                && item.ProductionScheduleProduct.Product.DepartmentId != null && ids.Contains(item.ProductionScheduleProduct.Product.DepartmentId.Value))
            .OrderBy(item => item.ProductionScheduleProduct.BatchNumber)
            .Select(item => new
            {
                Department = item.ProductionScheduleProduct.Product.DepartmentId,
                Batch = new OpenBatchDto
                {
                    ProductionActivityId = item.Id, BatchNumber = item.ProductionScheduleProduct.BatchNumber, ProductName = item.ProductionScheduleProduct.Product.Name,
                    StepName = item.Steps.Where(step => step.CompletedAt == null).OrderBy(step => step.Order).Select(step => step.Operation.Name).FirstOrDefault(),
                },
            }).ToListAsync();
        foreach (var department in departments) department.OpenBatches = open.Where(item => item.Department == department.Id).Select(item => item.Batch).ToList();
        return new HandoverOptionsDto
        {
            Departments = departments,
            Lines = await context.ShiftCategories.AsNoTracking().OrderBy(item => item.Name).Select(item => new HandoverChoiceDto { Id = item.Id, Name = item.Name }).ToListAsync(),
            Shifts = await context.ShiftTypes.AsNoTracking().OrderBy(item => item.StartTime).Select(item => new HandoverChoiceDto { Id = item.Id, Name = item.ShiftName }).ToListAsync(),
        };
    }

    public async Task<Result<Guid>> CreateHandover(SaveShiftHandoverRequest request)
    {
        if (await Problem(request, null) is { } problem) return problem;
        var handover = new ShiftHandover { Id = Guid.NewGuid() };
        await Fill(handover, request);
        context.ShiftHandovers.Add(handover);
        var saved = await Save(Signed);
        return saved.IsFailure ? saved.Error : handover.Id;
    }

    public async Task<Result> UpdateHandover(Guid id, SaveShiftHandoverRequest request)
    {
        var handover = await Find(id);
        if (handover is null) return NotFound;
        if (handover.Status != ShiftHandoverStatus.Draft) return Signed;
        if (await Problem(request, id) is { } problem) return problem;
        await Fill(handover, request);
        return await Save(Signed);
    }

    public async Task<Result> DeleteHandover(Guid id, Guid userId)
    {
        var handover = await Find(id);
        if (handover is null) return NotFound;
        if (handover.Status != ShiftHandoverStatus.Draft) return Signed;
        handover.DeletedAt = DateTime.UtcNow;
        handover.LastDeletedById = userId;
        return await Save(Signed);
    }

    public async Task<Result> HandOver(Guid id)
    {
        var handover = await Find(id);
        if (handover is null) return NotFound;
        if (handover.Status != ShiftHandoverStatus.Draft) return Signed;
        if (string.IsNullOrWhiteSpace(handover.WorkDone)) return Error.Validation("ShiftHandover.WorkDone", "Write what was done on the shift first.");
        handover.Status = ShiftHandoverStatus.HandedOver;
        handover.HandedOverById = currentUser.UserId;
        handover.HandedOverAt = DateTime.UtcNow;
        var saved = await Save(Signed);
        if (saved.IsFailure) return saved;

        var line = await context.ShiftCategories.Where(item => item.Id == handover.ShiftCategoryId).Select(item => item.Name).FirstOrDefaultAsync();
        var shift = await context.ShiftTypes.Where(item => item.Id == handover.IncomingShiftTypeId).Select(item => item.ShiftName).FirstOrDefaultAsync();
        var receivers = (await ShiftPlanner.Holders(context, PermissionKeys.CanReceiveShiftHandover, handover.DepartmentId))
            .Where(user => user.Id != currentUser.UserId).ToList();
        if (receivers.Count > 0)
            backgroundWorkerService.EnqueueNotification($"{line} is handed over to the {shift} shift. Read the notes and receive it.", NotificationType.ShiftHandover,
                users: receivers, relatedEntityType: nameof(ShiftHandover), relatedEntityId: handover.Id, relatedEntityStatus: handover.Status.ToString());
        return Result.Success();
    }

    public async Task<Result> Receive(Guid id, ReceiveShiftHandoverRequest request)
    {
        if (request?.Comment?.Trim().Length > 2000) return Error.Validation("ShiftHandover.Comment", "Keep the comment under 2000 characters.");
        var handover = await Find(id);
        if (handover is null) return NotFound;
        if (handover.Status == ShiftHandoverStatus.Draft) return Error.Conflict("ShiftHandover.Draft", "This handover is not signed over yet.");
        if (handover.Status == ShiftHandoverStatus.Received) return Received;
        if (handover.HandedOverById == currentUser.UserId) return Error.Forbidden("ShiftHandover.Own", "You handed this over, so someone else must receive it.");
        handover.Status = ShiftHandoverStatus.Received;
        handover.ReceivedById = currentUser.UserId;
        handover.ReceivedAt = DateTime.UtcNow;
        handover.ReceivedComment = Clean(request?.Comment);
        return await Save(Received);
    }

    private static readonly Error Exists = Error.Conflict("ShiftHandover.Exists", "There is already a handover from this shift on this line and day.");
    private static readonly Error Received = Error.Conflict("ShiftHandover.Received", "This handover was already received.");

    private Task<ShiftPlanner> Planner() => ShiftPlanner.Load(context, currentUser.UserId);

    /// <summary>The handover when it belongs to a department the person works on.</summary>
    private async Task<ShiftHandover> Find(Guid id)
    {
        var handover = await context.ShiftHandovers.Include(item => item.Batches).FirstOrDefaultAsync(item => item.Id == id);
        return handover is not null && (await Planner()).Covers(handover.DepartmentId) ? handover : null;
    }

    private async Task<Error> Problem(SaveShiftHandoverRequest request, Guid? id)
    {
        if (!(await Planner()).Covers(request.DepartmentId)) return Error.Forbidden("ShiftHandover.OtherDepartment", "You can write handovers only for your own department.");
        if (!await context.ShiftCategories.AnyAsync(item => item.Id == request.ShiftCategoryId)) return Error.Validation("ShiftHandover.Line", "Choose a line or room.");
        if (request.OutgoingShiftTypeId == request.IncomingShiftTypeId) return Error.Validation("ShiftHandover.Shifts", "Choose two different shifts.");
        if (await context.ShiftTypes.CountAsync(item => item.Id == request.OutgoingShiftTypeId || item.Id == request.IncomingShiftTypeId) != 2)
            return Error.Validation("ShiftHandover.Shifts", "Choose the shift that is leaving and the one coming in.");
        var day = ShiftRoster.Utc(request.Date);
        if (day > ShiftRoster.Utc(DateTime.UtcNow)) return Error.Validation("ShiftHandover.Date", "Choose today or an earlier day.");
        if (new[] { request.WorkDone, request.Problems, request.Equipment, request.Safety }.Any(text => text?.Trim().Length > LongestNote))
            return Error.Validation("ShiftHandover.Notes", $"Keep each note under {LongestNote} characters.");

        request.Batches = (request.Batches ?? []).DistinctBy(item => item.ProductionActivityId).ToList();
        if (request.Batches.Any(item => item.Note?.Trim().Length > 2000)) return Error.Validation("ShiftHandover.Notes", "Keep the note on a batch under 2000 characters.");
        var batches = request.Batches.Select(item => item.ProductionActivityId).ToList();
        if (await context.ProductionActivities.CountAsync(item => batches.Contains(item.Id) && item.ProductionScheduleProduct.Product.DepartmentId == request.DepartmentId) != batches.Count)
            return Error.Validation("ShiftHandover.Batches", "One or more of the batches are not in this department.");

        return await context.ShiftHandovers.AnyAsync(item => item.DepartmentId == request.DepartmentId && item.ShiftCategoryId == request.ShiftCategoryId
                && item.Date == day && item.OutgoingShiftTypeId == request.OutgoingShiftTypeId && item.Id != id)
            ? Exists : null;
    }

    private async Task Fill(ShiftHandover handover, SaveShiftHandoverRequest request)
    {
        handover.DepartmentId = request.DepartmentId;
        handover.ShiftCategoryId = request.ShiftCategoryId;
        handover.Date = ShiftRoster.Utc(request.Date);
        handover.OutgoingShiftTypeId = request.OutgoingShiftTypeId;
        handover.IncomingShiftTypeId = request.IncomingShiftTypeId;
        (handover.WorkDone, handover.Problems) = (Clean(request.WorkDone), Clean(request.Problems));
        (handover.Equipment, handover.Safety) = (Clean(request.Equipment), Clean(request.Safety));

        var ids = request.Batches.Select(item => item.ProductionActivityId).ToList();
        var steps = await context.ProductionActivities.Where(item => ids.Contains(item.Id))
            .Select(item => new { item.Id, Step = item.Steps.Where(step => step.CompletedAt == null).OrderBy(step => step.Order).Select(step => step.Operation.Name).FirstOrDefault() })
            .ToDictionaryAsync(item => item.Id, item => item.Step);
        context.ShiftHandoverBatches.RemoveRange(handover.Batches);
        context.ShiftHandoverBatches.AddRange(request.Batches.Select(item => new ShiftHandoverBatch
        {
            Id = Guid.NewGuid(), ShiftHandoverId = handover.Id, ProductionActivityId = item.ProductionActivityId, StepName = steps[item.ProductionActivityId], Note = Clean(item.Note),
        }));
    }

    /// <summary>Two people can sign at the same moment. The second is told instead of replacing the first.</summary>
    private async Task<Result> Save(Error changed)
    {
        try
        {
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException) { return changed; }
        catch (DbUpdateException error) when (error.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation }) { return Exists; }
    }

    private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
