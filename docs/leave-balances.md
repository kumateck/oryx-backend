# Leave balances

How annual leave is earned, taken, carried over and explained.

## The leave record

Every change to a balance is a line in `LeaveEntries`. Lines are added and never changed, so a balance is the sum of the lines of its leave year. `LeaveLedger` is the only code that adds them. `Employee.AnnualLeaveDays` is a copy of the current year's sum, kept for lists. Do not write to it.

| Kind | Meaning |
| --- | --- |
| Opening | The difference that brings the balance to the figure HR confirmed, or the figure held before this record began |
| Given | Days earned under the rules |
| CarriedIn, CarriedOut | Unused days, or days taken in advance, moving to the next leave year |
| Taken, Returned | Days a request holds, and days it gives back |
| Adjusted | A change by hand, with the reason |
| Lapsed | Unused days over the limit, or carried days not used in time |

After any change to a request, call `LeaveLedger.Settle`. It compares what the request should hold with what is recorded and adds the difference, so calling it twice changes nothing. Creating, editing, rejecting, cancelling, recalling, deleting, applying again and changing public holidays all use it.

Calls that depend on what is left run in a transaction that holds `LeaveLedger.Lock` on the employee, so two requests cannot spend the same days.

## Rules

`leave-rules` holds one set of rules for the company. **Nobody is given days until it is saved.** Saving gives everyone what is due at once.

| Setting | Default |
| --- | --- |
| When days are given | The whole year on the first day. The other choice is a twelfth at the start of each month |
| Month the leave year starts in | January. Fixed once days have been given |
| Fewest days a year | 15, the Labour Act minimum. It cannot be set lower |
| Unused days that move to the next year | All of them |
| Months the moved days can be used | They do not expire |

A staff grade can have its own days a year and carry-over. It then replaces the company's carry-over completely, including empty limits.

Days a year come from the person's leave entitlement for that year, then their grade, then their designation, and never less than the minimum. Raising the figure adds days: at once when the whole year is given, from the next share when it is monthly. Lowering it takes effect the next year.

Someone who joins part way through the year is given days from the month they join.

## Requests

- Working days are counted, without public holidays. People on shifts are counted by the company's working days.
- Days are taken when the request is made and come back when it is rejected, cancelled, recalled or deleted.
- Leave that crosses the end of a leave year is taken from each year.
- Leave can be booked against days that will be given before it ends. Carried days that expire before then do not count.
- Carried days are used first.
- `NumberOfDays` on a leave type is the most that can be requested in a leave year. The annual type, which covers the designation's whole allowance, is limited only by the balance.
- A request can be edited until an approver acts on it. The employee and category cannot change.
- Approved leave that has started cannot be deleted. Recall it instead. `LeaveRequestId` says which request to recall; without it, the one under way is used.
- A request nobody decides for 30 days expires and its days come back. Approved leave stays approved after it ends.

## Starting balances

The migration turns each existing balance into an opening line marked as not confirmed. `PUT leave-balance/opening` replaces it with the figure HR checked, by staff number. The figure is the days left today, after leave already requested in Oryx. It sets every row or none. For the rest of that leave year it stands for the days already given.

Someone made active again after leaving needs a starting balance from HR.

## Daily jobs

`HrDailyJobs` gives days that are due, closes the leave year, removes carried days whose time is up, counts requests again after holidays change, and expires undecided requests. A missed day is caught up on the next run.

## Leavers

`PayrollChecks` states the days owed to a leaver, or taken before they were earned. Leave is earned in proportion to service, and leave booked after the last day is left out. Payroll does not pay it automatically.

## Requesting your own leave

`POST my-leave` always files the request for the employee linked to the signed-in account, with the same checks, balance and approval stages as a request HR enters. One or two working days are filed as an absence, as the HR form requires. `PUT my-leave/{id}/cancel` takes back a request nobody has finished deciding, returns its days and removes its waiting approval stages.

Nobody approves or rejects their own request (`APP/Services/Leave/LeaveDecision`), and a closed request can no longer be decided.

## Endpoints

| Endpoint | Permission |
| --- | --- |
| `GET leave-balance`, `GET leave-balance/{employeeId}` | `CanViewLeaveBalances` |
| `POST leave-balance/{employeeId}/adjustment` | `CanAdjustLeaveBalance` |
| `PUT leave-balance/opening` | `CanSetOpeningLeaveBalances` |
| `GET leave-rules`, `PUT leave-rules` | `CanViewLeaveRules`, `CanManageLeaveRules` |
| `GET my-leave` | `CanViewOwnLeave` |
| `GET my-leave/types`, `POST my-leave`, `PUT my-leave/{id}/cancel` | `CanRequestOwnLeave` |

`leave-entitlement` keeps its own keys and sets one person's days for a year.

## Deployment

Migration `20261212152104_AddLeaveRecord` adds the tables, the opening lines, and the new keys for roles that hold the matching leave key. `CanViewOwnLeave` goes to roles that hold `CanViewOwnShifts`.

It also records the new tables for reports on past dates. Leave reports for a date before the migration answer that the history is not available. Other reports keep the dates they had.

## Not covered

- Requests that were expired after being cancelled or rejected cannot be told apart from undecided ones in old data.
- Leave is not posted to finance as a liability.
- Staff can take back only a request that is still waiting. With `CanCancelLeave`, HR cancels a waiting request for any employee, with or without an account, and approved leave that has not started. Leave under way is recalled.
