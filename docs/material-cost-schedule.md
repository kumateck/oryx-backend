# Material Cost Schedule

The raw and packaging materials costed in one month, with their batch numbers, in US dollars. It reads the posted costs described
in [landed-cost.md](landed-cost.md); nothing is entered or stored for it.

`GET /api/v1/costing/material-cost-schedule?year=2026&month=12` (`CanViewMaterialCostSchedule`)

- **Month.** A cost belongs to the month Costing posted it, and a top-up to the month it was posted. A cost can be cancelled only in
  its own month, so the amounts of a closed month do not change. Cancelled costs are left out.
- **Rows.** Each invoice line is split over its batches by quantity: invoice price, amount, share of the charges, cost per unit and
  total. The part of a line with no batch in stock records is a row without a batch number. The rows of a line always add up to its
  posted cost. If stock records hold more than the invoice, the posted cost is spread over that larger quantity.
- **Batches are read when the schedule is opened.** A batch received or corrected later changes how a line is split, not its total.
- **Top-ups** are listed apart: per batch, the part for stock on hand and the part for stock already used.
- **`InvoicesToCost`** counts the invoices cleared or arrived by the end of the month that are still not costed, so a schedule that
  is not complete says so.

`GrantMaterialCostScheduleKey` gives the key to the roles that hold `CanViewLandedCosts`, with the same access types. There is no
other migration.
