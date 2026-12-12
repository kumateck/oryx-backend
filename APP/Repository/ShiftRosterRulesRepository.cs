using APP.IRepository;
using APP.Services.Shifts;
using DOMAIN.Entities.ShiftRosters;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public class ShiftRosterRulesRepository(ApplicationDbContext context) : IShiftRosterRulesRepository
{
    private const int LongestNotice = 90;

    public async Task<Result<ShiftRosterRulesDto>> GetRules()
    {
        var rules = await RosterHistory.Rules(context);
        return new ShiftRosterRulesDto { ApprovalRequired = rules.ApprovalRequired, NoticeDays = rules.NoticeDays, Swaps = rules.Swaps, StopShortRosters = rules.StopShortRosters };
    }

    public async Task<Result> UpdateRules(ShiftRosterRulesDto request)
    {
        if (request.NoticeDays is < 0 or > LongestNotice)
            return Error.Validation("ShiftRosterRules.Notice", $"Notice can be 0 to {LongestNotice} days.");
        if (!Enum.IsDefined(request.Swaps))
            return Error.Validation("ShiftRosterRules.Swaps", "Choose how shifts are swapped.");

        var rules = await RosterHistory.Rules(context);
        if (rules.Id == Guid.Empty)
        {
            rules.Id = Guid.NewGuid();
            context.ShiftRosterRules.Add(rules);
        }
        rules.ApprovalRequired = request.ApprovalRequired;
        rules.NoticeDays = request.NoticeDays;
        rules.Swaps = request.Swaps;
        rules.StopShortRosters = request.StopShortRosters;
        await context.SaveChangesAsync();
        return Result.Success();
    }
}
