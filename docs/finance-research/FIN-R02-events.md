# FIN-R02 financial event catalogue (candidate baseline)
Stable event IDs are research identifiers, not API names or approved account codes. V = selected source/doc establishes transition; S = structural candidate, semantic inspection pending; P = missing/proposed finance event. Entries are illustrative accrual-accounting hypotheses, exclusive of tax unless noted. No posting for planning/approval alone except commitment tracking or a legally recognized obligation. Recognition date/ownership and amount rules must be signed by Finance; refs point to exact paths in the evidence index or candidate inventory. All events need entity/site, effective/recorded date, source ID/version and correlation; additional dimensions shown by domain. Corrections after posting must be linked reversal or adjustment, never deletion. Every event requires a duplicate/replay, permission, period and reconciliation test. 

## Purchase-to-pay and inbound
| ID | Event / source | Evidence | Proposed financial effect / recognition | Exception / control |
|---|---|---|---|---|
| E001 | Material requisition / Rfq / quotation / award (ProcurementController) | S | None; commitment forecast only | Cancellation removes commitment, no AP |
| E002 | PO approval/send/revision (ProcurementController, procurement-proforma-request.md) | V | Commitment/reservation of budget; generally no GL | Version, partial shipment, cancelled remainder |
| E003 | Supplier proforma request/response (ProcurementController) | V | None until actual obligation or advance | Proforma cannot create duplicate AP |
| E004 | Supplier advance (PaymentRepository.Payables; currently limited) | P | Dr supplier advance, Cr bank/clearing at settlement | Apply to invoices, refund, FX |
| E005 | Shipment invoice creation (ShipmentInvoiceCreation) | V | AP at approved liability date; offset inventory in transit/GRNI/prepayment per policy | Multi-PO/partial, price UOM, supplier invoice uniqueness |
| E006 | Shipment ownership/title transfer (shipping/inbound doc) | S | Dr goods in transit, Cr receipt accrual/AP as appropriate | Incoterm/evidence, invoice timing |
| E007 | Billing sheet approval and charges (inbound doc, PaymentRepository.Payables) | V | Dr eligible landed-cost clearing or expense/tax, Cr clearing vendor AP/accrual | Identify actual payee; avoid double counting |
| E008 | Billing sheet payment (PaymentRepository; BillingSheetChargePaymentTests path) | V | Dr AP/advance, Cr bank/clearing only once settled | Shared refs, multiple charges, partial/failed settlement |
| E009 | Shipment clearing/arrival/local waybill | V | Reclassify location/ownership only if relevant; clearing cost/deemed tax separately | Clearing date rate is management cost basis, not universally recognition rate |
| E010 | Department distribution and checklist (WarehouseRepository) | V | No additional acquisition; in-transit/location reclass if applicable | Share across departments without duplicate value |
| E011 | GRN into quarantine (WarehouseRepository.CreateGrn; inbound doc) | V | Dr owned quarantine inventory, Cr GRNI or transit; invoice match clears | Receipt may precede invoice; over/short receipt |
| E012 | Incoming QC release to shelves | S | Quality-state/location reclass only, no new purchase | Release quantity not same as ownership |
| E013 | Rejection or quarantine hold (MaterialReject entities) | S | If loss recognized, Dr impairment/loss or supplier claim, Cr allowance/inventory | Prove ownership, return rights, quality not automatic writeoff |
| E014 | Shipment discrepancy/shortage approved (ShipmentShortageWorkflowTests) | V | Claim/credit or adjust accrual when justified | Avoid duplicate supplier claim |
| E015 | No-charge make-up invoice / replacement (ShortageMakeUpInvoiceCreation) | V | Quantity correction; no additional AP, assign original economic cost if applicable | Cannot blindly value free replacement zero; recover original settlement |
| E016 | Supplier return / credit / refund | S/P | Dr AP/claim; Cr inventory/expense or tax; bank actual refund separate | Original document/cost layers, restocking |
| E017 | Supplier invoice/payment reversal | P | Linked reversal of liability or cash; restore open item | Closed periods, partial settlement, no destructive edit |

## Landed cost, stores and inventory
| ID | Event / source | Evidence | Proposed financial effect / recognition | Exception / control |
|---|---|---|---|---|
| E018 | Landed cost preview (LandedCostService) | V | None | Missing rate, readiness, approved bill |
| E019 | Landed cost post (LandedCostService) | V | Dr eligible inventory cost, Cr landed-cost clearing; allocate only incremental cost | Avoid rebooking invoice value already recognized |
| E020 | Cost top-up (LandedCostService.PostTopUp) | V | Allocate justified adjustment to raw/WIP/FG/COGS; offset AP/clearing | On-hand vs consumed provenance; closed period |
| E021 | Cancel cost in current month (LandedCostService.Cancel) | V | Linked reversal and replacement of original entry | Posting period, downstream consumption |
| E022 | Dated free-zone fee / FX config (LandedCostService) | V | None on configuration; future rule version | Authorized effective-date changes; no history rewrite |
| E023 | Legacy stock migration/additional opening top-up (StockMigrationController) | V | Dr/Cr opening inventory vs migration clearing only on approved cutover | Evidence counts and value; no duplicate purchase |
| E024 | Shelf transfer / holding transfer / stock swap (WarehouseRepository; StockTransferLedger) | V/S | No aggregate GL change; optional accounts by location/department | Same legal owner, in-transit reconciliation |
| E025 | Stock count adjustment (StockAdjustmentRepository) | V | Dr/Cr inventory and adjustment account for approved difference | Separate quantity vs cost correction, notes, batch |
| E026 | Damage/missing general item (DamagedStocksRepository) | V | Expense/loss or claim vs inventory | Update/delete paths must reverse financial effect |
| E027 | Expiry/retest/disposal request (MaterialDisposalRepository) | V | Request/hold no posting; approved impairment if required | Not same as disposal execution |
| E028 | Completed material disposal (MaterialDisposalRepository.PostDisposal) | V | Dr disposal loss or allowance, Cr inventory | No duplicate loss after earlier impairment; waste doc |
| E029 | Store open-market/trusted vendor memo (InventoryProcurementController) | V | Commitment or advance on payment; AP on liability recognition | Reconcile memo, supplier bill, payment and receipt |
| E030 | Store ItemGRN/approved receiving (ItemGrnRepository; InventoryLedger) | V | Inventory or expense/asset vs accrual/AP depending classification | Integer stock qty, maker/checker, identity by code |
| E031 | Store requisition and partial issue (ItemStockRequisitionController) | V | Dr department expense/WIP/asset as eligible, Cr consumables | Recoverable item custody may be non-expense |
| E032 | Store recoverable return/maintenance (ItemInventoryTransactions; recoverable report) | S | Reverse qualifying issue or custody change only | Classification/provenance, damaged return |
| E033 | Stock discrepancy reconciliation / repair (StockDiscrepancyController) | V | No blind journal; establish difference then approved adjustment | Distinguish historical data fix from economic event |

## Production, quality, WIP and assets
| ID | Event / source | Evidence | Proposed financial effect / recognition | Exception / control |
|---|---|---|---|---|
| E034 | Customer department production order / batch plan / BOM approval | S/V | Commit planned resources, no GL | Snapshot BOM revision; cost rollup separate |
| E035 | Reserve raw and packaging lots; issue request | S | No GL while reserved | Prevent availability loss being recorded as expense |
| E036 | Physical material issued to floor (StockTransferLedger) | V | Reclass floor inventory or WIP per policy | If WIP on issue, consumption must not double capitalize |
| E037 | Actual consumption / extra issue (product-costing-schedule.md) | V | Dr WIP, Cr floor inventory if not recognized on issue | Batch, qty, price UOM, effective cost, normal vs abnormal loss |
| E038 | Returned leftovers/full return (product-costing-schedule.md) | V | Dr inventory, Cr WIP or floor stock at originating cost | Cross-period reversal, lot identity |
| E039 | Unstart/repair BOM/packaging/reservations (ProductionScheduleController) | V | No automatic economic entry; undo prior effects only with evidence | Repairs may change quantities after financial close |
| E040 | Production labour/time allocation (Payroll/Production staffing paths) | S/P | Dr eligible WIP, Cr payroll absorption/clearing | Actual/standard basis, nonproductive time |
| E041 | Factory overhead absorption (WorkCenter/Route paths) | S/P | Dr WIP, Cr overhead absorbed | Normal capacity, allocation bases, variance |
| E042 | QC analytical consumption / routine testing (QC modules) | S/P | WIP eligible production testing or QC expense | No blanket capitalization; reagent issue |
| E043 | R&D trial, trial materials and white placebo (RndTrialBatchController; product-costing-schedule.md) | V/S | Dr R&D expense/WIP only if justified under policy, Cr inventory | Product schedule excludes R&D and white placebo; separate ledger |
| E044 | Abnormal yield reject / scrap / deviation | S/P | Dr abnormal loss, Cr WIP/FG | Normal yield loss allocated only under approved costing |
| E045 | Finished goods transfer note create/send (ProductionSchedule) | V | No sales; reclass WIP to FG on approved completion/ownership basis | Progressive receipts, distinguish physical count |
| E046 | FG receipt physical, saleable, quarantine, unlabelled/damaged (ProductionScheduleRepository.Receipts) | V | Dr owned FG/WIP reclass; segregate restricted inventory | Actual accepted count differs from sent; do not price twice |
| E047 | FG receipt adjustment/return/repackaging (same; FinishedGoodsRepackagingController) | V | Incremental quantity/cost correction or WIP reclass | Preserve previous figures, rework costs, no duplicate completion |
| E048 | Batch release, hold/unhold (FinishedGoodsWorkflow) | V | Usually state change only; impairment separate | Financial ownership distinct from dispatch eligibility |
| E049 | Batch cost confirmation (FinishedGoodsWorkflow.Costing) | V | Evidence only; no asserted actual cost posting | Supplied cost per pack reference; actual/standard reconcile |
| E050 | Maintenance job, consumed spares, completion (JobOrderController) | V | Expense or qualifying capital project, inventory decrement | Avoid double expense from stores issue and job use |
| E051 | Capex acquisition, capitalization, depreciation, disposal (instrument/QC equipment/asset candidate) | S/P | Asset/AP then depreciation; disposal removes carrying value | Asset register and capital threshold not established |

## Order-to-cash, recall and settlements
| ID | Event / source | Evidence | Proposed financial effect / recognition | Exception / control |
|---|---|---|---|---|
| E052 | Customer quotation, pricing agreement, consolidated price master (CostingPriceListController; desktop costing docs) | V | None, price version only | Agreement before fallback; scope/pack/currency snapshot |
| E053 | Approved customer production order / FG allocation and packing list | V/S | Reservations only; no revenue | Partial, batch substitution and correction |
| E054 | Commercial transaction preview/create/recost (CommercialTransactionService) | V | None until economic recognition | Freeze commercial price/quantity and recost evidence |
| E055 | Generate/send PFI, record PO, approval (CommercialTransactionService.CustomerOrders) | V | No revenue; customer advance if money received | Verify PO and revision; no duplicate charge |
| E056 | Final invoice generation (CommercialTransactionService.CustomerOrders) | V | Dr AR, Cr revenue/tax or deferred revenue per timing | Invoice not always transfer of control; invoice lines/frozen totals |
| E057 | Clearance/load/waybill (FinishedGoodsController) | V | No revenue by default; custody/transport staging | Prevent shipment of nonreleased, expired or held goods |
| E058 | Dispatch and delivery (FinishedGoodsWorkflow) | V | Revenue at contractual control transfer; Dr COGS, Cr FG; unbilled/deferral when invoice timing differs | Partial delivery, POD, batch substitution |
| E059 | Customer payment / deposit / allocation (PaymentRepository) | V/P | Dr bank/clearing, Cr AR or contract liability | Advance, split allocation, FX, actual settlement separate |
| E060 | Packing list revision/cancel/invoice void (FinishedGoodsWorkflow.Corrections) | V | If posted, linked reversal/correction; otherwise none | Check dispatch, payment, credits, period before reversal |
| E061 | Recall creation, contact, quarantine/return (FinishedGoodsWorkflow.Recalls) | V | Estimate obligation/impairment only when justified; no auto-credit | Batch-specific liability, affected sales |
| E062 | Credit note sales return vs rework (CreditNoteService) | V | Dr returns/revenue/tax adjustment, Cr AR or refund obligation; return inventory valuation separately | Original unit price/currency, cumulative qty, rework noncredit |
| E063 | Recall settlement/refund/replacement (FinishedGoodsWorkflow.Costing.RecordSettlement) | V | One settlement economic effect, not duplicate credit | External reference is evidence; migrate into governed posting |
| E064 | Recovered FG disposal / reconciliation (FinishedGoodsWorkflow.Corrections) | V | Dr writeoff/allowance, Cr inventory or approved discrepancy | Avoid double recognition of recall impairment |
| E065 | Customer bad debt/credit limit/ECL (customer credit controller) | S/P | Allowance/expense; writeoff per policy | Credit limit is risk control not ledger provision |

## Treasury, payroll, services, close and migration
| ID | Event / source | Evidence | Proposed financial effect / recognition | Exception / control |
|---|---|---|---|---|
| E066 | Cash payment approval or rejection (PaymentRepository) | V | Approval state only; actual bank/cash entry separate | Auto-approval fallback not new disbursement policy |
| E067 | Bank settlement/import/reconcile (no demonstrated module) | P | Dr/Cr bank and clearing; matching itself no duplicate GL | Unmatched statement lines, transfers, charges, reversed payments |
| E068 | FX settlement/revaluation (currency configuration) | V/P | Realized/unrealized FX by monetary item and period | Reversal, rate provenance, functional currency immutability |
| E069 | Payroll calculation/submit/reject (PayrollRepository.Runs) | V | No GL until approved liability recognition | Coverage, missing compensation/rates, rerun idempotency |
| E070 | Payroll approval/accrual (docs/payroll.md) | V/P | Dr payroll expense/eligible WIP, Cr net pay, PAYE/pension liabilities | Reconcile gross-to-net, employer contributions |
| E071 | Payroll processed/bank advice vs actual payment | V/P | Dr net pay liability, Cr bank only actual settlement | Processed flag does not move funds |
| E072 | Payroll statutory payments / return export (docs/payroll.md) | V/P | Dr payroll-tax/pension liabilities, Cr bank on settlement; report no GL | Verify official formats/rates, privacy |
| E073 | Service proforma/approved job and memo (ServiceMemoRepository) | V | Expense/asset accrual when service rendered or accepted; prepayment when advance | Memo may precede actual service; avoid duplicates |
| E074 | Mark memo paid / service payment (ServiceMemoRepository) | V | Dr service AP, Cr bank only confirmed settlement | Paid flag is not bank evidence; unsupported Payment payable |
| E075 | Tax determination, credit, withholding and remittance | P | Recoverable/payable tax split, WHT liability, remittance | Effective dated tax codes; Ghana product-specific treatment |
| E076 | Budget authorization and expenditure commitment | P | No GL on authorization; actual ledger and commitments tracked separately | Limit/budget override audit |
| E077 | Finance manual journal, accrual/prepayment, reversal | P | Balanced authorized entries; subledger control account restrictions | Approval and segregation, immutable posted entries |
| E078 | Period close/open/reopen and financial statements | P | Revaluation, accruals, inventory cost close, closing adjustments as approved | Freeze report cutoff; reopen independently governed |
| E079 | Tally opening balances and historical import | P | Balanced migration journal + subledger details without duplication | Reconcile TB, AP/AR, bank, inventory/WIP, assets, tax, payroll |
| E080 | Intercompany transfer/consolidation | P | Reciprocal intercompany entries and elimination only across verified legal entities | Internal department move is not intercompany |

## Successor baseline extensions (FIN-R02-Q01)

| ID | Source action | Evidence pointer (see Q01 index) | Proposed financial treatment (not approved) | Control / boundary |
|---|---|---|---|---|
| E081 | Exception intake / cancel; customer return, rejection, transport damage including shortage | FinishedGoodsExceptions.cs Log/Cancel; CustomerHoldings.cs | Restricted custody, no automatic credit/revenue reversal; evaluate ownership, recoverability and original sale | QuarantinedReturnQuantity; cancel only undecided; recall cannot cancel; reconcile physical vs short quantity |
| E082 | Exception repackage or rework to department | FinishedGoodsExceptions.cs; FinishedGoodsRepackagings.cs | Custody only at move; eligible incremental cost or loss under approved policy | Original quantity/batch, department transfer, no credit solely for rework |
| E083 | Department return of repaired own packs / new FG transfer | docs/returns-and-customer-transfers.md; FinishedGoodsRepackagings.cs | Restore saleable inventory only on eligible receipt and valuation assessment; not new sale | New transfer note; retain original cost identity and avoid duplicate receipt |
| E084 | Customer-owned repaired goods load/unload/dispatch/deliver | FinishedGoodsExceptions.Shipments.cs | No-charge return; no new AR or revenue merely on shipment | RLD/RWB, no packing list/invoice; release restriction on dispatch; POD and failure/cancellation reconciliation |
| E085 | Exception destruction / complete | FinishedGoodsExceptions.cs | Write-down/derecognition once if owned and carrying cost remains; customer custody may have different obligation | Destruction reference; recall recovery linkage; no repeated loss |
| E086 | Customer-to-customer transfer / reverse log | CustomerStockTransfers.cs; CustomerHoldings.cs | Custody reassignment only; no new AR, sale, inventory movement or ownership change inferred | From/to/date/qty, computed holdings check, correction reverse link; monetary assignment only under approved policy |
| E087 | Recall recovery and exception overlapping closure | FinishedGoodsWorkflow.Recalls.cs; FinishedGoodsExceptions.cs | Same loss/recovery obligation once across both workflows; provisions subject to policy | Trace recall, recovery, exception, settlement and credit; preserve destruction-only rule |
| E088 | Inventory procurement memo item marked paid; stock entry and approval submission | InventoryProcurementRepository.Memos.cs | Operational purchased/payment flag; no bank posting on flag alone | Each item; all-paid memo status; may trigger next workflow; link vendor invoice/payment proof |
| E089 | Direct approval vs auto receipt of memo stock | InventoryProcurementRepository.Receiving.cs | Receipt may establish inventory/GRNI based on ownership policy; one economic receipt on either route | Same stock entry identity, transaction log, rejection before receipt; reconcile alternate writers |
| E090 | Base currency flag change / effective-dated rate configuration | PaymentRepository.Configuration.cs; PaymentBalanceQuery.cs | Configuration only; no retrospective journal rewrite | Positive rate/date uniqueness; base rate 1; as-of lookup; historical balances independently reconstructable |

See [qualification evidence and controls](FIN-R02-qualification-01.md). IDs are refinements, not independent obligations or approved journals.

## Alternate writer refinements (FIN-R02-Q02)

| ID | Operation | Evidence (pinned links below) | Financial boundary (proposal, unless source fact) | Required control |
|---|---|---|---|---|
| E091 | FG opening stock direct spreadsheet import | ProductController L630–643; ProductRepository L1425–1637 | Opening balance or controlled adjustment, not current-period production, consumption, revenue or new purchase | Permission, source-file/row/run provenance, duplicate/reimport detection; synthetic BMR/BPR/FGTN distinguish migration |
| E092 | Legacy direct material stock upload | MaterialController L1175–1191 | No posting; endpoint rejects and directs to draft migration | Desktop still exposes mutation; verify error and no state change |
| E093 | Opening material migration replacement | StockMigrationRepository L523–548, 558–639 | Opening stock bridge against signed Tally valuation; physical replacement is not automatically ordinary P&L write-off | Preserve previous shelf qty/status and loaded lots, avoid booking removal/addition as unrelated losses/receipts |
| E094 | Approved material top-up match or separate lot | StockMigrationRepository.TopUps L91–139, 162–203; StockMigrationRepository L552–639 | Quantity correction/opening adjustment with approved valuation distinct from landed-cost top-up | Match material, batch, normalized AR, dates by month, UOM, department; warnings are not duplicate prohibition |
| E095 | Item damage/missing create/update/delete | DamagedStocksRepository L16–36, 67–118 | Recognize owned inventory loss once; correction delta or linked reversal, classification correction even when qty unchanged if financially needed | Report ID + transaction version, batch valuation where available, quantity ledger tie, permission |
| E096 | Stock adjustment approved writer for item/material/FG | StockAdjustmentRepository L406–529 | Approved signed variance only, subject to ownership/valuation | Separate item transaction/bin card/InventoryLedger representations of same variance; FG recall/quarantine/stale/allocation controls |
| E097 | Material discrepancy approved then reconcile | StockDiscrepancyService L51–108 | One approved/reconciled variance; report and approval alone not new stock | Reconcile by report ID; stale snapshot, consumed/reserved/assigned floor; one economic effect notwithstanding bin and audit records |
| E098 | Post-issue material repair apply | IssuedMaterialRepairService.Post L20–81; IssuedMaterialRepairService L62–106 | Correct issue/return cost layers only where quantity/cost obligation changes; not second original issue | Audit ID/line/allocation + shelf/reservation/movement/card, idempotency, signed variance not gross reissue |
| E099 | Reservation rebind / unstart reserve release / cancel unissued leftover | ReservationRepairService L57–91; UnstartReservationRepairService.Apply L32–59; UnstartLeftoverRepairService.Apply L34–61 | No GL for unused hold or unissued request only; update commitments, preserve existing posted history | Proof of no issue/consumption, stale token, request ID, audit receipt; exception blocked if actual flow exists |
| E100 | Material counting unit conversion | MaterialRepository.CountingUnit L20–96 | No monetary event from mathematically equivalent units alone; preserve original source quantity/UOM and cost basis | Preview hash, permissions, conversion and value invariance; lot/bin/shelf not rewritten by this path |
| E101 | Unlimited water background reset | WaterStockMaintenanceService L11–61 | Exclude sentinel quantity from automatic asset recognition; actual utilities costing follows independently approved policy | Code and batch identity separate from real purchased water; hourly direct update is not receipt, reversal or consumption |
| E102 | Full return / leftover / transfer receipt | MaterialRepository.FullReturnReceipt L1–108; LeftoverReceipt L1–124; TransferReceipt L1–95 | Physical return or relocation is not supplier/customer refund or new purchase; reconcile WIP/stock only at approved valuation boundary | Receipt/assignment identity and original issue/transfer; don't count movement and receiving again |

See [Q02 exact source and schema evidence](FIN-R02-qualification-02.md). Non-posting paths are intentionally represented; do not implement as journal triggers.

## Financial obligation and operational writer refinements (FIN-R02-Q03)

| ID | Event refinement | Writer evidence | Proposed economic boundary | Control |
|---|---|---|---|---|
| E103 | Manual shipment invoice paid (single/bulk) | ProcurementRepository L2376–2444 | Operational status only; no new settlement inferred | PaidAt and billing status vs Payment rows and bank; bulk direct update has no explicit transaction in the method |
| E104 | Item shipment invoice/clearing bill/charge payment flags | ItemRepository L389–426, L800–835; PaymentRepository.Payables L9–21 | Separate indirect AP obligations; flags not cash; not supported by current payable switch | Match invoice, charge, payee, currency, actual settlement; no duplicate from logistics and service |
| E105 | Commercial transaction invoice code vs earlier Invoice entity | CommercialTransactionService.CustomerOrders L22–138; ReportRepository.CustomerInvoices L57–87; PaymentRepository.ReportData L70–104 | Unify receivable obligations across routes, not duplicate invoice; actual control transfer policy independent | Preserve approved commercial document, frozen currency/line values and earlier source IDs |
| E106 | Item GRN document create/edit/delete | ItemGrnRepository L14–25, L47–68 | Document-only writer in this method; no quantity receipt inferred from GRN alone | Match to actual accepted StockEntry and ledger; avoid duplicate acquisition, linked correction if posted |
| E107 | Separate material batch spreadsheet import | MaterialController L1003–1015; MaterialRepository L3555–3696 | Approved cutover/correction only for imported physical quantities; no new purchase from import alone | Live alternate route despite legacy material upload disabled; origin, duplicates, status/aggregate reconciliation |
| E108 | Batch aggregate maintenance SQL | MaterialRepository L4462–4535; MaterialController L1301–1310 | No new consumption/receipt from recomputation of aggregate; investigate actual historical mismatches | Source events/shelves, before-after diff and controlled correction; exclude unlimited materials |
| E109 | Job consumption log and completion embedded consumption | JobExecutionRepository L151–243 | Consumption attribution evidence; not a second stock decrement or expense automatically | Match actual issue, external item, custody and cost center; reconcile duplicate lines and partial job |
| E110 | Payroll cancel approved but not processed | PayrollRepository.Runs L191–232 | If accrual previously posted, approved linked reversal/correction; no settlement from processed status | Retain prior decision and historical gross-to-net, period lock, bank reconciliation |
| E111 | Customer delivery POD partial or exception | ShippingService.Waybills L41–129 | No repeated COGS merely on POD; revenue/control timing per signed policy; shortage separately assessed | Waybill/batch line dispatched and delivered packs; exception / return / credit dedupe |
| E112 | Item shipment invoice or billing sheet soft delete and edit; shipment invoice update/delete | ItemRepository L353–427, L748–835; ProcurementRepository L2343–2373, L2459–2480 | No destructive rewriting of posted liability; correct via approved linked reversal when already recognized | Freeze financial source amounts and prior versions, cutoff effects; operational controls preserved |

See [Q03 evidence and consolidated disposition](FIN-R02-qualification-03.md). Do not treat separate operational representations as independent obligations.

## Consolidated closure refinements (FIN-R02-Q04)

| ID | Event refinement | Writer evidence | Proposed economic boundary | Control |
|---|---|---|---|---|
| E113 | R&D store issue and immediate consumption | RndStockRequisitions L59–99; RndMaterialService L225–249 | One issue/consumption financial effect, project dimension; no second charge on weighing or test completion | Lot, trial, issue, signed consumption and original cost; R&D capitalization policy open |
| E114 | R&D return, destruction and missing variance reconciliation | RndMaterialService L318–344 | Reverse returned portion at original approved cost; destroyed/missing classification not second inventory decrease | Reconciled lot once, negative consumption event, deviation and eligibility |
| E115 | Supplier bank master create/edit/delete | SupplierRelationshipRepository.Banking L19–75; SupplierController.Banking L11–46 | No GL; controlled beneficiary configuration distinct from actual bank account or settlement | Verified beneficiary change, independent release, immutable version, restricted access |
| E116 | Customer credit limits and exposure calculation | CustomerRepository.Credit L11–80 | Read-only exposure/control; not ECL or GL; reconcile invoice/credit route coverage | Legacy invoice amounts and current approved payments, preferred currency at current FX; separate provision policy |
| E117 | QC sampling/result release/retest completion | MaterialSamplingRepository L15–45; ResponseFinalApproval L63–127; MaterialRetestCompletion | Quality eligibility not acquisition or new revenue; impairment evidence separate | Preserve readiness and QA authorization; identify actual consumed sample material before accounting |
| E118 | Payroll compensation and approved statutory/bank advice exports | PayrollRepository.Compensation; PayrollRepository.Returns; PayrollControlTests L121–164 | Inputs and exported reports not separate cash/GL; approved pay liabilities and settlement separate | Effective dates, own-pay restriction, named preparer possible, restricted access and qualified statutory format |
| E119 | Supplier spend summary | SupplierRelationshipRepository.Spend L10–82 | Read-only payment summary, not statutory expense or complete AP spend | Payment-date filter, three payable types, rate as of payment date, warnings for absent rates |

[Individual 119-event disposition register](FIN-R02-event-disposition.md) and [consolidated exit](FIN-R02-closure.md) give source boundaries and residual gates.

## Required contract for next qualification
For each row: identify action method and exact persisted source/change, alternate writer/repair/migration, before/after status, authoritative timestamp, owner, data completeness, effective valuation and tax rules, reversibility, mapping to canonical accounts, per-line dimensions, posting failure handling and exact expected journal(s). A V flag does not mean this work is finished. Cases with P or S must not be implemented as if observed. Reconcile every event once at document and economic-obligation level, not just event ID.
