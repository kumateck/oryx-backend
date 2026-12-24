# FIN-R04 — Comprehensive Purchase-to-Pay research

Date: 2026-12-23. Status: **bounded research tranche; proposed controls and accounting treatments only; not accepted accounting policy or implementation authorization.**

## 1. Baseline, authority and scope

Target: ORYX backend branch `desmond-latest`. Research branch originates from verified target head `f89cd11a185bf0e46d45cec73ad734a75466ef38` (merged FIN-R03 PR #2206). FIN-R03's five deliverables and README were retrieved from that target. FIN-R02 closure and individual event dispositions remain controlling inputs. FIN-D001 is binding and unchanged.

FIN-R04 covers the buyer-side purchase-to-pay lifecycle from approved demand through supplier settlement and AP reconciliation: requisition, source/AVL eligibility, RFQ/quotation/award, purchase order and amendments, supplier acknowledgement, shipment/import charges, receiving and acceptance, supplier invoice/credit, liability, advance, payment, bank evidence, allocation and close. Local, foreign, goods, services and approved direct procurement are considered separately. It does not decide Ghana tax rates, statutory filing, functional currency, chart of accounts, legal title, Incoterms interpretation, or payment initiation authority.

**Authority distinctions:** ORYX operational documents remain the source of operational facts; Tally remains the financial system of record until signed migration/cutover. Research proposals are not accounting approval. No application code, schema, migration, live data, deployment or test execution is included.

## 2. Non-negotiable preservation

1. Preserve FIN-D001: existing finished-goods packing list, commercial costing, customer pricing and outputs, PFI/invoice/credit, stock allocation, partial receipt, batch substitution, dispatch and approved layouts must not be redesigned to deliver P2P.
2. Do not reinterpret protected materials-only management schedules as statutory inventory valuation. Statutory valuation is a separate, explicitly reconciled layer.
3. Preserve original procurement, supplier, invoice, charge, receipt, batch, currency, UOM, approval and revision evidence. No destructive correction, silent overwrite or retroactive master-data substitution.
4. A requisition, RFQ, award, PO, proforma, email, shipment document, GRN, accepted stock, supplier invoice, approved payment, bank transfer and bank statement are distinct facts. No one status implies another.
5. No purchase or payment may bypass effective supplier/manufacturer/material qualification, applicable approvals or financial authority. No emergency bypass is assumed.
6. No GL posting is inferred from document existence or status alone. Every candidate event must resolve through FIN-R03 event identity, recognition slot, rule version, period and independently approved policy; it may resolve to no-post or blocked.
7. Preserve source UOM and commercial basis; normalize once under the approved material/supplier purchase-unit policy. Never infer a conversion, FX rate, tax treatment or zero value.

## 3. Evidence method and source limitations

This tranche reuses FIN-R02 and FIN-R03 rather than repeating generic inventory. Selected current source files were retrieved from `desmond-latest`: `APP/Repository/ProcurementRepository.cs`, `APP/Repository/InventoryProcurementRepository.Receiving.cs`, `APP/Repository/PaymentRepository.cs`, `APP/Repository/PaymentRepository.Payables.cs`, `DOMAIN/Entities/Payments/Payment.cs`, `DOMAIN/Entities/PurchaseOrders/PurchaseOrder.cs`, `DOMAIN/Entities/PurchaseOrders/PurchaseOrderInvoice.cs`, `DOMAIN/Entities/PurchaseOrders/RevisedPurchaseOrder.cs`, supplier and purchase-unit contracts, and existing procurement tests/docs. These are targeted inspections, not an exhaustive audit of every writer, SQL path, desktop caller, migration, permission, approval configuration or live record. File hashes and baseline are indexed in `FIN-R04-evidence.md`.

The current source model demonstrates existing operational behavior, not necessarily a defect or deployed production outcome. Method-level observations must be verified against all callers, schema constraints, tests, actual tenant configuration and sanitized records before any implementation decision.

## 4. Lifecycle and proposed control model

### 4.1 Demand and requisition

- Preserve originating department, requester, material/service identity, specification/grade, required quantity and source UOM, required-by date, destination/site, cost centre/project where applicable, reason, budget reference, attachments and revision.
- A requisition is demand and approval evidence, not a supplier commitment, stock receipt, AP liability or GL posting.
- Consolidation across requisitions is allowed only when legal entity, specification, manufacturer/source eligibility, pack/UOM, destination, need date, currency and commercial terms remain compatible and each originating demand allocation is preserved.
- Changes after award/PO creation must calculate residual demand and commitments; never reopen or consume unrelated quotation rows.
- Distinguish cancelled demand from fulfilled, reserved, ordered, received, rejected, returned and outstanding quantities.

### 4.2 Supplier, manufacturer and sourcing eligibility

- Resolve supplier legal identity separately from manufacturer, manufacturer site, supplier site, payment beneficiary and delivery destination.
- Enforce the exact effective material/specification/grade + manufacturer/site + supplier/site + pack/UOM + destination/activity approval required by the applicable AVL and quality agreement.
- Qualification evidence may be collected before eligibility; it does not grant sourcing or purchasing authority.
- No material-specific RFQ, award or PO may proceed when mandatory source qualification is absent, expired, suspended or mismatched. No silent substitution.
- Supplier commercial terms, tax registrations, bank beneficiary and quality/regulatory qualification are separate versioned facts with distinct reviewers and effective dates.
- Bank detail changes require independently verified beneficiary evidence and controlled approval; a user who edits supplier details must not thereby authorize payment to the new beneficiary.

### 4.3 RFQ, quotation and award

- Retain RFQ scope, recipients, issue/response timestamps, supplier response, quote revision, expiry, currency, price UOM/denominator, pack, manufacturer/site, lead time, freight/insurance, tax/duty, payment/delivery terms, Incoterm/place where applicable, capacity and attachments.
- Compare normalized commercial price without discarding the original quote basis or non-price qualification. Landed-cost estimates are estimates until actual evidence and approved policy resolve them.
- Award must identify exact winning supplier, manufacturer/site, quote revision, material/spec, quantity, source unit and normalized capacity, price basis, delivery schedule, destination and approving authority.
- Losing offers remain historical alternatives; they cannot be reopened or converted into a new award automatically.
- A direct or replenishment order requires an explicitly approved procurement route and equivalent source/demand/authority evidence. It is not a means to avoid RFQ, AVL or approval controls.

### 4.4 Purchase order and supplier response

- PO is the authorized buyer order, not the requisition, award, proforma, receipt, invoice or payment.
- Preserve stable PO and line identities, immutable submitted/approved/issued revision snapshots, exact award and demand allocation, schedule, legal parties, currency, price basis, taxes/charges, payment terms and document digest.
- Each change request is a full candidate snapshot with a semantic before/after diff, base revision, reason, actor, source evidence and impact assessment. Validate all operations together before committing. Never partially mutate live lines and then record revision history.
- Assess impact on award capacity, remaining demand, receipts, quality status, invoices, advances, payment, budget commitment, permits, Incoterms, claims and supplier acknowledgement. Previously effective terms remain authoritative until a valid approved amendment becomes effective.
- Separate internal approval, document issue/delivery evidence, supplier acknowledgement and contractual effectiveness. Email sent does not prove delivery or acceptance. Supplier proposed changes are not approved changes.
- A legal supplier/buyer identity change is not a simple PO reassignment; require a controlled replacement/novation analysis and specialist decision.
- Cancellation is prospective for residual quantities/obligations only. Preserve already received, accepted, invoiced, paid, in-transit and claimed portions.

### 4.5 Shipment, import and ancillary charges

- Preserve PI, commercial invoice, packing list, bill of lading/air waybill, insurance, freight, customs/ICUMS, permits, clearing/billing sheets, waybill, arrival and delivery evidence with exact shipment and PO schedule links.
- Record Incoterm version, named place, contract, title/control/risk transfer evidence and date separately. Shipment, customs clearance, arrival, receipt and acceptance are not interchangeable recognition dates.
- Distinguish supplier invoice, carrier/insurer/clearing-agent invoice, statutory duty/tax, disbursement, recoverable tax, refundable deposit and bank settlement. Each payee and obligation is independent.
- Estimate landed cost for procurement decisions; actual eligible cost allocation must reference source charge, currency/rate, allocation basis, recipient lots/lines, rounding remainder and approval.
- A billing sheet or charge payment must not be capitalized twice when the same amount appears on supplier invoice, shipment invoice or later settlement. A no-charge shortage make-up must not create a second supplier liability.
- Preserve FIN-D001 operational USD cost calculations and reports. Statutory recognition, FX and valuation require their own approved rule and bridge.

### 4.6 Receipt, inspection and acceptance

- Distinguish delivery/physical custody, receipt recording, quarantine, sampling, QA/QC disposition, acceptance, stock posting and ownership/title. Only eligible shelf stock is available for issue under the existing stock rules.
- Receipt must bind exact PO line/schedule, supplier/manufacturer/site, material/spec/grade, lot/batch, expiry/retest, received quantity and UOM, pack conversion, location, condition, evidence and receiver.
- Support partial receipts, over/under delivery tolerance, damaged/short/extra goods, rejected goods, quarantine, return to supplier and no-charge replacement with distinct quantity and financial effects.
- No AP liability should be inferred solely from a stock row, nor inventory value solely from a supplier invoice. Contract and accounting policy determine recognition; QA acceptance and physical receipt are source facts.
- Service receipts require milestone/work evidence and authorized service acceptance, not inventory stock.
- Current targeted receiving code has an automatic receipt path when no receipt approval workflow is configured; the receipt/stock/transaction log are saved together in that path. This is a verified code behavior at the inspected revision, not evidence that all tenants use it. FIN-R04 requires an explicit policy decision whether automatic operational receipt is acceptable and how finance evidence/approval is kept distinct.

### 4.7 Supplier invoice, credit and matching

- Register original supplier document number, supplier/legal entity, issue/due/tax dates, currency, amounts, tax/charge lines, PO/line/schedule, shipment, receipt/acceptance and attachment digest. Preserve original and corrected document versions.
- Duplicate detection must use supplier legal identity, document type/number/date/currency/amount and source aliases; amount-only or filename-only matching is insufficient. Conflicts require investigation, not silent suppression.
- Three-way match (PO, receipt/acceptance, invoice) is a baseline candidate for goods; services require PO/milestone acceptance/invoice. Additional quality/specification, batch, tax and import evidence may make the control four-way or risk-specific. This is a proposed control pattern, not a blanket legal requirement.
- Match quantity, price basis/UOM, currency, tax, freight/charges, discounts, tolerances and cumulative prior invoices/credits/receipts. Recheck at approval and posting under concurrency. Partial invoices and partial receipts are independently allocated; no invoice count or document count can prove full quantity coverage.
- Block or route exception for missing receipt where receipt is mandatory, price/quantity/tax mismatch, invalid supplier/source, duplicate, expired quote, wrong currency, missing FX/tax evidence, closed period, missing PO, unmatched advance or unauthorized beneficiary.
- Credit notes, debit notes, supplier refunds, rejected-goods credits and price adjustments reference original liability/receipt/lot and reverse only the supported portion. Do not delete or rewrite original invoice/journal.

### 4.8 Accounts payable and accruals

- Distinguish approved invoice, recognized AP liability, due item, payment proposal, payment approval, payment instruction, bank debit, supplier allocation and reconciliation.
- Goods received but not invoiced may create GRNI/accrual only under an approved recognition policy and exact receipt/title slice. Invoice before receipt may be an advance, deposit or exception, not automatically inventory/AP.
- Supplier advances are separate open items by supplier, currency, contract/PO and payment purpose; apply against exact invoices/obligations through immutable allocations. No advance may be silently expensed or counted as a second liability.
- Reconcile AP subledger to control account by legal entity, book, currency and period. Retain unapplied credits, debit balances, disputed items, withholding, deductions and supplier statements with accountable resolution.
- Do not net unrelated suppliers, customers, companies or currencies without approved legal right and accounting policy.

### 4.9 Payment and settlement

- Existing `Payment` is polymorphic across BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice. It stores amount/currency/date/method/reference/payable identity, recorder, status and approval rows. This is a payment record against an operational payable, not by itself bank proof or GL settlement.
- The inspected `RecordPayment` path starts or participates in a Serializable transaction, validates positive amount, reference, currency, payable balance and overpayment. It skips the generic duplicate-reference query for BillingSheet because the dedicated charge-payment route associates payments to individual charges and supports a shared bank reference across several charges; dedicated tests explicitly cover this case. The missing generic check is therefore not classified as a defect without examining all BillingSheet callers and uniqueness constraints. Payment auto-approval when the workflow is absent/empty is an intentional repository-wide convention documented in `docs/approvals.md` and asserted by `PaymentApprovalTests.RecordPayment_AutoApproves_WhenNoWorkflowConfigured`; finance must decide whether this convention is appropriate for actual supplier disbursements and configure an effective approval workflow or compensating treasury control. It is not described as an unintentional code defect.
- Payable totals are resolved from source charge/amount rows for each payable type. The selected method does not establish complete supplier open-item allocation, bank-statement matching, beneficiary verification, payment batch controls or all alternate writers.
- Payment approval is not payment execution; recorded payment is not proof of bank debit; bank debit is not proof of supplier allocation or final reconciliation. Require external bank evidence ID, account/currency, value date, beneficiary, amount, reference, statement line and match status for settlement.
- Maker/checker, payment batch totals, dual authorization, beneficiary change cooling/verification, duplicate instruction detection, rejected/returned transfers, partial settlement, fees, FX and reconciliation must be separately qualified. Do not initiate bank payments in this research phase.

### 4.10 Period-end and supplier reconciliation

- Reconcile PO commitments, receipts, accepted/rejected quantities, GRNI, supplier invoices/credits, AP open items, advances, payments, bank evidence, allocations, FX differences and landed cost by entity/book/currency and cutoff.
- Identify unmatched receipts/invoices, invoice-without-receipt, received-not-invoiced, payment-without-invoice, advance not applied, duplicate source aliases, supplier statement differences and stale commitments.
- Use a source capture watermark and anti-join over all writers; late events are not hidden by a completed close.
- Closed periods require controlled reopen or approved current-period adjustment; no silent backdating. Unresolved material differences block signoff.
- Tally remains authoritative until the separate FIN-R12 migration/cutover gate is signed.

## 5. Proposed accounting treatment matrix (not approved)

| Economic event | Candidate treatment to qualify | Key guard |
|---|---|---|
| Approved requisition / RFQ / award | No GL; optional budget encumbrance only if approved | No liability from intent |
| PO approved/issued | Commitment memorandum/control only if policy requires; not AP or inventory | No double-count against award/encumbrance |
| Supplier advance paid | Dr supplier advances / Cr cash or bank on actual settlement | Actual bank evidence and open-item identity |
| Eligible goods receipt/title transfer, invoice absent | Dr inventory or GRNI clearing / Cr GRNI or accrued liability per policy | Legal title and recognition rule; not merely GRN |
| Supplier invoice matched to receipt | Clear GRNI and recognize AP; separate recoverable tax/expense/asset components | Exact matched slice; no duplicate receipt accrual |
| Supplier invoice before receipt | AP/advance/deposit/expense classification only under contract and policy | No automatic inventory |
| Service accepted and invoiced | Dr appropriate expense/asset/prepayment / Cr AP | Approved service acceptance |
| Freight/insurance/clearing charge | Allocate to eligible landed-cost layer, expense or recoverable tax as policy dictates | One source charge, one economic allocation |
| Supplier credit / return | Reduce liability and/or inventory/expense/claim to extent supported | Reference original obligation and returned lot |
| Payment approved but not executed | No cash journal | Approval alone is not settlement |
| Bank debit confirmed | Dr AP/advance/fees/FX as applicable / Cr bank | Exact bank statement line; allocation distinct |
| FX difference | Recognize only under approved rate and monetary-item policy | Frozen original rate and settlement/period-end rate |
| GRNI/AP reconciliation | Reclassification/adjustment only with evidence and approval | No plug journal |

The table is a research hypothesis. No account names, tax recoverability, inventory title date, expense classification, functional currency, rate source or journal rule is approved by it.

## 6. Initial event crosswalk

FIN-R03 E001–E017 route to R04. Maintain those stable IDs and their original R02 source evidence. This tranche refines the control questions, not the event catalogue identity:

- E001 requisition / sourcing demand — non-posting.
- E002 approved PO / commitment — normally non-posting to statutory GL unless a separately approved encumbrance subsystem is selected.
- E003 supplier proforma — evidence only; not final AP.
- E004 advance — settlement/open-item route; actual bank evidence required.
- E005 supplier invoice — AP candidate only after legal and matching qualification.
- E006 shipment/transport — custody/title evidence, not itself AP.
- E007 ancillary charges — liability/landed-cost/expense candidate by payee and source invoice.
- E008 charge settlement — settlement evidence, not a second charge.
- E009 clearing/arrival — source/title/charge evidence; distinct from receipt and payment.
- E010 distribution/waybill — no duplicate acquisition.
- E011 goods receipt — quantity/custody/value evidence; GRNI only if approved recognition rule.
- E012 QA release/stock availability — no new acquisition.
- E013 rejection/return — claim/credit/impairment candidate with original lot and supplier linkage.
- E014 discrepancy/shortage — claim or accrual only when obligation and evidence qualify.
- E015 no-charge make-up — fulfillment of prior claim, no second AP.
- E016 supplier credit/refund — unresolved writer/source evidence; exact reversal and cash refund distinct.
- E017 PO correction/cancellation — prospective commitment change; not reversal of posted AP without explicit financial adjustment.

## 7. Residuals and dependencies carried

- FIN-R02 remains bounded/partially qualified, not exhaustive closure. Preserve X01–X06.
- FIN-R03 remains proposed, not formally accepted; its 119-event routing, 30 conditional oracles and 12 proposed decisions are not executed tests or accounting approvals.
- Exact alternate writers, raw SQL/import/repair routes, desktop contract and permission coverage remain open.
- Supplier invoice/credit/refund writers and payment/bank settlement evidence require end-to-end tracing.
- Receipt automatic-approval behavior, split save boundaries, receipt/invoice matching and all tenant workflow configurations require qualification.
- Legal entity, chart, accounting framework, functional currency, fiscal calendar, accrual/title policy, FX, tax and payment authority require accountant/controller and relevant specialist decisions.
- Tally data completeness, AP opening items, advances, supplier balances and signed cutover remain FIN-R12 gates.
- FIN-D001 protected regression oracles are proposed only; baseline capture and independent acceptance remain open.

## 8. Exit criteria and next work

FIN-R04 may be considered research-complete only when:
1. Every R04-owned FIN-R03 event and applicable R02 gap has a specific source pin, applicability, owner and disposition.
2. All material purchase, receipt, invoice, credit, advance, payment and settlement writers—including desktop, import, SQL, repair and alternate paths—are mapped to canonical economic identities and commit boundaries.
3. Source-to-AP/GRNI/advance/payment/landed-cost routes are reconciled with no duplicate economic recognition.
4. Primary legal/accounting evidence and qualified local policy review settle recognition, tax, FX and title questions or explicitly gate them.
5. Independent synthetic golden oracles cover normal, partial, duplicate, mismatch, cancellation, return, concurrency, retry, late evidence, closed period and FIN-D001 protected equivalence.
6. Independent finance and QA reviewers record acceptance; implementation authorization remains separate.

Next bounded tranche: FIN-R04-Q02 alternate writer and source-to-open-item trace; Q03 Ghana/local accounting and supplier-tax evidence; Q04 independent scenario and reconciliation oracle qualification. Do not reopen already recovered inventories or claim final closure before these are resolved.


## FIN-R04-Q05 supplier credit and advance boundary

The customer Costing credit note is not a supplier AP credit. The payment payable dispatcher supports BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice only; no supplier advance class is established in the inspected source. The payment register's outgoing filter means non-CustomerInvoice, not supplier-only. Supplier spend reports approved paid outflows, not accrued AP or bank-cleared cash; missing FX conversions can be zeroed with warnings. See Q05 and oracles R04-O69–O76. These are bounded source findings and open finance design gates, not implementation authorization.


## FIN-R04-Q06 event and implementation crosswalk

Q06 maps the 17 P2P event IDs E001–E017 in the inherited R02 register to R03 route classes, current source findings and unresolved recognition/settlement boundaries. The crosswalk is intended as a coding-agent navigation aid; it is not a posting policy or release authorization. FIN-R02/R03 gates remain open and Tally remains authoritative until signed FIN-R12 cutover.


## FIN-R04-Q07 — alternate writers, schema and settlement

Q07 qualifies the Payment reference index, BillingSheet charge-specific identity, PO invoice mutability, memo PurchasedAt alternate writer, StoreReceipt automatic posting, supplier bank-detail CRUD, and the distinction between Payment approval and bank settlement. Eight additional proposed cases R04-O77–O84 are added. These observations remain bounded to the inspected source pins; live PostgreSQL schema, complete writer inventory, desktop/offline contracts, bank reconciliation and production behavior are not qualified. See [Q07](FIN-R04-Q07-writer-qualification.md).

## FIN-R04-Q08 — historical cutoff and writer inventory

Q08 revalidates FIN-R02 F01 against the current target: AP/AR source documents and approved payment sums are not historically filtered by the requested `asOf` date. This affects historical aging and cashflow reliability. Five proposed temporal acceptance cases R04-O85–O89 are added. The focused payment-writer search found one application insertion path through `PaymentRepository.RecordPayment`, with the BillingSheet writer delegating to it; the search remains bounded and does not close X01/X02. See [Q08](FIN-R04-Q08-historical-cutoff.md).


## FIN-R04-Q09 — legacy PaidAt writer mismatch

Q09 identifies single and bulk shipment-invoice paid-flag endpoints that set `ShipmentInvoice.PaidAt` and `BillingSheet.Status` without creating Payment rows. ShipmentInvoice balance, AP aging and supplier spend instead derive paid amounts from approved Payment records. This is a source-confirmed state/reporting mismatch; production use and historical data impact are unknown. Five proposed scenarios R04-O90–O94 are added. Do not infer a bank payment or backfill a Payment from PaidAt alone. See [Q09](FIN-R04-Q09-legacy-paid-writer.md).


## FIN-R04-Q10 — store-item vendor procurement

Q10 qualifies the distinct Vendor / ItemShipmentInvoice / ItemBillingSheet path. Legacy invoice PaidAt and charge Paid flags do not create Payment records, and the current AP/supplier-spend report sources do not include this vendor aggregate. Five additional proposed scenarios R04-O95–O99 are added. Verified Vendor/Supplier identity mapping, Tally/bank reconciliation and unified AP disposition remain open. See [Q10](FIN-R04-Q10-store-vendor-p2p.md).


## FIN-R04-Q11 — memo and ItemGRN source qualification

Q11 qualifies R02 E029–E030. MemoItem.PurchasedAt and Memo.Paid are operational paid markers that create/aggregate StockEntry and StoreReceipt workflow, not Payment or bank evidence. ItemGRN captures supplier, invoice number and received quantity without value/currency/tax. Link memo, GRN, shipment invoice and billing sheet through a canonical economic purchase/receipt identity to avoid duplicate AP/inventory recognition. Five proposed cases R04-O100–O104 are added. See [Q11](FIN-R04-Q11-store-memo-grn.md).


## FIN-R04-Q12 — service-provider memo paid flag

Q12 qualifies R02 E073–E074. The current service memo paid endpoint sets a Boolean for Issued or Completed status without creating Payment, provider invoice, tax/withholding or bank-settlement evidence. An older repair note specifies Issued-only, creating a product-policy discrepancy with current source. Five proposed cases R04-O105–O109 are added. Reconcile proforma, memo, accepted work, provider invoice and cash evidence to one economic obligation. See [Q12](FIN-R04-Q12-service-memo.md).


## FIN-R04-Q13 — service proforma-to-memo value lineage and acceptance

Q13 source-qualifies the service proforma, service memo and job-order execution chain. The approved proforma's service charge and item lines are not compared by the inspected CreateServiceMemo path with the caller-supplied AgreedServiceCharge/AgreedMaterialsCost; a controlled variance or accepted-work policy is therefore required before treating the memo as a final payable. Proforma response can auto-approve when no workflow exists, and email failure after request persistence is swallowed. Execution, supervisor verification and requester approval capture operational acceptance facts but do not create AP/Payment in the inspected methods. Five proposed cases R04-O110–O114 are added. See [Q13](FIN-R04-Q13-service-value-lineage.md).


## FIN-R04-Q14 — legacy payment writers and shared settlement register

Q14 qualifies the four shared Payment payable types and bounded direct-write paths on separate ItemShipmentInvoice/ItemBillingSheetCharge, Store Memo/MemoItem and ServiceMemo records. Shared AP/AR balances count approved Payment rows; inspected legacy writers set Paid/PaidAt/PurchasedAt without shared Payment creation. Item charge batch update has partial-subset and duplicate/parent validation gaps; item invoice PaidAt is overwritable. Store memo marker is coupled to StockEntry receiving, not bank settlement; ServiceMemo Paid is operational status only. Eight proposed cases R04-O115–O122 are added. Raw SQL/import/job writer inventory is not exhaustive. See [Q14](FIN-R04-Q14-legacy-payment-writers.md).


## FIN-R04-Q15 — ShipmentInvoice PaidAt versus shared Payment

Q15 corrects the bounded Q14 writer inventory by qualifying the generic ShipmentInvoice single/bulk mark-paid routes. Unlike ItemShipmentInvoice, this is the same entity referenced by PayableType.ShipmentInvoice. The legacy writer sets PaidAt and linked BillingSheet.Status=Paid without Payment creation; shared balance/AP reports derive paid amounts only from approved Payment rows. This creates a source-confirmed status divergence and a potential duplicate-payment control risk. Five proposed cases R04-O123–O127 are added. See [Q15](FIN-R04-Q15-shipment-paid-divergence.md).


## FIN-R04-Q16 — mutation and deletion of paid payables

Q16 qualifies PurchaseOrderInvoice, ShipmentInvoice and BillingSheet update/delete paths. The inspected methods do not check pending/approved Payment rows before changing payable source amounts or soft-deleting the source. Source query filters hide soft-deleted payables from normal AP report lines while separate Payment records remain. Payment balances recalculate against current source totals, so post-payment mutations can change apparent outstanding without a linked amendment/reversal. BillingSheet top-ups can be added after Paid and need explicit allocation semantics. Five proposed cases O128–O132 are added. See [Q16](FIN-R04-Q16-paid-payable-mutation.md).


## FIN-R04-Q17 — supplier beneficiary and payment identity

Q17 qualifies SupplierBankDetail CRUD and the Payment entity. Bank details are mutable master records with basic duplicate account/currency checks, no approval/verification/version fields in the inspected schema, and a shared CanManageSupplierContracts permission for read and write; GET returns full account number. Payment has no bank-detail identity or beneficiary snapshot, so payment history cannot prove the beneficiary version used. Five proposed cases O133–O137 are added. External bank/treasury controls remain unqualified. See [Q17](FIN-R04-Q17-supplier-beneficiary-controls.md).


## FIN-R04-Q18 — supplier-return and internal-return boundary

Q18 positively distinguishes the inspected return mechanisms: MaterialReturnNote/ProductionFullReturn returns production-issued material to departmental stores; RecoverableItemReport returns issued store items against an internal requisition; ItemGrn records item/supplier/invoice number/quantity metadata. None is a supplier-return document or supplier AP credit. ItemGrn update/soft-delete methods do not reconcile linked invoice/payment/stock records in the inspected paths. Five proposed cases O138–O142 are added. Supplier acceptance, tax-credit, refund and external process evidence remain open. See [Q18](FIN-R04-Q18-supplier-return-boundary.md).


## FIN-R04-Q19 — receipt-to-invoice matching and parallel payable identities

Q19 finds that ShipmentInvoiceCreation validates cumulative PO quantity and snapshots PO pricing, but uses request-supplied ReceivedQuantity without querying independent StoreReceipt/StockEntry/GRN evidence. ShipmentDocument and ShipmentDiscrepancy provide separate shipment evidence paths. PurchaseOrderInvoice, ShipmentInvoice and BillingSheet are distinct shared payable types, but their economic relationship and potential overlap remain unconfirmed. Five proposed cases O143–O147 are added. See [Q19](FIN-R04-Q19-receipt-invoice-match.md).


## FIN-R04-Q20 — supplier statement reconciliation and AP control

Q20 qualifies AP aging and supplier spend as distinct views, not a complete supplier statement reconciliation. AP aging uses BillingSheet charges, ShipmentInvoices and PurchaseOrderInvoice charges, offset by approved Payment sums. The inspected historical asOf date is not applied to source documents or PaymentDate in the AP line/payment-sum builder, so later approved payments may affect historical balances. Supplier spend summary reports approved payment outflows for three payable classes and does not include invoice/credit/opening-balance reconciliation. Missing FX rate warnings coexist with zero base conversion, and payable balances clamp overpayment to zero. Seven proposed cases O148–O154 are added. External statements, bank and Tally matching remain unresolved. See [Q20](FIN-R04-Q20-supplier-statement-reconciliation.md).


## FIN-R04-Q21 — payment approval versus external settlement

Q21 qualifies the distinction between internal approval and bank/cash/cheque/card settlement. Final approval marks Payment.Approved and approved Payments immediately reduce payable balances, but the inspected Payment model/request/schema do not carry bank transaction/statement-line identity, bank value/clearing date, settlement state or method-specific evidence. Seven proposed cases O155–O161 are added. Bank statements, transfer advice, cheque/cash/card evidence and external treasury controls remain unqualified. See [Q21](FIN-R04-Q21-bank-settlement-evidence.md).


## FIN-R04-Q22 — billing-sheet charge allocation and parent payable

Q22 qualifies the dedicated charge payment writer against the generic Payment route. The dedicated route creates one full-charge Payment per charge and stores BillingSheetChargeId; the generic route can record a parent BillingSheet Payment without a charge link. PaymentBalanceQuery aggregates approved payments by parent payable/currency, not charge. Therefore parent-level payments reduce aggregate outstanding without proving which charge they settle, and charge-level duplicate checks only find linked payments. Seven proposed cases O162–O168 are added. Allocation policy, historical unlinked payments and external bank/Tally evidence remain unresolved. See [Q22](FIN-R04-Q22-charge-allocation.md).


## FIN-R04-Q23 — StoreReceipt auto-approval and batch posting

Q23 qualifies the StoreReceipt DirectApproval type and its two inspected callers. Without a configured workflow, the system records an automatic approval and posts stock; bulk UploadStockItems persists the batch then processes receipts one by one, silently skipping ledger-blocked entries while returning Success without itemized outcomes. MarkMemoItemAsPaid persists PurchasedAt and StockEntry before automatic posting, so its success does not necessarily mean stock is posted. Explicit approve/reject tests exist, but the automatic batch path was not covered by inspected tests. Five proposed cases O169–O173 are added. See [Q23](FIN-R04-Q23-store-receipt-auto-approval.md).


## FIN-R04-Q24 — supplier tax identity and withholding settlement

Q24 qualifies supplier, payable and Payment contracts against Ghana tax requirements in Q03. The inspected contracts expose supplier identity/country/currency and gross charge/payment amounts, but no visible effective-dated TIN/VAT/WHT profile, line-level VAT/levy components, gross/net settlement split, WHT liability, retention or certificate/remittance evidence. Net-only supplier payments can leave gross AP residuals; gross payment recording does not separately represent tax remittance. Production practice is unverified. Seven proposed cases O174–O180 are added. Tax appointment, rates, thresholds and external evidence remain open. See [Q24](FIN-R04-Q24-tax-withholding-settlement.md).


## FIN-R04-Q25 — Payment auto-approval and maker-checker suitability

Q25 qualifies the Payment no-workflow path. Missing or zero-stage workflow sets Payment Approved immediately and records a system log without a human approver; approved rows reduce AP/AR balances. Configured stages create Pending rows, and final review rechecks payable balance, but a recorder named on the open stage can approve their own payment (see [RV01-C03](FIN-REVIEW-01-corrections.md)). The same workflow applies to customer receipts and supplier disbursements. This is intentional generic behavior, but its suitability for outgoing supplier payments remains an open Finance/Security decision. Five proposed cases O181–O185 are added; Q07-G08 and Q14-G07 remain open. See [Q25](FIN-R04-Q25-payment-auto-approval.md).


## FIN-R04-Q26 — partially linked PO mutation and cancellation

Q26 identifies that ShipmentInvoiceCreation transitions POs through PartiallyLinked to Linked based on cumulative QuantityInvoiced, but update/revise/delete guards block only fully Linked orders. PartiallyLinked orders can be revised, quantities changed without comparison to QuantityInvoiced, lines removed, soft-deleted or cancelled. Cancellation has no inspected downstream invoice/receipt/payment checks; pipeline queries exclude Cancelled/Revised POs while invoice/AP sources remain separate. Six proposed cases O186–O191 are added. See [Q26](FIN-R04-Q26-po-partial-link-lifecycle.md).


## FIN-R04-Q27 — payment rejection, retry, reversal and payable integrity

Q27 qualifies the Payment state model, API mutation surface, duplicate-reference behavior, payable-balance predicate, payment schema migrations and existing payment tests. The entity has Pending/Approved/Rejected states only. The inspected controller exposes record and review but no dedicated cancel/void/reversal/returned-settlement route. Rejection updates status and approval evidence; the balance query includes only Approved rows. Non-BillingSheet duplicate identity is checked across existing statuses and enforced by the filtered unique index; rejected/pending references therefore remain occupied. The polymorphic PayableType/PayableId pair has no direct FK to its source tables. Six proposed cases R04-O192–O197 are added. These findings do not prove production impact or exhaustive writer coverage. See [Q27](FIN-R04-Q27-payment-rejection-reversal.md).


## FIN-R04-Q28 — FX rate provenance and report completeness

Q28 qualifies rate records, base-currency maintenance and three report conversion paths. AP/AR aging and cashflow use the report asOf rate, while supplier spend uses PaymentDate. Missing rates cause aging to value lines at zero, cashflow to omit lines and supplier spend to sum null base amounts as zero, each with warnings. Rate records lack source/purpose/approval/correction metadata in the inspected contract; base currency is a mutable flag and rate maintenance uses CanRecordPayment. Six proposed cases O198–O203 are added. R04-G15 is expanded but remains open. See [Q28](FIN-R04-Q28-fx-valuation.md).


## FIN-R04-Q29 — supplier invoice identity and duplicate payable prevention

Q29 advances Q19-G04 by qualifying the three procurement document identities. PurchaseOrderInvoice create/update does not check duplicate Code and the model snapshot has no unique Code index. ShipmentInvoice creation checks Code in application code, but the snapshot has no unique Code index and the inspected update path does not recheck it. BillingSheet creation checks for an existing InvoiceId, but the snapshot's InvoiceId index is non-unique. PaymentRepository.Payables resolves BillingSheet, ShipmentInvoice and PurchaseOrderInvoice as separate payable types. These source findings expose concurrency and cross-document identity questions, not proof of production duplicates. Six proposed cases R04-O204–O209 are added; legal invoice meaning and no-double-count policy remain unresolved. See [Q29](FIN-R04-Q29-supplier-invoice-identity.md).


## FIN-R04-Q30 — payment allocation integrity, concurrency and persistence failures

Q30 confirms positive safeguards: RecordPayment validates positive amount, payable/currency identity and outstanding balance inside a Serializable relational transaction; ReviewPayment repeats the balance check before approval in its own Serializable transaction. PaymentBalanceQuery aggregates by currency and clamps outstanding to zero. However, RecordPayment maps every DbUpdateException to Payment.Duplicate, and the inspected PaymentRepositoryTests use EF InMemory without exercising RecordPayment, relational concurrency, serialization failures or concurrent approvals. There is no explicit overpayment/unapplied-credit disposition in the inspected balance contract. Six proposed cases R04-O210–O215 are added. Existing safeguards are not runtime-qualified until PostgreSQL concurrency tests execute. See [Q30](FIN-R04-Q30-payment-allocation-integrity.md).


## FIN-R04-Q31 — supplier credits, advances, returns and refunds

Q31 confirms that the existing CreditNote is a customer sales-return/rework document linked to customer batches and original selling prices, while MaterialReturnNote is an internal production return. The inspected Payment.PayableType and payable dispatcher contain BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice, but no supplier advance/credit/refund class. The supplier/payment entity inventories and bounded code searches did not identify supplier-specific credit/advance/refund/debit-note entities or writers. This is bounded negative evidence, not exhaustive proof of absence. Six proposed cases R04-O216–O221 are added. Supplier legal/tax documents and Tally/bank evidence remain external gates. See [Q31](FIN-R04-Q31-supplier-credits-advances.md).



## FIN-R04-Q32 — GRN creation atomicity, replay and supplier-receipt boundary

Q32 qualifies the raw/packaging GRN writer. WarehouseRepository.CreateGrn saves the header first, then validates MaterialBatchIds and saves batch.GrnId, quarantine and checklist state in a second SaveChanges without an explicit encompassing transaction. Missing/duplicate IDs or failure between saves can leave an orphan GRN; replay can reassign batches because already-linked batches are not rejected. The separate WhitePlacebo internal GRN is transactional, while StoreReceipt and ItemGRN remain distinct paths. The GRN header itself lacks supplier invoice amount/currency/settlement evidence and must not alone trigger AP. Six proposed cases R04-O222–O227 are added. Runtime failure injection and PostgreSQL concurrency remain unexecuted. See [Q32](FIN-R04-Q32-grn-atomicity.md).


### Q32 correction — upstream raw/packaging receipt lineage

FIN-REVIEW-01 RV01-C01 corrects the earlier raw/packaging receipt framing. The actual route is ShipmentInvoiceItem → MaterialItemDistribution → DistributedRequisitionMaterial → Checklist → MaterialBatch → GRN. A distribution may span several invoice lines. Checklist's optional caller-supplied ShipmentInvoiceId is not compared with the distribution's invoice in the inspected create path. General ordinary checklist receipt does not reconcile batch total against distributed/invoice quantities; only make-up deliveries receive a specialized line/count check. Q32 adds R04-O228–O230 and gates Q32-G07–G09. See [Q32](FIN-R04-Q32-grn-atomicity.md) and [FIN-REVIEW-01](FIN-REVIEW-01-corrections.md).


## FIN-R04-Q33 — cashflow migration backfills and approval/direct mutation classification

Q33 qualifies the one-time AddCashflowPayments backfills and production runbook. TermsOfPayment.DueDays recognizes only due-on-receipt/COD and net-N patterns; unknown labels remain null. ShipmentInvoice.CurrencyId is inferred only when every line has one common non-null currency. PurchaseOrderInvoice, ShipmentInvoice and BillingSheet due dates are filled only when null and under distinct source-date rules. The runbook validates unknown terms and legacy Invoice due dates but omits unresolved PO invoice/shipment invoice/BillingSheet due dates and ShipmentInvoice currency. Approval workflow reassignment changes pending PaymentApproval assignees only; it does not change Payment.Status/Approved. Bounded set-based/raw SQL search found no runtime direct Payment/payable table update/delete; ItemBillingSheetCharge.Paid remains the known Q14 legacy exception. Six proposed cases R04-O231–O236 are added. No migration/test execution or Tally reconciliation occurred. See [Q33](FIN-R04-Q33-cashflow-migration-backfills.md).


## FIN-R04-Q34 — PO invoice valuation, line matching and due-date basis

Q34 qualifies the separate PO invoice model. PO items carry material/UOM/quantity/price/currency, but invoice BatchItems carry only batch/manufacturer/quantity and lack a direct PO-item link. PurchaseOrderCharge carries amount and nullable currency; the shared payable resolver derives the payable from charges only. The create path checks manufacturer eligibility but does not perform quantity/price/currency matching. DueDate is based on record-creation date plus PO terms, with no supplier invoice date in the request/entity. Six proposed cases O237–O242 are added; R04-G03/G04/G13/G14 remain open. See [Q34](FIN-R04-Q34-po-invoice-valuation.md).


## FIN-R04-Q35 — BillingSheet charge payee attribution and AP integrity

Q35 confirms that BillingSheetCharge has no payee identity and Charge contains only Name/Description. PaymentRepository.ReportData.GetApLines assigns every charge to BillingSheet.SupplierId, so charges payable to a carrier, clearing agent or statutory authority would appear under the shipment supplier. Payment rows are linked to the charge but do not retain a payee/beneficiary snapshot. The charge-payment tests preserve one shared bank reference across multiple charges; Q22 remains controlling. Six proposed cases R04-O243–O248 are added. This advances R04-G13 and FIN-REVIEW-01 RV01-C04; FIN-D001 remains unchanged. See [Q35](FIN-R04-Q35-billingsheet-charge-payee.md).
