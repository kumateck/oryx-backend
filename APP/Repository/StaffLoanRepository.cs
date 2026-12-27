using APP.IRepository;
using APP.Services.Authorization;
using APP.Services.Background;
using APP.Services.Employees;
using APP.Services.StaffLoans;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Notifications;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.StaffLoans;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SHARED;

namespace APP.Repository;

/// <summary>Asking for a loan or an advance and deciding it. One person approves and another pays it out.</summary>
public partial class StaffLoanRepository(ApplicationDbContext context, IBackgroundWorkerService worker) : IStaffLoanRepository
{
    private const decimal LargestAmount = 10_000_000;

    public Task<Result<Guid>> Ask(AskStaffLoanRequest request, Guid actorId) => Add(request, null, actorId);

    public Task<Result<Guid>> Create(CreateStaffLoanRequest request, Guid actorId) => Add(request, request.EmployeeId, actorId);

    /// <param name="employeeId">Null when the signed-in person asks for themselves.</param>
    private async Task<Result<Guid>> Add(AskStaffLoanRequest request, Guid? employeeId, Guid actorId)
    {
        if (!Enum.IsDefined(request.Kind)) return Error.Validation("StaffLoan.Kind", "Choose a loan or an advance.");
        if (!IsMoney(request.Amount)) return BadAmount;
        var reason = Clean(request.Reason);
        if (reason is null || reason.Length > StaffLoan.LongestNote) return Error.Validation("StaffLoan.Reason", $"Say what it is for in up to {StaffLoan.LongestNote} characters.");
        var months = request.Kind == StaffLoanKind.Advance ? 1 : request.Months;
        if (months is < 1 or > 120) return Error.Validation("StaffLoan.Months", "Enter how many months it is repaid over.");

        await using var transaction = await Begin();
        var person = await context.Employees.AsNoTracking().FirstOrDefaultAsync(item => employeeId == null ? item.UserId == actorId : item.Id == employeeId);
        if (person is null)
            return employeeId is null ? Error.Validation("StaffLoan.NotEmployee", "Your login is not linked to an employee record. Ask HR to link it.") : Error.NotFound("Employee.NotFound", "Employee not found.");
        await Lock(person.Id);
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(employeeId is null ? PermissionKeys.CanRequestOwnLoan : PermissionKeys.CanCreateStaffLoan)) return Refused;
        if (employeeId is not null && person.UserId == actorId) return Error.Forbidden("StaffLoan.Own", "Ask for your own loan on My loans.");
        if ((await StaffLoanLimits.For(context, person)).Problem(request.Kind, request.Amount, months) is { } problem) return problem;

        var loan = new StaffLoan { Id = Guid.NewGuid(), EmployeeId = person.Id, Kind = request.Kind, Amount = request.Amount, Months = months, Reason = reason, CreatedById = actorId };
        context.StaffLoans.Add(loan);
        await Save(transaction);
        await Tell(PermissionKeys.CanApproveStaffLoan, loan, $"{person.FirstName} {person.LastName}'s request for {A(loan)} waits for a decision.", [actorId, person.UserId]);
        return loan.Id;
    }

    public async Task<Result> Withdraw(Guid id, Guid actorId)
    {
        await using var transaction = await Begin();
        if (await Find(id) is not { } loan || loan.Employee.UserId != actorId) return NotFound;
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(PermissionKeys.CanRequestOwnLoan)) return Refused;
        if (loan.Status != StaffLoanStatus.Waiting) return Error.Conflict("StaffLoan.Decided", "This request was already decided.");
        Close(loan, StaffLoanStatus.Cancelled, "Taken back by the employee.", actorId);
        await Save(transaction);
        return Result.Success();
    }

    public async Task<Result> Approve(Guid id, DecideStaffLoanRequest request, Guid actorId)
    {
        var note = Clean(request.Note);
        if (note?.Length > StaffLoan.LongestNote) return LongNote;
        await using var transaction = await Begin();
        if (await Find(id) is not { } loan) return NotFound;
        if (await MayDo(loan, PermissionKeys.CanApproveStaffLoan, StaffLoanStatus.Waiting, actorId) is { } refused) return refused;
        if (loan.CreatedById == actorId) return Error.Forbidden("StaffLoan.OwnEntry", "You entered this request, so another person must approve it.");
        // The salary, the other loans or the limits can have changed since it was asked for.
        if ((await StaffLoanLimits.For(context, loan.Employee, loan.Id)).Problem(loan.Kind, loan.Amount, loan.Months) is { } problem) return problem;
        (loan.Status, loan.DecidedAt, loan.DecidedById, loan.DecisionNote) = (StaffLoanStatus.Approved, DateTime.UtcNow, actorId, note);
        await Save(transaction);
        await Tell(PermissionKeys.CanPayOutStaffLoan, loan, $"{loan.Employee.FirstName} {loan.Employee.LastName}'s {StaffLoanLimits.Name(loan.Kind)} is approved and can be paid out.", [actorId, loan.Employee.UserId]);
        await TellOwner(loan, "was approved");
        return Result.Success();
    }

    public async Task<Result> Reject(Guid id, DecideStaffLoanRequest request, Guid actorId)
    {
        if (Reason(request.Note) is { } invalid) return invalid;
        await using var transaction = await Begin();
        if (await Find(id) is not { } loan) return NotFound;
        if (await MayDo(loan, PermissionKeys.CanRejectStaffLoan, StaffLoanStatus.Waiting, actorId) is { } refused) return refused;
        (loan.Status, loan.DecidedAt, loan.DecidedById, loan.DecisionNote) = (StaffLoanStatus.Rejected, DateTime.UtcNow, actorId, Clean(request.Note));
        await Save(transaction);
        await TellOwner(loan, "was rejected. Open My loans to see why");
        return Result.Success();
    }

    /// <summary>Stops a loan that is not paid out yet.</summary>
    public async Task<Result> Cancel(Guid id, DecideStaffLoanRequest request, Guid actorId)
    {
        if (Reason(request.Note) is { } invalid) return invalid;
        await using var transaction = await Begin();
        if (await Find(id) is not { } loan) return NotFound;
        if (await MayDo(loan, PermissionKeys.CanCancelStaffLoan, loan.Status == StaffLoanStatus.Waiting ? StaffLoanStatus.Waiting : StaffLoanStatus.Approved, actorId) is { } refused) return refused;
        Close(loan, StaffLoanStatus.Cancelled, Clean(request.Note), actorId);
        await Save(transaction);
        await TellOwner(loan, "was cancelled. Open My loans to see why");
        return Result.Success();
    }

    public async Task<Result<StaffLoanRulesDto>> GetRules() => AsDto(await StaffLoanBook.Rules(context));

    public async Task<Result> SaveRules(StaffLoanRulesDto request, Guid actorId)
    {
        static bool Within(decimal value, decimal most) => value >= 0 && value <= most && decimal.Round(value, 2) == value;
        if (!Within(request.LoanMonthsOfSalary, 60)) return Error.Validation("StaffLoanRules.Loan", "Enter the largest loan in months of salary, 0 to 60. 0 stops new loans.");
        if (request.LongestMonths is < 1 or > 120) return Error.Validation("StaffLoanRules.Months", "Enter the longest time to repay, 1 to 120 months.");
        if (!Within(request.AdvancePercent, 100)) return Error.Validation("StaffLoanRules.Advance", "Enter the largest advance as a percentage, 0 to 100. 0 stops new advances.");
        if (request.MonthlyPercent == 0 || !Within(request.MonthlyPercent, 100)) return Error.Validation("StaffLoanRules.Monthly", "Enter the most taken in a month as a percentage, up to 100.");
        if (request.ServiceMonths is < 0 or > 120) return Error.Validation("StaffLoanRules.Service", "Enter how long somebody must have worked here, 0 to 120 months.");
        await using var transaction = await Begin();
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(PermissionKeys.CanManageStaffLoanRules)) return Refused;
        var rules = await StaffLoanBook.Rules(context);
        if (rules.Id == Guid.Empty) context.StaffLoanRules.Add(rules);
        (rules.LoanMonthsOfSalary, rules.LongestMonths, rules.AdvancePercent, rules.MonthlyPercent, rules.ServiceMonths) =
            (request.LoanMonthsOfSalary, request.LongestMonths, request.AdvancePercent, request.MonthlyPercent, request.ServiceMonths);
        await Save(transaction);
        return Result.Success();
    }

    /// <summary>Nobody handles their own loan, whatever they are allowed to do for others.</summary>
    private async Task<Error> MayDo(StaffLoan loan, string key, StaffLoanStatus status, Guid actorId)
    {
        if (!(await CurrentPermissionSet.Load(context, actorId)).Contains(key)) return Refused;
        if (loan.Employee.UserId == actorId) return Error.Forbidden("StaffLoan.Own", "Somebody else must handle your own loan.");
        return loan.Status == status ? null : Error.Conflict("StaffLoan.Status", "This loan has moved on since you opened it. Refresh and look again.");
    }

    private static void Close(StaffLoan loan, StaffLoanStatus status, string reason, Guid actorId) =>
        (loan.Status, loan.ClosedAt, loan.ClosedById, loan.CloseReason) = (status, DateTime.UtcNow, actorId, reason);

    /// <summary>Read after waiting for any other change to the same person's loans.</summary>
    private async Task<StaffLoan> Find(Guid id)
    {
        var owner = await context.StaffLoans.Where(item => item.Id == id).Select(item => (Guid?)item.EmployeeId).FirstOrDefaultAsync();
        if (owner is not { } employeeId) return null;
        await Lock(employeeId);
        return await context.StaffLoans.Include(item => item.Employee).Include(item => item.Repayments).FirstOrDefaultAsync(item => item.Id == id);
    }

    private async Task<IDbContextTransaction> Begin() => context.Database.IsRelational() ? await context.Database.BeginTransactionAsync() : null;

    private async Task Lock(Guid employeeId)
    {
        if (context.Database.IsNpgsql())
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"staff-loan:" + employeeId}, 0))");
    }

    private async Task Save(IDbContextTransaction transaction)
    {
        await context.SaveChangesAsync();
        if (transaction is not null) await transaction.CommitAsync();
    }

    /// <summary>Alerts name the person and never the amount.</summary>
    private async Task Tell(string key, StaffLoan loan, string message, Guid?[] except)
    {
        var people = await PermissionHolders.Query(context, [key]).Where(user => !except.Contains(user.Id)).ToListAsync();
        if (people.Count > 0)
            worker.EnqueueNotification(message, NotificationType.StaffLoan, users: people, relatedEntityType: nameof(StaffLoan), relatedEntityId: loan.Id, relatedEntityStatus: loan.Status.ToString());
    }

    private async Task TellOwner(StaffLoan loan, string outcome)
    {
        var owner = await context.Users.Where(user => user.Id == loan.Employee.UserId).ToListAsync();
        if (owner.Count > 0)
            worker.EnqueueNotification($"Your {StaffLoanLimits.Name(loan.Kind)} {outcome}.", NotificationType.OwnStaffLoan, users: owner,
                relatedEntityType: nameof(StaffLoan), relatedEntityId: loan.Id, relatedEntityStatus: loan.Status.ToString());
    }

    private static string A(StaffLoan loan) => loan.Kind == StaffLoanKind.Loan ? "a loan" : "an advance";
    private static bool IsMoney(decimal amount) => amount is > 0 and <= LargestAmount && decimal.Round(amount, 2) == amount;
    private static string Clean(string text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    private static DateTime Day(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);
    private static Error Reason(string text) => Clean(text) is { Length: <= StaffLoan.LongestNote } ? null : Error.Validation("StaffLoan.Note", $"Say why in up to {StaffLoan.LongestNote} characters.");

    private static readonly Error NotFound = Error.NotFound("StaffLoan.NotFound", "Loan not found.");
    private static readonly Error Refused = Error.Forbidden("StaffLoan.Permission", "You do not have permission to do this.");
    private static readonly Error LongNote = Error.Validation("StaffLoan.Note", $"Keep the note under {StaffLoan.LongestNote + 1} characters.");
    private static readonly Error BadAmount = Error.Validation("StaffLoan.Amount", "Enter an amount above 0, with at most two decimals.");
}
