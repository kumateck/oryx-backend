# Product Costing Schedule

The raw and packaging materials used in production in one month × the cost of their batches, by product, in US dollars. Materials
only: labour and overheads are not included. It reads consumption records and the costs in [landed-cost.md](landed-cost.md); nothing
is entered or stored for it.

`GET /api/v1/costing/product-costing-schedule?year=2026&month=12` (`CanViewProductCostingSchedule`)

- **Used** means recorded as consumed on a production floor, in the month of the consumption. Material issued but not used yet is not
  counted, and neither is material taken from a store by R&D trials or white placebo.
- **Leftovers** production returned after a batch are taken off in the month they were returned. A line can therefore be below zero
  when its use was in an earlier month.
- **Cost.** Each use takes the unit cost its material batch had at that moment. When a cost changed during the month, the batch has a
  line for each cost.
- **Top-ups.** The part of a top-up for material already used is listed apart, in the month the top-up was posted, and is not split by
  product. Earlier months do not change. That part follows the batch's total used quantity, which includes R&D use.
- **Not costed.** A batch with no cost is listed with the reason, never as zero, and `LinesToCost` counts those still to be costed.
  Once Costing posts the cost, the month the material was used in shows it. Unlimited materials such as water, and free replacements,
  have no cost and are not counted.
- **Old records** that did not keep the production batch are listed under a product without a name.

`GrantProductCostingScheduleKey` gives the key to the roles that hold `CanViewLandedCosts`, with the same access types. There is no
other migration.
