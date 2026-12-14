using APP.Services.Leave;
using DOMAIN.Entities.Employees;
using DOMAIN.Entities.LeaveBalances;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class LeaveBalanceRepository
{
    public async Task<Result<LeaveRulesDto>> GetRules()
    {
        var rules = await LeavePolicy.Rules(context);
        return new LeaveRulesDto
        {
            Saved = rules.Id != Guid.Empty, Grant = rules.Grant, YearStartMonth = rules.YearStartMonth, MinimumDays = rules.MinimumDays,
            CarryOverDays = rules.CarryOverDays, CarryOverMonths = rules.CarryOverMonths, YearStartFixed = await DaysWereGiven(),
            Grades = rules.Grades.OrderBy(g => g.Level).Select(g => new LeaveGradeRuleDto
            {
                Level = g.Level, DaysPerYear = g.DaysPerYear, CarryOverDays = g.CarryOverDays, CarryOverMonths = g.CarryOverMonths,
            }).ToList(),
        };
    }

    /// <summary>Saves the rules and at once gives everybody the days they are due under them.</summary>
    public async Task<Result> UpdateRules(LeaveRulesDto request)
    {
        if (Problem(request) is { } problem) return problem;

        var rules = await LeavePolicy.Rules(context);
        if (rules.YearStartMonth != request.YearStartMonth && await DaysWereGiven())
            return Error.Validation("LeaveRules.YearStart", "Days have already been given for this leave year, so the month it starts in can no longer change.");

        return await Locked(async ledger =>
        {
            if (rules.Id == Guid.Empty)
            {
                rules.Id = Guid.NewGuid();
                context.LeaveRules.Add(rules);
            }
            if (rules.YearStartMonth != request.YearStartMonth)
                foreach (var line in await context.LeaveEntries.IgnoreQueryFilters().ToListAsync()) line.Year = LeaveYear.Of(line.Date, request.YearStartMonth);

            (rules.Grant, rules.YearStartMonth, rules.MinimumDays) = (request.Grant, request.YearStartMonth, request.MinimumDays);
            (rules.CarryOverDays, rules.CarryOverMonths) = (request.CarryOverDays, request.CarryOverMonths);
            context.RemoveRange(rules.Grades);
            rules.Grades = [];
            context.AddRange((request.Grades ?? []).Select(g => new LeaveGradeRule
            {
                Id = Guid.NewGuid(), LeaveRulesId = rules.Id, Level = g.Level, DaysPerYear = g.DaysPerYear,
                CarryOverDays = g.CarryOverDays, CarryOverMonths = g.CarryOverMonths,
            }));
            await context.SaveChangesAsync();
            await ledger.Give(await context.Employees.Where(e => e.Status == EmployeeStatus.Active).ToListAsync(), DateTime.UtcNow);
        });
    }

    private static Error Problem(LeaveRulesDto request)
    {
        if (!Enum.IsDefined(request.Grant)) return Error.Validation("LeaveRules.Grant", "Choose how staff earn their days.");
        if (request.YearStartMonth is < 1 or > 12) return Error.Validation("LeaveRules.YearStart", "Choose the month the leave year starts in.");
        if (request.MinimumDays is < LeaveRules.LegalMinimum or > MostDays)
            return Error.Validation("LeaveRules.Minimum", $"The Labour Act gives at least {LeaveRules.LegalMinimum} working days a year.");
        var grades = request.Grades ?? [];
        if (grades.Any(g => !Enum.IsDefined(g.Level)) || grades.Select(g => g.Level).Distinct().Count() != grades.Count)
            return Error.Validation("LeaveRules.Grades", "Enter each staff grade once.");
        if (grades.Any(g => g.DaysPerYear is < LeaveRules.LegalMinimum or > MostDays))
            return Error.Validation("LeaveRules.GradeDays", $"A grade needs at least {LeaveRules.LegalMinimum} days a year.");
        if (grades.Select(g => (g.CarryOverDays, g.CarryOverMonths)).Append((request.CarryOverDays, request.CarryOverMonths))
            .Any(carry => carry.CarryOverDays is < 0 or > MostDays || carry.CarryOverMonths is < 1 or > 12))
            return Error.Validation("LeaveRules.CarryOver", "Carried days cannot be negative, and they last 1 to 12 months.");
        return null;
    }

    private Task<bool> DaysWereGiven() =>
        context.LeaveEntries.IgnoreQueryFilters().AnyAsync(e => e.Kind == LeaveEntryKind.Given || e.Kind == LeaveEntryKind.CarriedIn);
}
