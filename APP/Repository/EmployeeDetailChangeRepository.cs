using System.Linq.Expressions;
using APP.IRepository;
using APP.Services.Authorization;
using APP.Services.Background;
using APP.Services.Employees;
using APP.Utils;
using DOMAIN.Entities.EmployeeDetailChanges;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SHARED;

namespace APP.Repository;

public class EmployeeDetailChangeRepository(ApplicationDbContext context, IBackgroundWorkerService worker) : IEmployeeDetailChangeRepository
{
    private const int OwnShown = 50;

    public async Task<Result<MyDetailsDto>> GetMine(Guid actorId)
    {
        if (await Me(actorId) is not { } me) return new MyDetailsDto();
        var pay = (await Pay(me.Id)).FirstOrDefault();
        return new MyDetailsDto
        {
            IsEmployee = true, Name = $"{me.FirstName} {me.LastName}".Trim(), StaffNumber = me.StaffNumber, HasPay = pay is not null,
            Values = DetailFields.All.Select(rule => new DetailValueDto { Field = rule.Field, Kind = rule.Kind, Value = rule.Read(me, pay) }).ToList(),
            Requests = await context.EmployeeDetailChanges.AsNoTracking().Where(item => item.EmployeeId == me.Id)
                .OrderByDescending(item => item.CreatedAt).Take(OwnShown).Select(AsDto(actorId)).ToListAsync(),
        };
    }

    public async Task<Result<Guid>> Request(RequestDetailChangeRequest request, Guid actorId)
    {
        if (!Enum.IsDefined(request.Kind)) return Error.Validation("DetailChange.Kind", "Choose what to change.");
        if (request.MaritalStatus is { } married && !Enum.IsDefined(married)) return Error.Validation("DetailChange.MaritalStatus", "Choose a marital status.");
        var (reason, other) = (DetailFields.Clean(request.Reason), DetailFields.Clean(request.Other));
        if (reason?.Length > EmployeeDetailChange.LongestNote) return Error.Validation("DetailChange.Reason", $"Keep the reason under {EmployeeDetailChange.LongestNote + 1} characters.");
        if (other?.Length > EmployeeDetailChange.LongestOther) return Error.Validation("DetailChange.Other", $"Keep other changes under {EmployeeDetailChange.LongestOther + 1} characters.");
        // Free text is seen by everyone who handles personal details, so it is not taken with bank or identity numbers.
        if (other is not null && request.Kind != DetailChangeKind.Personal) return Error.Validation("DetailChange.Other", "Ask for other changes with your personal details.");

        await using var transaction = await Begin();
        if (await Me(actorId) is not { } me) return Error.Validation("DetailChange.NotEmployee", "Your login is not linked to an employee record. Ask HR to link it.");
        await Lock(me.Id);
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(PermissionKeys.CanRequestOwnDetailChange)) return Refused;
        if (await context.EmployeeDetailChanges.AnyAsync(item => item.EmployeeId == me.Id && item.Kind == request.Kind && item.Status == DetailChangeStatus.Waiting))
            return Error.Conflict("DetailChange.Waiting", $"You already asked to change your {DetailFields.Name(request.Kind)}. Take that request back to send a new one.");
        var pay = (await Pay(me.Id)).FirstOrDefault();
        if (request.Kind == DetailChangeKind.Bank && pay is null)
            return Error.Validation("DetailChange.NoPay", "HR has not set up your pay yet, so there is no account to change. Give your bank details to HR.");

        var lines = new List<EmployeeDetailChangeLine>();
        foreach (var rule in DetailFields.All.Where(rule => rule.Kind == request.Kind))
        {
            var (stored, asked) = (DetailFields.Clean(rule.Read(me, pay)), DetailFields.Clean(rule.Asked(request)));
            if (asked is null || asked == stored) continue;
            if (DetailFields.Problem(rule, asked) is { } problem) return Error.Validation($"DetailChange.{rule.Field}", problem);
            lines.Add(new EmployeeDetailChangeLine { Id = Guid.NewGuid(), Field = rule.Field, OldValue = stored, NewValue = asked });
        }
        if (lines.Count == 0 && other is null) return Error.Validation("DetailChange.Nothing", "Nothing is different from your record.");
        // A new bank with the old account number, or the reverse, would send the salary to an account that does not exist.
        if (lines.Any(line => line.Field == DetailField.BankName) && lines.All(line => line.Field != DetailField.BankAccountNumber))
            return Error.Validation("DetailChange.BankAccount", "Enter the account number at the new bank.");

        var change = new EmployeeDetailChange { Id = Guid.NewGuid(), EmployeeId = me.Id, Kind = request.Kind, Reason = reason, Other = other, Lines = lines, CreatedById = actorId };
        context.EmployeeDetailChanges.Add(change);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        await TellDeciders(change, me, actorId);
        return change.Id;
    }

    public async Task<Result> Withdraw(Guid id, Guid actorId)
    {
        await using var transaction = await Begin();
        if (await Find(id) is not { } change || change.Employee.UserId != actorId) return NotFound;
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(PermissionKeys.CanRequestOwnDetailChange)) return Refused;
        if (change.Status != DetailChangeStatus.Waiting) return Decided;
        (change.Status, change.DecidedAt, change.DecidedById) = (DetailChangeStatus.Withdrawn, DateTime.UtcNow, actorId);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }

    /// <summary>The requests whose details the reader may see. The rest are left out, not shown without values.</summary>
    public async Task<Result<Paginateable<IEnumerable<EmployeeDetailChangeDto>>>> GetChanges(DetailChangeStatus? status, int page, int pageSize, Guid actorId)
    {
        var kinds = DetailFields.Visible(await CurrentPermissionSet.Load(context, actorId));
        var query = context.EmployeeDetailChanges.AsNoTracking().Where(item => kinds.Contains(item.Kind) && (status == null || item.Status == status));
        // Those waiting longest come first; anything decided is read newest first.
        var ordered = status == DetailChangeStatus.Waiting ? query.OrderBy(item => item.CreatedAt) : query.OrderByDescending(item => item.CreatedAt);
        return await PaginationHelper.GetPaginatedResultAsync(ordered.ThenBy(item => item.Id).Select(AsDto(actorId)), Math.Max(page, 1), Math.Clamp(pageSize, 1, 100), item => item);
    }

    public async Task<Result> Approve(Guid id, DecideDetailChangeRequest request, Guid actorId)
    {
        var note = DetailFields.Clean(request.Note);
        if (note?.Length > EmployeeDetailChange.LongestNote) return LongNote;
        await using var transaction = await Begin();
        if (await Find(id) is not { } change) return NotFound;
        if (await MayDecide(change, PermissionKeys.CanApproveEmployeeDetailChange, actorId, DetailFields.KeysToApprove(change.Kind)) is { } refused) return refused;

        var employee = change.Employee;
        var pays = change.Kind == DetailChangeKind.Bank ? await Pay(employee.Id) : [];
        if (change.Kind == DetailChangeKind.Bank && pays.Count == 0)
            return Error.Conflict("DetailChange.NoPay", "This person's pay is no longer set up, so there is no account to change.");
        // The bank payment file reads the account when it is made, after the payroll was approved with the old one.
        if (change.Kind == DetailChangeKind.Bank && await context.Payslips.AnyAsync(slip => slip.EmployeeId == employee.Id && slip.PayrollRun.Status == PayrollRunStatus.Approved))
            return Error.Conflict("DetailChange.Paying", "An approved payroll is about to pay this person into the old account. Approve this once that payroll is marked as processed.");
        var moved = change.Lines.Select(line => (line, rule: DetailFields.Of(line.Field)))
            .Where(item => DetailFields.Clean(item.rule.Read(employee, pays.FirstOrDefault())) != item.line.OldValue).Select(item => item.rule.Label).ToList();
        if (moved.Count > 0)
            return Error.Conflict("DetailChange.Outdated", $"The {string.Join(" and the ", moved)} changed after this was asked for. Reject the request and ask for a new one.");
        if (await TakenBy(change) is { } taken) return taken;

        DetailFields.Apply(context, employee, change.Lines);
        foreach (var pay in pays) DetailFields.ApplyBank(pay, change.Lines);
        if (change.Lines.Any(line => line.Field is DetailField.FirstName or DetailField.LastName)
            && employee.UserId is { } userId && await context.Users.FirstOrDefaultAsync(user => user.Id == userId) is { } account)
            (account.FirstName, account.LastName) = (employee.FirstName, employee.LastName);
        Decide(change, DetailChangeStatus.Approved, note, actorId);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        await TellAsker(change, "was approved");
        return Result.Success();
    }

    public async Task<Result> Reject(Guid id, DecideDetailChangeRequest request, Guid actorId)
    {
        var note = DetailFields.Clean(request.Note);
        if (note is null) return Error.Validation("DetailChange.Note", "Say why the request is rejected.");
        if (note.Length > EmployeeDetailChange.LongestNote) return LongNote;
        await using var transaction = await Begin();
        if (await Find(id) is not { } change) return NotFound;
        // Turning a request down changes nothing, so seeing the details is enough.
        if (await MayDecide(change, PermissionKeys.CanRejectEmployeeDetailChange, actorId, [DetailFields.KeysToApprove(change.Kind)[0]]) is { } refused) return refused;
        Decide(change, DetailChangeStatus.Rejected, note, actorId);
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
        await TellAsker(change, "was rejected. Open My details to see why");
        return Result.Success();
    }

    private static void Decide(EmployeeDetailChange change, DetailChangeStatus status, string note, Guid actorId) =>
        (change.Status, change.DecisionNote, change.DecidedAt, change.DecidedById) = (status, note, DateTime.UtcNow, actorId);

    private async Task<Error> MayDecide(EmployeeDetailChange change, string key, Guid actorId, IReadOnlyList<string> also)
    {
        var grants = await CurrentPermissionSet.Load(context, actorId);
        if (!grants.Contains(key)) return Refused;
        if (!also.All(grants.Contains))
            return Error.Forbidden("DetailChange.Group", $"You need permission to change {DetailFields.Name(change.Kind)} to decide this request.");
        if (change.Employee.UserId == actorId) return Error.Forbidden("DetailChange.Own", "Somebody else must decide your own request.");
        return change.Status == DetailChangeStatus.Waiting ? null : Decided;
    }

    /// <summary>An identity number belongs to one person. Only the approver learns that somebody else holds it.</summary>
    private async Task<Error> TakenBy(EmployeeDetailChange change)
    {
        foreach (var line in change.Lines.Where(line => line.Field is DetailField.SsnitNumber or DetailField.GhanaCardNumber))
        {
            var value = line.NewValue.ToUpper();
            var card = line.Field == DetailField.GhanaCardNumber;
            var holder = await context.Employees.AsNoTracking().Where(item => item.Id != change.EmployeeId
                    && (card ? item.GhanaCardNumber != null && item.GhanaCardNumber.ToUpper() == value : item.SsnitNumber != null && item.SsnitNumber.ToUpper() == value))
                .Select(item => item.FirstName + " " + item.LastName).FirstOrDefaultAsync();
            if (holder is not null) return Error.Conflict("DetailChange.Taken", $"{holder} already has this {DetailFields.Of(line.Field).Label}.");
        }
        return null;
    }

    private Task<Employee> Me(Guid actorId) => context.Employees.AsNoTracking().FirstOrDefaultAsync(item => item.UserId == actorId);

    /// <summary>Pay that is still in force, or starts later, newest first. The first is the one salaries are paid from.</summary>
    private Task<List<EmployeeCompensation>> Pay(Guid employeeId)
    {
        var now = DateTime.UtcNow;
        return context.EmployeeCompensations.IgnoreAutoIncludes().Where(item => item.EmployeeId == employeeId && (item.EffectiveTo == null || item.EffectiveTo > now))
            .OrderBy(item => item.EffectiveTo != null).ThenByDescending(item => item.EffectiveFrom).ToListAsync();
    }

    /// <summary>The request with everything a decision needs, read after waiting for any other decision about the same person.</summary>
    private async Task<EmployeeDetailChange> Find(Guid id)
    {
        var employeeId = await context.EmployeeDetailChanges.Where(item => item.Id == id).Select(item => (Guid?)item.EmployeeId).FirstOrDefaultAsync();
        if (employeeId is not { } owner) return null;
        await Lock(owner);
        return await context.EmployeeDetailChanges.Include(item => item.Employee).Include(item => item.Lines).FirstOrDefaultAsync(item => item.Id == id);
    }

    private async Task<IDbContextTransaction> Begin() => context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;

    private async Task Lock(Guid employeeId)
    {
        if (context.Database.IsNpgsql())
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"detail-change:" + employeeId}, 0))");
    }

    /// <summary>Tells everyone who could approve it. The message names the group and never the values.</summary>
    private async Task TellDeciders(EmployeeDetailChange change, Employee me, Guid actorId)
    {
        var people = PermissionHolders.Query(context, [PermissionKeys.CanApproveEmployeeDetailChange]).Where(user => user.Id != actorId);
        foreach (var key in DetailFields.KeysToApprove(change.Kind))
        {
            var holders = PermissionHolders.Query(context, [key]).Select(user => user.Id);
            people = people.Where(user => holders.Contains(user.Id));
        }
        var told = await people.ToListAsync();
        if (told.Count > 0)
            worker.EnqueueNotification($"{me.FirstName} {me.LastName} asked to change their {DetailFields.Name(change.Kind)}.", NotificationType.EmployeeDetailChange,
                users: told, relatedEntityType: nameof(EmployeeDetailChange), relatedEntityId: change.Id, relatedEntityStatus: change.Status.ToString());
    }

    private async Task TellAsker(EmployeeDetailChange change, string outcome)
    {
        var asker = await context.Users.Where(user => user.Id == change.Employee.UserId).ToListAsync();
        if (asker.Count > 0)
            worker.EnqueueNotification($"Your request to change your {DetailFields.Name(change.Kind)} {outcome}.", NotificationType.OwnDetailChangeDecided,
                users: asker, relatedEntityType: nameof(EmployeeDetailChange), relatedEntityId: change.Id, relatedEntityStatus: change.Status.ToString());
    }

    private static readonly Error NotFound = Error.NotFound("DetailChange.NotFound", "Request not found.");
    private static readonly Error Refused = Error.Forbidden("DetailChange.Permission", "You do not have permission to do this.");
    private static readonly Error Decided = Error.Conflict("DetailChange.Decided", "This request was already decided or taken back.");
    private static readonly Error LongNote = Error.Validation("DetailChange.Note", $"Keep the note under {EmployeeDetailChange.LongestNote + 1} characters.");

    private static Expression<Func<EmployeeDetailChange, EmployeeDetailChangeDto>> AsDto(Guid actorId) => item => new EmployeeDetailChangeDto
    {
        Id = item.Id, EmployeeId = item.EmployeeId, StaffName = item.Employee.FirstName + " " + item.Employee.LastName, StaffNumber = item.Employee.StaffNumber,
        Department = item.Employee.Department == null ? null : item.Employee.Department.Name, Kind = item.Kind, Status = item.Status, Reason = item.Reason, Other = item.Other,
        RequestedAt = item.CreatedAt, DecidedAt = item.DecidedAt, DecisionNote = item.DecisionNote, IsMine = item.Employee.UserId == actorId,
        DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName,
        Lines = item.Lines.OrderBy(line => line.Field).Select(line => new EmployeeDetailChangeLineDto { Field = line.Field, OldValue = line.OldValue, NewValue = line.NewValue }).ToList(),
    };
}
