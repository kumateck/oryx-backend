# FIN-R07 — Batch costing: the open points

Date: 2026-12-23. Covers F07 of [FIN-PLAN-02](FIN-PLAN-02-complete-module.md). Source read at `73d495e4`. It builds on [Annex A](FIN-R01-A-inventory-costing.md), which compares products and sets tests T0–T13. This paper answers what Annex A left open. [FIN-D001](FIN-D001-protected-fg-costing.md) stays unchanged: the product costing schedule keeps its materials-only rule.

## 1. Short answer

- ORYX records enough to build a full batch cost, except **time, rates and normal loss**.
- Stock changes are written in **four different places**. No single one has them all. Finance needs one complete list of stock movements before it can value stock.
- Material is booked as used in one go, at a named step, for the **full amount issued**. Leftovers come off later. A month end between the two would overstate use.
- Samples are counted but do not reduce the material balance.
- Start and finish times are the moment someone presses a button. They are not labour hours.
- ORYX already records yield, samples, repacking and rework per batch. That is a strong base many costing tools lack (judgement).

## 2. Where stock changes are recorded today

Four trails exist: the batch event, the bin card, the inventory ledger and the movement record.

| What happens | Batch event | Bin card | Inventory ledger | Finance needs |
|---|---|---|---|---|
| Used in production | Yes, with production batch | **No**, in the code that books the use | **No** | WIP |
| Moved to production | Yes, as "moved" | Yes | **No** | No cost change |
| Leftover returned | Yes, as negative use | Yes | **No** | Reduce WIP |
| R&D trial issue and return | Yes, **without** the trial on the event | Yes, trial in text | **No** | Development cost |
| White placebo | Yes, **without** a production batch | Yes, batch in text | **No** | Overhead or development cost |
| Expired material destroyed | **No** | Yes | Yes | Loss |
| Count difference corrected | **No** | Yes | Yes | Loss or gain |
| Stock adjustment | **No** | Yes | Yes | Loss or gain |
| Goods-receipt or retest sample | **No** | Not in the code read | Not in the code read | Test cost or overhead |
| Opening stock or top-up from an old system | **No** | Yes | **No** | Opening value |

"No" means the code that changes the quantity was read, or searched for that record type, and none was found. The fourth trail, the movement record, holds transfers only. Finished goods have their own stock posting, which writes to the inventory ledger.

**Consequence.** Adding up batch events alone gives a wrong stock value. Expiry, counts, adjustments and samples would be missed.

**Design rule S1.** Finance reads one movement list: identity, date and time, item, batch, place, quantity, unit, reason, source document and user. Each code path that changes stock must write exactly one movement in the same database transaction. A daily check compares opening + movements with the balance for each batch. A difference stops the close for that batch.

## 3. Findings in the production flow

| ID | Finding | Evidence | Effect | Rule |
|---|---|---|---|---|
| B01 | Raw material is used when a step whose name begins "Product Preparation" is completed; packaging when it begins "Final Packing" | `ProductionScheduleRepository.cs`, about lines 712–780 | Renaming a step would stop use from being recorded there | Mark the step with a fixed purpose, not its name |
| B02 | Use equals the full issued amount, not the weighed amount | Same place | WIP too high until leftovers return | At month end, list open batches with material not yet accounted for |
| B03 | Sampled quantity rises, but the balance formula is total − used − reserved | `MaterialBatch.cs` line 39; `MaterialSamplingRepository.cs` line 43 | Stock on paper includes material already taken by QC | Record the sample as a movement |
| B04 | Step times are set to the server's current time when a user acts | `ProductionScheduleRepository.cs` lines 652, 813, 3651 | A step left open overnight looks like 20 hours of work | Ask for hours worked, with the clock time only as a suggestion |
| B05 | No labour, machine or overhead rate, and no normal capacity | FIN-PLAN-01 section 3 | Only material cost is possible | Section 5 |
| B06 | One final packing per batch, in the batch's own packing style | Same file, line 3635 and yield check | Splitting one bulk into several pack sizes is not possible today | Section 7 |
| B07 | Yield record holds packed quantity, QC, retained and stability samples, gain or loss | `FinalPacking.cs` | Very good base for loss accounting | Section 6 |
| B08 | Water and other unlimited materials have events but no cost | `product-costing-schedule.md` | Utilities missing from cost | Cost through overhead, not as material |
| B09 | Loading stock from an old system creates no cost | `StockMigrationRepository.cs`, about line 565 | Old stock has no value | Section 8 |
| B10 | Repacking records link the source batch, extra material and a "rework" mark | `FinishedGoodsRepackaging.cs`, `ProductionExtraPacking` | Rework cost can be traced | Section 7 |

## 4. What makes up batch cost

| Part | Source | Rule |
|---|---|---|
| Raw and packaging material | Movements less returns, at the lot's landed cost | Actual |
| Direct labour | Approved hours × rate | Actual hours, planned rate, corrected at month end |
| Machine | Approved hours × rate | As above |
| Variable overhead | By hours or units | Actual use of the facility |
| Fixed overhead | Rate on **normal** capacity | Unused part is an expense |
| Outside processing | Supplier bill linked to batch | Actual |
| Normal loss | Included in good output | Approved range per product and stage |
| Abnormal loss | Taken out | Expense, with the deviation number |

IAS 2 supports the split: overhead uses normal capacity (paragraph 13), and abnormal waste, unneeded storage, unrelated administration and selling costs are expenses (paragraph 16) ([IAS 2][1]).

**What about QC and utilities?** Default: routine batch testing, cleaning between batches, water, power and production-area air handling go to production overhead. Stability studies, method development and market complaints do not. The accountant confirms.

## 5. Labour, machines and overhead without heavy work

Factories often lack good time records. ORYX should work at three levels and show which one was used:

1. **Start:** monthly cost of each work centre ÷ normal hours, using a standard time per batch size.
2. **Better:** supervisor confirms actual hours when the step is signed. ORYX suggests a figure and flags odd ones.
3. **Best:** machine or line data.

- Rates have a start date, an approver and the calculation behind them.
- Payroll gives cost by department only. No one in costing sees a person's pay.
- At month end, actual cost less absorbed cost is shown. The part caused by low production is an expense and does not raise product cost.

**Example H.** Fixed cost 4,000 a month and normal 160 hours give a rate of 25. In a month with 130 hours, 3,250 goes to batches and **750** is an expense.

## 6. Yield, samples and losses

**Example I.** One batch, theoretical output 10,000 packs, normal loss 3%. USD.

| Cost | Amount |
|---|---:|
| Raw material: 100 kg × 50 + 200 kg × 5 | 6,000.00 |
| Packaging issued 1,500, returned 250 | 1,250.00 |
| Labour: 40 h × 10 | 400.00 |
| Machine, fixed: 20 h × 25 | 500.00 |
| Variable overhead | 300.00 |
| Water | 50.00 |
| **Total** | **8,500.00** |

| Output | Packs | Cost | Where it goes |
|---|---:|---:|---|
| Good packs | 9,400 | 8,324.74 | Finished stock, 0.885611 each |
| QC 60 and retained 40 | 100 | in good packs | Normal cost of making the batch |
| Normal loss (3%) | 300 | in good packs | Normal cost |
| Loss above normal | 100 | 87.63 | Expense, linked to the deviation |
| Stability samples | 100 | 87.63 | Study cost |
| **Total** | **10,000** | **8,500.00** | |

The rate used for the last two is 8,500 ÷ 9,700 = 0.876289. Treating stability packs as study cost is a default for the accountant.

- A **gain** above theory is checked as a possible measuring error before cost per pack falls.
- An old "normal loss" cannot be raised just to hide a bad batch. Changes need approval and a start date.

**Example J, part output.** At month end 5,000 packs are finished and 7,000 has been spent. At an estimate of 0.90, stock is 4,500 and WIP is 2,500. When the batch closes, the first 5,000 cost 4,428.05, so 71.95 is taken back. If some of those packs were sold, their share goes to cost of sales.

## 7. Special cases

| Case | Default |
|---|---|
| **Rework** | A child job on the same batch. Good packs keep their old cost plus approved rework. Abnormal rework is an expense. Stock is tested against expected selling price less rework cost |
| **Repacking after damage** | Extra material and time are an expense unless a carrier or supplier claim is supported |
| **Reprocessed material added to a new batch** | Enters at its carrying cost, or lower if its value has fallen. QA must approve it. It is never free by accident |
| **Several pack sizes from one bulk** (not possible in ORYX today) | Bulk cost by quantity used; packing cost direct to each size. SAP splits joint products with set ratio numbers ([training page][2]) |
| **By-product** | No by-product record found in ORYX. If it exists and is small, deduct its net sale value from the main product (IAS 2, paragraph 14) |
| **White placebo and line-clearing material** | Production overhead when used for routine production; development cost when used for a trial |
| **R&D trial batch** | Expense while in research. Later costs are an asset only if every IAS 38 condition is met ([paragraphs 54–57][3]) |
| **Validation batch intended for sale** | Not decided by a fixed rule. Finance looks at regulatory approval, remaining shelf life and expected sale. One listed company shows such stock as "pre-launch inventory" and later wrote off USD 47.3 million after a defect ([report][4]) |
| **Batch cancelled halfway** | Reusable material returns; the rest is abnormal loss |
| **Customer supplies the material** | Quantity tracked, no value in own stock |

## 8. Units and old stock

**Units**

- Each movement stores the entered quantity and unit, the stock quantity and unit, and the factor used.
- Cost is held per stock unit with full precision. Money is rounded only when posted, and the rounding difference goes to a named account.
- When mass is turned into volume, the density saved at production start is used. ORYX already saves it, so a later density change does not alter the batch.
- Finished goods are held in base units (tablets, bottles) but sold in packs. Cost per pack = cost per base unit × units per pack **at the time of the movement**.
- Price per physical kilogram and price per kilogram of active content are stored separately. Potency is never applied twice.
- A missing factor stops valuation and is listed. It is never assumed to be 1.

**Old stock without cost**

1. List each lot with quantity, supplier, date and any known price.
2. Use, in this order: supplier invoice; Tally value for the same lot; average of the nearest purchases; an approved estimate.
3. Show the source beside every value.
4. Lots still without a value are shown as "not valued" and stop official opening balances. They are never shown as zero.
5. Finance and stores approve the total together.

## 9. Batch close

A batch is ready to close when:

1. all steps are finished;
2. issued material is used, returned, sampled or explained;
3. hours are approved;
4. yield adds up to 100% of theory;
5. QA has released or rejected it;
6. rework is finished or listed;
7. expected supplier bills are recorded or estimated.

Later costs still follow the batch as in Annex A, posted in the open month. The page shows cost by part, cost per pack, last five batches, and the reasons for change: price, usage, yield, hours, rate.

**Where ORYX can lead:** one page links each cost change to its cause, such as deviation number, material lot or supplier bill. The figures are the same ones production and QA already signed.

## 10. Tests

| ID | Test | Pass |
|---|---|---|
| BC1 | Example I | 8,324.74 + 87.63 + 87.63 = 8,500.00 |
| BC2 | Example H | 3,250 absorbed; 750 expense |
| BC3 | Example J | 71.95 correction in the open month |
| BC4 | One of every movement in section 2 | Movement list equals the balance; each has one reason |
| BC5 | QC sample taken at receipt | Balance and value fall once |
| BC6 | Month end between issue and leftover return | Open item listed with batch and quantity |
| BC7 | Production step renamed | Material use still recorded |
| BC8 | Step left open for 20 hours | Hours flagged, not costed without approval |
| BC9 | R&D issue and return | Goes to the trial, never to a commercial product |
| BC10 | Density changed after batch start | Batch cost unchanged |
| BC11 | Lot without cost used in a batch | Batch marked incomplete; no false profit shown |
| BC12 | Rework of 500 packs | Not counted as new output |
| BC13 | Protected schedule before and after | Identical |
| BC14 | Costing user opens labour detail | Sees department totals only |

## 11. Permission tasks

Separate keys for each task: view batch cost; set rates; approve rates; set normal loss; approve normal loss; confirm hours; close a batch; reopen a batch; value old stock; approve old-stock value.

## 12. Changes needed in ORYX before full costing

These are proposals, not released work:

1. One complete movement list (S1), including samples.
2. A fixed purpose on production steps (B01).
3. Hours confirmed at step signing (B04).
4. Rates, normal capacity and normal loss with dates and approval.
5. Trial or placebo identity stored on the movement, not only in text.

Items 1–3 touch regulated production records. They need QA review and normal testing.

## 13. Questions

| ID | Ask | Of |
|---|---|---|
| C01 | How are labour, power and machine costs shared today? | Customer |
| C02 | Normal batches or hours per month for each line? | Production |
| C03 | Normal loss per product and stage? | Production and QA |
| C04 | Is one bulk ever packed in several sizes? | Production |
| C05 | Which testing and utility costs belong in stock? | Accountant |
| C06 | How are stability, validation and trial batches treated? | Accountant |
| C07 | Is any material bought by active content? | Purchasing |
| C08 | Value of current stock by lot, and its source? | Customer |
| C09 | Is any product made for others, or made by others? | Customer |

## 14. Limits

Source was read, not run, and only the material paths in section 2 were followed. Finished-goods paths, including imports, still need the same check. SAP was read from training pages. A PwC guide on medicine-industry accounting refused access, so validation batches rest on the standards and one company's report. Rates and percentages in examples are invented.

[1]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias2.html
[2]: https://learning.sap.com/courses/cost-object-controlling-in-sap-s-4hana/performing-preliminary-settlement-using-co-production
[3]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias38.html
[4]: https://reports.argenx.com/2023/financial-statements/notes-to-the-consolidated-financial-statements/inventories.html
