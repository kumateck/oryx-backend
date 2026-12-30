using APP.IRepository;
using APP.Services.Employees;
using APP.Utils;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.EmploymentContracts;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;
using SHARED.Services.Identity;

namespace APP.Repository;

/// <summary>The terms people work under, the end of their probation, and what changed about their job over time.</summary>
public class EmploymentContractRepository(ApplicationDbContext context, ICurrentUserService currentUser) : IEmploymentContractRepository
{
    private static readonly Error NotFound = Error.NotFound("EmploymentContract.NotFound", "Contract not found.");
    private static readonly Error Closed = Error.Conflict("EmploymentContract.Closed", "This contract is over, so it stays as it was.");
    private static readonly Error Changed = Error.Conflict("EmploymentContract.Changed", "This person's contract was changed a moment ago. Reload and try again.");

    public async Task<Result<Paginateable<IEnumerable<EmploymentContractListDto>>>> GetContracts(int page, int pageSize, string searchQuery,
        Guid? departmentId, bool attentionOnly, bool? hasContract = null)
    {
        var query = context.Employees.AsNoTracking().IgnoreAutoIncludes().Include(person => person.Department).Include(person => person.Designation)
            .Where(person => person.Status == EmployeeStatus.Active);
        if (departmentId is { } department) query = query.Where(person => person.DepartmentId == department);
        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            var text = searchQuery.Trim().ToLower();
            query = query.Where(person => (person.FirstName + " " + person.LastName).ToLower().Contains(text) || person.StaffNumber.ToLower().Contains(text));
        }
        if (hasContract is { } recorded)
            query = query.Where(person => context.EmploymentContracts.Any(item => item.EmployeeId == person.Id && item.ClosedOn == null) == recorded);
        query = query.OrderBy(person => person.FirstName).ThenBy(person => person.LastName).ThenBy(person => person.Id);

        var rules = await ContractWatch.Rules(context);
        if (!attentionOnly)
        {
            var people = await PaginationHelper.GetPaginatedResultAsync(query, page, pageSize, person => person);
            var shown = people.Data.ToList();
            var contracts = await Contracts(shown);
            return new Paginateable<IEnumerable<EmploymentContractListDto>>
            {
                Data = shown.Select(person => Line<EmploymentContractListDto>(person, contracts[person.Id].ToList(), rules)).ToList(),
                PageIndex = people.PageIndex, PageCount = people.PageCount, TotalRecordCount = people.TotalRecordCount,
                StartPageIndex = people.StartPageIndex, StopPageIndex = people.StopPageIndex,
            };
        }
        var everyone = await query.ToListAsync();
        var all = await Contracts(everyone);
        return PaginationHelper.Paginate(page, pageSize, everyone.Select(person => Line<EmploymentContractListDto>(person, all[person.Id].ToList(), rules))
            .Where(line => line.Attention != ContractAttention.None).OrderBy(line => line.AttentionDate ?? DateTime.MaxValue).ToList());
    }

    public async Task<Result<EmploymentFileDto>> GetFile(Guid employeeId)
    {
        var person = await context.Employees.AsNoTracking().IgnoreAutoIncludes().Include(item => item.Department).Include(item => item.Designation)
            .FirstOrDefaultAsync(item => item.Id == employeeId);
        if (person is null) return Error.NotFound("Employee.NotFound", "Employee not found.");

        var contracts = await context.EmploymentContracts.AsNoTracking().Include(item => item.ConfirmedBy).Where(item => item.EmployeeId == employeeId)
            .OrderByDescending(item => item.StartDate).ToListAsync();
        var file = Line<EmploymentFileDto>(person, contracts, await ContractWatch.Rules(context));
        if (person.Status != EmployeeStatus.Active) (file.Attention, file.AttentionDate) = (ContractAttention.None, null);
        file.DateEmployed = person.DateEmployed;
        file.Status = person.Status;
        file.Rules = (await GetRules()).Value;
        file.Contracts = contracts.Select(item => new EmploymentContractDto
        {
            Id = item.Id, Kind = item.Kind, StartDate = item.StartDate, EndDate = item.EndDate, ProbationEndDate = item.ProbationEndDate,
            ConfirmedOn = item.ConfirmedOn, ConfirmedBy = item.ConfirmedBy is null ? null : $"{item.ConfirmedBy.FirstName} {item.ConfirmedBy.LastName}".Trim(),
            ClosedOn = item.ClosedOn, Note = item.Note,
        }).ToList();
        file.History = await context.JobHistory.AsNoTracking().Where(item => item.EmployeeId == employeeId)
            .OrderByDescending(item => item.Date).ThenByDescending(item => item.CreatedAt).Select(item => new JobHistoryDto
            {
                Id = item.Id, Date = item.Date, What = item.What, From = item.From, To = item.To,
                RecordedBy = item.CreatedBy == null ? null : item.CreatedBy.FirstName + " " + item.CreatedBy.LastName,
            }).ToListAsync();
        return file;
    }

    public async Task<Result<Guid>> Create(SaveEmploymentContractRequest request)
    {
        var person = await context.Employees.FirstOrDefaultAsync(item => item.Id == request.EmployeeId);
        if (person is null) return Error.NotFound("Employee.NotFound", "Employee not found.");
        if (person.Status != EmployeeStatus.Active) return Error.Validation("EmploymentContract.Employee", "Contracts are for people who work here now.");
        if (Problem(request, person) is { } problem) return problem;

        var start = Day(request.StartDate);
        var current = await context.EmploymentContracts.Where(item => item.EmployeeId == person.Id && item.ClosedOn == null).ToListAsync();
        if (current.Any(item => item.StartDate >= start))
            return Error.Validation("EmploymentContract.Start", "The new contract must start after the one it follows.");
        foreach (var item in current) item.ClosedOn = start;

        var contract = new EmploymentContract { Id = Guid.NewGuid(), EmployeeId = person.Id };
        Fill(contract, request);
        context.EmploymentContracts.Add(contract);
        await SetType(person, contract);
        var saved = await Save();
        return saved.IsFailure ? saved.Error : contract.Id;
    }

    public async Task<Result> Update(Guid id, SaveEmploymentContractRequest request)
    {
        var contract = await context.EmploymentContracts.Include(item => item.Employee).FirstOrDefaultAsync(item => item.Id == id);
        if (contract is null) return NotFound;
        if (contract.ClosedOn is not null) return Closed;
        if (contract.EmployeeId != request.EmployeeId) return Error.Validation("EmploymentContract.Employee", "A contract stays with the person it was made for.");
        if (Problem(request, contract.Employee) is { } problem) return problem;
        if (contract.ConfirmedOn is not null && Same(contract.ProbationEndDate, request.ProbationEndDate) is false)
            return Error.Validation("EmploymentContract.Confirmed", "The probation is already confirmed, so its end date stays.");
        var start = Day(request.StartDate);
        if (await context.EmploymentContracts.AnyAsync(item => item.EmployeeId == contract.EmployeeId && item.Id != id && item.StartDate >= start))
            return Error.Validation("EmploymentContract.Start", "The contract must start after the one it follows.");
        foreach (var before in await context.EmploymentContracts
                     .Where(item => item.EmployeeId == contract.EmployeeId && item.Id != id && item.ClosedOn == contract.StartDate).ToListAsync())
            before.ClosedOn = start;
        Fill(contract, request);
        await SetType(contract.Employee, contract);
        return await Save();
    }

    public async Task<Result> Confirm(Guid id, ConfirmEmploymentRequest request)
    {
        var contract = await context.EmploymentContracts.Include(item => item.Employee).FirstOrDefaultAsync(item => item.Id == id);
        if (contract is null) return NotFound;
        if (Waiting(contract) is { } problem) return problem;
        var day = Day(request.Date);
        if (day < contract.StartDate || day > Day(DateTime.UtcNow)) return Error.Validation("EmploymentContract.ConfirmDate", "Choose a day from the start of the contract to today.");
        contract.ConfirmedOn = day;
        contract.ConfirmedById = currentUser.UserId;
        context.JobHistory.Add(new JobHistoryEntry { Id = Guid.NewGuid(), EmployeeId = contract.EmployeeId, Date = day, What = "Probation", To = "Confirmed" });
        return await Save();
    }

    public async Task<Result> ExtendProbation(Guid id, ExtendProbationRequest request)
    {
        var contract = await context.EmploymentContracts.Include(item => item.Employee).FirstOrDefaultAsync(item => item.Id == id);
        if (contract is null) return NotFound;
        if (Waiting(contract) is { } problem) return problem;
        var day = Day(request.ProbationEndDate);
        if (day <= contract.ProbationEndDate) return Error.Validation("EmploymentContract.Probation", "Choose a day after the probation ends now.");
        if (contract.EndDate < day) return Error.Validation("EmploymentContract.Probation", "The probation cannot end after the contract.");
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 200) return Error.Validation("EmploymentContract.Reason", "Say why in up to 200 characters.");
        context.JobHistory.Add(new JobHistoryEntry
        {
            Id = Guid.NewGuid(), EmployeeId = contract.EmployeeId, Date = Day(DateTime.UtcNow), What = "Probation",
            From = $"Until {contract.ProbationEndDate:dd MMM yyyy}", To = $"Extended to {day:dd MMM yyyy}: {reason}",
        });
        contract.ProbationEndDate = day;
        return await Save();
    }

    public async Task<Result<EmploymentRulesDto>> GetRules()
    {
        var rules = await ContractWatch.Rules(context);
        return new EmploymentRulesDto
        {
            ProbationMonths = rules.ProbationMonths, FixedTermMonths = rules.FixedTermMonths, TemporaryMonths = rules.TemporaryMonths,
            TemporaryLimitMonths = rules.TemporaryLimitMonths, ReminderDays = rules.ReminderDays, NoticeDays = rules.NoticeDays,
        };
    }

    public async Task<Result> UpdateRules(EmploymentRulesDto request)
    {
        if (request.ProbationMonths is < 0 or > 24) return Error.Validation("EmploymentRules.Probation", "Probation can be 0 to 24 months.");
        if (request.FixedTermMonths is < 1 or > 120) return Error.Validation("EmploymentRules.FixedTerm", "A fixed-term contract can be 1 to 120 months.");
        if (request.TemporaryLimitMonths is < 1 or > 24) return Error.Validation("EmploymentRules.Limit", "The limit for temporary work can be 1 to 24 months.");
        if (request.TemporaryMonths < 1 || request.TemporaryMonths > request.TemporaryLimitMonths)
            return Error.Validation("EmploymentRules.Temporary", "Temporary work can be 1 month up to its limit.");
        if (request.ReminderDays is < 1 or > 180) return Error.Validation("EmploymentRules.Reminder", "Remind 1 to 180 days ahead.");
        if (request.NoticeDays is < 0 or > 365) return Error.Validation("EmploymentRules.Notice", "Notice can be 0 to 365 days.");

        var rules = await ContractWatch.Rules(context);
        if (rules.Id == Guid.Empty)
        {
            rules.Id = Guid.NewGuid();
            context.EmploymentRules.Add(rules);
        }
        (rules.ProbationMonths, rules.FixedTermMonths, rules.TemporaryMonths) = (request.ProbationMonths, request.FixedTermMonths, request.TemporaryMonths);
        (rules.TemporaryLimitMonths, rules.ReminderDays, rules.NoticeDays) = (request.TemporaryLimitMonths, request.ReminderDays, request.NoticeDays);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    private async Task<ILookup<Guid, EmploymentContract>> Contracts(List<Employee> people)
    {
        var ids = people.Select(person => person.Id).ToList();
        return (await context.EmploymentContracts.AsNoTracking().Where(item => ids.Contains(item.EmployeeId)).ToListAsync()).ToLookup(item => item.EmployeeId);
    }

    private static T Line<T>(Employee person, IReadOnlyCollection<EmploymentContract> contracts, EmploymentRules rules) where T : EmploymentContractListDto, new()
    {
        var current = ContractWatch.Current(contracts);
        var (attention, date) = ContractWatch.Look(person, contracts, rules, DateTime.UtcNow);
        return new T
        {
            EmployeeId = person.Id, EmployeeName = $"{person.FirstName} {person.LastName}".Trim(), StaffNumber = person.StaffNumber,
            Department = person.Department?.Name, Designation = person.Designation?.Name, Kind = current?.Kind, StartDate = current?.StartDate,
            EndDate = current?.EndDate, ProbationEndDate = current?.ProbationEndDate, ConfirmedOn = current?.ConfirmedOn, Attention = attention, AttentionDate = date,
        };
    }

    private static Error Problem(SaveEmploymentContractRequest request, Employee person)
    {
        if (!Enum.IsDefined(request.Kind)) return Error.Validation("EmploymentContract.Kind", "Choose the type of contract.");
        var start = request.StartDate.Date;
        if (start < person.DateEmployed.Date) return Error.Validation("EmploymentContract.Start", $"The contract cannot start before the person was employed, {person.DateEmployed:dd MMM yyyy}.");
        if (request.Kind == ContractKind.Permanent && request.EndDate is not null) return Error.Validation("EmploymentContract.End", "A permanent contract has no end date.");
        if (request.Kind != ContractKind.Permanent && request.EndDate is null) return Error.Validation("EmploymentContract.End", "Enter the last day of this contract.");
        if (request.EndDate?.Date < start) return Error.Validation("EmploymentContract.End", "The contract must end on or after its first day.");
        if (request.ProbationEndDate?.Date < start || request.ProbationEndDate?.Date > request.EndDate?.Date)
            return Error.Validation("EmploymentContract.Probation", "The probation must end within the contract.");
        return request.Note?.Trim().Length > 1000 ? Error.Validation("EmploymentContract.Note", "Keep the note under 1000 characters.") : null;
    }

    private static Error Waiting(EmploymentContract contract)
    {
        if (contract.ClosedOn is not null) return Closed;
        if (contract.ProbationEndDate is null) return Error.Validation("EmploymentContract.Probation", "This contract has no probation.");
        return contract.ConfirmedOn is not null ? Error.Conflict("EmploymentContract.Confirmed", "This person is already confirmed.") : null;
    }

    private static void Fill(EmploymentContract contract, SaveEmploymentContractRequest request)
    {
        contract.Kind = request.Kind;
        contract.StartDate = Day(request.StartDate);
        contract.EndDate = request.EndDate is { } end ? Day(end) : null;
        contract.ProbationEndDate = request.ProbationEndDate is { } probation ? Day(probation) : null;
        contract.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
    }

    /// <summary>The employee record knows only casual and permanent, and payroll reads it, so it follows the contract.</summary>
    private async Task SetType(Employee person, EmploymentContract contract)
    {
        person.Type = contract.Kind == ContractKind.Temporary ? EmployeeType.Casual : EmployeeType.Permanent;
        await JobHistory.Record(context, person, contract.StartDate);
    }

    private async Task<Result> Save()
    {
        try
        {
            await context.SaveChangesAsync();
            return Result.Success();
        }
        catch (DbUpdateException error) when (error is DbUpdateConcurrencyException
            || error.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation }) { return Changed; }
    }

    private static bool Same(DateTime? one, DateTime? other) => one?.Date == other?.Date;
    private static DateTime Day(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);
}
