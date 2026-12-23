# FIN-R01-A — Inventory valuation, landed cost, batch costing and quality-related value

> Annex to [FIN-R01 benchmark](FIN-R01-benchmark.md). Read that document first; where the two differ, it takes precedence. Research only: no policy is approved and no implementation is released.

Research date: 2026-12-23. Design stage only.

Labels: **V** vendor page opened; **I** independent source or public code/issue tracker opened; **C** community page opened; **U** search result only, not opened. **[inf]** marks my own inference. Numbers in square brackets refer to the source list in section 5.

Scope guard: FIN-D001 stays as it is. The landed cost, Material Cost Schedule and Product Costing Schedule reports remain materials-only and unchanged. Everything proposed here is a **separate statutory calculation** with its own cost layers, its own name and a reconciliation to the protected reports.

## 1. Main conclusions

1. **The hard problem is late cost, not the valuation method.** Every product offers standard, average or FIFO. They differ in what happens when a freight, duty or invoice difference arrives after the material was consumed, made into a batch and partly sold.
2. **Oracle (actual cost with propagation) and Business Central have the best documented late-cost design.** They push the change through consumption. Oracle under average cost, Acumatica, and Odoo 19 stop earlier or send the consumed share to expense.
3. **Batch-specific cost is not automatically the right statutory method.** IAS 2 restricts specific identification to items that are not ordinarily interchangeable [1]. ORYX needs batch *traceability* always, and batch *valuation* only as one policy choice.
4. **No product page I opened shows quality status (quarantine, rejected, near expiry, recalled) driving an accounting proposal.** This is a gap in the evidence, not proof of absence. It is the best opening for ORYX.
5. **Three ERPNext costing issues often cited (65885, 66074, 67757) are fixed and released.** They must not be used as current flaws. Two other ERPNext issues are open and relevant (topics 2 and 3).

## 2. Findings per topic

### 2.1 Table

| # | Topic | Best approach seen | Evidence | Documented weakness or limit | What ORYX should do | How to prove it |
|---|---|---|---|---|---|---|
| 1 | Valuation method and batch cost | **Oracle, Sage X3, SAP Business One, Odoo** all offer a lot- or layer-based option. Sage X3 has "Lot AUC", an average per lot and sublot. Business One has a serial/batch method. Odoo 20 can value by lot under FIFO or average | V [5][19][24][28] | *Trade-off:* IAS 2 says specific identification is inappropriate for large numbers of interchangeable items, and requires one formula for inventories of similar nature and use: I [1]. *Limit:* Business One holds batch cost at company level even when cost per warehouse is on: V [25]. *Limit:* NetSuite's method cannot be changed after saving the item: V [31] | Store cost by batch always. Make the statutory formula (FIFO, weighted average, specific batch) a versioned policy per item class. Block a change without approval and an effective date | T1 |
| 2 | Stock agrees with the ledger | **Business Central** closes an inventory period only when costs are adjusted and no outbound entry is open. **Oracle** lists named pre-close checks | V [12][8] | *Trade-off:* Odoo's accounting value updates at invoicing or at a closing entry, not at each movement: V [20]. *Trade-off:* Oracle can be configured to close with failed checks: V [9]. *Open bug:* an ERPNext repost can fail after the stock ledger is saved, leaving stock and ledger apart: I [33] | Write stock value and journal in one transaction, or neither. Reconcile daily by item, batch and account. No close with an unexplained difference | T2 |
| 3 | Backdated and late cost changes | **Business Central** forwards the change along recorded application links and dates it on the first day of the next open period if the original period is closed | V [11] | *Limit:* Sage X3 ignores some late adjustments when the period and stock status are closed, and does not list them in the log: V [18]. *Limit:* ERPNext landed cost rewrites entries at the original receipt date. A maintainer says a period closing voucher blocks this, calls it a design matter rather than a bug, and points to a possible version 17 change: I [34]. *Limit:* NetSuite does not update item cost when the vendor bill price changes: V [31] | Never rewrite a posted entry. Post a linked adjustment in the open period, showing the original date and reason. Put anything that cannot post on a visible exception list | T3 |
| 4 | Landed cost: estimate, actual, variance | **Dynamics 365** accrues estimates by voyage, container and item, then reverses them through a clearing account for each cost type. **Oracle** matches invoice lines to charge lines and offers a reconcile page | V [15][6][7] | *Limit:* Odoo's documented flow is created from a bill or by hand; I saw no estimate stage on the page: V [21]. *Design choice:* D365 can force all differences to a variance account: V [16] | One accrual per shipment, charge type and supplier. Clear estimate against actual. Age what remains uncleared | T4 |
| 5 | Splitting late charges between stock and consumed goods | **Oracle actual cost** revalues consumption, work orders and transfers, and what remains in stock. Release 26A extends this to transfers between organizations | V [5][10][4] | *By design:* Oracle average cost expenses the consumed share; standard cost expenses all of it: V [5]. *By design:* Acumatica sends it to a landed cost variance account once stock has left; an Acumatica employee calls this standard: C [29]. Users report the same after a warehouse transfer although nothing was sold: C [30]. *Open report:* Odoo 19 creates no entry if nothing remains: I [35] | Follow the batch lineage and split to raw stock, WIP, finished stock, cost of sales and losses. See 2.2 | T5 |
| 6 | Batch order cost and WIP | **Oracle** values completions provisionally and corrects them when the work order closes. **SAP** public cloud is moving from period-end posting to event-based posting | V [3][36] | *Limit:* Odoo WIP entries are manual snapshots, not tied to order progress; a reversal is scheduled for the next day by default: V [22]. *Limit:* Acumatica's own guide says the actual cost method is not ideal for partial receipts: V [32]. *Limit:* SAP training says WIP does not reach the balance sheet without extra steps: V [38] | Post WIP from each approved material, labour and overhead event. Value partial output provisionally, then true up at batch close | T6 |
| 7 | Labour and overhead absorption | **Oracle** offers several absorption bases (fixed, % of material, % of resource cost) | V [39] | IAS 2 requires fixed overhead to be allocated on normal capacity, with unallocated overhead expensed: I [1]. I found no product page that calculates this test automatically (absence not proven). *Fixed bug:* ERPNext missed the operating cost of some operations: I [40] | Hold normal capacity per work centre and period with an approver. Compute absorbed, unabsorbed and abnormally high production cases | T7 |
| 8 | Yield, usage variance and process loss | **Oracle** separates rate, substitution, usage, efficiency, batch size, yield and job-close variances | V [3] | *Limit:* SAP public cloud note title says only total variance is calculated in event-based posting; the cause was behind a login: V, preview only [37]. IAS 2 requires abnormal waste to be expensed: I [1] | Hold an approved normal loss range per product and stage. Keep normal loss in batch cost. Expense abnormal loss with the deviation number | T8 |
| 9 | Potency-adjusted quantity | **SAP** keeps physical quantity as the stock quantity, with a batch-specific factor. The factor can come from the quality decision, and the purchase can then be debited. **D365** balances active, compensating and filler ingredients | V [41][14] | The SAP page is from release 4.70 and must be checked for S/4HANA. *Limit:* D365 allows one active ingredient per product: V [14] | Store physical and potency quantity side by side. Value on physical quantity unless the purchase contract prices on assay | T9 |
| 10 | Co-products and rework | **D365** total cost allocation adjusts to actual reported quantities. **Oracle** tracks rework separately from product cost | V [13][3] | *Limit:* D365 needs a co-product cost price above zero: V [13]. *Limits:* the Oracle rework tracking and scrap/scrap return described are for discrete work orders; actual-cost loops stop after three rounds: V [3] | Record the allocation basis on each batch. Treat rework as a linked child order. Expense abnormal rework | T10 |
| 11 | Period-end cost runs | **Business Central** runs item by item and saves partial progress | V, archived release plan [17] | *Documented:* D365 close can take minutes to several hours and should run off-peak; only the latest close can be reversed: V [2][23]. *Documented:* an SAP public cloud note describes a costing run growing from about 5 to about 30 minutes with no error: V, preview only [42] | Cost each event as it happens. Make month end a check, not a calculation. Any rerun must be restartable and give the same result | T11 |
| 12 | Quarantine, rejection, expiry, write-down | **SAP** has lowest-value procedures by market price, coverage and movement rate, with an automated delta posting. **D365** blocks by quality order and batch disposition code and can scrap from quarantine | V [38][43][44][45][46] | The D365 pages opened describe availability and stock transactions, not a write-down for blocked or near-expiry stock. SAP's coverage and movement tests are not quality tests. Neither proves absence | Link each quality decision to a proposed accounting entry that Finance approves. See 2.3 | T12 |
| 13 | Tracing a sold batch to materials and journals | **Aptean Ross** describes graphical lot trace from finished goods to ingredients and forward to customers. **SAP** keeps an actual quantity structure for multilevel costing | V, marketing [47]; V [48] | I found no opened page showing one view from customer invoice to batch, material lot, supplier invoice and journal line. Needs a vendor demo | One screen and one export showing the full chain, with amounts that add up | T13 |

### 2.2 The late-charge split in detail (topic 5)

A flat split between "on hand" and "consumed" is enough for the protected report (FIN-D001 P04). It is not enough for statutory accounts, because "consumed" material may still be inventory: it can sit in WIP or in unsold finished goods.

Worked example. Lot A: 1,000 kg. A late freight charge of 1,000 arrives.

| Where lot A is now | Share | Amount | Account |
|---|---|---|---|
| 300 kg in the raw store | 30% | 300 | Raw material stock |
| 200 kg in an open batch | 20% | 200 | WIP |
| 500 kg used in batch B1 (5,000 packs) | 50% | 500 | split below |
| – 3,000 packs sold | | 300 | Cost of sales |
| – 1,500 packs in stock | | 150 | Finished goods |
| – 500 packs rejected | | 50 | Quality loss |
| **Total** | | **1,000** | |

- The FIN-D001 style split gives 300 on hand and 700 consumed.
- The statutory split keeps 650 in inventory (300 + 200 + 150) and expenses 350.
- Both are right for their purpose. The reconciliation must show the 350 difference as WIP 200 plus finished goods 150.

**Odoo changed between versions.** I read the source code of both. Version 19.0 posts only the share still on hand and leaves the rest in the expense account. Version 20.0 debits the full charge to the stock valuation account [35]. The later stock closing entry should then bring the ledger back to the calculated stock value **[inf]**. Issue 249198 calls the 19.0 result an imbalance. The code suggests the consumed share may simply have stayed in expense, so treat it as an open user report, not a proven fault.

### 2.3 Quality status and accounting effect (topic 12)

This is a design proposal for the accountant to correct, not something copied from a product.

| Quality event | Stock value effect | Reason |
|---|---|---|
| Received, in quarantine | Stays in inventory at cost, shown separately | Blocked for use is not the same as impaired |
| Released | None; reclassify if shown separately | Status change only |
| Rejected on receipt, supplier liable | Move to a supplier claim only if recovery is supported | Depends on contract and evidence |
| Rejected in-house batch | Expense the loss | IAS 2: abnormal waste and inventory losses are expenses [1] |
| Failed batch approved for rework | Keep, subject to a net realisable value test including rework cost | IAS 2: value is net of costs to complete [1] |
| Near expiry | Propose a write-down from expected sale quantity and price | IAS 2: lower of cost and net realisable value [1] |
| Expired | Normally write down fully, then remove on destruction evidence | Destruction cost needs its own policy |
| Recall | Separate entries for returned stock, unsold stock, customer credits and other obligations | Touches revenue and provisions as well as inventory |
| Shelf life extended or price recovers | Allow a reversal, limited to the original write-down | IAS 2 limits reversals [1] |

Two rules prevent mistakes:

- **Raw materials are not written down only because their market price fell.** IAS 2 says they stay at cost if the finished product is expected to sell at or above cost [1].
- **The write-down and the destruction are two events.** The second must not expense the value again.

### 2.4 Tests (all use synthetic data and an independently calculated answer)

| Test | Input | Pass condition |
|---|---|---|
| T1 | Same movements valued by FIFO, weighted average and specific batch | Each matches a hand calculation; opening + receipts − issues = closing, to the smallest currency unit |
| T2 | Stop the server at 50 random points during posting | Zero cases where the stock value moved without its journal, or the reverse |
| T3 | Late cost for a closed month | Closed-month balances are unchanged; the adjustment is in the open month and linked to its source. If it is blocked, it appears on the exception list. Silent skips = 0 |
| T4 | Estimate 1,000; actuals 700 + 450 from two suppliers | Accrual clears to zero; the 150 extra is allocated; duplicate invoice rejected |
| T5 | The 2.2 example, then repeated with a warehouse transfer before the charge | 300 / 200 / 300 / 150 / 50 both times; total 1,000; a transfer alone never creates expense |
| T6 | Open batch at month end with partial output and late labour | WIP equals the list of open batches; no leftover after batch close |
| T7 | Fixed overhead 100,000; normal 50 batches; run 40, then 60 | 40 batches: 80,000 absorbed, 20,000 expensed. 60 batches: rate falls to 1,666.67, so 100,000 absorbed in total |
| T8 | 100 kg at 50; normal loss 5%; actual output 90 kg | Good output 4,736.84; abnormal loss 263.16; total 5,000.00 (no scrap value) |
| T9 | 10 kg active needed at 100%; lot assay 95%; 100 per physical kg | 10.526 kg issued (rounded for display); 1,052.63 charged; potency never applied twice |
| T10 | Batch with a co-product, then a reworked portion | Allocations total the batch cost; reworked units are not counted as new output twice |
| T11 | 1 year of data at agreed volume; kill the run halfway | Restart gives the same result as an uninterrupted run; meets a time target **to be measured and set**, not assumed |
| T12 | Batch goes quarantine → rejected → destroyed | One loss only; a value reversal is capped at the original write-down |
| T13 | Pick 25 sold invoice lines at random | Each traces to materials, supplier invoices and journals, and totals agree, without a spreadsheet |
| T0 | Existing FIN-D001 cases FG-P01 to FG-P10 | Protected reports give identical results before and after |

## 3. Earlier claims that were tested

| Claim | Result |
|---|---|
| ERPNext 65885 (operating cost omitted) | **Fixed.** Closed 2026-11-22; backport 68898 listed in v16.61.0. I [40] |
| ERPNext 66074 (landed cost on subcontract scrap) | **Fixed.** Closed 2026-11-19; backport 68408 listed in v16.61.0. I [40] |
| ERPNext 67757 (rounding remainder) | **Fixed.** Closed 2026-11-20; backport 68613 listed in v16.62.0. I [40] |
| ERPNext Repost Item Valuation docs | Site refused access (403). Used public code and issues instead. The docs themselves are U |
| SAP Note 3191636 and SAP post 13553072 | Not opened (login; 403). The claim that universal parallel accounting excludes product cost by period is **U and possibly outdated**. A KBA preview shows product cost collectors being settled with event-based postings in public cloud, with an error for split-valued materials [49]. **Do not claim this exclusion** |
| SAP actual costs settle at period end | **Confirmed**, SAP training. Actual costing is optional: V [48] |
| Oracle Doc 2676178.1 | Page gave no readable text. Not used |
| Oracle Cost Accounting Period Validations | **Confirmed** on the 26D page [8] |
| Oracle late-cost treatment by method | **Confirmed** on the 26D page [5] |
| D365 close can run for hours | **Confirmed**; Microsoft says from a few minutes to several hours [23] |
| Odoo WIP entries are manual snapshots | **Confirmed** for 20.0 [22] |
| SAP Business One KB 3768155 | **Symptom confirmed** from the preview: the production standard cost *update* appears to average all batches, including those no longer in stock. The preview does not say whether this is a defect, and it is not evidence that actual batch issue cost is wrong [26] |

## 4. Where ORYX could lead, and where it will not

### Could genuinely lead

1. **Quality decision to accounting entry.** ORYX already holds the batch, quality status, expiry and dispatch facts. Competitor pages I opened treat quality mainly as availability. ORYX can propose the entry with its evidence and let Finance approve it.
2. **Late charge split through the whole batch chain.** Oracle does the closest thing under actual cost. ORYX can match the principle, add the quality-loss destination, and show the split on one page.
3. **One trace from customer invoice to supplier invoice and journal.** Valuable in audits, recalls and margin questions.
4. **Management cost and statutory cost side by side, reconciled.** FIN-D001 forces this separation. Presented well, it becomes a feature: each difference has a name (conversion cost, timing, currency, impairment).
5. **Automatic normal-capacity and abnormal-loss working papers**, linked to the deviation record.

These are positions to earn. They hold only if tests T0 to T13 pass and vendor demos do not show the same thing.

### Will not lead soon

- **Depth of method and multi-ledger costing.** SAP carries up to three currencies and valuations with multilevel actual costing [48]. Oracle covers many methods and transfer cases.
- **Proven volume.** ORYX has no measured cost-run result. It cannot claim to be faster than D365 or SAP.
- **Voyage and container logistics.** D365's landed cost module is mature.
- **Complex co-products, circular recipes and many-plant transfer pricing.** Keep the first release to the customer's real cases.
- **Late-cost posting alone is not new.** Business Central and Oracle already do much of it.

## 5. Open questions

**Accountant or auditor**
1. Are the customer's batches "ordinarily interchangeable"? This decides between specific identification and FIFO or weighted average.
2. Which reporting framework applies, and which cost formula is used today?
3. What are normal capacity and normal loss for each stage?
4. When does an adjustment to a closed month need a restatement instead of a current-month entry? What is the threshold?
5. Are quality control, stability testing, quarantine storage and utilities production overhead or period expense? IAS 2 excludes storage unless it is needed before a further production stage [1].
6. What is the write-down policy for near-expiry stock, and who approves the expected sales quantity?
7. How are recall costs, destruction costs and supplier claims recognised?
8. Should exchange differences on import invoices enter inventory cost? Oracle lets companies exclude them [50], so it is a policy choice to be checked against IAS 21.

**Tax adviser:** tax treatment of expired and destroyed stock, evidence needed for destruction, and input tax on goods lost.

**Customer:** labour and machine time capture; whether purchase price depends on assay; real co-product and rework cases; how often charges arrive after the batch is sold; monthly movement volume for T11.

**Vendor demos:** SAP (batch-level actual cost, current parallel accounting scope); Infor M3; QAD; BatchMaster; Aptean; Sage X3. Ask each to run T5 and T12 live.

## 6. Coverage gaps

- **Infor M3:** documentation site returned errors (503). Search text says historic actual cost is kept by item and not by lot, and that late landed cost can be allocated across orders. **U – do not rely on it.**
- **QAD:** no current official costing page found. No evidence.
- **BatchMaster:** one 2018 data sheet opened. It says ingredient cost is based on standard, weighted or moving average cost, and that potency is held by lot: V [51]. Newer pages refused access.
- **Aptean Ross:** marketing page only. No valuation detail.
- **ProcessPro and Marg ERP:** no usable page opened.
- **TallyPrime:** additional purchase costs can be loaded onto stock items in the purchase voucher, and a last-purchase-rate valuation exists: V [52]. I did not find how charges arriving after consumption are handled.
- **IFS and LN:** not researched here.
- **Auditor or regulator findings on ERP costing failures:** none opened. Search results mentioned filings but the site refused access.

## 7. Sources

All opened 2026-12-23 unless marked. "Date" is the date shown on the page.

| # | Source | Label | Product, version, date | Supports |
|---|---|---|---|---|
| 1 | [IAS 2 full text](https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias2.html); [summary](https://www.ifrs.org/issued-standards/list-of-standards/ias-2-inventories/) | I | IFRS Foundation, 2026 issued | Paras 13, 14, 16, 21, 23–25, 28–34 |
| 2 | [Inventory close](https://learn.microsoft.com/en-us/dynamics365/supply-chain/cost-management/inventory-close) | V | D365 SCM, 2026-12-02 | Close needed except for moving average; reversal order; off-peak advice |
| 3 | [Cost accounting for work orders](https://docs.oracle.com/en/cloud/saas/supply-chain-and-manufacturing/26d/fapma/cost-accounting-for-manufacturing-work-orders.html) | V | Oracle Fusion 26D | Provisional completion, variances, rework, three-loop limit |
| 4 | [Propagate cost changes for transfers](https://docs.oracle.com/en/cloud/saas/readiness/scm/26a/inv26a/26A-inventory-wn-f42396.htm) | V | Oracle Fusion 26A | Late charges follow transfers; opt-in |
| 5 | [Acquisition cost adjustment](https://docs.oracle.com/en/cloud/saas/supply-chain-and-manufacturing/26d/fapma/acquisition-cost-adjustment.html) | V | Oracle Fusion 26D | Treatment by cost method |
| 6 | [Create actual landed costs](https://docs.oracle.com/en/cloud/saas/supply-chain-and-manufacturing/26d/fapma/create-actual-landed-costs.html) | V | Oracle Fusion 26D | Invoice to charge matching |
| 7 | [Reconcile landed costs](https://docs.oracle.com/en/cloud/saas/supply-chain-and-manufacturing/26d/fapma/reconcile-landed-costs.html) | V | Oracle Fusion 26D | Reconciliation page |
| 8 | [Cost accounting period validations](https://docs.oracle.com/en/cloud/saas/supply-chain-and-manufacturing/26d/fapma/cost-accounting-period-validations.html) | V | Oracle Fusion 26D | Pre-close checks |
| 9 | [Cost period statuses](https://docs.oracle.com/en/cloud/saas/supply-chain-and-manufacturing/26d/fapma/cost-accounting-period-statuses-and-transaction-accounting.html) | V | Oracle Fusion 26D | Close with failed checks is configurable; backdating |
| 10 | [Receipt cost adjustment and propagation](https://docs.oracle.com/en/cloud/saas/supply-chain-and-manufacturing/26d/fapma/receipt-cost-adjustment-and-propagation.html) | V | Oracle Fusion 26D | Propagation only under actual cost |
| 11 | [Design details: cost adjustment](https://learn.microsoft.com/en-us/dynamics365/business-central/design-details-cost-adjustment) | V | Business Central | Forwarding; next open period; performance trade-off |
| 12 | [Design details: inventory periods](https://learn.microsoft.com/en-us/dynamics365/business-central/design-details-inventory-periods) | V | Business Central, 2026-03-17 | Conditions to close |
| 13 | [Total cost allocation](https://learn.microsoft.com/en-us/dynamics365/supply-chain/cost-management/methodology-total-cost-allocation) | V | D365 SCM | Co-product allocation |
| 14 | [Batch balancing](https://learn.microsoft.com/en-us/dynamics365/supply-chain/production-control/batch-balancing) | V | D365 SCM | Potency balancing; one active ingredient |
| 15 | [Landed cost overview](https://learn.microsoft.com/en-us/dynamics365/supply-chain/landed-cost/landed-cost-overview) | V | D365 SCM | Estimates, clearing accounts |
| 16 | [Landed cost parameters](https://learn.microsoft.com/en-us/dynamics365/supply-chain/landed-cost/landed-cost-parameters) | V | D365 SCM, 2026-06-22 | Variance option |
| 17 | [Cost adjustment improvements](https://learn.microsoft.com/en-us/previous-versions/dynamics365/release-plan/2025wave1/smb/dynamics365-business-central/improved-performance-enhanced-troubleshooting-options-cost-adjustment-runs) | V | Business Central 2025 wave 1, archived plan | Partial progress saved |
| 18 | [Cost adjustment (FUNSTKADJ)](https://online-help.sagex3.com/erp/12/en-us/Content/FCT/FUNSTKADJ.htm) | V | Sage X3 12, 2026-11-17 | Closed-period handling, negative stock limit |
| 19 | [Valuation methods (GESTCM)](https://online-help.sagex3.com/erp/12/en-us/Content/FCT/GESTCM.htm) | V | Sage X3 12 | Lot AUC |
| 20 | [Inventory valuation](https://www.odoo.com/documentation/20.0/applications/finance/accounting/get_started/inventory_valuation.html) | V | Odoo 20.0 | When accounting value updates |
| 21 | [Landed costs](https://www.odoo.com/documentation/20.0/applications/inventory_and_mrp/inventory/inventory_valuation/landed_costs.html) | V | Odoo 20.0 | Split methods; average or FIFO only |
| 22 | [Work-in-progress costs](https://www.odoo.com/documentation/20.0/applications/inventory_and_mrp/manufacturing/basic_setup/work_in_progress.html) | V | Odoo 20.0 | Manual WIP snapshot |
| 23 | [Inventory costing FAQ](https://learn.microsoft.com/en-us/dynamics365/supply-chain/cost-management/inventory-costing-faq) | V | D365 SCM | Run time and causes |
| 24 | [Valuation methods lesson](https://learning.sap.com/courses/managing-logistics-in-sap-business-one/exploring-the-inventory-valuation-methods-in-sap-business-one) | V | SAP Business One | Methods, including serial/batch |
| 25 | [KBA 3433811](https://userapps.support.sap.com/sap/support/knowledge/en/3433811) | V | SAP Business One | Batch cost at company level |
| 26 | [KBA 3768155](https://userapps.support.sap.com/sap/support/knowledge/en/3768155) | V, preview | SAP Business One, all versions | Standard cost update symptom |
| 28 | [Valuation by lots](https://www.odoo.com/documentation/20.0/applications/inventory_and_mrp/inventory/inventory_valuation/valuation_by_lots.html) | V | Odoo 20.0 | Lot valuation |
| 29 | [Landed cost and WIP thread](https://community.acumatica.com/manufacturing-89/landed-cost-wip-adjustment-question-25703) | C | Acumatica, 2024-08-19 | Variance is standard behaviour |
| 30 | [Landed cost after transfer thread](https://community.acumatica.com/financials-7/landed-cost-entire-cost-posted-to-landed-cost-variance-instead-of-inventory-after-transfer-37526) | C | Acumatica, 2026-11-02 | Transfer case; a workaround through transfer orders is given |
| 31 | [Costing methods](https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/section_N2191818.html) | V | NetSuite | Method fixed; bill price does not update cost |
| 32 | [Valuation and manufacturing costing guide](https://www.acumatica.com/media/2022/02/Inventory_Valuation_Manufacturing_Costing-EB-DST_MFG-20240229.pdf) | V | Acumatica, 2024-02-29 (file name) | Actual cost and partial receipts |
| 33 | [Issue 72169](https://github.com/frappe/erpnext/issues/72169) | I | ERPNext development branch, opened 2026-12-18, **open**, bug label, no linked fix seen | Repost failure leaves stock and ledger apart. Happens with specific freeze or period settings; a workaround is given |
| 34 | [Issue 50174](https://github.com/frappe/erpnext/issues/50174) | I | ERPNext v15, opened 2025-10-20, **open** | Landed cost and the immutable ledger; maintainer reply |
| 35 | [Issue 249198](https://github.com/odoo/odoo/issues/249198); code [19.0](https://github.com/odoo/odoo/blob/19.0/addons/stock_landed_costs/models/stock_landed_cost.py) and [20.0](https://github.com/odoo/odoo/blob/20.0/addons/stock_landed_costs/models/stock_landed_cost.py) | I | Odoo; issue opened 2026-02-18, **open**, no maintainer ruling seen | Consumed-share handling by version |
| 36 | [KBA 3599914](https://userapps.support.sap.com/sap/support/knowledge/en/3599914) | V, preview | S/4HANA Cloud Public Edition | Period-end method deprecated since 2408, planned end in 2602 |
| 37 | [KBA 3325817](https://userapps.support.sap.com/sap/support/knowledge/en/3325817) | V, preview | S/4HANA Cloud Public Edition | Only total variance calculated |
| 38 | [Closing activities in materials management](https://learning.sap.com/courses/configuring-the-financial-closing-in-sap-s-4hana/managing-closing-activities-in-materials-management) | V | SAP S/4HANA | WIP steps; lowest value; delta posting |
| 39 | [Overhead absorption type](https://docs.oracle.com/en/cloud/saas/supply-chain-and-manufacturing/26d/fapma/overhead-absorption-type.html) | V | Oracle Fusion 26D | Absorption bases |
| 40 | Issues [65885](https://github.com/frappe/erpnext/issues/65885), [66074](https://github.com/frappe/erpnext/issues/66074), [67757](https://github.com/frappe/erpnext/issues/67757); [releases](https://github.com/frappe/erpnext/releases) | I | ERPNext v16.61.0 (2026-11-25), v16.62.0 (2026-12-02) | All three fixed. History only |
| 41 | [Batch-specific units of measure](https://help.sap.com/saphelp_470/helpdata/EN/25/283d744f7811d18a150000e816ae6e/content.htm) | V | SAP R/3 4.70 (old) | Potency factor, quality decision, valuation |
| 42 | [KBA 3807842](https://userapps.support.sap.com/sap/support/knowledge/en/3807842) | V, preview | S/4HANA Cloud Public Edition | Example of longer costing run |
| 43 | [Lowest value principle](https://help.sap.com/saphelp_46c/helpdata/EN/fd/45c5939d6411d189b60000e829fbbd/content.htm) | V | SAP R/3 4.6C (old) | Purpose and three procedures |
| 44 | [Quarantine orders](https://learn.microsoft.com/en-us/dynamics365/supply-chain/inventory/quarantine-orders) | V | D365 SCM, 2026-05-27 | Quarantine and scrap movements |
| 45 | [Inventory blocking](https://learn.microsoft.com/en-us/dynamics365/supply-chain/inventory/inventory-blocking) | V | D365 SCM | Blocking routes |
| 46 | [Batch disposition codes](https://learn.microsoft.com/en-us/dynamics365/supply-chain/inventory/batch-disposition-codes) | V | D365 SCM | Available or unavailable status |
| 47 | [Ross ERP](https://www.aptean.com/en-CA/solutions/erp/products/ross-process-manufacturing-erp) | V, marketing | Aptean Ross | Lot trace, potency |
| 48 | [Describing material ledger](https://learning.sap.com/courses/product-cost-planning-in-sap-s-4hana/describing-material-ledger) | V | SAP S/4HANA | Period-end actual price; optional; multilevel |
| 49 | [KBA 3672780](https://userapps.support.sap.com/sap/support/knowledge/en/3672780) | V, preview | S/4HANA Cloud Public Edition | Cost collectors in event-based postings; split valuation error |
| 50 | [Variance absorption](https://docs.oracle.com/en/cloud/saas/supply-chain-and-manufacturing/26d/fapma/variance-absorption.html) | V | Oracle Fusion 26D | Option to exclude exchange variance |
| 51 | [Inventory data sheet](https://www.batchmaster.com/wp-content/uploads/BM-NA-ALL-DS-Inventory.pdf) | V | BatchMaster, 2018 | Cost basis, potency by lot |
| 52 | [Additional cost of purchase](https://help.tallysolutions.com/tally-prime/purchase-process/additional-cost-of-purchase/); [stock valuation FAQ](https://help.tallysolutions.com/tally-prime/inventory/stock-valuation-faq/) | V | TallyPrime, 2026-11-20 and 2026-06-05 | Purchase cost loading; valuation |

Number 27 is not used.
