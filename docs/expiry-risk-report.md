# Expiry risk report

`GET /api/v1/report/expiry-risk` shows stock that has expired or expires within 3, 6 or 12 months, what it cost, and how much will
probably be left when it expires if use goes on as it did. It only reads, in one repeatable-read transaction, so all figures are
from the same moment. There is no schema change.

## Permission

`CanViewExpiryRiskReport`, granted to nobody by default. As in [the other expiry reports](expiry-report-departments.md), a person sees
the stock of their own department. All departments need `CanViewExpiryAcrossDepartments` too, or an account without a department.

## Filters

| Filter | Choices | Default |
| --- | --- | --- |
| `Months` (batches that expire within) | 3, 6, 12 | 12 |
| `UseMonths` (where the rate of use comes from) | 3, 6, 12 | 6 |
| `DepartmentId`, `WarehouseId`, `Kind` | one, or all | all |

Filters only choose what is shown. They never change an estimate.

## Stock

- **Materials** (raw and packaging): quantity on the shelves plus what was issued to production and is not used yet, per batch and
  store. The date is the expiry date, or the retest date when there is no expiry date (`MaterialValidity.EffectiveDate`).
- **Finished goods**: received less dispatched, in packs of the packing style, or in units when the style does not say how many fill a pack.
  Loaded goods count until they are dispatched. They cannot be sold on the day they expire, so that day counts as expired.
- Stock that is not released, on hold, frozen or rejected is listed apart with the reason. It is in no total and no estimate.
- Materials supplied without limit (water) are left out and counted.

## Figures

- **Groups**: already expired; to 3, 3 to 6 and 6 to 12 calendar months from today (UTC); and no expiry date. Quantities are in many
  units, so only money is added up.
- **Unit cost**: the landed cost of the batch in US dollars ([landed-cost.md](landed-cost.md)), turned into the unit of the stock. Without
  one the reason is given and the batch is counted as not costed. The latest purchase price is not used instead. Finished goods never
  have a cost: ORYX records no actual cost per finished batch.
- **Value** = quantity × unit cost.
- **Use** of an item in a department during the period:
  - materials: used in production, less leftovers returned, plus trials and white placebo;
  - finished goods: dispatched, per packing style. Goods that came back are not taken off.
- **Days in the period**: from `UseMonths` ago, or from the department's first recorded use when that is later, to today. Below 30 days
  there is no estimate.
- **Use per 30 days** = use ÷ days in the period × 30.
- **Left at expiry**: the released, unexpired batches of an item in a department are used one after the other, soonest expiry first. A
  batch can give at most *use per day × days to its expiry*, less what the batches before it took. The rest is left. Batches without a
  date are used last. A batch in two stores shares what is left by quantity. All of an expired batch is left.
- **Value at risk** = left at expiry × unit cost.

Example: use is 1 kg a day. Batches of 100, 200 and 500 kg expire in 60, 150 and 300 days. The first gives 60 kg (40 left), the second
150 − 60 = 90 kg (110 left), the third 300 − 150 = 150 kg (350 left). At 12.50 a kg, 500 dollars of the first is at risk.

`Basis` says why there is no estimate: no use in the period, too few days of records, units that cannot be converted, or no date. Such a
batch is counted with its cost beside the total and never counted as zero.

## What it does not know

- Stock waiting for release would be used too, so more can be left than shown.
- An item first used recently looks slower than it is.
- Use of an item in another department is not counted.
- It assumes steady use. Planned production is not read.

`APP/Services/Inventory/ExpiryRisk.cs` reads and `ExpiryRiskEstimate.cs` estimates. `ExpiryRiskTests` holds the hand-worked figures.
