# Packaging used and issued report

`GET /api/v1/report/production/packaging-use` shows, for each packed batch and packaging material, what was received and what became of it,
beside the store's own records. Permission `CanViewPackagingUseReport`. Access, filters and the general rules are in
[batch-yield-report.md](batch-yield-report.md#shared-by-the-four-production-reports).

`Limit` (0 to 50, default 2) marks lines where more than that percentage of what was received was rejected.

## Figures

From the materials of final packing (`FinalPackingMaterials`), by the day of packing:

- **Total** = received + extra deliveries.
- **Not accounted** = total − used − rejected − sampled − returned. Final packing works out what is returned as the rest, so this is normally
  zero. The server does not check it on saving, which is why the report does.
- **Used %** and **rejected %** = share of the total × 100.

Beside them, for comparison:

- **Required**: the batch's stock requisition lines, without rejected requisitions and lines retired by a repair.
- **Store issued**: the issued quantity on the bin cards of those requisitions. **Difference** = received − store issued.
- **Return note**: the quantity on the batch's material return notes. **Not returned** = returned according to packing − that quantity.

Quantities are in the numbers of the requisition line. They are shown in the smallest unit of its family (mg, ml), because that is how a
batch's quantities are kept even when the line says kg or L. Bin cards and return notes in another unit are converted as issuing does; if
that is not possible they are not compared. Without a requisition line the unit is unknown and nothing is compared.

## What it does not know

- What is used, rejected and sampled is what production typed in. Nobody counts the leftover: it is the rest of a subtraction.
- Batches whose record names no packaging material are counted apart.

`PackagingUseReportTests` holds the hand-worked figures.
