using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using APP.Utils;
using DOMAIN.Entities.FinanceLedger;
using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Services.FinanceLedger;

/// <summary>
/// Brings approved payrolls into the books as totals. One person brings a payroll in and another approves it; ORYX then posts
/// it from its fact. It calculates no pay, and it neither stores nor returns the pay of one person. See docs/finance-ledger.md.
/// </summary>
public sealed class FinancePayrolls(ApplicationDbContext db, FinanceEvents events)
{
    private const string AllStaff = "All staff";
    private static readonly Error NoPayroll = Error.NotFound("FinanceLedger.Payroll", "The payroll was not found.");
    private static readonly Error NoStaffCosts = Error.Conflict("FinanceLedger.Role", $"No open account is set for {FinanceEventTypes.Words(FinanceAccountRole.StaffCosts)}.");
    private static readonly PayrollRunStatus[] Done = [PayrollRunStatus.Approved, PayrollRunStatus.Processed];

    private static bool Live(FinancePayrollStatus status) => status is FinancePayrollStatus.AwaitingApproval or FinancePayrollStatus.Approved;

    /// <summary>Posted payrolls whose ORYX run was cancelled afterwards, and that nobody reversed yet.</summary>
    internal static IQueryable<FinancePayroll> Cancelled(ApplicationDbContext db, Guid companyId) => db.FinancePayrolls.AsNoTracking().Where(item => item.CompanyId == companyId && item.Status == FinancePayrollStatus.Approved && item.RunId != null
        && db.PayrollRuns.Any(run => run.Id == item.RunId && run.Status == PayrollRunStatus.Cancelled)
        && !db.FinanceEntries.Any(entry => entry.Status != FinanceEntryStatus.Rejected && entry.ReversesEntry.EventId != null && entry.ReversesEntry.EventId == item.EventId));

    public async Task<Result<Paginateable<List<FinancePayrollSummaryDto>>>> List(Guid companyId, FinancePayrollStatus? status, int page, int pageSize, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        return await FinanceLedgerPages.Of(db.FinancePayrolls.AsNoTracking().Where(item => item.CompanyId == companyId && (status == null || item.Status == status))
            .OrderByDescending(item => item.PeriodEnd).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id).Select(item => new FinancePayrollSummaryDto
            {
                Id = item.Id, Kind = item.Kind, Reference = item.Reference, StaffGroup = item.StaffGroup, PeriodStart = item.PeriodStart, PeriodEnd = item.PeriodEnd, Date = item.Date, GrossPay = item.GrossPay, EmployerCost = item.EmployerCost,
                NetPay = item.NetPay, Source = item.Source, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = item.CreatedBy.FirstName + " " + item.CreatedBy.LastName, CreatedAt = item.CreatedAt,
                Currency = new FinanceOptionDto { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol },
                Entry = db.FinanceEntries.Where(entry => entry.EventId == item.EventId && item.EventId != null).Select(entry => new FinanceEntryLinkDto { Id = entry.Id, Number = entry.Number, Status = entry.Status }).FirstOrDefault(),
                WaitReason = item.Event == null || item.Event.Status == FinanceEventStatus.Posted ? null : item.Event.Status == FinanceEventStatus.Dismissed ? "Set aside: " + item.Event.DismissReason : item.Event.WaitReason,
            }), page, pageSize);
    }

    public async Task<Result<FinancePayrollDto>> Read(Guid companyId, Guid id, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var item = await db.FinancePayrolls.AsNoTracking().Include(other => other.Currency).Include(other => other.CreatedBy).Include(other => other.DecidedBy).Include(other => other.Corrects).Include(other => other.Event)
            .FirstOrDefaultAsync(other => other.Id == id && other.CompanyId == companyId);
        if (item is null) return NoPayroll;
        var accounts = await db.FinanceAccounts.AsNoTracking().Where(other => other.CompanyId == companyId).ToDictionaryAsync(other => other.Id, other => $"{other.Number} {other.Name}");
        var entry = item.EventId is null ? null : await db.FinanceEntries.Where(other => other.EventId == item.EventId).Select(other => new FinanceEntryLinkDto { Id = other.Id, Number = other.Number, Status = other.Status }).FirstOrDefaultAsync();
        var reversal = entry is null ? null : await db.FinanceEntries.Where(other => other.ReversesEntryId == entry.Id && other.Status != FinanceEntryStatus.Rejected)
            .Select(other => new FinanceEntryLinkDto { Id = other.Id, Number = other.Number, Status = other.Status }).FirstOrDefaultAsync();
        var dto = new FinancePayrollDto
        {
            Id = item.Id, Kind = item.Kind, Reference = item.Reference, StaffGroup = item.StaffGroup, PeriodStart = item.PeriodStart, PeriodEnd = item.PeriodEnd, Date = item.Date, PayDate = item.PayDate, People = item.People,
            Currency = new() { Id = item.Currency.Id, Name = item.Currency.Name, Symbol = item.Currency.Symbol }, GrossPay = item.GrossPay, EmployerCost = item.EmployerCost, Deductions = item.Deductions, NetPay = item.NetPay,
            Items = item.Items, Debts = item.Debts, Costs = item.Costs.Select(cost => new FinancePayrollCostDto { Department = cost.Department, WorkCentre = cost.WorkCentre, Account = accounts.GetValueOrDefault(cost.AccountId), Amount = cost.Amount }).ToList(),
            Source = item.Source, Status = item.Status, CreatedById = item.CreatedById, CreatedBy = $"{item.CreatedBy.FirstName} {item.CreatedBy.LastName}", CreatedAt = item.CreatedAt,
            DecidedBy = item.DecidedBy is null ? null : $"{item.DecidedBy.FirstName} {item.DecidedBy.LastName}", DecidedAt = item.DecidedAt, DecisionReason = item.DecisionReason, CorrectsId = item.CorrectsId, CorrectsReference = item.Corrects?.Reference,
            Entry = entry, ReversedBy = reversal,
            WaitReason = item.Event is null || entry is not null ? null : item.Event.Status == FinanceEventStatus.Dismissed ? $"Set aside: {item.Event.DismissReason}" : item.Event.WaitReason ?? "ORYX will post it in a moment.",
        };
        if (item.RunId is { } run && Live(item.Status) && reversal is null && !await db.PayrollRuns.AnyAsync(other => other.Id == run && Done.Contains(other.Status)))
            dto.Attention.Add(item.Status == FinancePayrollStatus.Approved ? "The ORYX payroll run was cancelled. Reverse the entry." : "The ORYX payroll run was cancelled. Reject this payroll.");
        if (item.Status == FinancePayrollStatus.Approved && reversal is null && item.Debts.Any(debt => debt.Use == FinanceAccountRole.StaffLoans)
            && await db.FinanceEntryLines.Where(line => line.Account.CompanyId == companyId && line.Account.Control == FinanceAccountRole.StaffLoans && line.Entry.Status == FinanceEntryStatus.Posted && line.Entry.Date <= item.Date).SumAsync(line => line.Debit - line.Credit) < 0)
            dto.Attention.Add("More was taken back from staff than the books show as lent to them. Enter the loans that were given.");
        return dto;
    }

    /// <summary>Approved ORYX runs that no live payroll holds. ORYX has one payroll, so a run goes into the books of one company.</summary>
    public async Task<Result<List<FinancePayrollRunOptionDto>>> Runs(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var runs = await db.PayrollRuns.AsNoTracking().Where(run => Done.Contains(run.Status) && !db.FinancePayrolls.Any(item => item.RunId == run.Id
                && (item.Status == FinancePayrollStatus.AwaitingApproval || item.Status == FinancePayrollStatus.Approved && !db.FinanceEntries.Any(entry => entry.Status == FinanceEntryStatus.Posted && entry.ReversesEntry.EventId != null && entry.ReversesEntry.EventId == item.EventId))))
            .OrderByDescending(run => run.PeriodStart).Take(60).Select(run => new { run.Id, run.PeriodStart, run.PeriodEnd }).ToListAsync();
        return runs.Select(run => new FinancePayrollRunOptionDto { Id = run.Id, PeriodStart = DateOnly.FromDateTime(run.PeriodStart), PeriodEnd = DateOnly.FromDateTime(run.PeriodEnd) }).ToList();
    }

    public Task<Result<Guid>> ImportRun(Guid companyId, ImportFinancePayrollRunRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, PermissionKeys.CanImportFinancePayrollRun, actor, companyId, async () =>
        {
            if (await Sent(companyId, request.RequestId) is { } sent) return sent;
            var run = await db.PayrollRuns.AsNoTracking().FirstOrDefaultAsync(item => item.Id == request.RunId);
            if (run is null || !Done.Contains(run.Status)) return Error.Conflict("FinanceLedger.PayrollRun", "Choose a payroll run that HR has approved.");
            var totals = await FromRun(companyId, run, request.PayDate);
            if (totals.IsFailure) return totals.Error;
            return await Save(new FinancePayroll
            {
                CompanyId = companyId, RequestId = request.RequestId, Kind = FinancePayrollKind.Regular, Reference = request.Reference, StaffGroup = AllStaff, PeriodStart = DateOnly.FromDateTime(run.PeriodStart), PeriodEnd = DateOnly.FromDateTime(run.PeriodEnd),
                PayDate = request.PayDate, CurrencyId = request.CurrencyId, People = totals.Value.People, Source = FinancePayrollSource.OryxRun, RunId = run.Id, Fingerprint = totals.Value.Print, CreatedById = actor,
            }, totals.Value.Totals);
        });

    private async Task<Result<(FinancePayrollTotals Totals, int People, string Print)>> FromRun(Guid companyId, PayrollRun run, DateOnly payDate)
    {
        var (items, departments) = await Mapping(companyId);
        if (await StaffCosts(companyId) is not { } staffCosts) return NoStaffCosts;
        var read = await FinancePayrollRuns.Read(db, run, departments, items, staffCosts);
        if (read.IsFailure) return read.Error;
        var end = DateOnly.FromDateTime(run.PeriodEnd);
        var totals = FinancePayrollTotals.Of(read.Value.Cells, read.Value.People, await Smallest(companyId), staffCosts, end, payDate, false);
        return totals.IsFailure ? totals.Error : (totals.Value, read.Value.People, RunPrint(run, read.Value.Cells));
    }

    /// <summary>
    /// By item, not by department: someone who moves to another department after the run changes nothing in the old month. The
    /// people are counted in, so a run that was made again shows as another one.
    /// </summary>
    private static string RunPrint(PayrollRun run, IEnumerable<FinancePayrollCell> cells) => Print($"run:{run.Id}",
        cells.GroupBy(cell => cell.Item).Select(group => new FinancePayrollCell(null, group.Key, group.Sum(cell => cell.People), group.Sum(cell => cell.Amount))));

    /// <summary>What the run says now, to compare with what was brought in.</summary>
    private async Task<string> PrintNow(Guid companyId, PayrollRun run)
    {
        var (items, _) = await Mapping(companyId);
        var read = await FinancePayrollRuns.Read(db, run, null, items, Guid.Empty);
        return read.IsFailure ? null : RunPrint(run, read.Value.Cells);
    }

    public async Task<Result<FinancePayrollTemplateDto>> Template(Guid companyId, Guid actor)
    {
        if (!await FinanceLedgerWork.IsMember(db, companyId, actor)) return FinanceLedgerWork.NoCompany;
        var (items, departments) = await Mapping(companyId);
        return new FinancePayrollTemplateDto { FileName = "Payroll totals.xlsx", Content = FinancePayrollSheet.Template(departments.OrderBy(item => item.Name), items.OrderBy(item => item.Kind).ThenBy(item => item.Name)) };
    }

    /// <summary>Reads a sheet of totals. With any error nothing is saved and every error is told, by row.</summary>
    public Task<Result<FinancePayrollUploadDto>> Upload(Guid companyId, UploadFinancePayrollRequest request, Guid actor) =>
        FinanceLedgerWork.Write<FinancePayrollUploadDto>(db, PermissionKeys.CanUploadFinancePayrollSheet, actor, companyId, async () =>
        {
            if (await Sent(companyId, request.RequestId) is { } sent) return new FinancePayrollUploadDto { Id = sent };
            if (request.File is not { Length: > 0 and <= FinancePayrollSheet.LargestFile }) return Error.Validation("FinanceLedger.PayrollFile", "Choose an Excel file of at most 1 MB.");
            if (!Enum.IsDefined(request.Kind)) return Error.Validation("FinanceLedger.PayrollKind", "Choose what kind of payroll it is.");
            var correction = request.Kind == FinancePayrollKind.Correction;
            var corrected = request.CorrectsId is { } id ? await db.FinancePayrolls.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId && item.Status == FinancePayrollStatus.Approved) : null;
            if (correction && (corrected is null || corrected.CurrencyId != request.CurrencyId)) return Error.Validation("FinanceLedger.PayrollCorrects", "Choose the approved payroll this corrects, in the same currency.");
            var (items, departments) = await Mapping(companyId);
            if (await StaffCosts(companyId) is not { } staffCosts) return NoStaffCosts;
            await using var copy = new MemoryStream();
            await request.File.CopyToAsync(copy); copy.Position = 0;
            var (cells, errors) = FinancePayrollSheet.Read(copy, departments, items);
            if (errors.Count > 0) return new FinancePayrollUploadDto { Errors = errors };
            var totals = FinancePayrollTotals.Of(cells, request.People, await Smallest(companyId), staffCosts, request.PeriodEnd, request.PayDate, correction);
            if (totals.IsFailure) return totals.Error;
            if (totals.Value.NetPay != request.NetPay) return Error.Validation("FinanceLedger.PayrollNet", $"The sheet comes to a net pay of {totals.Value.NetPay:#,##0.00}, not {request.NetPay:#,##0.00}. Check it against the payroll report.");
            var group = string.IsNullOrWhiteSpace(request.StaffGroup) ? AllStaff : request.StaffGroup.Trim();
            var saved = await Save(new FinancePayroll
            {
                CompanyId = companyId, RequestId = request.RequestId, Kind = request.Kind, Reference = request.Reference, StaffGroup = group, PeriodStart = request.PeriodStart, PeriodEnd = request.PeriodEnd, PayDate = request.PayDate,
                CurrencyId = request.CurrencyId, People = request.People, Source = FinancePayrollSource.Sheet, CorrectsId = correction ? corrected!.Id : null, CreatedById = actor,
                Fingerprint = Print($"sheet:{group.ToLowerInvariant()}:{request.PeriodStart:O}:{request.PeriodEnd:O}:{request.CurrencyId}", cells),
            }, totals.Value);
            return saved.IsFailure ? saved.Error : new FinancePayrollUploadDto { Id = saved.Value };
        });

    private async Task<Result<Guid>> Save(FinancePayroll payroll, FinancePayrollTotals totals)
    {
        if (payroll.RequestId == Guid.Empty) return Error.Validation("FinanceLedger.Request", "The form is missing its request number. Open it again.");
        payroll.Reference = payroll.Reference?.Trim();
        if (string.IsNullOrEmpty(payroll.Reference) || payroll.Reference.Length > 60) return Error.Validation("FinanceLedger.PayrollReference", "Enter the payroll number, within 60 characters.");
        if (payroll.StaffGroup.Length > 60) return Error.Validation("FinanceLedger.PayrollGroup", "Keep the staff group within 60 characters.");
        if (payroll.PeriodStart.Year is < 2000 or > 2100 || payroll.PeriodEnd < payroll.PeriodStart || payroll.PeriodEnd.DayNumber - payroll.PeriodStart.DayNumber > 366) return Error.Validation("FinanceLedger.PayrollPeriod", "Choose the first and the last day the payroll is for.");
        if (payroll.PayDate < payroll.PeriodStart || payroll.PayDate.DayNumber - payroll.PeriodEnd.DayNumber > 366) return Error.Validation("FinanceLedger.PayrollPayDate", "Choose the day staff are paid, near the period.");
        if (!await db.Currencies.AnyAsync(item => item.Id == payroll.CurrencyId)) return Error.Validation("FinanceLedger.Currency", "Choose the currency staff are paid in.");
        await NoteReversed(payroll.CompanyId, payroll.RunId);
        var live = db.FinancePayrolls.AsNoTracking().Where(item => item.CompanyId == payroll.CompanyId && (item.Status == FinancePayrollStatus.AwaitingApproval || item.Status == FinancePayrollStatus.Approved));
        var reference = payroll.Reference.ToLower();
        if (payroll.RunId is { } shared && await db.FinancePayrolls.AnyAsync(item => item.RunId == shared && item.CompanyId != payroll.CompanyId && (item.Status == FinancePayrollStatus.AwaitingApproval || item.Status == FinancePayrollStatus.Approved)))
            return Error.Conflict("FinanceLedger.PayrollTwice", "This payroll run is already in the books of another company. Reject or reverse it there first.");
        if (payroll.RunId is { } run && await live.AnyAsync(item => item.RunId == run) || await live.AnyAsync(item => item.Fingerprint == payroll.Fingerprint)) return Error.Conflict("FinanceLedger.PayrollTwice", "This payroll is already in the books.");
        if (await live.AnyAsync(item => item.Reference.ToLower() == reference)) return Error.Conflict("FinanceLedger.PayrollTwice", $"Payroll {payroll.Reference} is already in the books.");
        var group = payroll.StaffGroup.ToLower();
        if (payroll.Kind == FinancePayrollKind.Regular && await live.Where(item => item.Kind == FinancePayrollKind.Regular && item.StaffGroup.ToLower() == group && item.PeriodStart <= payroll.PeriodEnd && item.PeriodEnd >= payroll.PeriodStart)
                .Select(item => item.Reference).FirstOrDefaultAsync() is { } same)
            return Error.Conflict("FinanceLedger.PayrollTwice", $"{payroll.StaffGroup} already has payroll {same} for these days. Choose off-cycle or correction if this comes on top of it.");
        (payroll.Id, payroll.Date, payroll.CreatedAt) = (Guid.NewGuid(), payroll.PeriodEnd, DateTime.UtcNow);
        (payroll.GrossPay, payroll.EmployerCost, payroll.Deductions, payroll.NetPay, payroll.Items, payroll.Costs, payroll.Debts) = (totals.GrossPay, totals.EmployerCost, totals.Deductions, totals.NetPay, totals.Items, totals.Costs, totals.Debts);
        db.FinancePayrolls.Add(payroll);
        await db.SaveChangesAsync();
        return payroll.Id;
    }

    /// <summary>A payroll whose entry was reversed makes room for the right one.</summary>
    private async Task NoteReversed(Guid companyId, Guid? run)
    {
        var reversed = await db.FinancePayrolls.Where(item => (item.CompanyId == companyId || run != null && item.RunId == run) && item.Status == FinancePayrollStatus.Approved && item.EventId != null
            && db.FinanceEntries.Any(entry => entry.Status == FinanceEntryStatus.Posted && entry.ReversesEntry.EventId != null && entry.ReversesEntry.EventId == item.EventId)).ToListAsync();
        foreach (var item in reversed) item.Status = FinancePayrollStatus.Reversed;
        await db.SaveChangesAsync();
    }

    public Task<Result<Guid>> Decide(Guid companyId, Guid id, bool approve, FinanceDecisionRequest request, Guid actor) =>
        FinanceLedgerWork.Write<Guid>(db, approve ? PermissionKeys.CanApproveFinancePayroll : PermissionKeys.CanRejectFinancePayroll, actor, companyId, async () =>
        {
            var reason = request?.Reason?.Trim();
            if (FinanceLedgerService.ReasonRefused(!approve, reason) is { } refused) return refused;
            var payroll = await db.FinancePayrolls.FirstOrDefaultAsync(item => item.Id == id && item.CompanyId == companyId);
            if (payroll is null) return NoPayroll;
            if (payroll.Status != FinancePayrollStatus.AwaitingApproval) return Error.Conflict("FinanceLedger.Decided", "This payroll is already decided.");
            if (approve)
            {
                if (payroll.CreatedById == actor) return Error.Forbidden("FinanceLedger.OwnWork", "Another person must approve a payroll you brought in.");
                if (payroll.RunId is { } source)
                {
                    var run = await db.PayrollRuns.AsNoTracking().FirstOrDefaultAsync(item => item.Id == source);
                    if (run is null || !Done.Contains(run.Status) || await PrintNow(companyId, run) != payroll.Fingerprint) return Error.Conflict("FinanceLedger.PayrollChanged", "The payroll run changed since it was brought in. Reject this one and bring it in again.");
                }
                var chosen = payroll.Costs.Select(item => item.AccountId).Distinct().ToList();
                if (await db.FinanceAccounts.CountAsync(item => item.CompanyId == companyId && chosen.Contains(item.Id) && item.ClosedAt == null) != chosen.Count)
                    return Error.Conflict("FinanceLedger.AccountClosed", "An account this payroll goes to was closed. Reject it, correct the setup and bring it in again.");
                payroll.EventId = await Post(payroll, actor);
            }
            (payroll.Status, payroll.DecidedAt, payroll.DecidedById, payroll.DecisionReason) = (approve ? FinancePayrollStatus.Approved : FinancePayrollStatus.Rejected, DateTime.UtcNow, actor, reason);
            await db.SaveChangesAsync();
            return payroll.Id;
        });

    /// <summary>Saves the fact in the same transaction as the approval, so an approved payroll is always on its way to the books, once.</summary>
    private async Task<Guid> Post(FinancePayroll payroll, Guid actor)
    {
        var key = $"payroll:{payroll.Id}";
        var departments = payroll.Costs.Select(cost => cost.DepartmentId).OfType<Guid>().Distinct().ToList();
        var centres = await db.FinanceCostCentres.Where(item => item.CompanyId == payroll.CompanyId && item.ClosedAt == null && item.DepartmentId != null && departments.Contains(item.DepartmentId.Value)).ToDictionaryAsync(item => item.DepartmentId!.Value, item => item.Id);
        var fact = new FinanceEvent
        {
            Id = Guid.NewGuid(), CompanyId = payroll.CompanyId, Type = FinanceEventType.PayrollApproved, SourceKey = key, EffectKey = key, Date = payroll.Date, Reference = payroll.Reference, CreatedById = actor,
            Description = $"Payroll {payroll.Reference}, {payroll.StaffGroup}, {payroll.PeriodStart:d MMMM yyyy} to {payroll.PeriodEnd:d MMMM yyyy}",
            Amounts = payroll.Costs.Select(cost => new FinanceEventAmount { Name = FinancePayrollPosting.Cost, CurrencyId = payroll.CurrencyId, Amount = cost.Amount, AccountId = cost.AccountId, Note = Note(cost), CostCentreId = cost.DepartmentId is { } department && centres.TryGetValue(department, out var centre) ? centre : null })
                .Concat(payroll.Debts.Select(debt => new FinanceEventAmount
                {
                    Name = FinanceEventTypes.PayrollDebts[debt.Use], CurrencyId = payroll.CurrencyId, Amount = debt.Amount, PartyKey = FinancePayrollPosting.PartyKey(debt.Use, debt.Body), PartyName = debt.Body, DueDate = debt.DueDate,
                })).ToList(),
        };
        if (!await events.Record(fact)) throw new InvalidOperationException("The fact of this payroll was not saved.");
        return fact.Id;
    }

    internal static string Note(FinancePayrollCost cost) => cost.WorkCentre is null ? cost.Department : $"{cost.Department}, {cost.WorkCentre}";

    private async Task<(List<FinancePayItem> Items, List<FinancePayDepartment> Departments)> Mapping(Guid companyId) => (
        await db.FinancePayItems.AsNoTracking().Where(item => item.CompanyId == companyId && !item.IsClosed).ToListAsync(),
        await db.FinancePayDepartments.AsNoTracking().Where(item => item.CompanyId == companyId && !item.IsClosed).ToListAsync());

    private Task<Guid?> StaffCosts(Guid companyId) => db.FinanceAccounts.Where(item => item.CompanyId == companyId && item.Role == FinanceAccountRole.StaffCosts).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();

    private Task<int> Smallest(Guid companyId) => FinancePayrollSetup.SmallestGroup(db, companyId);

    private async Task<Guid?> Sent(Guid companyId, Guid requestId) =>
        await db.FinancePayrolls.Where(item => item.CompanyId == companyId && item.RequestId == requestId).Select(item => (Guid?)item.Id).FirstOrDefaultAsync();

    /// <summary>One way only: the figures cannot be read back from it, because it covers all of them together.</summary>
    private static string Print(string source, IEnumerable<FinancePayrollCell> cells) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source + string.Concat(
        cells.Select(cell => string.Create(CultureInfo.InvariantCulture, $"|{cell.Department?.Id}:{cell.Item.Id}:{cell.People}:{cell.Amount:0.##}")).Order(StringComparer.Ordinal)))));
}
