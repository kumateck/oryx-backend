# FIN-R05 — Proposed Order-to-Cash acceptance and reconciliation oracles

Date: 2026-12-23. Status: proposed specifications only. **No tests executed; no accounting policy approved.** All test data must be synthetic or sanitized.

## Oracle rules
- Every case records customer/legal entity, source type and ID, legal invoice identity, source revision, currency, original amount, due-date basis, effective/recorded dates, event identity, evidence and correlation.
- Test source completeness, identity, lifecycle and reconciliation before asserting journals. Journal expectations are conditional on approved Finance policy.
- Keep invoice issue, commercial approval, customer PO, dispatch, delivery/control transfer, revenue, AR recognition, receipt, bank settlement and allocation as distinct events.
- Preserve FIN-D001 customer-facing outputs and compare before/after with identical fixtures.
- No binary floating-point arithmetic; allocation must reconcile exactly under an approved currency precision and deterministic remainder policy.

## Initial proposed scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O01 | CommercialTransaction invoice generated after PFI | Invoice code/date/actor and approval are retained; determine legal invoice identity; no silent duplicate legacy Invoice row |
| R05-O02 | CommercialTransaction invoice approved but customer PO not yet reconciled | Approval state does not imply order fulfillment, delivery, settlement or revenue recognition |
| R05-O03 | Customer PO reconciled and transaction approved, but no dispatch | Order approval alone does not imply delivery/control transfer or cash |
| R05-O04 | Legacy ProformaInvoice → Invoice route | Legacy invoice, frozen amount rows, terms/due date and CustomerInvoice payment lineage reconcile once |
| R05-O05 | Both invoice pathways refer to the same sale/packing list | Canonical identity detects alias/duplicate; one legal receivable only |
| R05-O06 | Commercial invoice exists but legacy AR aging and credit-limit query omit it | Completeness exception raised; no false zero exposure or silent acceptance |
| R05-O07 | Partial payment against either invoice population | Correct original currency open balance; payment approval distinct from bank settlement and allocation |
| R05-O08 | One customer has invoices in multiple currencies | Open items remain in document currency; preferred/reporting currency conversion uses approved dated rates and exact reconciliation |
| R05-O09 | Approved sales-return credit note for partially paid batch | Credit quantity/value is bounded by sold less previously credited quantity; link to original invoice/open item and do not exceed eligible remaining exposure |
| R05-O10 | Re-work return of dispatched batch | Re-work credit value remains zero under existing operational rule; physical return/rework trace remains separate from AR credit |
| R05-O11 | Credit note approved, cancelled or rejected | Only eligible approved and non-cancelled credit entitlement affects proposed open-item allocation; preserve original numbered evidence and reversal history |
| R05-O12 | Customer cash refund after an approved credit note | Credit entitlement and actual bank refund are separate; refund requires bank evidence and reconciles once |
| R05-O13 | Commercial transaction recost/revision after PFI/invoice generated | Preserve superseded invoice snapshot; require approved correction/reissue policy; no mutation of posted/open original identity |
| R05-O14 | Dispatch partial across multiple batches and dates | Reconcile delivered quantities to packing list, transfer notes, waybill/POD and remaining order; no duplicate revenue slice |
| R05-O15 | Invoice issued before/after delivery under differing customer terms | Apply contract-specific recognition policy; do not infer transfer of control from invoice timestamp alone |
| R05-O16 | Customer statement versus AR aging versus Tally control total | Reconcile by customer, legal invoice/open-item ID, currency, due date, payment and credit allocations; unexplained difference blocks acceptance |

## Acceptance boundary

Passing these scenarios would establish only the tested source identity and reconciliation behavior. It would not approve IFRS framework, Ghana tax, revenue recognition, credit-note legal treatment, FX policy, chart accounts, period rules, production deployment or Tally cutover. Independent Finance/legal review and inherited FIN-R02/R03 gates remain mandatory.


## Q02 — dispatch, POD and invoice-register scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O17 | Customer-invoice report includes approved CommercialTransaction and eligible non-voided legacy Invoice records | Each population appears once under its documented eligibility rule; invoice report remains distinct from AR aging and customer credit |
| R05-O18 | CommercialTransaction invoice is generated but status is not Approved, or invoice code/date is absent | It is excluded from the current customer-invoice report; no inference that invoice creation alone means accepted customer order |
| R05-O19 | Legacy Invoice proforma line totals agree or disagree with saved InvoiceAmounts | Use line detail only when per-currency totals reconcile; otherwise preserve saved invoice amount as customer-owed total |
| R05-O20 | Goods are loaded before CommercialTransaction approval | Loading/custody may be recorded, but waybill issue and dispatch remain blocked until transaction approval |
| R05-O21 | One CommercialTransaction is fulfilled by several partial LoadingRecords and waybills | Every loading line preserves packing-list/batch identity; cumulative loaded quantity cannot silently exceed allocation; each waybill represents actual loaded packs |
| R05-O22 | Waybill is issued but not dispatched | No stock issue or delivery claim; retain ReadyForDispatch and distinguish document creation from physical departure |
| R05-O23 | Waybill dispatch is retried or a batch quantity is no longer eligible/available | Dispatch occurs once; exact batch quantity is issued once; ineligible or unreconciled stock blocks departure |
| R05-O24 | POD status Delivered with line totals equal loaded quantity | Require one POD line per waybill line and exact full quantity; retain receiver, reference, time and condition evidence |
| R05-O25 | POD status PartiallyDelivered with some but not all packs | Require explanatory notes; store exact delivered quantities; outstanding/damaged/short quantities remain explicit and are not silently recognized as accepted |
| R05-O26 | POD status DeliveryExceptions | Require explanatory notes and per-line quantities; retain exception state even when coarse waybill workflow status advances |
| R05-O27 | Packing list spans multiple waybills, one with partial/exception POD | Packing-list POD-completion marker must not be interpreted as full quantity acceptance; reconcile delivered vs loaded vs remaining quantities per batch |
| R05-O28 | Credit note is prepared against a partially delivered commercial or legacy sale | Sold-batch quantity and original invoice price trace to the correct source; prevent credit beyond eligible delivered/sold quantity; keep AR credit allocation and refund separate |

These are proposed specifications only; they do not assert revenue recognition or statutory journal outcomes.


## Q03 — customer receipt and bank-settlement scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O29 | Partial and full customer receipt against one legacy Invoice | Payment portions reconcile by currency and invoice; pending approval does not reduce balance; final approved amount reconciles exactly |
| R05-O30 | One external bank receipt is split across two or more customer invoices | One canonical bank receipt is linked to several allocations; total allocations cannot exceed cleared receipt amount |
| R05-O31 | Same bank statement line/reference is submitted twice against the same invoice | Duplicate external evidence is rejected idempotently, including retries after timeout |
| R05-O32 | Same bank statement line is submitted against two different invoices | Cross-invoice duplicate is detected; valid split requires explicit shared receipt identity and allocation rows |
| R05-O33 | Payment is approved but not yet bank-settled or statement-matched | Operational approval, cash receipt, bank settlement and AR allocation remain distinct; no false bank-reconciled state |
| R05-O34 | Cheque is recorded, later clears or is returned unpaid | Receipt/AR treatment follows approved clearance and reversal policy; returned cheque restores the correct open balance |
| R05-O35 | Cash receipt is deposited and appears on a bank statement | Cash custody and deposit-to-bank transfer reconcile without creating a second customer receipt |
| R05-O36 | Customer pays before an invoice exists | Record an unapplied advance/customer credit with customer, currency and receipt evidence; apply/refund later without creating a fictitious invoice |
| R05-O37 | Receipt exceeds eligible open invoice balances | Preserve unapplied remainder or approved refund/advance; never silently clamp or discard customer credit |
| R05-O38 | Approved customer receipt is later reversed or charged back | Append linked reversal/chargeback and restore the correct receivable; preserve original receipt and bank evidence |
| R05-O39 | Receipt currency differs from customer preferred/reporting currency | Preserve source amount/currency and apply approved dated FX rules; reconcile rounding and realized differences |
| R05-O40 | Customer receipt register, invoice open items, bank statement and Tally receipt vouchers are reconciled | Reconcile by stable receipt ID, allocation ID, invoice/open-item ID, currency, value date and status; unexplained difference blocks acceptance |

These are proposed specifications only. They do not approve recognition date, bank settlement policy, journal mapping or Tally cutover.


## Q04 — credit-note lifecycle and reconciliation scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O41 | SalesReturn against current CommercialTransaction invoice line with discount | Snapshot the correct original invoice identity/date, currency and discount-adjusted selling price; amount equals returned quantity × effective unit price |
| R05-O42 | SalesReturn against earlier ProformaInvoice/Invoice route | Resolve latest eligible non-voided invoice and original proforma price; preserve original invoice lineage and currency |
| R05-O43 | Rework return | Operational quantity is recorded, credit amount remains zero and no sales-price/AR credit is created by re-work alone |
| R05-O44 | Partial POD: 30 loaded, 28 delivered | Credit eligibility follows exact per-line delivered quantity for POD-complete waybill, not loaded quantity or packing-list DeliveredAt alone |
| R05-O45 | Waybill dispatched but POD not yet recorded | Loaded packs may be operationally eligible under the current rule; financial revenue/credit recognition remains separately gated |
| R05-O46 | Two SalesReturn notes are created while the first awaits approval | Pending quantity is reserved; combined pending/approved sales returns cannot exceed eligible sold packs |
| R05-O47 | Credit note is rejected with reason | No official number is assigned; rejected quantity is released for another note; no AR credit is posted |
| R05-O48 | Multi-stage credit-note approval completes | Assign one annual serial/number only on final approval; preserve approver signature and original line snapshots |
| R05-O49 | Approved credit note is later cancelled | Preserve its number and cancellation evidence; restore operational return eligibility; require linked financial/tax reversal if an accounting effect had been recognized |
| R05-O50 | Same batch has multiple notes across pending, approved, rejected and cancelled states | Only pending/approved SalesReturn quantities reserve the operational creditable quantity; rejected/cancelled quantities are released exactly once |
| R05-O51 | SalesReturn lines span invoices with different currencies | Refuse mixed currencies on one note; split notes by currency without losing batch/invoice lineage |
| R05-O52 | Original invoice is voided or no original price is available | Block SalesReturn valuation; allow zero-value Rework only where operationally valid; do not invent a price |

These are proposed specifications only. They do not approve tax treatment, AR posting, customer refund or revenue recognition.


## Q05 — customer terms, due-date and credit-control scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O53 | Legacy Invoice uses customer default TermsOfPayment with DueDays | Snapshot selected terms and due date using the approved date basis; later customer-term edits do not rewrite issued invoice |
| R05-O54 | CreateInvoice supplies an explicit TermsOfPaymentId different from customer default | Explicit override is retained with actor/reason/authority under approved policy; due date derives from selected terms |
| R05-O55 | Customer has no terms or selected terms have null DueDays | Preserve null DueDate and report DueDateUnknown; do not assume due on receipt |
| R05-O56 | Customer default terms change after legacy invoice creation | Existing Invoice.DueDate and TermsOfPaymentId remain unchanged; new invoices use the new effective terms |
| R05-O57 | Legacy migration sees ambiguous terms name or inconsistent linked terms | Leave DueDays/DueDate unknown and raise data-quality exception; no guessed payment period |
| R05-O58 | Current CommercialTransaction invoice is generated for a customer with default terms | Expose missing terms/due-date snapshot as a qualification gap; no fabricated DueDate or silent legacy Invoice duplicate |
| R05-O59 | Additional order value exceeds current calculated credit limit | Behavior follows an explicitly approved gate/override policy; do not introduce an undocumented block into existing order workflow |
| R05-O60 | Customer has open invoices from both commercial and legacy invoice populations | Unified credit exposure includes each eligible legal open item once, with credit/receipt allocations reconciled |
| R05-O61 | Customer has approved credit note and outstanding legacy invoice | Exposure follows approved AR credit allocation; operational credit-note status alone must not silently change AR |
| R05-O62 | Customer credit exposure includes foreign-currency invoices | Convert using approved FX date/source and preserve original-currency balances; missing rate blocks or warns per approved policy |
| R05-O63 | Customer terms override or credit-limit exception is granted | Retain approver, reason, evidence, effective interval and immutable decision history |
| R05-O64 | Customer credit exposure is reconstructed for a historical date | Use an approved historical event/snapshot model, not today's invoice/payment/terms/FX state |

These are proposed specifications only. They do not authorize a credit block, customer terms override, revenue recognition date or journal policy.


## Q06 — invoice supersession, cancellation and void scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O65 | Current CommercialTransaction with generated PFI/invoice is cancelled before customer PO reconciliation | Require reason/version and goods unloaded; preserve original codes/history, release packing lists and exclude cancelled row from active customer invoice report |
| R05-O66 | Current CommercialTransaction cancellation attempted after customer PO reconciliation or while goods remain loaded | Refuse cancellation; require unload before cancellation and prohibit post-PO cancellation through this path |
| R05-O67 | Packing list changes after current PFI/invoice generation | Set RecostRequired; block send/PO progression; require all lists re-approved and damaged loading packs replaced before recost |
| R05-O68 | Current commercial recost supersedes issued PFI/invoice | Snapshot old document numbers, timestamps, lines, prices, currency and send/approval history; clear active fields and preserve revision number |
| R05-O69 | New PFI/invoice is generated after recost | Generate R-number suffix, require new approval and customer sending; never reuse superseded document number or approval |
| R05-O70 | Rejected current commercial documents are corrected | Require rejection reason, recost or cancellation; preserve rejected snapshot and ensure PO reconciliation is repeated when rejection followed a matched PO |
| R05-O71 | Legacy Invoice is voided before dispatch and without a non-rejected payment | Require finance evidence; void invoice and waybills, clear proforma issued-invoice link, preserve history and allow controlled reissue |
| R05-O72 | Legacy Invoice void is attempted after dispatch | Block void and require financial credit/reversal workflow |
| R05-O73 | Legacy Invoice void is attempted after pending/approved non-rejected CustomerInvoice payment | Block void; do not treat pending or approved payment as if no receipt existed |
| R05-O74 | Legacy invoice void then replacement invoice is issued | Preserve both invoice records, only replacement is active; no duplicate AR open item or lost payment evidence |
| R05-O75 | Approved credit note or refund follows a dispatched/paid legacy invoice | Link credit/reversal to original open item and batch; reconcile tax, refund and bank evidence; do not erase invoice |
| R05-O76 | Customer invoice report and Tally register after recost, cancellation, void and reissue | Show current eligible invoice once and retain superseded/voided history with links; reconcile original/replacement/credit amounts and customer balance |

These are proposed specifications only; they do not approve legal void, tax correction, AR reversal or closed-period treatment.


## Q07 — customer statement and AR reconciliation scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O77 | One customer has current CommercialTransaction invoices and legacy Invoice records in the same period | Invoice register and canonical open-item view include each legal invoice exactly once; AR totals reconcile across both lineages |
| R05-O78 | One legacy invoice is split across departments/currencies in the invoice register | Department/currency detail sums exactly to frozen invoice amounts; statement preserves invoice identity and currency without conversion loss |
| R05-O79 | One invoice has partial approved receipt, pending receipt and rejected receipt | Only policy-eligible receipt events reduce open balance; each receipt links to the exact invoice and status/effective date |
| R05-O80 | Approved sales-return credit note relates to an original invoice and batch | Statement shows credit entitlement separately from AR allocation; balance changes only after approved allocation/financial effect |
| R05-O81 | Customer pays more than all eligible open invoices | Excess amount remains a visible unapplied customer credit/advance or approved refund; it is not silently discarded by a zero balance clamp |
| R05-O82 | AR aging is requested before a later invoice and before a later payment | Neither later event changes the earlier balance; source inclusion and FX use the explicitly approved cutoff basis |
| R05-O83 | Payment is entered before cutoff but approved after cutoff, or approved before cutoff but bank-settled after cutoff | Historical view applies separately approved receipt, approval and settlement event-date semantics; no implicit use of current Approved flag |
| R05-O84 | Invoice is voided, superseded or credit-adjusted after the requested cutoff | Earlier statement preserves the then-valid open item; later view shows linked correction without erasing history |
| R05-O85 | Legacy Invoice.Code differs from ProformaInvoice.Code | Customer-facing statement and AR detail show the legal invoice number and proforma reference in distinct fields |
| R05-O86 | Customer invoice register, payment register, AR aging and credit status are reconciled | Each report is derived from one consistent source population or documented bridge; totals reconcile by customer/currency with explained differences |
| R05-O87 | Customer has balances in multiple currencies and a preferred reporting currency | Preserve original-currency opening/activity/closing balances; translate only using approved dated FX basis with rate/source disclosed |
| R05-O88 | Customer statement is compared to AR control and Tally customer ledger | Opening + debits − credits/allocations ± adjustments = closing; subledger-to-control and Tally differences are itemized, owned and signed off |

These are proposed specifications only. They do not approve recognition dates, statement legal form, FX policy, credit allocation or Tally cutover.


## Q08 — CRM quotation, CPO and commercial price-lineage scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O89 | Draft CRM quotation contains products from Beta, Tablet and Syrup departments | Preserve requested packs/shipper/loose quantities and delivery dates; do not invent a selling price where the CRM route is quantity-only |
| R05-O90 | Submit a CRM quotation with products in multiple departments | Create exactly one customer ProductionOrder and one active CPO per represented department; every CPO demand links to the correct order line |
| R05-O91 | Duplicate or concurrent submission of the same CRM quotation | Do not create duplicate customer orders or duplicate CPO demands; preserve source quotation identity and idempotent result |
| R05-O92 | Edit a submitted CRM quotation before packing is complete | Update the existing order and CPO demands consistently; preserve department grouping and fulfilment links |
| R05-O93 | Reduce a submitted quotation line below packs already on packing lists | Reject without mutation; retain existing quantity, CPO demand and packing-list references |
| R05-O94 | All products of a submitted quotation are fully packed | Refuse further quotation/order edits; retain final submitted demand and CPO history |
| R05-O95 | Hold and release a CRM quotation | Require a note for each transition; held quote blocks edits/copy/delete/submit; retain actor/time/note history |
| R05-O96 | Customer agreement or Price List Master changes after CRM submit but before commercial consolidation | Apply only the approved price-lock policy; store selected source, revision/agreement, pricing date, currency and PFI amount |
| R05-O97 | Same customer order is accessed through CRM and earlier CustomerController quotation route | Enforce canonical route decision; no conflicting status, duplicate order, price overwrite or bypass of required revision/approval |
| R05-O98 | Commercial transaction PFI/invoice is generated and sent | Invoice is generated from PFI price snapshot; PFI and packing lists are sent to customer, invoice remains internal as specified |
| R05-O99 | Customer PO differs from PFI on packs, unit price, currency, line count or attachment | Refuse reconciliation; do not mark commercial transaction Approved or permit approved-order path |
| R05-O100 | Customer PO exactly matches PFI after document approval | Require PO number/date/attachment and one-to-one line match; transition to Approved with actor/time evidence and preserve PFI/PO link |

These are proposed specifications only. They do not approve customer acceptance, pre-PO production exposure, price-lock date or revenue recognition.


## Q09 — customer agreement and Price List Master governance scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O101 | Exactly one active agreement exists for customer/product/packing at pricing date | Agreement price and currency win over the consolidated master; agreement ID and effective date are retained |
| R05-O102 | No active agreement exists at pricing date | Resolve the exact packing style from the approved/effective Price List Master; missing style remains unpriced and cannot borrow |
| R05-O103 | Two overlapping agreements are created concurrently for the same customer/product/packing | One write is rejected by a database-safe overlap invariant; no ambiguous active state is committed |
| R05-O104 | Agreement request pairs a product with another product's packing style | Refuse create/update; no invalid agreement row is persisted |
| R05-O105 | Agreement price/effective dates are amended after a historical quotation or commercial transaction | Create a new immutable revision; prior as-of lookup and original source identity remain reproducible |
| R05-O106 | Agreement is retired after it priced a historical transaction | Preserve the retired agreement/revision for historical reconstruction; new pricing follows the approved expiry/fallback rule |
| R05-O107 | Agreement EffectiveFrom/EffectiveTo boundaries are queried | Apply the approved inclusive/exclusive boundary consistently in CRUD validation, resolver and reports |
| R05-O108 | Price List Master is approved after its EffectiveFrom date | It becomes usable no earlier than ApprovedAt; no retroactive price change before approval |
| R05-O109 | An approved master revision receives a correction | Original revision remains immutable; correction is a separate approved snapshot and historical selection uses approval/effective cutoff |
| R05-O110 | First consolidated master is prepared from Beta and Non-Beta history | Seed each exact product/packing style once, retain prior division history and keep missing styles unpriced |
| R05-O111 | Commercial transaction is created from priced packing lists | Store price, currency, discount, source type, agreement ID or master revision ID and pricing date; PFI and invoice use the same snapshot |
| R05-O112 | Customer agreement changes between quotation, order and packing-list consolidation | Apply the approved price-lock contract; explain any difference with source agreement/master revision and effective date |

These are proposed specifications only. They do not approve agreement governance, pricing exceptions, customer contract interpretation or accounting policy.


## Q10 — manual price, discount and production-order edit scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O113 | Create a priced quotation with an explicit manual UnitPrice and DiscountPercent | Store the entered net/gross basis, currency, override reason/source and approval evidence; do not mislabel it as a list revision |
| R05-O114 | Create a quotation with omitted UnitPrice and an active agreement/master price | Resolve the correct source, currency and revision; apply discount once and preserve source identity |
| R05-O115 | Submit discount values below zero, above 100 or above an approved role threshold | Reject or route for required independent approval; never silently clamp or accept |
| R05-O116 | Convert an approved quotation to a ProductionOrder | Carry unit price, discount, currency and source lineage exactly; order value reconciles to quotation |
| R05-O117 | Amend a converted quotation with a price/discount change | Require reason, new immutable revision and approval; apply only after approval and preserve supersession history |
| R05-O118 | Generic ProductionOrder PUT targets an order with SourceCustomerQuotationId | Refuse or route through controlled quotation amendment; do not bypass reason, approval, packed floor or stock checks |
| R05-O119 | Generic ProductionOrder PUT targets a partially packed order | Preserve all fulfilled quantities, packing-list links and CPO demands; reject any reduction below already packed/departed quantity |
| R05-O120 | Generic ProductionOrder PUT targets an order already in a CommercialTransaction or with customer PO reconciled | Refuse direct mutation or create an approved linked correction/revision; preserve existing commercial snapshot |
| R05-O121 | Customer agreement/master price changes after quotation but before commercial consolidation | Apply the approved price-lock rule; any repricing is explicit, authorized and traceable to the correct source revision |
| R05-O122 | Legacy ProformaInvoice path and CommercialTransaction path price the same authorized order/packing facts | Both produce the same approved net unit price, discount, currency and amount, or a documented route-specific contract blocks interchange |
| R05-O123 | CommercialTransaction is recosted after a packing-list revision | Preserve prior price/discount snapshot and calculate new approved snapshot once; no discount reset or double application |
| R05-O124 | Invoice is generated from approved PFI after discount/override | Invoice amount, currency, price source and discount reconcile exactly to the approved PFI and original customer authorization |

These are proposed specifications only. They do not approve discount thresholds, manual override authority, price-lock date or accounting policy.


## Q11 — customer advance, unapplied receipt and refund scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O125 | Customer pays a deposit before a commercial/legacy invoice exists | Record one customer advance with receipt evidence and approved liability treatment; do not require a fictitious invoice |
| R05-O126 | Customer advance is later applied to one invoice | Create an explicit allocation; reduce the invoice balance once and retain the original receipt identity |
| R05-O127 | One customer receipt is split across several invoices with a remainder | Preserve one receipt parent, multiple allocations and visible unapplied remainder; total allocation cannot exceed receipt |
| R05-O128 | Customer pays more than the invoice balance | Preserve excess as unapplied credit/advance or process an approved refund; never silently discard it at zero outstanding |
| R05-O129 | Approved sales-return credit note is applied to original invoice or future customer balance | Preserve credit-note identity and separate approved AR allocation; no cash refund is implied |
| R05-O130 | Approved credit note is refunded in cash/bank transfer | Create linked refund record with approval, beneficiary, original credit note/invoice and bank evidence; retain credit note history |
| R05-O131 | Previously approved customer receipt is returned by bank or cheque | Record linked reversal/returned-cheque event; restore receivable or customer advance correctly without deleting original receipt |
| R05-O132 | Bank chargeback arrives after receipt was allocated to multiple invoices | Reverse only the affected receipt allocation amounts; restore open items and retain unapplied/remaining receipt balance |
| R05-O133 | Refund is retried after timeout or duplicate bank instruction | Idempotency prevents duplicate cash outflow; same refund identity returns the prior disposition |
| R05-O134 | Refund beneficiary/account differs from original remitter or customer master | Require independently verified authorization and retain reason/evidence; block unauthorized diversion |
| R05-O135 | Advance, unapplied receipt, credit note and refund appear on customer statement | Show each as a distinct dated event with opening, applied, unapplied, refunded and closing balances by currency |
| R05-O136 | Customer receipt/refund/credit activity is reconciled to bank and Tally | Reconcile receipt, allocation, reversal, refund, AR and cash/bank vouchers by stable IDs; unexplained differences block acceptance |

These are proposed specifications only. They do not approve advance recognition, refund authority, tax treatment or journal policy.


## Q12 — Tally handoff and ledger-authority scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O137 | Approved customer invoice is represented in ORYX and Tally | One legal invoice maps to one approved voucher/open item; amount, currency, customer, date and source identity reconcile |
| R05-O138 | Customer receipt is approved/settled and recorded in both operational source and Tally | One cash effect and one allocation per receipt; approval, bank settlement and invoice application remain distinct |
| R05-O139 | Sales-return credit note, AR credit and cash refund are processed | Separate linked credit entitlement, AR allocation and refund voucher; no duplicate cash or erased original invoice |
| R05-O140 | Quotation, production order, PFI or dispatch event has no approved recognition policy | No GL journal is posted merely because an operational status changed; unresolved event remains visible |
| R05-O141 | Legacy and current invoice aliases or alternate writers refer to the same economic sale | Canonical recognition slot prevents duplicate posting; all legal/operational source references remain drillable |
| R05-O142 | AR report is requested for a historical accounting cutoff | Invoice, receipt, credit, reversal and FX events use approved effective/recorded cutoffs; later events do not rewrite the earlier balance |
| R05-O143 | ORYX shadow events are compared with Tally vouchers | Every in-scope source event is matched, explicitly non-posting or listed as a blocker; no silent unmatched items |
| R05-O144 | Source event has missing account, currency rate, tax rule or legal entity mapping | Block posting with an owned exception; no invented account, default rate or balancing plug |
| R05-O145 | Tally opening balances are imported by customer/supplier/open item | Trial balance and subledgers reconcile exactly to signed exports; no duplicated aggregate opening balance |
| R05-O146 | Customer AR subledger and Tally control account are compared by currency/entity/cutoff | Detail sums to control account; every difference is itemized, owned and approved or blocks acceptance |
| R05-O147 | Finance ledger/reporting capability is introduced beside FIN-D001 management outputs | Existing FG packing-list, commercial costing and management outputs remain unchanged; statutory valuation bridge is separately reconciled |
| R05-O148 | Tally authority switch is proposed | X01–X06/A01–A04, FIN-R02 G20 and independent Finance acceptance are signed; no dual posting; rollback and evidence retention are tested |

These are proposed specifications only. They do not approve journal rules, Tally export, opening balances, ledger platform or cutover.
