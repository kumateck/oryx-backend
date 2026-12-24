using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>Where pay items and departments go in the books, and how small a group may show. Payrolls already brought in keep their own totals.</summary>
public sealed class FinancePayrollSetup(ApplicationDbContext db)
{
    private static readonly Error Changed = Error.Conflict("FinanceLedger.Changed", "This record changed while you were working. Refresh and try again.");

    public async Task<Result<FinancePayrollSetupDto>> Read(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var departments = await db.FinancePayDepartments.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Name).ToListAsync();
        var mapped = departments.Select(item => item.DepartmentId).OfType<Guid>().ToHashSet();
        return new FinancePayrollSetupDto
        {
            SmallestGroup = await SmallestGroup(db, companyId),
            GroupChanges = await db.FinancePayrollGroupChanges.AsNoTracking().Where(item => item.CompanyId == companyId).OrderByDescending(item => item.CreatedAt).Take(100).Select(item => new FinancePayrollGroupChangeDto
            {
                Id = item.Id, OldPeople = item.OldPeople, People = item.People, Reason = item.Reason, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
                DecidedBy = item.DecidedBy == null ? null : item.DecidedBy.FirstName + " " + item.DecidedBy.LastName, DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason,
            }).ToListAsync(),
            Items = await db.FinancePayItems.AsNoTracking().Where(item => item.CompanyId == companyId).OrderBy(item => item.Kind).ThenBy(item => item.Name).Select(item => new FinancePayItemDto
            {
                Id = item.Id, Code = item.Code, Name = item.Name, Kind = item.Kind, Use = item.Use, Body = item.Body, DueDay = item.DueDay, AccountId = item.AccountId, IsClosed = item.IsClosed, Version = item.Version,
            }).ToListAsync(),
            Departments = departments.Select(item => new FinancePayDepartmentDto { Id = item.Id, Name = item.Name, DepartmentId = item.DepartmentId, Parts = item.Parts, IsClosed = item.IsClosed, Version = item.Version }).ToList(),
            Unmapped = (await db.Departments.AsNoTracking().OrderBy(item => item.Name).Select(item => new FinancePayDepartmentOptionDto { Id = item.Id, Name = item.Name }).ToListAsync()).Where(item => !mapped.Contains(item.Id)).ToList(),
            Accounts = await CostAccounts(companyId).OrderBy(item => item.Number).Select(FinanceLedgerSetupService.AccountRow).ToListAsync(),
            WorkCentres = await db.FinanceProductionRates.Where(item => item.CompanyId == companyId && item.Kind == FinanceProductionCost.Labour && item.Status != FinanceDecision.Rejected).Select(item => item.WorkCentre).Distinct().OrderBy(item => item).ToListAsync(),
        };
    }

    /// <summary>Expenses, the pools of labour and overhead, and the provisions that pay for leave and the end of service.</summary>
    private IQueryable<FinanceAccount> CostAccounts(Guid companyId) => db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClosedAt == null && item.Control == null
        && (item.Type == FinanceAccountType.Expense || item.Role == FinanceAccountRole.LabourPool || item.Role == FinanceAccountRole.OverheadPool || item.Role == FinanceAccountRole.LeaveOwed || item.Role == FinanceAccountRole.EndOfServiceOwed));

    public Task<Result<Guid>> SaveItem(Guid companyId, SaveFinancePayItemRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinancePayrollMapping, actor, companyId, async () =>
        {
            string code = request.Code?.Trim().ToUpperInvariant(), name = request.Name?.Trim(), body = string.IsNullOrWhiteSpace(request.Body) ? null : request.Body.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 100) return Error.Validation("FinanceLedger.PayItem", "Enter the name of the pay item, within 100 characters.");
            if (!Enum.IsDefined(request.Kind)) return Error.Validation("FinanceLedger.PayItem", "Choose pay, a deduction or an employer cost.");
            if (request.Kind == FinancePayItemKind.Pay) (request.Use, body, request.DueDay) = (null, null, null);
            else
            {
                if (request.Use is not { } use || !FinanceMatching.HoldsPayroll(use) || use == FinanceAccountRole.NetPayOwed || request.Kind == FinancePayItemKind.EmployerCost && use == FinanceAccountRole.StaffLoans)
                    return Error.Validation("FinanceLedger.PayItem", "Choose which debt this makes.");
                if (use == FinanceAccountRole.StaffLoans) body = FinancePayrollTotals.Staff;
                if (body is null || body.Length > 100) return Error.Validation("FinanceLedger.PayItem", "Name who is owed, within 100 characters.");
                if (request.DueDay is < 1 or > 31) return Error.Validation("FinanceLedger.PayItem", "Choose the day of the next month it is due, from 1 to 31.");
            }
            if (request.Kind == FinancePayItemKind.Deduction) request.AccountId = null;
            if (request.AccountId is { } account && !await CostAccounts(companyId).AnyAsync(item => item.Id == account)) return Error.Validation("FinanceLedger.PayAccount", "Choose an open account a cost can go to.");

            FinancePayItem item;
            if (request.Id is { } id)
            {
                item = await db.FinancePayItems.FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
                if (item is null) return Error.NotFound("FinanceLedger.PayItem", "The pay item was not found.");
                if (item.Version != request.Version) return Changed;
                if (item.Kind != request.Kind) return Error.Validation("FinanceLedger.PayItem", "What kind of item it is cannot change. Close it and add another.");
                item.Version++; item.UpdatedAt = DateTime.UtcNow; item.UpdatedById = actor;
            }
            else
            {
                if (string.IsNullOrEmpty(code) || code.Length > 40 || !code.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-'))
                    return Error.Validation("FinanceLedger.PayItem", "Enter a code of up to 40 letters, digits or dashes.");
                if (await db.FinancePayItems.AnyAsync(other => other.CompanyId == companyId && other.Code == code)) return Error.Conflict("FinanceLedger.PayItem", $"The code {code} is already used.");
                item = new() { Id = Guid.NewGuid(), CompanyId = companyId, Code = code, Kind = request.Kind, CreatedAt = DateTime.UtcNow, CreatedById = actor };
                db.FinancePayItems.Add(item);
            }
            (item.Name, item.Use, item.Body, item.DueDay, item.AccountId, item.IsClosed) = (name, request.Use, body, request.DueDay, request.AccountId, request.IsClosed);
            await db.SaveChangesAsync();
            return item.Id;
        });

    public Task<Result<Guid>> SaveDepartment(Guid companyId, SaveFinancePayDepartmentRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinancePayrollMapping, actor, companyId, async () =>
        {
            var name = request.Name?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 100) return Error.Validation("FinanceLedger.PayDepartment", "Enter the name of the department, within 100 characters.");
            var parts = (request.Parts ?? []).Select(part => new FinancePayDepartmentPart { AccountId = part.AccountId, Percent = part.Percent, WorkCentre = string.IsNullOrWhiteSpace(part.WorkCentre) ? null : part.WorkCentre.Trim() }).ToList();
            if (parts.Count is < 1 or > 20 || parts.Any(part => part.Percent <= 0 || decimal.Round(part.Percent, 2) != part.Percent) || parts.Sum(part => part.Percent) != 100)
                return Error.Validation("FinanceLedger.PayDepartment", "The parts must each be above zero and add up to 100 percent.");
            var chosen = parts.Select(part => part.AccountId).Distinct().ToList();
            var accounts = await CostAccounts(companyId).Where(item => chosen.Contains(item.Id)).Select(item => new { item.Id, item.Role }).ToListAsync();
            if (accounts.Count != chosen.Count) return Error.Validation("FinanceLedger.PayAccount", "Choose an open account a cost can go to on every part.");
            var centres = await db.FinanceProductionRates.Where(item => item.CompanyId == companyId && item.Kind == FinanceProductionCost.Labour).Select(item => item.WorkCentre).Distinct().ToListAsync();
            foreach (var part in parts.Where(part => part.WorkCentre is not null))
            {
                if (accounts.Single(item => item.Id == part.AccountId).Role != FinanceAccountRole.LabourPool) return Error.Validation("FinanceLedger.PayDepartment", "Only the account that shares labour to batches takes a work centre.");
                if (centres.FirstOrDefault(centre => string.Equals(centre, part.WorkCentre, StringComparison.OrdinalIgnoreCase)) is not { } known)
                    return Error.Validation("FinanceLedger.PayDepartment", "Choose a work centre that has a labour rate.");
                part.WorkCentre = known;
            }
            if (parts.DistinctBy(part => (part.AccountId, part.WorkCentre)).Count() != parts.Count) return Error.Validation("FinanceLedger.PayDepartment", "Two parts go to the same place. Put them together.");
            if (request.DepartmentId is { } oryx && !await db.Departments.AnyAsync(item => item.Id == oryx)) return Error.Validation("FinanceLedger.PayDepartment", "Choose an ORYX department from the list.");
            var others = await db.FinancePayDepartments.Where(item => item.CompanyId == companyId && item.Id != request.Id).Select(item => new { item.Name, item.DepartmentId }).ToListAsync();
            if (others.Any(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase) || request.DepartmentId is not null && item.DepartmentId == request.DepartmentId))
                return Error.Conflict("FinanceLedger.PayDepartment", "This department is already set up.");

            FinancePayDepartment department;
            if (request.Id is { } id)
            {
                department = await db.FinancePayDepartments.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
                if (department is null) return Error.NotFound("FinanceLedger.PayDepartment", "The department was not found.");
                if (department.Version != request.Version) return Changed;
                department.Version++; department.UpdatedAt = DateTime.UtcNow; department.UpdatedById = actor;
            }
            else
            {
                department = new() { Id = Guid.NewGuid(), CompanyId = companyId, CreatedAt = DateTime.UtcNow, CreatedById = actor };
                db.FinancePayDepartments.Add(department);
            }
            (department.Name, department.DepartmentId, department.Parts, department.IsClosed) = (name, request.DepartmentId, parts, request.IsClosed);
            await db.SaveChangesAsync();
            return department.Id;
        });

    /// <summary>The fewest people a figure may stand for, for a payroll or an amount brought in now.</summary>
    internal static async Task<int> SmallestGroup(ApplicationDbContext db, Guid companyId) =>
        await db.FinancePayrollGroupChanges.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinanceDecision.Approved).OrderByDescending(item => item.DecidedAt).Select(item => (int?)item.People).FirstOrDefaultAsync()
            ?? FinancePayrollGroupChange.Default;

    /// <summary>Asks for another smallest group. It protects people, so it always waits for another person.</summary>
    public Task<Result<Guid>> AskSmallestGroup(Guid companyId, ChangeFinancePayrollPrivacyRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanEditFinancePayrollPrivacy, actor, companyId, async () =>
        {
            // Of two people, each could work out the pay of the other.
            if (request.SmallestGroup is < FinancePayrollGroupChange.Lowest or > FinancePayrollGroupChange.Highest) return Error.Validation("FinanceLedger.PayrollPeople", "Choose from 3 to 100 people.");
            var reason = request.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(true, reason) is { } refused) return refused;
            var now = await SmallestGroup(db, companyId);
            if (now == request.SmallestGroup) return Error.Validation("FinanceLedger.PayrollPeople", "This is already the number in use.");
            if (await db.FinancePayrollGroupChanges.AnyAsync(item => item.CompanyId == companyId && item.Status == FinanceDecision.AwaitingApproval)) return Error.Conflict("FinanceLedger.PayrollGroupWaits", "A change of this number already waits. Decide it first.");
            var change = new FinancePayrollGroupChange { Id = Guid.NewGuid(), CompanyId = companyId, OldPeople = now, People = request.SmallestGroup, Reason = reason, CreatedAt = DateTime.UtcNow, CreatedById = actor };
            db.FinancePayrollGroupChanges.Add(change);
            await db.SaveChangesAsync();
            return change.Id;
        });

    public Task<Result<Guid>> DecideSmallestGroup(Guid companyId, Guid id, FinanceDecision decision, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, decision == FinanceDecision.Approved ? PermissionKeys.CanApproveFinancePayrollPrivacy : PermissionKeys.CanRejectFinancePayrollPrivacy, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(decision == FinanceDecision.Rejected, reason) is { } refused) return refused;
            var change = await db.FinancePayrollGroupChanges.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (change is null) return Error.NotFound("FinanceLedger.PayrollGroup", "The change was not found.");
            if (change.Status != FinanceDecision.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This change is already decided.");
            if (decision == FinanceDecision.Approved && change.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a change you asked for.");
            (change.Status, change.DecidedAt, change.DecidedById, change.DecisionReason) = (decision, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return change.Id;
        });

    /// <summary>Adds the usual items the company does not have yet, with the codes ORYX payroll runs use. It changes none that are there.</summary>
    public Task<Result<int>> AddUsualItems(Guid companyId, Guid actor) =>
        FinanceLedgerWork.Write<int>(db, PermissionKeys.CanEditFinancePayrollMapping, actor, companyId, async () =>
        {
            var ghana = await db.FinanceCompanies.Where(item => item.Id == companyId).Select(item => item.CountryPack).SingleAsync() == "ghana";
            var known = await db.FinancePayItems.Where(item => item.CompanyId == companyId).Select(item => item.Code).ToListAsync();
            var added = Usual(ghana).Where(item => !known.Contains(item.Code)).ToList();
            foreach (var item in added) (item.Id, item.CompanyId, item.CreatedAt, item.CreatedById) = (Guid.NewGuid(), companyId, DateTime.UtcNow, actor);
            db.FinancePayItems.AddRange(added);
            await db.SaveChangesAsync();
            return added.Count;
        });

    /// <summary>Working defaults for the payroll adviser to confirm. The day the second tier is due was not confirmed.</summary>
    private static List<FinancePayItem> Usual(bool ghana)
    {
        static FinancePayItem Pay(string code, string name) => new() { Code = code, Name = name, Kind = FinancePayItemKind.Pay };
        static FinancePayItem Owed(string code, string name, FinancePayItemKind kind, FinanceAccountRole use, string body, int? due = null) => new() { Code = code, Name = name, Kind = kind, Use = use, Body = body, DueDay = due };
        const FinancePayItemKind taken = FinancePayItemKind.Deduction, employer = FinancePayItemKind.EmployerCost;
        string tax = ghana ? "Ghana Revenue Authority" : "Tax authority", social = ghana ? "SSNIT" : "Social security";
        return
        [
            Pay(FinancePayrollRuns.Basic, "Basic pay"), Pay(FinancePayrollRuns.Allowances, "Allowances"), Pay(FinancePayrollRuns.Overtime, "Overtime"), Pay(FinancePayrollRuns.Bonus, "Bonus"), Pay(FinancePayrollRuns.OtherPay, "Other pay"),
            Owed(FinancePayrollRuns.IncomeTax, "Income tax of staff", taken, FinanceAccountRole.StaffIncomeTax, tax, ghana ? 15 : null),
            Owed(FinancePayrollRuns.SocialStaff, "Social security, from staff", taken, FinanceAccountRole.SocialSecurity, social, ghana ? 14 : null),
            Owed(FinancePayrollRuns.SocialEmployer, "Social security, from the employer", employer, FinanceAccountRole.SocialSecurity, social, ghana ? 14 : null),
            Owed(FinancePayrollRuns.SecondPension, "Second-tier pension", employer, FinanceAccountRole.SecondPension, "Second-tier pension trustee", ghana ? 14 : null),
            Owed(FinancePayrollRuns.ThirdPension, "Third-tier pension", taken, FinanceAccountRole.ThirdPension, "Third-tier pension trustee", ghana ? 14 : null),
            Owed(FinancePayrollRuns.Union, "Union dues", taken, FinanceAccountRole.OtherPayDeductions, "Staff union"),
            Owed(FinancePayrollRuns.OtherDeductions, "Other deductions", taken, FinanceAccountRole.OtherPayDeductions, "Other deductions"),
            Owed(FinancePayrollRuns.Loan, "Loan repayments", taken, FinanceAccountRole.StaffLoans, FinancePayrollTotals.Staff), Owed(FinancePayrollRuns.Advance, "Salary advances taken back", taken, FinanceAccountRole.StaffLoans, FinancePayrollTotals.Staff),
        ];
    }

    /// <summary>What the readiness check says about payroll: its setup, and debts or runs that need someone.</summary>
    internal static async Task<List<FinanceCheckDto>> Checks(ApplicationDbContext db, Guid companyId, DateOnly today)
    {
        FinanceCheckDto Check(FinanceCheckCode code, FinanceCheckState state, string detail) => new() { Code = code, State = state, Detail = detail };
        var checks = new List<FinanceCheckDto>();
        var items = await db.FinancePayItems.AsNoTracking().Where(item => item.CompanyId == companyId && !item.IsClosed).ToListAsync();
        var departments = await db.FinancePayDepartments.AsNoTracking().Where(item => item.CompanyId == companyId && !item.IsClosed).ToListAsync();
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(item => item.CompanyId == companyId && item.ClosedAt == null).Select(item => new { item.Id, item.Role }).ToListAsync();
        if (items.Count == 0 || departments.Count == 0)
            checks.Add(Check(FinanceCheckCode.PayrollSetup, FinanceCheckState.Attention, "Payroll is not set up. Add the pay items and say where the cost of each department goes, or leave it if payroll is not kept here."));
        else
        {
            var uses = items.Select(item => item.Use).OfType<FinanceAccountRole>().Concat([FinanceAccountRole.NetPayOwed, FinanceAccountRole.StaffCosts]).Distinct().Where(use => accounts.All(item => item.Role != use)).Order().ToList();
            var closed = departments.Where(item => item.Parts.Any(part => accounts.All(account => account.Id != part.AccountId))).Select(item => item.Name)
                .Concat(items.Where(item => item.AccountId is { } id && accounts.All(account => account.Id != id)).Select(item => item.Name)).ToList();
            checks.Add(uses.Count > 0 ? Check(FinanceCheckCode.PayrollSetup, FinanceCheckState.Missing, $"Payroll finds no account for: {string.Join(", ", uses.Select(use => FinanceEventTypes.Words(use)))}.")
                : closed.Count > 0 ? Check(FinanceCheckCode.PayrollSetup, FinanceCheckState.Missing, $"These go to a closed account: {string.Join(", ", closed.Take(5))}{(closed.Count > 5 ? $" and {closed.Count - 5} more" : "")}.")
                : Check(FinanceCheckCode.PayrollSetup, FinanceCheckState.Ready, "Every pay item and department has a place in the books."));
        }
        var late = (await FinanceMatching.States(db, companyId, lines => lines.Where(line => line.Account.Control >= FinanceAccountRole.NetPayOwed && line.Account.Control <= FinanceAccountRole.OtherPayDeductions && line.Credit > 0 && line.DueDate < today))).Count(item => item.Open != 0);
        var cancelled = await FinancePayrolls.Cancelled(db, companyId).CountAsync();
        checks.Add(cancelled > 0 ? Check(FinanceCheckCode.PayrollDebts, FinanceCheckState.Attention, $"{cancelled} posted {(cancelled == 1 ? "payroll was" : "payrolls were")} cancelled in ORYX payroll. Reverse the entry.")
            : late > 0 ? Check(FinanceCheckCode.PayrollDebts, FinanceCheckState.Attention, $"{late} payroll {(late == 1 ? "debt is" : "debts are")} past the day it was due.")
            : Check(FinanceCheckCode.PayrollDebts, FinanceCheckState.Ready, "No payroll debt is late."));
        return checks;
    }
}
