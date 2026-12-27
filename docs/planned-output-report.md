# Planned and actual output report

`GET /api/v1/report/production/planned-output` follows the batches that were planned to end in a period: which were packed, how late, and
where the missing quantity went. Permission `CanViewPlannedOutputReport`. Access, filters and the general rules are in
[batch-yield-report.md](batch-yield-report.md#shared-by-the-four-production-reports).

## Which batches

Those whose production schedule has its `ScheduledEndTime` in the period. Schedules that carry stock from the old system (code starting with
`IMPORT-`) were never a plan and are left out.

| State | When |
| --- | --- |
| Packed on time | final packing recorded on or before the planned end day |
| Packed late | final packing recorded after it |
| Overdue | not packed, and the planned end day has passed |
| Not due | not packed, and it has not passed |
| Cancelled | cancelled and never packed |

## Figures

- **Planned**: the expected yield of the packing style, half for a half batch. For a packed batch the style as it was then, otherwise as it is now.
- **Made**: everything counted at final packing, samples included.
- **Days late**: planned end day to packing day, or to today when overdue. Below zero is early.
- **On time %** = packed on time ÷ (packed on time + packed late + overdue) × 100.
- **Per product and style**: planned = made + overdue + not due + cancelled + below plan. Below plan is planned − made of the packed batches.
- **Output %** = made ÷ (planned − not due) × 100.
- A batch without an expected yield, or packed without a count, is in the counts of batches (`NotCounted`) but in no quantity.

Example: planned 11,000 = made 3,950 + overdue 3,000 + not due 2,000 + cancelled 2,000 + below plan 50. Output is 3,950 ÷ 9,000 = 43.89%.

## What it does not know

- Dates are per schedule, not per batch. A changed plan replaces the old one, so a batch that was moved is judged by its latest date.
- Why a batch is late is not recorded. The [batch time report](batch-time-report.md) shows where it waited.

`PlannedOutputReportTests` holds the hand-worked figures.
