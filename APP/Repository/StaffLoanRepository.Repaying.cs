using APP.Services;
using APP.Services.Authorization;
using APP.Services.StaffLoans;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Leavers;
using DOMAIN.Entities.Payroll;
using DOMAIN.Entities.StaffLoans;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SHARED;

namespace APP.Repository;

/// <summary>Paying a loan out and getting it back. A month already in a payroll is never touched here.</summary>
public partial class StaffLoanRepository
{
    public async Task<Result> PayOut(Guid id, PayOutStaffLoanRequest request, Guid actorId)
    {
        if (Reference(request.Reference) is { } invalid) return invalid;
        var paidOn = Day(request.PaidOn);
        await using var transaction = await BeginRepaying();
        if (await Find(id) is not { } loan) return NotFound;
        if (await MayDo(loan, PermissionKeys.CanPayOutStaffLoan, StaffLoanStatus.Approved, actorId) is { } refused) return refused;
        if (loan.DecidedById == actorId) return Error.Forbidden("StaffLoan.OwnApproval", "You approved this, so another person must pay it out.");
        if (loan.Employee.Status != EmployeeStatus.Active) return Error.Conflict("StaffLoan.Left", "This person no longer works here. Cancel the loan.");
        if (paidOn > DateTime.UtcNow.Date || paidOn < loan.DecidedAt!.Value.Date) return Error.Validation("StaffLoan.PaidOn", "The day it was paid is between the approval and today.");
        if (await MonthProblem(request.FirstMonth, 3) is { } month) return month;

        (loan.Status, loan.PaidOutOn, loan.PaidOutById, loan.PaymentReference) = (StaffLoanStatus.PaidOut, paidOn, actorId, Clean(request.Reference));
        Plan(loan, loan.Amount, loan.Months, request.FirstMonth, actorId);
        await Save(transaction);
        await TellOwner(loan, "was paid out");
        return Result.Success();
    }

    /// <summary>Moves what is still to be taken to other months, for example to skip a month or to take the rest from final pay.</summary>
    public async Task<Result> ChangePlan(Guid id, ChangeStaffLoanPlanRequest request, Guid actorId)
    {
        if (Reason(request.Reason) is { } invalid) return invalid;
        if (request.Months < 1) return Error.Validation("StaffLoan.Months", "Enter how many months the rest is repaid over.");
        await using var transaction = await BeginRepaying();
        if (await Find(id) is not { } loan) return NotFound;
        if (await MayDo(loan, PermissionKeys.CanChangeStaffLoanPlan, StaffLoanStatus.PaidOut, actorId) is { } refused) return refused;
        var position = await Position(loan);
        if (position.Open <= 0) return Nothing;
        if (await MonthProblem(request.FirstMonth, 12) is { } month) return month;
        var limits = await StaffLoanLimits.For(context, loan.Employee, loan.Id);
        if (request.Months > limits.Rules.LongestMonths) return Error.Validation("StaffLoan.Months", $"A loan is repaid within {limits.Rules.LongestMonths} months.");
        if (StaffLoanBook.Spread(position.Open, request.Months)[0] <= 0) return Error.Validation("StaffLoan.Months", "Choose fewer months.");
        // Final pay is the last chance to take the rest, so the monthly limit does not hold for somebody who is leaving.
        var leaving = loan.Employee.Status != EmployeeStatus.Active || await context.LeaverCases.AnyAsync(item => item.EmployeeId == loan.EmployeeId && item.Status == LeaverStatus.Open);
        if (!leaving && limits.TooMuch(StaffLoanBook.Spread(position.Open, request.Months)[^1]) is { } tooMuch) return tooMuch;

        foreach (var planned in position.Planned) Remove(planned, actorId);
        Plan(loan, position.Open, request.Months, request.FirstMonth, actorId);
        // The reason stays with the loan, next to whoever changed the plan last.
        (loan.PlanReason, loan.LastUpdatedById, loan.UpdatedAt) = (Clean(request.Reason), actorId, DateTime.UtcNow);
        await Save(transaction);
        await TellOwner(loan, "has a new repayment plan");
        return Result.Success();
    }

    /// <summary>Money paid back by hand shortens the plan from its last month.</summary>
    public async Task<Result<Guid>> RecordRepayment(Guid id, RecordStaffLoanRepaymentRequest request, Guid actorId)
    {
        if (!IsMoney(request.Amount)) return BadAmount;
        if (Reference(request.Reference) is { } invalid) return invalid;
        var paidOn = Day(request.PaidOn);
        await using var transaction = await BeginRepaying();
        if (await Find(id) is not { } loan) return NotFound;
        if (await MayDo(loan, PermissionKeys.CanRecordStaffLoanRepayment, StaffLoanStatus.PaidOut, actorId) is { } refused) return refused;
        if (paidOn > DateTime.UtcNow.Date || paidOn < loan.PaidOutOn) return Error.Validation("StaffLoan.PaidOn", "The day it was paid is between the payout and today.");
        var position = await Position(loan);
        if (request.Amount > position.Open)
            return Error.Validation("StaffLoan.TooMuch", position.InPayroll > 0
                ? $"At most {position.Open:N2} can be paid by hand. The rest is in a payroll that waits for approval." : $"Only {position.Open:N2} is still owed.");

        var repayment = new StaffLoanRepayment { Id = Guid.NewGuid(), StaffLoanId = loan.Id, Amount = request.Amount, PaidOn = paidOn, Reference = Clean(request.Reference), CreatedById = actorId };
        context.StaffLoanRepayments.Add(repayment);
        var left = request.Amount;
        foreach (var planned in Enumerable.Reverse(position.Planned))
        {
            if (left <= 0) break;
            Remove(planned, actorId);
            if (planned.Amount > left) Take(loan, planned.Amount - left, planned.EffectiveFrom, actorId);
            left -= Math.Min(left, planned.Amount);
        }
        await Save(transaction);
        return repayment.Id;
    }

    /// <summary>Takes back a repayment entered by mistake. The amount becomes one more month at the end of the plan.</summary>
    public async Task<Result> RemoveRepayment(Guid id, Guid repaymentId, Guid actorId)
    {
        await using var transaction = await BeginRepaying();
        if (await Find(id) is not { } loan || loan.Repayments.FirstOrDefault(item => item.Id == repaymentId) is not { } repayment) return NotFound;
        if (await MayDo(loan, PermissionKeys.CanDeleteStaffLoanRepayment, StaffLoanStatus.PaidOut, actorId) is { } refused) return refused;
        var position = await Position(loan);
        (repayment.DeletedAt, repayment.LastDeletedById) = (DateTime.UtcNow, actorId);
        var month = position.Plan.Select(item => item.Month).Append(StaffLoanBook.MonthOf(DateTime.UtcNow)).Max().AddMonths(1);
        while (await InPreparedPayroll(month)) month = month.AddMonths(1);
        Take(loan, repayment.Amount, month, actorId);
        await Save(transaction);
        return Result.Success();
    }

    public async Task<Result> WriteOff(Guid id, DecideStaffLoanRequest request, Guid actorId)
    {
        if (Reason(request.Note) is { } invalid) return invalid;
        await using var transaction = await BeginRepaying();
        if (await Find(id) is not { } loan) return NotFound;
        if (await MayDo(loan, PermissionKeys.CanWriteOffStaffLoan, StaffLoanStatus.PaidOut, actorId) is { } refused) return refused;
        var position = await Position(loan);
        if (position.InPayroll > 0) return Error.Conflict("StaffLoan.InPayroll", "Part of it is in a payroll that waits for approval. Write off the rest once that payroll is decided.");
        if (position.Open <= 0) return Nothing;
        foreach (var planned in position.Planned) Remove(planned, actorId);
        loan.WrittenOff = position.Open;
        Close(loan, StaffLoanStatus.WrittenOff, Clean(request.Note), actorId);
        await Save(transaction);
        await TellOwner(loan, "is closed. Nothing more is taken from your pay");
        return Result.Success();
    }

    /// <summary>
    /// Waits while a payroll is being prepared, so a month is never moved after its payslip took it. This lock always comes
    /// before the one for the person.
    /// </summary>
    private async Task<IDbContextTransaction> BeginRepaying()
    {
        var transaction = await Begin();
        if (context.Database.IsNpgsql()) await PayrollControls.LockSubmission(context);
        return transaction;
    }

    private async Task<StaffLoanPosition> Position(StaffLoan loan) => (await StaffLoanBook.Positions(context, [loan]))[loan.Id];

    private void Plan(StaffLoan loan, decimal amount, int months, DateTime first, Guid actorId)
    {
        var month = StaffLoanBook.MonthOf(first);
        foreach (var (part, index) in StaffLoanBook.Spread(amount, months).Select((part, index) => (part, index))) Take(loan, part, month.AddMonths(index), actorId);
    }

    /// <summary>The first of the month falls in exactly one payroll, whichever day the company's payroll month begins.</summary>
    private void Take(StaffLoan loan, decimal amount, DateTime month, Guid actorId) => context.PayrollDeductions.Add(new PayrollDeduction
    {
        Id = Guid.NewGuid(), EmployeeId = loan.EmployeeId, StaffLoanId = loan.Id, Amount = amount, EffectiveFrom = month, CreatedById = actorId,
        Type = loan.Kind == StaffLoanKind.Loan ? PayrollDeductionType.LoanRepayment : PayrollDeductionType.SalaryAdvance,
        Description = loan.Kind == StaffLoanKind.Loan ? "Staff loan repayment" : "Salary advance repayment",
    });

    private static void Remove(PayrollDeduction planned, Guid actorId) => (planned.DeletedAt, planned.LastDeletedById) = (DateTime.UtcNow, actorId);

    private async Task<Error> MonthProblem(DateTime first, int ahead)
    {
        var (month, now) = (StaffLoanBook.MonthOf(first), StaffLoanBook.MonthOf(DateTime.UtcNow));
        if (month < now || month > now.AddMonths(ahead)) return Error.Validation("StaffLoan.FirstMonth", $"The first month to take it from pay is this month or up to {ahead} months later.");
        return await InPreparedPayroll(month) ? Error.Conflict("StaffLoan.FirstMonth", $"The payroll for {month:MMMM yyyy} is already prepared. Choose a later month.") : null;
    }

    private Task<bool> InPreparedPayroll(DateTime month)
    {
        var next = month.AddDays(1);
        return context.PayrollRuns.AnyAsync(run => run.Status != PayrollRunStatus.Cancelled && run.PeriodStart < next && run.PeriodEnd >= month && run.Payslips.Any());
    }

    private static Error Reference(string text) => Clean(text)?.Length > 100 ? Error.Validation("StaffLoan.Reference", "Keep the reference under 101 characters.") : null;

    private static readonly Error Nothing = Error.Conflict("StaffLoan.Nothing", "Nothing is left to change on this loan.");
}
