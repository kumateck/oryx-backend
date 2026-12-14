using DOMAIN.Entities.Employees;
using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services;

/// <summary>What a person earned in the month, split the way GRA taxes it.</summary>
public sealed record TaxablePay(decimal Salary, decimal Other, decimal Bonus, decimal Overtime, decimal MonthlySalary, decimal MonthlyTaxableAllowances,
    decimal Pension, decimal MonthlyReliefs, decimal BonusTaxedThisYear, EmployeeLevel? Level);

/// <summary><see cref="Income"/> is taxed with the salary. The special parts are taxed on their own.</summary>
public sealed record TaxResult(decimal Income, decimal IncomeTax, decimal OtherTaxable, decimal BonusSpecial, decimal BonusTax, decimal OvertimeSpecial, decimal OvertimeTax)
{
    public decimal Total => IncomeTax + BonusTax + OvertimeTax;
}

/// <summary>Income tax on one month's pay. Amounts are rounded to the pesewa, halves up.</summary>
public static class PayTax
{
    public static decimal Money(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static TaxResult On(TaxablePay pay, PayTaxStatus status, PayrollRules rules, IReadOnlyList<PayeTaxBand> bands)
    {
        if (status == PayTaxStatus.Casual)
        {
            var all = pay.Salary + pay.Other + pay.Bonus + pay.Overtime;
            return new TaxResult(all, Money(all * rules.CasualTaxRate / 100), pay.Other + pay.Overtime, 0, 0, 0, 0);
        }

        if (status == PayTaxStatus.NonResident)
        {
            var chargeable = Math.Max(pay.Salary + pay.Other - pay.Pension, 0);
            return new TaxResult(chargeable, Money(chargeable * rules.NonResidentTaxRate / 100), pay.Other,
                pay.Bonus, Money(pay.Bonus * rules.NonResidentBonusTaxRate / 100), pay.Overtime, Money(pay.Overtime * rules.NonResidentBonusTaxRate / 100));
        }

        // The bonus limit is for the whole year, so what earlier payslips used is taken off.
        var bonusLeft = Math.Max(pay.MonthlySalary * 12 * rules.BonusLimitPercent / 100 - pay.BonusTaxedThisYear, 0);
        var bonusSpecial = Money(Math.Min(pay.Bonus, bonusLeft));

        var junior = pay.Level == EmployeeLevel.JuniorStaff && (pay.MonthlySalary + pay.MonthlyTaxableAllowances) * 12 <= rules.OvertimeIncomeLimit;
        var overtimeSpecial = junior ? pay.Overtime : 0;
        var atLowerRate = Math.Min(overtimeSpecial, pay.MonthlySalary * rules.OvertimeLimitPercent / 100);
        var overtimeTax = Money(atLowerRate * rules.OvertimeTaxRate / 100 + (overtimeSpecial - atLowerRate) * rules.OvertimeExcessTaxRate / 100);

        var other = pay.Other + pay.Overtime - overtimeSpecial;
        var income = Math.Max(pay.Salary + other + pay.Bonus - bonusSpecial - pay.Pension - pay.MonthlyReliefs, 0);
        return new TaxResult(income, Money(Graduated(income * 12, bands) / 12), other, bonusSpecial, Money(bonusSpecial * rules.BonusTaxRate / 100), overtimeSpecial, overtimeTax);
    }

    /// <summary>Yearly tax on yearly income. Each band taxes only the income inside it.</summary>
    public static decimal Graduated(decimal yearly, IReadOnlyList<PayeTaxBand> bands) =>
        bands.Sum(band => Math.Max(Math.Min(yearly, band.UpperBound ?? yearly) - band.LowerBound, 0) * band.Rate / 100);

    /// <summary>
    /// The tax bands for a period: those with the latest start on or before its last day. Bands with an earlier start are an
    /// older schedule and never count with them.
    /// </summary>
    public static async Task<List<PayeTaxBand>> Schedule(ApplicationDbContext context, DateTime end)
    {
        var started = await context.PayeTaxBands.AsNoTracking().Where(b => b.EffectiveFrom < end).ToListAsync();
        return started.GroupBy(b => b.EffectiveFrom.Date).OrderByDescending(g => g.Key).FirstOrDefault()?.OrderBy(b => b.LowerBound).ToList() ?? [];
    }

    /// <summary>Why a schedule would tax some income twice or not at all. Null when it is complete.</summary>
    public static string Problem(IReadOnlyList<PayeTaxBand> bands)
    {
        if (bands.Count == 0) return "No PAYE tax bands are in force for this period.";
        if (bands[0].LowerBound != 0) return $"The PAYE tax bands that start on {bands[0].EffectiveFrom:dd MMM yyyy} do not begin at 0.";
        for (var i = 0; i < bands.Count; i++)
        {
            var last = i == bands.Count - 1;
            if (last ? bands[i].UpperBound is not null : bands[i].UpperBound != bands[i + 1].LowerBound)
                return $"The PAYE tax bands that start on {bands[0].EffectiveFrom:dd MMM yyyy} " +
                    (last ? "have no last band without an upper limit." : $"have a gap or an overlap after {bands[i].LowerBound:#,##0.##}.");
        }
        return null;
    }
}
