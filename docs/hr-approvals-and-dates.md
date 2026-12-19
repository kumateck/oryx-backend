# HR approvals and dates

How overtime, leave, payroll and employment status behave on the server.

## Overtime

- `OvertimeHours` is the only calculation. An end before the start is on the next day, part hours count, and one request covers at most 12 hours. The API returns hours as a decimal.
- One person has one request for a date. Work past midnight may not run into the next day's request. Rejected and expired requests free the date.
- Everyone on the request must be an active employee.
- Only a pending request that nobody has approved yet can be edited.

Overtime is not yet checked against the roster. Approved overtime is paid through payroll, as described below.

## Leave

- Pending, reapplied and approved requests hold their dates, as does approved leave that is over. Rejected, cancelled and unapproved expired requests free them. A recall frees the days from the recall date.
- Applying again after a rejection runs the same checks as a new request, takes the days from the balance and starts the approval from its first stage.
- A rejection gives days back only for leave types that take them.

Balances, carry-over and the rules behind them are in [leave-balances.md](leave-balances.md).

## Overtime pay

`payroll/overtime-rates` (`CanViewPayrollConfiguration`, `CanManagePayrollConfiguration`) holds the rates. Each has a start date, the normal hours in a month, multiples of hourly pay for a working day, rest day and public holiday, and the staff grades that qualify. No rate is supplied by default. It applies until the next one starts.

Submitting a payroll run adds one addition line for each person and approved request:

- Pay is basic salary / monthly hours x the rate x the hours requested. The rate and kind of day come from the date the overtime starts.
- A public holiday comes first. Otherwise, in a week (Monday to Sunday) the person is rostered, days without a shift are rest days; in other weeks Saturday and Sunday are.
- Overtime dated up to the end of the period is included if no other run that is not cancelled has paid it. Overtime approved late is therefore paid by the next run. `PayslipLineItem.OvertimeRequestId` records what was paid, and submissions run one at a time.
- A grade that does not qualify gets a line of zero, so the request is still accounted for.
- The run is refused when overtime in the period has no rate, when a person's missing grade decides whether they are paid, or when overtime was also entered by hand as an addition.
- Overtime from before the first rate and before the period is ignored.

Overtime pay is taxed as described in [payroll](payroll.md) and is not counted for SSNIT. Overtime approved after a person left is paid by the next run.

## Payroll

- A payroll is never approved automatically. It needs a workflow with at least one required stage before it can be submitted.
- Submission covers everyone employed during the period, as described in [payroll](payroll.md). If one has no salary, or the tax bands or pension rates are missing, nothing is submitted and the answer says who or what.
- Submitting again after a rejection replaces the earlier payslips and stages.
- The person who prepared a run may approve it when the workflow names them. Anyone who entered or removed pay it is the first to use cannot approve it. `GET payroll/runs/{id}/pay-changes` (`CanViewCompensation`) lists those changes for the approver. For the first payroll this means everyone who entered salaries.
- Nobody can change their own pay.
- A run whose people, dates or unpaid leave changed after it was submitted cannot be approved. Reject it and submit it again.
- Bank advice needs an approved or processed run, no negative net pay, and a bank name and account for everyone.
- Deleted deductions, additions, reliefs, allowances, tax bands, rates and payslips no longer count anywhere.

## Employment status

`EmploymentStatus.Apply` is the only place that changes it.

- Leaving needs a reason. The exit date is today unless given, and cannot be in the future or before the employment date.
- Saving other details of somebody who left keeps the exit. Making them active or assigning them again clears it.
- A suspension needs a start and an end.
- The movement report counts someone who joined and left in one period as both. Turnover uses employment dates, and deleted records are left out. The exit report shows the notice period as "Not recorded", because the date notice was given is not stored.

Exit dates are not filled in for people made inactive before this change.

## Daily jobs

`HrDailyJobsService` runs `HrDailyJobs` every hour. Each job can run again without changing anything twice.

| Job | Effect |
| --- | --- |
| End suspensions | The day after the last day, for active employees only |
| Shift schedules | In progress from the first day once staff are assigned; expired after the last. Cancelled ones are left alone |
| Staff requisitions | Approved requests expire after the date the people were needed by |
| Late approvals | Reminds whoever holds a leave, overtime or staff requisition stage past the workflow's escalation time, then weekly. It never approves |
| Leave | Gives days, closes the leave year, counts again after holidays change, and expires requests nobody decided in 30 days |

Reminders use the existing leave, overtime and staff request alerts, so those must be configured to reach anyone. Late payroll approvals use the "Payroll approval is late" alert, which the migration adds as an in-app alert; administrators can add email or turn it off.

No permission was added and there is no migration.
