using DOMAIN.Entities.Payroll;
using INFRASTRUCTURE.Context;
using Microsoft.EntityFrameworkCore;

namespace APP.Services;

/// <summary>
/// Works out one person's payslip. Salary and allowances are paid for the days employed, less unpaid leave, at the salary in
/// force on each day. SSNIT, Tier 2 and Tier 3 are charged on basic salary only. Tax reliefs are entered by HR as yearly
/// amounts, because several depend on facts this system does not hold. See docs/payroll.md.
/// </summary>
public class PayrollCalculationService(ApplicationDbContext context) : IPayrollCalculationService
{
    public async Task<Payslip> CalculatePayslip(PayrollPerson person, PayrollRun run, PayCalendar calendar, IReadOnlyCollection<OvertimeToPay> overtime = null)
    {
        var (start, end) = PayrollPeriod.Of(run);
        var rules = await PayrollControls.Rules(context);
        var pension = await context.SsnitRates.AsNoTracking()
                .Where(r => r.EffectiveFrom < end && (r.EffectiveTo == null || r.EffectiveTo > start))
                .OrderByDescending(r => r.EffectiveFrom).FirstOrDefaultAsync()
            ?? throw new InvalidOperationException("No SSNIT rate is configured for this period.");
        var bands = await PayTax.Schedule(context, end);
        if (PayTax.Problem(bands) is { } problem) throw new InvalidOperationException(problem);

        // The record in force on a day is the latest one that has started, so an overlap never counts twice.
        var records = await context.EmployeeCompensations.AsNoTracking().Include(c => c.Allowances)
            .Where(c => c.EmployeeId == person.Id && c.EffectiveFrom < end)
            .OrderByDescending(c => c.EffectiveFrom).ThenByDescending(c => c.CreatedAt).ToListAsync();
        var latest = records.FirstOrDefault() ?? throw new InvalidOperationException("There is no salary record for this period.");

        var days = calendar.For(person, start, end);
        var shares = Shares(records, days, calendar.Rule);
        decimal Earned(decimal amount, decimal share) => share == 1 ? amount : PayTax.Money(amount * share);
        var salary = shares.Sum(s => Earned(s.Record.BasicSalary, s.Share));
        var allowances = shares.SelectMany(s => s.Record.Allowances.Select(a => (Allowance: a, Amount: Earned(a.Amount, s.Share)))).ToList();

        var additions = await PayrollItems.Additions(context, run).AsNoTracking()
            .Where(a => a.EmployeeId == person.Id && (!person.Settlement || !a.IsRecurring)).OrderBy(a => a.EffectiveFrom).ToListAsync();
        var deductions = await PayrollItems.Deductions(context, run).AsNoTracking()
            .Where(d => d.EmployeeId == person.Id && (!person.Settlement || !d.IsRecurring)).OrderBy(d => d.EffectiveFrom).ToListAsync();
        var overtimeLines = (overtime ?? []).Select(o => o.Line(latest.BasicSalary)).ToList();

        decimal Taxed(PayrollAdditionType type) => additions.Where(a => a.IsTaxable && a.Type == type).Sum(a => a.Amount);
        var bonus = Taxed(PayrollAdditionType.Bonus);
        var overtimePay = overtimeLines.Sum(l => l.Amount) + Taxed(PayrollAdditionType.Overtime);
        var otherTaxable = allowances.Where(a => a.Allowance.IsTaxable).Sum(a => a.Amount)
            + additions.Where(a => a.IsTaxable && a.Type is not (PayrollAdditionType.Bonus or PayrollAdditionType.Overtime)).Sum(a => a.Amount);

        var pensionable = latest.SsnitExempt ? 0 : Math.Min(salary, pension.InsurableEarningsCeiling);
        var ssnitEmployee = PayTax.Money(pensionable * pension.EmployeeRate / 100);
        var tier3 = latest.Tier3VoluntaryEnrolled ? PayTax.Money(salary * latest.Tier3Rate / 100) : 0;

        // Only a resident's tax uses personal reliefs.
        var reliefs = latest.TaxStatus != PayTaxStatus.Resident ? [] : await context.EmployeeTaxReliefs.AsNoTracking()
            .Where(r => r.EmployeeId == person.Id && r.EffectiveFrom < end && (r.EffectiveTo == null || r.EffectiveTo > start)).ToListAsync();
        var monthlyReliefs = PayTax.Money(reliefs.Sum(r => r.AnnualAmount) / 12);

        var tax = PayTax.On(new TaxablePay(salary, otherTaxable, bonus, overtimePay, latest.BasicSalary, latest.Allowances.Where(a => a.IsTaxable).Sum(a => a.Amount),
            ssnitEmployee + tier3, monthlyReliefs, bonus == 0 ? 0 : await BonusTaxedThisYear(person.Id, run), person.Level), latest.TaxStatus, rules, bands);

        var totalAllowances = allowances.Sum(a => a.Amount);
        var totalAdditions = additions.Sum(a => a.Amount) + overtimeLines.Sum(l => l.Amount);
        var gross = salary + totalAllowances + totalAdditions;
        var totalDeductions = ssnitEmployee + tier3 + tax.Total + deductions.Sum(d => d.Amount);

        var lines = new List<PayslipLineItem>();
        void Line(PayslipLineItemType type, string description, decimal amount) => lines.Add(new PayslipLineItem { Type = type, Description = description, Amount = amount });
        foreach (var (allowance, amount) in allowances)
            Line(PayslipLineItemType.Allowance, $"{allowance.Type} Allowance" + (string.IsNullOrWhiteSpace(allowance.Description) ? "" : $" ({allowance.Description})"), amount);
        lines.AddRange(additions.Select(a => new PayslipLineItem
        {
            Type = PayslipLineItemType.Addition, Description = string.IsNullOrWhiteSpace(a.Description) ? a.Type.ToString() : a.Description, Amount = a.Amount,
            PayrollAdditionId = a.IsRecurring ? null : a.Id,
        }));
        lines.AddRange(overtimeLines);
        if (!latest.SsnitExempt) Line(PayslipLineItemType.StatutoryDeduction, $"SSNIT ({pension.EmployeeRate:0.##}% of basic salary)", ssnitEmployee);
        if (tier3 > 0) Line(PayslipLineItemType.StatutoryDeduction, $"Tier 3 pension ({latest.Tier3Rate:0.##}% of basic salary)", tier3);
        if (monthlyReliefs > 0) Line(PayslipLineItemType.TaxRelief, "Tax Reliefs (" + string.Join(", ", reliefs.Select(r => r.Type.ToString())) + ")", monthlyReliefs);
        Line(PayslipLineItemType.Tax, "PAYE Income Tax", tax.IncomeTax);
        if (tax.BonusTax > 0) Line(PayslipLineItemType.Tax, "Tax on bonus", tax.BonusTax);
        if (tax.OvertimeTax > 0) Line(PayslipLineItemType.Tax, "Tax on overtime", tax.OvertimeTax);
        lines.AddRange(deductions.Select(d => new PayslipLineItem
        {
            Type = PayslipLineItemType.OtherDeduction, Description = string.IsNullOrWhiteSpace(d.Description) ? d.Type.ToString() : d.Description, Amount = d.Amount,
            PayrollDeductionId = d.IsRecurring ? null : d.Id,
        }));

        return new Payslip
        {
            EmployeeId = person.Id,
            BasicSalary = salary,
            TotalAllowances = totalAllowances,
            TotalAdditions = totalAdditions,
            GrossPay = gross,
            TotalReliefs = monthlyReliefs,
            TaxableIncome = tax.Income,
            SsnitEmployeeContribution = ssnitEmployee,
            SsnitEmployerContribution = PayTax.Money(pensionable * pension.EmployerRate / 100),
            Tier2Contribution = PayTax.Money(pensionable * pension.Tier2Rate / 100),
            PayeTax = tax.Total,
            TotalDeductions = totalDeductions,
            NetPay = gross - totalDeductions,
            MonthlySalary = latest.BasicSalary,
            PeriodDays = days.PeriodDays,
            PaidDays = days.PaidDays,
            UnpaidLeaveDays = days.UnpaidLeave,
            TaxStatus = latest.TaxStatus,
            PensionablePay = pensionable,
            Tier3Contribution = tier3,
            OtherTaxablePay = tax.OtherTaxable,
            Bonus = bonus,
            BonusAtSpecialRate = tax.BonusSpecial,
            BonusTax = tax.BonusTax,
            OvertimeAtSpecialRate = tax.OvertimeSpecial,
            OvertimeTax = tax.OvertimeTax,
            LineItems = lines,
        };
    }

    /// <summary>Each salary record used in the month with the share of the month it is paid for.</summary>
    private static List<(EmployeeCompensation Record, decimal Share)> Shares(List<EmployeeCompensation> records, PayDays days, PartMonthRule rule)
    {
        if (days.Employed.Count == 0) return [];
        // A company that pays the full month pays it at the latest salary.
        if (rule == PartMonthRule.FullMonth) return [(records[0], (decimal)days.Paid.Count / days.Month.Count)];

        EmployeeCompensation On(DateTime day) => records.FirstOrDefault(r => r.EffectiveFrom.Date <= day);
        var uncovered = days.Employed.Where(day => On(day) is null).ToList();
        if (uncovered.Count != 0)
            throw new InvalidOperationException($"There is no salary record from {uncovered[0]:dd MMM yyyy} to {uncovered[^1]:dd MMM yyyy}. " +
                "Start the salary on the first day it applies, then submit again.");
        // Each salary takes its part of the paid days, so a raise during the month never changes how many days are paid.
        return days.Paid.GroupBy(On).OrderBy(g => g.Key.EffectiveFrom)
            .Select(g => (g.Key, (decimal)(g.Count() * days.PaidDays) / (days.Paid.Count * days.PeriodDays))).ToList();
    }

    private Task<decimal> BonusTaxedThisYear(Guid employeeId, PayrollRun run)
    {
        var from = new DateTime(run.PeriodEnd.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var to = from.AddYears(1);
        return context.Payslips.Where(p => p.EmployeeId == employeeId && p.PayrollRunId != run.Id && p.PayrollRun.Status != PayrollRunStatus.Cancelled
            && p.PayrollRun.PeriodEnd >= from && p.PayrollRun.PeriodEnd < to).SumAsync(p => p.BonusAtSpecialRate);
    }
}
