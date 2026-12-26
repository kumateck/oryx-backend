# Batch yield and losses report

`GET /api/v1/report/production/batch-yield` compares what each packed batch gave with its expected yield, and shows whether units were
lost before or during packing. It only reads, in one repeatable-read transaction. There is no schema change.

## Shared by the four production reports

The rules in this section also hold for [planned output](planned-output-report.md), [packaging use](packaging-use-report.md) and
[batch time](batch-time-report.md). `APP/Services/Production/Reports/ProductionReportSource.cs` holds them.

- **Permission**: each report has its own key, granted to nobody by default. No key opens another report.
- **Department**: a production user sees only their own department. Other users see one production department or all. An account
  without a department is refused.
- **Filters**: `From` and `To` (UTC days, both included, at most 366; without them this month and the two before it), `DepartmentId`,
  `ProductId`.
- **Units** of different products are never added up. Across products there are only counts of batches and medians.
- **Missing figures** are null, never zero.

## Permission and limit

`CanViewBatchYieldReport`. `Limit` (0.1 to 50, default 2) marks batches that differ more than that percentage from expected. Final packing
asks for a reason from the same 2 percent.

## Figures

A batch belongs to the day its final packing was recorded. Cancelled batches are left out. Counts are in the base unit of the packing
style, such as tablets or bottles.

- **Expected**: `ProductPacking.ExpectedYield` as it was on the day of packing (`ProductPackingRevisions`), half of it for a half batch.
- **Bulk units**: `FinalPacking.ExpectedYield`, the received weight ÷ the average fill. Not used for syrup, which is not weighed, nor where an
  older record has no value.
- **Packed**: `YieldTotalQuantityPacked`, samples included.
- **Before packing** = bulk units − expected. **In packing** = packed − bulk units. **Difference** = packed − expected. The two parts add up
  to the difference. Below zero is a loss.
- **Yield** = packed ÷ expected × 100. **Packing yield** = packed ÷ bulk units × 100.
- **Loose** = packed − samples − units in whole packs. When that is below zero, or a whole pack or more, `CountsDisagree` is set.
- **Per product**: sums over the batches that have both an expected and a packed count. The split covers only batches with a bulk count.

Example: expected 100,000, bulk enough for 98,000, packed 97,000. Lost 2,000 before packing and 1,000 in packing: 3,000, a yield of 97%.

## What it does not know

- Losses inside production, such as at compression or coating, are not recorded as quantities. They are all in "before packing".
- For syrup and older records the loss cannot be split.

`BatchYieldReportTests` holds the hand-worked figures.
