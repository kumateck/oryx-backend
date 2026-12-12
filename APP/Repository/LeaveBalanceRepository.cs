using APP.IRepository;
using APP.Services.Leave;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveBalances;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Repository;

public partial class LeaveBalanceRepository(ApplicationDbContext context, ICurrentUserService currentUser) : ILeaveBalanceRepository
{
    private const int MostDays = 366;
    private const int MyRequests = 50;

    public async Task<Result<Paginateable<IEnumerable<LeaveBalanceDto>>>> GetBalances(int page, int pageSize, string searchQuery, Guid? departmentId,
        int? year, bool unconfirmedOnly)
    {
        var policy = await LeavePolicy.Load(context);
        var shown = year ?? LeaveYear.Of(DateTime.UtcNow, policy.StartMonth);
        var people = context.Employees.AsNoTracking().IgnoreAutoIncludes().Include(e => e.Department).Include(e => e.Designation)
            .Where(e => e.Status == EmployeeStatus.Active);
        if (departmentId is { } department) people = people.Where(e => e.DepartmentId == department);
        if (unconfirmedOnly)
            people = people.Where(e => context.LeaveEntries.Any(l => l.EmployeeId == e.Id && l.Kind == LeaveEntryKind.Opening)
                && !context.LeaveEntries.Any(l => l.EmployeeId == e.Id && l.Kind == LeaveEntryKind.Opening && l.CreatedById != null));
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var text = searchQuery.Trim().ToLower();
            people = people.Where(e => (e.FirstName + " " + e.LastName).ToLower().Contains(text) || e.StaffNumber.ToLower().Contains(text));
        }

        var result = await PaginationHelper.GetPaginatedResultAsync(people.OrderBy(e => e.FirstName).ThenBy(e => e.LastName).ThenBy(e => e.Id), page, pageSize, e => e);
        var shownPeople = result.Data.ToList();
        var totals = await LeaveBook.Totals(context, policy, shownPeople.Select(e => e.Id).ToList(), shown);
        return new Paginateable<IEnumerable<LeaveBalanceDto>>
        {
            Data = shownPeople.Select(e => Balance(e, totals.GetValueOrDefault(e.Id, LeaveTotals.None), shown, policy)).ToList(),
            PageIndex = result.PageIndex, PageCount = result.PageCount, TotalRecordCount = result.TotalRecordCount,
            StartPageIndex = result.StartPageIndex, StopPageIndex = result.StopPageIndex,
        };
    }

    public async Task<Result<LeaveStatementDto>> GetStatement(Guid employeeId, int? year)
    {
        var person = await context.Employees.AsNoTracking().Include(e => e.Department).Include(e => e.Designation).FirstOrDefaultAsync(e => e.Id == employeeId);
        return person is null ? Error.NotFound("Employee.NotFound", "Employee not found.") : await Statement(person, year);
    }

    public async Task<Result<MyLeaveDto>> GetMyLeave(int? year)
    {
        var userId = currentUser.UserId;
        var me = userId is null ? null
            : await context.Employees.AsNoTracking().Include(e => e.Department).Include(e => e.Designation).FirstOrDefaultAsync(e => e.UserId == userId);
        if (me is null) return new MyLeaveDto();

        var requests = await context.LeaveRequests.AsNoTracking().Where(l => l.EmployeeId == me.Id).OrderByDescending(l => l.StartDate).Take(MyRequests)
            .Select(l => new MyLeaveRequestDto
            {
                Id = l.Id, LeaveType = l.LeaveType != null ? l.LeaveType.Name : null, Category = l.RequestCategory, StartDate = l.StartDate, EndDate = l.EndDate,
                Status = l.LeaveStatus, Days = (l.PaidDays ?? 0) + (l.UnpaidDays ?? 0),
            }).ToListAsync();
        return new MyLeaveDto { IsEmployee = true, Statement = await Statement(me, year), Requests = requests };
    }

    public async Task<Result> Adjust(Guid employeeId, AdjustLeaveBalanceRequest request)
    {
        if (request.Days == 0 || Math.Abs(request.Days) > MostDays || decimal.Round(request.Days, 2) != request.Days)
            return Error.Validation("LeaveBalance.Days", $"Enter the days to add or remove, up to {MostDays} with two decimals.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 400)
            return Error.Validation("LeaveBalance.Reason", "Say why the balance changes, in up to 400 characters.");
        var person = await context.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);
        if (person is null) return Error.NotFound("Employee.NotFound", "Employee not found.");

        return await Locked(async ledger =>
        {
            await ledger.Lock(person.Id);
            await ledger.Adjust(person, request.Days, request.Reason.Trim(), DateTime.UtcNow);
        });
    }

    /// <summary>Sets all the figures or none, so a mistake in the list never leaves it half done.</summary>
    public async Task<Result<int>> SetOpeningBalances(SetOpeningBalancesRequest request)
    {
        var rows = (request.Balances ?? []).Select(row => (Number: row.StaffNumber?.Trim() ?? "", row.Days)).ToList();
        if (rows.Count == 0) return Error.Validation("LeaveBalance.Empty", "Enter at least one balance.");
        if (rows.FirstOrDefault(row => row.Days < -MostDays || row.Days > MostDays || decimal.Round(row.Days, 2) != row.Days) is { Number.Length: > 0 } wrong)
            return Error.Validation("LeaveBalance.Days", $"The days of {wrong.Number} must be a number up to {MostDays} with two decimals.");
        if (rows.GroupBy(row => row.Number.ToLower()).FirstOrDefault(g => g.Count() > 1) is { } twice)
            return Error.Validation("LeaveBalance.Duplicate", $"Staff number {twice.First().Number} is in the list more than once.");

        var numbers = rows.Select(row => row.Number.ToLower()).ToList();
        var people = (await context.Employees.Where(e => e.Status == EmployeeStatus.Active && e.StaffNumber != null && numbers.Contains(e.StaffNumber.ToLower())).ToListAsync())
            .GroupBy(e => e.StaffNumber.ToLower()).ToDictionary(g => g.Key, g => g.First());
        var unknown = rows.Where(row => !people.ContainsKey(row.Number.ToLower())).Select(row => row.Number.Length == 0 ? "(blank)" : row.Number).ToList();
        if (unknown.Count != 0)
            return Error.Validation("LeaveBalance.Unknown", $"No active employee has staff number {string.Join(", ", unknown.Take(10))}{(unknown.Count > 10 ? $" and {unknown.Count - 10} more" : "")}.");

        var saved = await Locked(async ledger =>
        {
            foreach (var row in rows.OrderBy(row => people[row.Number.ToLower()].Id))
            {
                var person = people[row.Number.ToLower()];
                await ledger.Lock(person.Id);
                await ledger.Open(person, row.Days, DateTime.UtcNow);
            }
        });
        return saved.IsSuccess ? rows.Count : saved.Error;
    }

    private async Task<LeaveStatementDto> Statement(Employee person, int? year)
    {
        var policy = await LeavePolicy.Load(context);
        var shown = year ?? LeaveYear.Of(DateTime.UtcNow, policy.StartMonth);
        var (start, end) = (LeaveYear.Start(shown, policy.StartMonth), LeaveYear.End(shown, policy.StartMonth));
        var every = !policy.Saved;
        var lines = await context.LeaveEntries.AsNoTracking().Include(e => e.CreatedBy).Where(e => e.EmployeeId == person.Id && (every || e.Year == shown))
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Date).ThenBy(e => e.Kind).ToListAsync();
        var spans = await LeaveBook.Standing(context, [person.Id], start, end);
        var (carried, until) = LeaveLedger.CarriedLeft(person, shown, lines, spans, await LeaveCalendar.Load(context), policy);
        var totals = (await LeaveBook.Totals(context, policy, [person.Id], shown)).GetValueOrDefault(person.Id, LeaveTotals.None);

        decimal running = 0;
        return new LeaveStatementDto
        {
            Balance = Balance(person, totals, shown, policy), YearStart = start, YearEnd = end, CarriedLeft = carried, CarriedUntil = until,
            Years = (await context.LeaveEntries.Where(e => e.EmployeeId == person.Id).Select(e => e.Year).Distinct().ToListAsync()).OrderByDescending(y => y).ToList(),
            EntitlementId = await context.LeaveEntitlements.Where(e => e.EmployeeId == person.Id && e.Year == shown && e.DeletedAt == null && e.LastDeletedById == null)
                .OrderByDescending(e => e.CreatedAt).Select(e => (Guid?)e.Id).FirstOrDefaultAsync(),
            Lines = lines.Select(line => new LeaveLineDto
            {
                Id = line.Id, RecordedAt = line.CreatedAt, Date = line.Date, Kind = line.Kind, Days = line.Days, Balance = running += line.Days, Note = line.Note,
                LeaveRequestId = line.LeaveRequestId, RecordedBy = line.CreatedBy is null ? null : $"{line.CreatedBy.FirstName} {line.CreatedBy.LastName}".Trim(),
            }).ToList(),
        };
    }

    private static LeaveBalanceDto Balance(Employee person, LeaveTotals totals, int year, LeavePolicy policy) => new()
    {
        EmployeeId = person.Id, EmployeeName = $"{person.FirstName} {person.LastName}".Trim(), StaffNumber = person.StaffNumber,
        Department = person.Department?.Name, Designation = person.Designation?.Name, Year = year, DaysPerYear = policy.DaysPerYear(person, year),
        Allowed = totals.Allowed, Used = totals.Used, Waiting = totals.Waiting, Closed = totals.Closed, Balance = totals.Balance, Confirmed = totals.Confirmed,
    };

    private async Task<Result> Locked(Func<LeaveLedger, Task> change)
    {
        await using var transaction = context.Database.IsRelational() && context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync() : null;
        await change(new LeaveLedger(context));
        if (transaction is not null) await transaction.CommitAsync();
        return Result.Success();
    }
}
