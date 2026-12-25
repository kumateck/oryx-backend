using APP.Services;
using DOMAIN.Entities.Payroll;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class PayrollRepository
{
    private const int MostBands = 20;

    public async Task<Result<PayrollRulesDto>> GetPayrollRules() => mapper.Map<PayrollRulesDto>(await PayrollControls.Rules(context));

    public async Task<Result> UpdatePayrollRules(PayrollRulesDto request)
    {
        if (!Enum.IsDefined(request.PartMonth))
            return Error.Validation("PayrollRules.PartMonth", "Choose how part of a month is paid.");
        if (request.PartMonthDays is < 1 or > 31)
            return Error.Validation("PayrollRules.PartMonthDays", "A month's pay can be divided by 1 to 31 days.");
        decimal[] percentages =
        [
            request.BonusTaxRate, request.BonusLimitPercent, request.OvertimeTaxRate, request.OvertimeLimitPercent, request.OvertimeExcessTaxRate,
            request.NonResidentTaxRate, request.NonResidentBonusTaxRate, request.CasualTaxRate,
        ];
        if (percentages.Any(value => value is < 0 or > 100)) return Error.Validation("PayrollRules.Percentage", "Enter each rate and limit as a percentage from 0 to 100.");
        if (request.OvertimeIncomeLimit < 0) return Error.Validation("PayrollRules.IncomeLimit", "The yearly pay limit for overtime tax cannot be below 0.");

        var rules = await context.PayrollRules.FirstOrDefaultAsync();
        if (rules is null) context.PayrollRules.Add(rules = new PayrollRules { Id = Guid.NewGuid() });
        request.PartMonthDays ??= rules.PartMonthDays;
        mapper.Map(request, rules);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<List<PayeTaxScheduleDto>>> GetTaxSchedules()
    {
        var bands = await context.PayeTaxBands.AsNoTracking().ToListAsync();
        var today = DateTime.UtcNow.Date;
        var current = bands.Where(b => b.EffectiveFrom.Date <= today).Select(b => (DateTime?)b.EffectiveFrom.Date).Max();
        return bands.GroupBy(b => b.EffectiveFrom.Date).OrderByDescending(g => g.Key).Select(g =>
        {
            var ordered = g.OrderBy(b => b.LowerBound).ToList();
            return new PayeTaxScheduleDto
            {
                EffectiveFrom = PayrollPeriod.Day(g.Key), Current = g.Key == current, Problem = PayTax.Problem(ordered),
                Bands = ordered.Select(b => new PayeTaxScheduleBandDto { UpTo = b.UpperBound, Rate = b.Rate }).ToList(),
            };
        }).ToList();
    }

    /// <summary>Saves a complete set of bands at once, so payroll never runs on half a schedule or on two of them.</summary>
    public async Task<Result> CreateTaxSchedule(CreatePayeTaxScheduleRequest request)
    {
        var bands = request.Bands ?? [];
        if (bands.Count is 0 or > MostBands) return Error.Validation("TaxSchedule.Bands", $"Enter 1 to {MostBands} bands.");
        if (bands.Any(b => b.Rate is < 0 or > 100)) return Error.Validation("TaxSchedule.Rate", "Enter each rate as a percentage from 0 to 100.");
        if (bands[^1].UpTo is not null) return Error.Validation("TaxSchedule.LastBand", "Leave the upper limit of the last band empty. It covers all income above the others.");
        for (var i = 0; i < bands.Count - 1; i++)
            if (bands[i].UpTo is not { } limit || limit <= (i == 0 ? 0 : bands[i - 1].UpTo))
                return Error.Validation("TaxSchedule.Order", $"Band {i + 1} must end at a higher yearly income than the one before it.");

        var start = PayrollPeriod.Day(request.EffectiveFrom);
        var nextDay = start.AddDays(1);
        if (await context.PayeTaxBands.AnyAsync(b => b.EffectiveFrom >= start && b.EffectiveFrom < nextDay))
            return Error.Conflict("TaxSchedule.Exists", "Tax bands already start on that date. Delete them first to replace them.");

        context.PayeTaxBands.AddRange(bands.Select((band, i) => new PayeTaxBand
        {
            Id = Guid.NewGuid(), LowerBound = i == 0 ? 0 : bands[i - 1].UpTo!.Value, UpperBound = band.UpTo, Rate = band.Rate, EffectiveFrom = start,
        }));
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeleteTaxSchedule(DateTime effectiveFrom, Guid userId)
    {
        var start = PayrollPeriod.Day(effectiveFrom);
        var nextDay = start.AddDays(1);
        var bands = await context.PayeTaxBands.Where(b => b.EffectiveFrom >= start && b.EffectiveFrom < nextDay).ToListAsync();
        if (bands.Count == 0) return Error.NotFound("TaxSchedule.NotFound", "No tax bands start on that date.");
        foreach (var band in bands) (band.DeletedAt, band.LastDeletedById) = (DateTime.UtcNow, userId);
        await context.SaveChangesAsync();
        return Result.Success();
    }
}
