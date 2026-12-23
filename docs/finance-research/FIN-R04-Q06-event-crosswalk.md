# FIN-R04-Q06 — Purchase-to-Pay event and implementation crosswalk

Date: 2026-12-23. Baseline: `desmond-latest` after merged FIN-R04 PR #2209 (`2e1237893d51465e065087c4074c413232838b69`). Status: research crosswalk; not acceptance, accounting-policy approval or implementation authorization.

## Purpose and governing baseline

This document connects the inherited FIN-R02 119-event register and FIN-R03 route model to FIN-R04's current source qualification. It is intended to prevent a coding agent from treating every procurement status/document as a new liability, cash event or journal.

Authority order:
1. FIN-D001 protected FG/costing decision (unchanged).
2. FIN-R02 event catalogue, 119-ID individual disposition register and residual source evidence.
3. FIN-R03 event-routing crosswalk, 30 conditional journal oracles and X01–X06/A01–A04 gates.
4. FIN-R04 source-qualified evidence Q02–Q05 and the 76 proposed FIN-R04 oracles.
5. Approved client contracts, signed accounting/tax policies and real source evidence, when obtained.

The FIN-R03 routing model deliberately treats route labels as review queues, not automatic posting instructions. A source event can be non-posting (N), a procurement/claim event (P), settlement/allocation/advance (S), valuation (V), correction (C), revenue (R), finance policy (F) or migration (M).

## 1. Event-to-source crosswalk

| R02 event | Operational event / route | FIN-R04 source qualification | Accounting boundary and current disposition |
|---|---|---|---|
| E001 | Requisition, RFQ, quotation and award / N | Q02 §2.1–2.2; requisition and supplier quotation source pins | Demand and sourcing evidence only. No AP or cash merely because a requisition/quote exists. Exact demand authorization and any commitment/budget treatment remain open. |
| E002 | Purchase order approval, send and revision / N | Inherited R02/R03 evidence; current PO writer variants remain part of X01 | PO is a commercial commitment/source link, not automatically an AP liability. Preserve revisions and supplier/material identity. |
| E003 | Proforma request/response / N | Inherited R02/R03 evidence; Q02 distinguishes PO invoice from supplier legal invoice | Proforma is not by itself proof of received legal invoice, ownership or payable recognition. Any advance is a separate settlement event. |
| E004 | Supplier advance / S | Q05 §3; payable dispatcher and Payment schema inspected | FIN-R03 O03 is illustrative only. No SupplierAdvance payable class/allocation lifecycle found in inspected current payment dispatcher. Do not record advance as invoice overpayment. |
| E005 | Supplier invoice / P | Q02 §2.3–2.4; PO invoice and shipment invoice source pins | Distinguish supplier legal/tax invoice from ORYX PurchaseOrderInvoice, ShipmentInvoice and BillingSheet. Legal invoice identity, invoice capture and matching remain incomplete. |
| E006 | Shipping, dispatch and arrival / P | Q02 §2.5 receipt boundary; inherited R02 evidence | Logistics/arrival is not automatically title transfer or accepted stock. Contract/Incoterm, custody and legal ownership must establish recognition date. |
| E007 | Supplier freight, customs, clearing and other charges / P/V | Q02 §2.4 shipment invoice and billing sheet; Q03 §5 imports/ICUMS | Charge is not automatically a second acquisition or duplicate liability. Identify charge owner, invoice identity, currency, allocation and capitalizable/recoverable treatment under approved policy. |
| E008 | Payment / S | Q02 §2.6; Q05 §4; payment register and payable source paths | Approved Payment is an operational approved payable record. It is not proof of bank debit/settlement. Reconcile to exact bank evidence and allocate once. |
| E009 | Customs clearance / P/V | Q03 §5; inherited R02 customs/clearance evidence | Customs assessment, duty, import VAT/levies, cash payment and clearing-agent disbursement are separate evidence lines. HS code, valuation, exemption and title treatment require specialist approval. |
| E010 | Distribution/stock movement after receiving / N/V | Inherited R02/R03 source evidence | Internal warehouse distribution is not a new purchase or AP. Preserve stock quantity and cost lineage; no duplicate acquisition on shelf release. |
| E011 | GRN/receipt and accepted quantity / P/V | Q02 §2.5; receiving and memo alternate-path source pins | Operational receipt posting is not automatically AP recognition. Establish quantity, quality, ownership and cutoff; no duplicate stock posting across alternate writers. |
| E012 | QC release / N | Q02 §2.5; R03 route model | QC/shelf release ordinarily changes availability/status, not purchase liability. Any impairment/rejection/return effect requires a distinct approved event. |
| E013 | Receipt rejection/return / P/C | Inherited R02/R03 evidence; alternate return writer remains unqualified | Rejected receipt, supplier claim, physical return, credit entitlement and refund are distinct. Do not reverse AP or inventory from status alone. |
| E014 | Shipment discrepancy/shortage / P/C | Inherited R02/R03 evidence; shortage route is preserved | Record evidence/claim against original shipment and source obligation. Determine whether to hold, adjust, claim or credit; avoid duplicate recognition. |
| E015 | Zero-charge replacement / N/P | Inherited R02/R03 evidence; no-charge make-up invoice explicitly excluded from payable balance in Q02 | Replacement satisfying an existing shortage does not create a second supplier liability by itself. Link to original claim/entitlement and original carrying value. |
| E016 | Supplier return, supplier credit or refund / S/C | Q05 §2–3; no supplier AP credit or advance lifecycle found in targeted search | Customer Costing CreditNote is not a supplier credit. Supplier credit/debit note, return, offset and refund need distinct supplier/source/tax/bank lineage. |
| E017 | Supplier invoice/payment reversal / C | Q02 §2.6; Q05 §5; inherited R02/R03 correction route | Editing flags or deleting an operational document is not an immutable financial reversal. Require original economic slot, reason, approval, signed reversal and balance-preserving replay. |

## 2. Source evidence vs proposed accounting treatment

The following statements are supported as source observations:
- Requisition and quotation paths enforce selected operational constraints and AVL/UOM checks (Q02).
- Shipment invoice creation freezes PO price/UOM/currency and guards ordered quantity (Q02).
- BillingSheet charge payment is charge-linked and has dedicated duplicate/atomicity tests (Q02).
- StoreReceipt and Payment may auto-approve when their workflow is absent/empty; this is an intentional existing generic convention, not an inferred accounting approval (Q02).
- Payment register and supplier spend report are operational payment views; they do not establish bank-cleared cash (Q05).
- Customer credit note is for returned customer goods and is not a supplier AP credit (Q05).

The following remain proposed or unproven:
- Legal invoice and ownership recognition, GRNI and three-way match.
- Supplier advance, supplier credit, debit adjustment, refund and allocation.
- Bank statement capture, bank matching and settlement evidence.
- Statutory input-tax recoverability and withholding settlement.
- Supplier statement/AP control account/GL reconciliation.
- Posting journals, account assignments, period policy and effective-date rules.

## 3. Inherited gates and workstream handoff

FIN-R03 remains unaccepted and unreleased. In particular:
- X01: all committed writer variants, raw SQL/import/repair paths and atomic source-to-intent proof.
- X02: DTO/desktop/generated contracts, permissions, roles and revisions.
- X03: signed accounting framework, legal entity, chart, functional currency, fiscal policy and recognition/valuation/tax decisions.
- X04: independent golden source-to-journal oracles and FIN-D001 regression comparison.
- X05: authorized Tally export, reconciliation and signed opening/cutover plan.
- X06: independent review and owner acceptance.
- A01–A04: architecture, PostgreSQL/runtime, event mapping and rollout/protected-output acceptance.

FIN-R02 X01–X06 remain carried. FIN-R04 Q06 does not close or waive any inherited gate. No Claude implementation assignment is authorized by this crosswalk.

## 4. Coding-agent reading order

Before any P2P implementation is proposed, read:
1. `FIN-D001-protected-fg-costing.md`
2. `FIN-R02-closure.md`, `FIN-R02-event-disposition.md`, `FIN-R02-gaps.md`
3. `FIN-R03-ledger-contract.md`, `FIN-R03-event-routing.md`, `FIN-R03-posting-oracles.md`, `FIN-R03-decision-gates.md`
4. `FIN-R04-purchase-to-pay.md`, `FIN-R04-evidence.md`, `FIN-R04-gaps-and-decisions.md`, Q02–Q05 and the 76-case oracle register.

Do not implement any conditional debit/credit example as approved policy. Tally remains the financial system of record until FIN-R12 signed cutover.
