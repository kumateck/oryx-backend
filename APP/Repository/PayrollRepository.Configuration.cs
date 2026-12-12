using APP.Services;
using DOMAIN.Entities.Payroll;
using Microsoft.EntityFrameworkCore;
using SHARED;

namespace APP.Repository;

public partial class PayrollRepository
{
    public async Task<Result<Guid>> CreatePayGrade(CreatePayGradeRequest request)
    {
        var payGrade = mapper.Map<PayGrade>(request);
        await context.PayGrades.AddAsync(payGrade);
        await context.SaveChangesAsync();
        return payGrade.Id;
    }

    public async Task<Result<List<PayGradeDto>>> GetPayGrades()
    {
        var payGrades = await context.PayGrades.OrderBy(p => p.MinSalary).ToListAsync();
        return mapper.Map<List<PayGradeDto>>(payGrades);
    }

    public async Task<Result> UpdatePayGrade(Guid id, CreatePayGradeRequest request)
    {
        var payGrade = await context.PayGrades.FirstOrDefaultAsync(p => p.Id == id);
        if (payGrade is null)
        {
            return Error.NotFound("PayGrade.NotFound", "Pay grade not found");
        }

        mapper.Map(request, payGrade);
        context.PayGrades.Update(payGrade);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result> DeletePayGrade(Guid id, Guid userId)
    {
        var payGrade = await context.PayGrades.FirstOrDefaultAsync(p => p.Id == id);
        if (payGrade is null)
        {
            return Error.NotFound("PayGrade.NotFound", "Pay grade not found");
        }

        payGrade.DeletedAt = DateTime.UtcNow;
        payGrade.LastDeletedById = userId;
        context.PayGrades.Update(payGrade);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<Guid>> CreateSsnitRate(CreateSsnitRateRequest request)
    {
        if (new[] { request.EmployeeRate, request.EmployerRate, request.Tier2Rate }.Any(value => value is < 0 or > 100))
            return Error.Validation("SsnitRate.Rate", "Enter each rate as a percentage from 0 to 100.");
        if (request.Tier2Rate > request.EmployeeRate + request.EmployerRate)
            return Error.Validation("SsnitRate.Tier2", "Tier 2 is part of the employee and employer contributions, so it cannot be more than both together.");
        if (request.InsurableEarningsCeiling <= 0)
            return Error.Validation("SsnitRate.Ceiling", "Enter the highest monthly salary that contributions are charged on.");
        request.EffectiveFrom = PayrollPeriod.Day(request.EffectiveFrom);
        if (await context.SsnitRates.AnyAsync(r => r.EffectiveFrom == request.EffectiveFrom))
            return Error.Conflict("SsnitRate.Exists", "A SSNIT rate already starts on that date. Delete it first to replace it.");

        var rate = mapper.Map<SsnitRate>(request);
        await context.SsnitRates.AddAsync(rate);
        await context.SaveChangesAsync();
        return rate.Id;
    }

    public async Task<Result<List<SsnitRateDto>>> GetSsnitRates()
    {
        var rates = await context.SsnitRates
            .OrderByDescending(r => r.EffectiveFrom)
            .ToListAsync();
        return mapper.Map<List<SsnitRateDto>>(rates);
    }

    public async Task<Result> DeleteSsnitRate(Guid id, Guid userId)
    {
        var rate = await context.SsnitRates.FirstOrDefaultAsync(r => r.Id == id);
        if (rate is null)
        {
            return Error.NotFound("SsnitRate.NotFound", "SSNIT rate not found");
        }

        rate.DeletedAt = DateTime.UtcNow;
        rate.LastDeletedById = userId;
        context.SsnitRates.Update(rate);
        await context.SaveChangesAsync();
        return Result.Success();
    }

    public async Task<Result<Guid>> CreateOvertimeRate(CreateOvertimeRateRequest request)
    {
        if (request.MonthlyHours is <= 0 or > 744)
            return Error.Validation("OvertimeRate.MonthlyHours", "Enter the normal working hours in a month, up to 744.");
        if (new[] { request.WorkingDayRate, request.RestDayRate, request.HolidayRate }.Any(rate => rate is < 0 or > 10))
            return Error.Validation("OvertimeRate.Rate", "A rate is a multiple of hourly pay, from 0 to 10. Time and a half is 1.5.");
        if (!request.JuniorStaff && !request.SeniorStaff && !request.SeniorManagement)
            return Error.Validation("OvertimeRate.Grades", "Choose at least one staff grade that is paid overtime.");

        var start = DateTime.SpecifyKind(request.EffectiveFrom.Date, DateTimeKind.Utc);
        if (await context.OvertimeRates.AnyAsync(r => r.EffectiveFrom == start))
            return Error.Conflict("OvertimeRate.Exists", "An overtime rate already starts on that date. Delete it first to replace it.");

        var rate = mapper.Map<OvertimeRate>(request);
        rate.EffectiveFrom = start;
        await context.OvertimeRates.AddAsync(rate);
        await context.SaveChangesAsync();
        return rate.Id;
    }

    public async Task<Result<List<OvertimeRateDto>>> GetOvertimeRates() =>
        mapper.Map<List<OvertimeRateDto>>(await context.OvertimeRates.OrderByDescending(r => r.EffectiveFrom).ToListAsync());

    public async Task<Result> DeleteOvertimeRate(Guid id, Guid userId)
    {
        var rate = await context.OvertimeRates.FirstOrDefaultAsync(r => r.Id == id);
        if (rate is null) return Error.NotFound("OvertimeRate.NotFound", "Overtime rate not found");

        rate.DeletedAt = DateTime.UtcNow;
        rate.LastDeletedById = userId;
        await context.SaveChangesAsync();
        return Result.Success();
    }
}
