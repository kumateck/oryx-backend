# Payroll calculation, rules and returns

How a payslip is worked out. Approval rules and overtime rates are in [HR approvals and dates](hr-approvals-and-dates.md).

A payroll adviser must confirm the rates, the pension basis and the return columns before the first live payroll. The sources used are
the [GRA PAYE page](https://gra.gov.gh/domestic-tax/tax-types/paye/) and SSNIT's
[2026 notice on insurable earnings](https://www.ssnit.org.gh/wp-content/uploads/2026/01/Public-Notice-Min-Max-Insurable.pdf).

## Who and what a run covers

- A run covers one month, such as 1 to 31 October or 26 October to 25 November. Two runs cannot share a day.
- It pays everyone employed on any day of the month. Someone who left during it gets final pay. Someone who left after it, but before
  the run was prepared, is paid the whole month. Someone who left earlier is included only for
  approved overtime or a one-off addition that is still unpaid, with no salary. A leaver without an exit date is not paid.
- It is refused, naming the people, when somebody has no salary record for a day they worked.
- `PayrollPeople.ForRun` decides this for submission, approval and checks. Approval is refused when somebody joined, left, or had their dates or unpaid
  leave changed after the payslips were made.

## One payslip

1. **Days.** `payroll/rules` sets what a part month is divided by: calendar days (the default), working days, a fixed number of days, or nothing, which pays the full month.
   With a fixed number (`partMonthDays`, 22 unless changed) a whole month is full pay, someone who joins or leaves is paid the working days
   they were employed up to that number, and each day of unpaid leave takes one day off, however many working days the month has.
   Working days come from the company working days, or Monday to Friday if none are set. Approved unpaid leave always lowers pay; with
   full-month pay it is counted in working days.
2. **Salary and allowances** are paid for those days, at the salary in force on each day. With full-month pay the latest salary is used.
3. **Additions and deductions** are used in full. A recurring one counts in every period it covers. A one-off counts once, in the first run that covers
   its date, and the payslip line keeps its id. A cancelled run frees it. Staff loan repayments are one-off deductions made by the loan ([hr-functions.md](hr-functions.md)).
4. **SSNIT and Tier 2** are charged on basic salary paid, up to the ceiling. Allowances, bonus, overtime and arrears are left out. An exempt person pays none.
5. **Tier 3** is the enrolled person's percentage of basic salary, up to 16.5%, taken before tax.
6. **Income tax** (`PayTax`) uses the latest set of bands that has started by the last day of the period. Older sets never count with it.
   - Bonus is taxed at 5% up to 15% of a year's basic salary, counted across the calendar year. The rest is taxed with the salary.
   - Junior staff overtime is taxed at 5% up to half the month's basic salary and 10% above it, if their yearly pay is 18,000 or less. Other overtime is
     taxed with the salary.
   - Non-residents pay 25% on pay and 20% on bonus and overtime. Casual workers pay 5% on everything. Reliefs apply to residents only.
   - These rates are in `payroll/rules` and are not dated. A payslip keeps the amounts it was made with.

Amounts round to the pesewa, halves up. `Payslip.PayeTax` is all the income tax; `BonusTax` and `OvertimeTax` are parts of it.

## Tax bands

`payroll/tax-schedules` holds complete sets of yearly bands, identified by start date. A set is saved or deleted whole. An incomplete set stops payroll and
says why. The seeder adds the sets of January and September 2026. The migration adds the September set to a database that has bands but none from that date.

## Things to check

`GET payroll/runs/{id}/checks` (`CanViewPayslip`) lists final pay, negative net pay, missing TIN, Ghana Card or SSNIT numbers, and any of the last three
months whose paid days or salaries no longer match the records. Earlier months are not corrected automatically. HR enters an addition or deduction.

## Returns

Each needs an approved run and its own key, and is refused with names when someone lacks the number it needs.

| Address | Key | Holds |
| --- | --- | --- |
| `payroll/runs/{id}/paye-return` | `CanExportPayeReturn` | The month's PAYE schedule |
| `payroll/paye-returns/{year}` | `CanExportAnnualPayeReturn` | The year's PAYE, one line a person |
| `payroll/runs/{id}/ssnit-return` | `CanExportSsnitReturn` | SSNIT contributions, less Tier 2 |
| `payroll/runs/{id}/tier2-return` | `CanExportTier2Return` | Tier 2 and Tier 3 contributions |

The columns have not been compared with the current GRA, SSNIT and trustee templates. Nothing is sent to them; Finance files the workbook.

## Deployment

Migration `20261212144207_AddPayrollRulesAndReturns` adds the fields, the `PayrollRules` table, the September 2026 bands, and the four return keys to roles that hold
`CanExportPayrollRegister`. Before it runs, check that the database has no older table named `PayrollRules`. The desktop must be released with it, because
`payroll/tax-bands` is replaced.

## Not covered

- Leave pay, notice pay and recovering an overpaid leaver are entered by hand. The checks on a run state the leave days owed to a leaver ([leave-balances.md](leave-balances.md)).
- No employer Tier 3 contribution, no finance posting from this page.
- Salary arrears are not counted for pension.
