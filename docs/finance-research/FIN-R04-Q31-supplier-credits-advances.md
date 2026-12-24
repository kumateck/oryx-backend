# FIN-R04-Q31 — Supplier credits, advances, returns and refunds

Date: 2026-12-23. Baseline: `6bd36bda516a4e566e82d6418a1479c29331f070` (Q30 payment allocation/concurrency qualification merged). Status: bounded source qualification; supplier credit/advance policy and external evidence remain unresolved.

## Scope and method

Q31 rechecks the distinction between customer sales-return credits, supplier returns, supplier credit notes, supplier advances and inbound supplier refunds. It inspects the current customer CreditNote entity/service/controller, internal production material-return model/writer, supplier and payment entity inventories, supported payable dispatch and repository code-search results. It extends Q05/Q18 without repeating their earlier findings. Search results are bounded evidence, not proof of exhaustive absence across every generated client, raw SQL, external integration or historical database.

## Exact source pins and inventory

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/Costing/CreditNote.cs` | `f48ba03b7007e2aeee52fffbb181903fd7d5a41d` | CustomerId, customer sales-return/rework lines, original invoice and customer credit status |
| `APP/Services/Costing/CreditNoteService.cs` | `08233a7aacb3a176c73dd50c3044f5ff73183688` | Customer sold-batch validation, original invoice price, approve/reject/cancel |
| `APP/Services/Costing/CreditNoteService.Queries.cs` | `6e0fb0ca41c85be9ebc5962761b7804f76ad0b10` | Customer dispatch/invoice/batch lineage and credited quantities |
| `API/Controllers/CreditNoteController.cs` | `350285816b894706efaf7588ec00fd4bc101b6a2` | /costing/credit-notes routes and customer credit permissions |
| `DOMAIN/Entities/Materials/MaterialReturnNote.cs` | `c5e1c714307de7bf09c511ebb1f103d2fcf23a2a` | ProductionScheduleProduct-linked internal material return |
| `APP/Repository/MaterialRepository.FullReturnReceipt.cs` | `d1044a9a8718697dacfb7bb9e8a92f6098cb93de` | Internal return-to-shelf receiving and stock ledger effects |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Supported Payment PayableType enum |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Payable dispatcher: BillingSheet, ShipmentInvoice, PurchaseOrderInvoice, CustomerInvoice |
| `APP/Repository/CustomerRepository.Credit.cs` | `9ce158dab8961798d947dd6166b819fe59cf5241` | Customer credit-limit balance using approved CustomerInvoice payments |
| `DOMAIN/Entities/Procurement/Suppliers/Supplier.cs` | `d14e61e4ed8a2a8d3dc6ff30812cfa50bff05274` | Supplier master identity |
| `APP/Repository/VendorRepository.cs` | `693d6ecfec3fe1568a5d4977fecf37d7539356c1` | Separate store Vendor master/item association, not a supplier-credit ledger |

## Source-qualified findings

### 1. CreditNote is a customer sales-return document

The CreditNote entity is explicitly customer-oriented: it has CustomerId, customer name/address, returned waybill numbers, customer invoice number/date on each line, original unit price, currency, total, approval/rejection/cancellation state and sales-return/rework line type. It has no SupplierId or supplier payable identity.

CreditNoteService validates that returned batches were previously sent to that customer, caps credited quantities against sold and previously credited quantities, uses the original invoice price for SalesReturn, and assigns zero credit for Rework. CreditNoteController exposes the routes under `/costing/credit-notes` with customer-credit permissions. This is the protected customer commercial process, not a supplier AP credit note. Do not reuse it to record supplier returns, supplier rebates or supplier refunds.

### 2. MaterialReturnNote is an internal production return

MaterialReturnNote is linked to ProductionScheduleProduct and internal material batch reservations. MaterialRepository.FullReturnReceipt verifies the cancelled production schedule, issued quantity evidence, department, warehouse and physical floor stock before moving material back to shelves and updating inventory movement/ledger records. It does not identify a supplier invoice, supplier credit entitlement, supplier payable or bank refund. An internal return to stores must not be interpreted as a supplier return or AP credit.

### 3. Current supplier payment model has no supplier credit/advance/refund payable class

Payment.PayableType currently enumerates BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice. PaymentRepository.Payables resolves those four types. It contains no SupplierAdvance, SupplierCreditNote, SupplierRefund or SupplierDebitNote resolver. Payment is an outgoing payment record; the inspected entity has no incoming refund/receipt direction or supplier-credit application identity.

The inspected DOMAIN/Entities/Procurement/Suppliers directory contains Supplier, SupplierCommercial, SupplierContact, SupplierCertification, SupplierPerformance and request/DTO/status types; no dedicated supplier credit note, advance, refund or return-finance entity was present in that directory. The DOMAIN/Entities/Payments directory contains Payment, DTO, register, reports and request types; no separate supplier advance/credit/refund entity was present in that directory.

### 4. Bounded code-search disposition

Repository code searches for SupplierAdvance, SupplierCreditNote, VendorCredit, SupplierRefund, SupplierDebitNote and SupplierReturn returned no code matches in the connected GitHub search. Broader "Refund supplier" matches were in finance research documents, not a supplier credit/refund implementation. This is a bounded indexed search and directory inspection. It does not prove that no alternate legacy writer, raw SQL, integration, migration-only table, unindexed branch or external Tally workflow exists.

### 5. Supplier and Vendor are distinct source models

The inspected VendorRepository manages a Vendor master and item associations for store/vendor procurement. It is not a supplier AP credit/refund subsystem. Q10/Q11 remain controlling for store vendor memos and ItemGRN; Q31 does not merge Vendor and Supplier identities or infer that a store vendor is a supplier for accounting purposes.

## Proposed acceptance scenarios — not executed

- **R04-O216 — Supplier return to credit entitlement:** approved supplier return links the original supplier, legal invoice, receipt/lot and accepted returned quantity; it creates a claim/credit entitlement only under approved policy, not a customer CreditNote.
- **R04-O217 — Supplier credit note application:** supplier credit note reduces the correct AP/tax open item once, retains supplier document number/currency/tax treatment and links the original payable and return evidence.
- **R04-O218 — Supplier advance lifecycle:** advance paid before invoice is recognized as a supplier prepayment asset, allocated once to later eligible invoices, with unused/unapplied balance visible and reconcilable.
- **R04-O219 — Inbound supplier refund:** bank-received supplier refund is matched to an existing supplier credit/advance and bank statement evidence; it is not recorded as an outgoing Payment or a second AP credit.
- **R04-O220 — Internal material return isolation:** production full/partial material return changes internal inventory custody/quantity but does not create supplier AP credit without separate supplier-return evidence.
- **R04-O221 — Duplicate supplier credit/return route:** the same economic return/credit arriving through procurement return, vendor memo or supplier statement is linked and settled once, with duplicate claims detected.

## Gates

- **Q31-G01:** Finance/Procurement classify supplier returns, rejected receipts, supplier claims, credit notes, debit notes, rebates and refunds as distinct documents/events.
- **Q31-G02:** Define supplier advance recognition, authorization, bank settlement, allocation, refund and unused-balance treatment.
- **Q31-G03:** Define supplier credit note tax/VAT/withholding treatment, currency, original invoice linkage and allocation across multiple open items.
- **Q31-G04:** Define incoming refund evidence, bank reconciliation, supplier statement matching and the point at which cash/prepayment/AP balances change.
- **Q31-G05:** Obtain sanitized supplier return, credit/debit note, advance, refund bank advice and Tally vouchers; none were accessed in this tranche.
- **Q31-G06:** Independent Finance/QA acceptance of the six scenarios; Q05/Q18 source research is supplemented, not accepted accounting policy.

## Disposition

Q31 confirms that the current CreditNote is a customer sales-return/rework document and MaterialReturnNote is an internal production return. The inspected supplier/payment model and bounded code search did not identify supplier-specific credit note, advance, refund or debit-note posting classes. This advances Q05/Q18 but does not establish exhaustive absence or close the external policy/evidence gates. Q31 does not authorize code changes or close FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04 or FIN-R04 X01–X06. FIN-D001 remains binding. Tally remains the financial system of record pending signed FIN-R12 cutover. No application code, schema, migration, production data or financial posting changed; no tests were executed.
