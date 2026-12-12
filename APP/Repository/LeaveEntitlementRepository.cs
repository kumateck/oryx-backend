using APP.Extensions;
using APP.IRepository;
using APP.Services.Leave;
using APP.Utils;
using AutoMapper;
using DOMAIN.Entities.LeaveBalances;
using DOMAIN.Entities.LeaveEntitlements;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class LeaveEntitlementRepository(ApplicationDbContext context, IMapper mapper) : ILeaveEntitlementRepository
{
    public async Task<Result<Guid>> CreateLeaveEntitlement(LeaveEntitlementDto leaveEntitlementRequest)
    {
        if (await Problem(leaveEntitlementRequest) is { } problem) return problem;

        var employee = await context.Employees
            .FirstOrDefaultAsync(e => e.Id == leaveEntitlementRequest.EmployeeId);

        if (employee is null)
        {
            return Error.NotFound("Employee.NotFound", "Employee is not found");
        }

        var existingEntitlement =
            await context.LeaveEntitlements.FirstOrDefaultAsync(l =>
                l.EmployeeId == leaveEntitlementRequest.EmployeeId
                && l.Year == leaveEntitlementRequest.Year
                && l.LastDeletedById == null);

        if (existingEntitlement is not null)
        {
            return Error.Validation("LeaveEntitlement.AlreadyExists", "Leave entitlement already exists");
        }

        var leaveEntitlement = mapper.Map<LeaveEntitlement>(leaveEntitlementRequest);

        await context.LeaveEntitlements.AddAsync(leaveEntitlement);
        await context.SaveChangesAsync();
        await new LeaveLedger(context).Give([employee], DateTime.UtcNow);

        return leaveEntitlement.Id;
    }

    public async Task<Result<LeaveEntitlementDto>> GetLeaveEntitlement(Guid leaveEntitlementId)
    {
        var leaveEntitlement = await context.LeaveEntitlements
            .FirstOrDefaultAsync(l => l.Id == leaveEntitlementId
            && l.LastDeletedById == null);

        return leaveEntitlement is null ?
            Error.NotFound("LeaveEntitlement.NotFound", "Leave entitlement is not found") :
            Result.Success(mapper.Map<LeaveEntitlementDto>(leaveEntitlement));
    }

    public async Task<Result<Paginateable<IEnumerable<LeaveEntitlementDto>>>> GetLeaveEntitlements(int page, int pageSize, string searchQuery)
    {
        var query = context.LeaveEntitlements
            .Where(l => l.LastDeletedById == null)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            query = query.WhereSearch(searchQuery);
        }

        return await PaginationHelper.GetPaginatedResultAsync(
            query,
            page,
            pageSize,
            mapper.Map<LeaveEntitlementDto>
        );
    }

    public async Task<Result> UpdateLeaveEntitlement(Guid id, LeaveEntitlementDto leaveEntitlementDto)
    {
        var query = context.LeaveEntitlements.AsQueryable();
        var leaveEntitlement = await query
            .FirstOrDefaultAsync(l => l.Id == id && l.LastDeletedById == null);
        if (leaveEntitlement is null)
        {
            return Error.NotFound("LeaveEntitlement.NotFound", "Leave entitlement is not found");
        }

        if (await Problem(leaveEntitlementDto) is { } problem) return problem;
        if (leaveEntitlementDto.EmployeeId != leaveEntitlement.EmployeeId || leaveEntitlementDto.Year != leaveEntitlement.Year)
            return Error.Validation("LeaveEntitlement.Identity", "Only the days can change. Make a new entitlement for another person or year.");

        leaveEntitlement.DaysAllowed = leaveEntitlementDto.DaysAllowed;
        await context.SaveChangesAsync();
        if (await context.Employees.FirstOrDefaultAsync(e => e.Id == leaveEntitlement.EmployeeId) is { } employee)
            await new LeaveLedger(context).Give([employee], DateTime.UtcNow);
        return Result.Success();
    }

    /// <summary>The year is the one the leave year starts in, and no year that is over can change.</summary>
    private async Task<Error> Problem(LeaveEntitlementDto request)
    {
        var rules = await LeavePolicy.Rules(context);
        if (request.Year < LeaveYear.Of(DateTime.UtcNow, rules.YearStartMonth))
            return Error.Validation("LeaveEntitlement.Year", "The leave year must be this one or a later one.");
        return request.DaysAllowed < LeaveRules.LegalMinimum
            ? Error.Validation("LeaveEntitlement.Days", $"The Labour Act gives at least {LeaveRules.LegalMinimum} working days a year.") : null;
    }

    public async Task<Result> DeleteLeaveEntitlement(Guid id, Guid userId)
    {
        var leaveEntitlement = await context.LeaveEntitlements
            .FirstOrDefaultAsync(l => l.Id == id && l.LastDeletedById == null);
        if (leaveEntitlement is null)
        {
            return Error.NotFound("LeaveEntitlement.NotFound", "Leave entitlement is not found");
        }

        leaveEntitlement.DeletedAt = DateTime.UtcNow;
        leaveEntitlement.LastDeletedById = userId;
        context.LeaveEntitlements.Update(leaveEntitlement);
        await context.SaveChangesAsync();
        return Result.Success();
    }
}