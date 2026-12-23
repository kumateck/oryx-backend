# FIN-R04-Q02 — ORYX source-to-open-item and alternate-writer qualification

Date: 2026-12-23. Target: `desmond-latest`. Status: bounded source qualification; not a full repository audit, not an accounting-policy approval and not implementation authorization.

## 1. Scope and method

This tranche follows the source references already pinned in FIN-R04 and expands into requisition, sourcing, PO invoice, shipment invoice, billing-sheet, receipt, payment, reporting and approval code. All observations below describe inspected methods and contracts at the pinned branch revision only. Search coverage is not proof that an entity, writer, integration or business process does not exist elsewhere.

## 2. Operational demand and sourcing

### 2.1 Inventory purchase requisition

Pinned source: `APP/Repository/InventoryProcurementRepository.Requisitions.cs`, blob `67e6cd3ee34a3158642a1c3702460f8dbca58b64`.

Observed behavior:
- A requisition is created with a unique code, expected delivery date, remarks and item lines. Lines retain item, UOM, quantity and status.
- A requisition is constrained to one store; item lines must be active, quantities positive, item identities unique and UOMs present.
- Before any line is sourced, update replaces the child item rows with new identities and updates delivery date/remarks; after first sourcing, update/delete is blocked.
- Sourcing can proceed to trusted vendors or open market. A line is sourced once; the requisition completes when all lines are sourced.
- This operational requisition model is not a finance-approved budget reservation or a liability. The selected method does not show a budget commitment/GL effect.

Control qualification:
- Replacing unsourced child rows may be acceptable operationally, but a future finance audit trail needs a durable before/after snapshot or event record if the requisition becomes a source document for approvals, budget encumbrance or later commitments.
- The exact authorization/review stages for demand approval and store/dept authority must be mapped from API attributes, permission catalogue, settings and tenant config; not inferred from repository method alone.

### 2.2 Trusted-vendor quotation and price recording

Pinned source: `APP/Services/Materials/SupplierQuotationPriceRecorder.cs`, blob `1413a171bde454639950e33eb738876718741175`; `APP/Repository/InventoryProcurementRepository.Memos.cs`, blob `386a1067e82a3b667681e4c5124c024dd3e8e1da`.

Observed behavior:
- Supplier quotation price recording uses Serializable isolation for relational providers.
- It checks that submitted quote line IDs belong to the quotation, supplier remains on the applicable approved vendor list, prices are positive, and the quoted price UOM can be priced against the requisition line UOM.
- It rejects changes to processed/closed quote lines, normalizes price-unit symbols and only updates response lines included in the payload.
- The trusted-vendor memo route uses each chosen quotation line at most once, requires received positive price, and checks the memo item matches the quotation item/UOM/quantity. Competing quotes for the same item/UOM are set aside.
- These controls preserve sourcing lineage and commercial unit basis. They do not, on their own, prove final PO authorization, legal contract formation or invoice acceptance.

### 2.3 Purchase-order invoice vs supplier invoice semantics

Pinned source: `APP/Repository/ProcurementRepository.cs`, blob `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7`; `DOMAIN/Entities/PurchaseOrders/PurchaseOrderInvoice.cs`, blob `aa39616db29f7ca0075d9235d8656abecd073bbc`; `API/Controllers/ProcurementController.cs`, blob `910816592ace96b63acc03f9b4362298fdc598a8`.

Observed behavior:
- `CreatePurchaseOrderInvoice` checks the manufacturer against the approved vendor rules for the referenced PO, maps request data into a `PurchaseOrderInvoice`, derives due date from PO payment terms, then saves.
- The entity contains a code, PO reference, batch items (batch number, manufacturer, quantity), charges (description, optional currency, amount) and due date.
- `UpdatePurchaseOrderInvoice` loads the existing invoice, rechecks manufacturer eligibility, maps the new request onto the existing invoice and saves. `DeletePurchaseOrderInvoice` soft-deletes it.
- The controller exposes create/update/delete routes behind `CanCreatePurchaseOrderInvoice` and related procurement permissions; this is an operational route, not evidence that supplier's legally valid tax invoice has been received, checked or approved by finance.
- The selected create/update methods do not themselves show invoice-number uniqueness, three-way receipt match, tax validation, a maker/checker workflow, immutable submitted snapshots or explicit supplier document digest. These are targeted observations and must be cross-checked against DB indexes, DTO validation, API middleware, other callers and production settings before any defect is alleged.
- The PO invoice's batch quantities/manufacturer links are operational batch/production traceability evidence; do not treat them as supplier invoice line matching unless an exact contractual and source link is demonstrated.

Required distinction:
1. Supplier's commercial/tax invoice (external source document).
2. ORYX purchase-order invoice object (operational document linked to PO and charges).
3. Payment record against that object.
4. Bank debit/settlement evidence.
5. AP subledger liability/open-item allocation.

Do not assume these are equivalent records.

### 2.4 Shipment invoice and billing sheet

Pinned source: `APP/Services/Procurement/ShipmentInvoiceCreation.cs`, blob `98a85c704b787c98e65f560c9aaaf598222dd952`; `APP/Repository/ProcurementRepository.cs`, blob `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7`.

Observed behavior:
- Shipment invoice creation prevents duplicate PO/material pairs within a request, checks approved manufacturer eligibility, validates PO and PO line, prevents invoiced quantity exceeding ordered quantity, and freezes authoritative PO price, price UOM and currency onto invoice lines. It increments PO item quantity invoiced and updates PO linkage state in the same SaveChanges call.
- Billing sheet creation prevents a second billing sheet for the same shipment invoice, calculates due date where payment terms are unambiguous, saves the billing sheet, then invokes initial approvals in a separate call. This is a split persistence boundary: a failure after the first save can leave a saved billing sheet before approval initialization. Confirm whether Approval initialization itself is idempotent/recoverable and inspect current migration/data before designing a repair.
- Billing-sheet charge payment validates that selected charges exist, belong to one sheet, are unpaid, have currency and positive amount, and have no non-rejected payment already linked to the exact charge. It requires the billing sheet to be approved and executes a Serializable outer transaction. It creates one Payment per selected charge, linking each through `BillingSheetChargeId`; the same bank reference can be reused across distinct charges in a single batch.
- Tests in `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs`, blob `e172d90031e7d293e7bb6b5b3faa76090d2c77a7`, assert atomic rejection when one selected charge is missing, hold charges unpaid until configured payment approval completes, reject an unapproved billing sheet and permit one bank reference for multiple distinct charges.
- The generic `RecordPayment` path intentionally skips the generic duplicate-reference check for BillingSheet; do not report this alone as a defect. The dedicated charge-level identity is the important idempotency dimension. Confirm production DB constraints and every alternate caller before closing duplicate protection.

### 2.5 Receipt

Pinned source: `APP/Repository/InventoryProcurementRepository.Receiving.cs`, blob `76f424a63f57d8bfe0121d2a8eb5ef7827174eaf`; `APP/Repository/InventoryProcurementRepository.cs`, blob `063da660337f612f684c255640ff834b84c0eba4`; `APP/Repository/InventoryProcurementRepository.Memos.cs`, blob `386a1067e82a3b667681e4c5124c024dd3e8e1da`.

Observed behavior:
- When a StoreReceipt approval workflow exists, receipt submission announces approval and waits for the configured route.
- When none exists, `ReceiveAutomatically` checks the item ledger balance and can automatically approve/post the receipt; if the ledger is inconsistent, the entry stays in the receiving area.
- Posting writes the purchased item transaction log, sets the stock entry approved and updates available quantity. The code comments that the receipt, stock row and ledger are saved together; the exact all-path DB transaction/crash semantics remain to be tested against relational PostgreSQL.
- Memo payment/receipt flow has its own writer and calls the same automatic receipt method after save when approval is not pending. This is an alternate operational path that must be included in source-to-finance reconciliation.
- Operational receipt and shelf availability are not automatically AP recognition or proof of title transfer.

### 2.6 Payment and approval

Pinned source: `APP/Repository/PaymentRepository.cs`, blob `220ea3efa8b63ffae8ab70ed39b916adbc95907e`; `DOMAIN/Entities/Payments/Payment.cs`, blob `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; `docs/approvals.md`, blob `9aefac5bbaf7091e5fad855b1c1dd0629e639804`; `tests/APP.Tests/Repository/PaymentApprovalTests.cs`, blob `3fb506b9ba0840f026a73c7b033c2e92c807f8f7`.

Observed behavior:
- Payment stores amount, currency, payment date, method, reference, notes, recorder, polymorphic payable type/id, optional BillingSheetCharge link, Approved and Status, and approval rows. Payment methods include bank transfer, cheque, cash, card and other.
- Supported payable types include BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice. CustomerInvoice is an AR use of the same payment abstraction; reports must partition AR/AP and must not classify every Payment row as supplier AP.
- `RecordPayment` validates positive amount, reference, currency, payable existence, currency match and outstanding balance, and uses Serializable isolation when it owns the relational transaction. `ReviewPayment` rechecks outstanding balance before final approval.
- No workflow or an empty workflow auto-approves a Payment. This is intentional existing convention: documented in `docs/approvals.md` and asserted by `PaymentApprovalTests.RecordPayment_AutoApproves_WhenNoWorkflowConfigured`. The finance question is whether this generic convention is appropriate for external supplier disbursements; it is not a confirmed code defect. The application can enforce maker/checker only when a non-empty Payment workflow is configured.
- A Payment marked Approved is a system approval/effective payable record; the inspected model does not carry bank statement line ID, bank account, bank value date, beneficiary confirmation, payment batch or settlement match. Thus it is not proof that a transfer cleared.
- The generic duplicate-reference check excludes BillingSheet. Dedicated charge writer prevents another non-rejected payment for the same BillingSheetCharge; a test explicitly permits shared reference across multiple charges. The complete unique-key/DB-index story and all other callers remain unverified.

## 3. AP report source and limits

Pinned source: `APP/Repository/PaymentRepository.ReportData.cs`, blob `b0457f582cedc97df38ee84be7c4080296240318`.

Observed behavior:
- AP aging assembles lines from BillingSheet charges (supplier required), ShipmentInvoices (supplier and currency required, no-charge shortage make-up excluded) and PurchaseOrderInvoices (one row per charge).
- It aggregates only Approved Payment amounts by payable type, payable ID and currency.
- Missing supplier/currency records are excluded and surfaced as warnings; therefore AP report completeness depends on warnings being reviewed and cleared, not just a zero displayed balance.
- AR aging uses CustomerInvoice separately.
- This report is an operational aging projection over selected document sources. It is not a fully evidenced AP control account, supplier-statement reconciliation, GRNI register, supplier advance ledger, bank reconciliation or complete GL subledger.
- No standalone supplier advance/open-item entity or bank statement import/reconciliation route was identified in this targeted source search. This is a search limitation, not proof no integration exists elsewhere.

## 4. Confirmed, conditional and unresolved dispositions

| Topic | Current disposition |
|---|---|
| Requisition create/update/sourcing | Observed bounded lifecycle; no finance posting demonstrated |
| Supplier quotation UOM/AVL | Observed control in selected source; caller/config coverage open |
| PO invoice CRUD | Operational invoice-like object; external tax invoice and finance matching not proven |
| Shipment invoice | Quantity/price/UOM/currency frozen from PO; observed method |
| Billing sheet | Unique per shipment invoice; approval initialization is a separate save boundary |
| Charge payment | Exact-charge idempotency, serializable batch, approval gating, linked Payment row; tested in selected unit tests |
| Payment approval missing/empty | Intentional generic convention; finance policy suitability open |
| Receipt missing workflow | Intentional auto-approval convention; operational policy suitability open |
| Bank settlement evidence | Not found in selected payment model; full integration search open |
| Supplier advances / supplier credits | No complete source-to-open-item lifecycle established |
| AP aging | Source-derived report with warnings; not a reconciled GL subledger |

## 5. Remaining source inspection

- Inspect every controller route and call site for PO invoice, BillingSheet, shipment invoice, payment, memo and receipt.
- Inspect relational indexes, FKs, delete behavior, migrations and actual production configuration; InMemory unit tests do not prove PostgreSQL concurrency or transaction behavior.
- Search desktop, import, raw SQL, jobs, scheduled processes, support scripts and repair pathways.
- Inspect payment batch/statement integration and bank beneficiary master changes.
- Trace supplier advances, supplier refunds, debit/credit notes and supplier statement ingestion from every writer.
- Verify whether `PurchaseOrderInvoice` is used as an internal invoice/receiving summary or the legal supplier invoice for Entrance; customer process evidence and finance owner must confirm.
- Reconcile AP report warnings and source rows to Tally/AP control account using sanitized, read-only extracts.

## 6. Release position

Q02 improves source qualification but does not close FIN-R04. No source code was modified, no tests were executed, no production data was accessed, and no bank or tax filing action was taken. Keep FIN-D001, FIN-R02 X01–X06, FIN-R03 acceptance gates and FIN-R12 cutover holds intact.


## 2.7 Supplier beneficiary master and foreign-exchange configuration

Additional source pins:
- `APP/Repository/SupplierRelationshipRepository.Banking.cs`, blob `f841f14c9fe86ec9229dd3a7c011ed4d5347f284`.
- `API/Controllers/SupplierController.Banking.cs`, blob `458c1fedc22aad86e95d1c6d2f84dcb50478a949`.
- `DOMAIN/Entities/Procurement/Suppliers/SupplierCommercial.cs`, blob `504aaf71ca5275934050680bc293fd5da102e58d`.
- `INFRASTRUCTURE/Migrations/20260902121047_AddSupplierRelationshipManagement.cs`, blob `3fd1ccba7ae92a5c8fdefd4a94eb37874ed6150b`.
- `APP/Repository/PaymentRepository.Configuration.cs`, blob `e8b4ba71439c1225479780c3b965467b60fd6c5b`.
- `APP/Repository/PaymentRepository.Reports.cs`, blob `0e596230c07bfae3629c4b40ceea8acb8d813c14`.
- `DOMAIN/Entities/Currencies/ExchangeRate.cs`, blob `43c773c84c0ec00c3e7aabf184a5be83385563ab`.

### Supplier bank details — observed
- Supplier has a child collection of `SupplierBankDetail`; fields include bank, account name/number, SWIFT, IBAN, branch address and currency.
- API exposes GET/POST/PUT/DELETE under `/{supplierId}/bank-details`, all protected by `CanManageSupplierContracts`.
- Repository enforces same-supplier + account-number + currency duplicate checks; the migration adds a unique index on those three columns. This is identity uniqueness, not independent beneficiary verification.
- Create records `CreatedById`. Update checks supplier ownership and currency, applies new details and saves; the inspected method accepts `userId` but does not set `LastUpdatedById`, create a separate approval, record old/new bank details or require independent verification. Delete is soft-delete and records `LastDeletedById`.
- No bank-change cooling period, out-of-band supplier confirmation, dual approval, effective-dated beneficiary history, payment-time beneficiary snapshot or bank account verification evidence was demonstrated in these methods.

Disposition: supplier bank master exists; previous statement that no supplier bank-detail model was found is superseded. The remaining gap is change governance and proof that a payment goes to the independently verified, effective beneficiary. Treat this as a high-priority treasury/security policy gate, not proof that unauthorized changes have occurred.

### Exchange rates and cashflow conversion — observed
- ExchangeRate stores currency, decimal RateToBase and EffectiveDate.
- Setting base currency uses a Serializable transaction and unsets existing base flags before setting the chosen currency.
- AddExchangeRate validates positive rate, currency, base currency rate of 1 and rejects a duplicate currency/effective-date row at repository level. It records CreatedById but the selected method does not show a separate rate approval, source quotation, bid/ask direction, rate type or correction/reversal history.
- AP/AR aging and cashflow summary convert outstanding source-derived balances using the most recent rate effective on or before the report's as-of date. Missing rate is returned as a data-quality warning; the aging builder assigns zero rate to the affected line, which means report totals can be understated if users ignore warnings.
- These rates are reporting/base-currency conversions in the inspected path. They are not yet proven to be the authoritative transaction-date rates for supplier invoice recognition or settlement FX journals.

Required decision: define source and rate type, effective date/time/time zone, quote direction, precision, approval, correction/reversal, transaction vs reporting purpose and warning treatment. A report with missing FX rates must not be presented as complete.


## 2.8 Supplier credit, advances and payment-register boundary

See [Q05 supplier credit, advance and payment-register qualification](FIN-R04-Q05-supplier-credits-advances.md). Exact source pins and the bounded distinctions are recorded there. The existing Costing credit note is a customer-return document, not a supplier AP credit. No supplier-advance payable class was identified in the targeted payable dispatcher. The outgoing payment-register filter is every non-CustomerInvoice payment, not a supplier-only classification.
