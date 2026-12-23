# FIN-R04-Q07 — Alternate writers, database constraints and settlement evidence

Date: 2026-12-23. Research target: `desmond-latest`, baseline commit `a1aa0d92780d40d7f3f36086a50515d027f320e7` (merged PR #2210). Status: bounded source qualification. No live database inspection, no runtime tests in this tranche, no accounting-policy approval and no implementation authorization.

## 1. Scope and method

This pass follows the outstanding FIN-R04 requirement to qualify alternate writers, payment/receipt transaction boundaries, schema constraints, supplier bank details and settlement evidence. It reuses Q02–Q06 and inspects the exact current branch files listed below. Blob SHAs are source pins, not claims about deployed production binaries or live schema state.

## 2. Source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | PO invoice create/update/delete; billing-sheet create and charge-payment writer |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Payment recording/review and relational transaction behavior |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Four payable types and outstanding-balance calculation |
| `APP/Repository/PaymentRepository.Register.cs` | `bb798de2b042cd8ac007852537a3bc982a2fe985` | Register filtering and currency configuration |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment fields and payable enum |
| `INFRASTRUCTURE/Migrations/20260902065334_AddCashflowPayments.cs` | `346fdceb361bdfcb31c12a290ef4ceb911f75429` | Initial payment table and unique payable/reference index |
| `INFRASTRUCTURE/Migrations/20261025160000_AllowSharedBillingChargeReference.cs` | `e324b353808738c6fe455f7d3cf7cf41db14221d` | Partial unique index excludes BillingSheet payable type |
| `APP/Repository/InventoryProcurementRepository.Memos.cs` | `386a1067e82a3b667681e4c5124c024dd3e8e1da` | Memo payment flag and alternate stock-receipt creation |
| `APP/Repository/InventoryProcurementRepository.Receiving.cs` | `76f424a63f57d8bfe0121d2a8eb5ef7827174eaf` | Manual and automatic StoreReceipt posting |
| `APP/Repository/SupplierRelationshipRepository.Banking.cs` | `f841f14c9fe86ec9229dd3a7c011ed4d5347f284` | Supplier bank-detail CRUD |
| `DOMAIN/Entities/Procurement/Suppliers/SupplierCommercial.cs` | `504aaf71ca5275934050680bc293fd5da102e58d` | SupplierBankDetail fields |
| `API/Controllers/SupplierController.Banking.cs` | `458c1fedc22aad86e95d1c6d2f84dcb50478a949` | Bank-detail endpoint authorization |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Payment API permissions and routes |
| `APP/Repository/SupplierRelationshipRepository.Spend.cs` | `3107ce7710dc43d156fa06ca91d97248ff296bda` | Supplier spend reporting inputs and FX behavior |
| `docs/payment-register.md` | `f66bd2ce5565e749ebcbb68e8b30ca8a39349267` | Published payment register semantics |
| `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs` | `e172d90031e7d293e7bb6b5b3faa76090d2c77a7` | Charge-level validation and batch test cases |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Auto-approval and approval workflow test cases |
| `INFRASTRUCTURE/Context/ApplicationDbContext.cs` | `4bf05f3bb46b370f916518ac3cf889ab5a704fa9` | Payment and supplier-bank relationships/index configuration |

## 3. Payment identity and database constraints

The initial cashflow migration creates a unique index on `(PayableType, PayableId, Reference)`. The later `AllowSharedBillingChargeReference` migration replaces it with the same unique key filtered to `PayableType <> 0`. In the current enum, value 0 is BillingSheet.

Consequences:
- For non-BillingSheet payable types, the database unique key prevents the same reference being recorded more than once against the same payable. The filter is not status-based, so a rejected payment still occupies that reference identity unless a separately approved correction/removal policy applies.
- BillingSheet payments are deliberately excluded from that index because a single bank reference may cover several distinct charges on one sheet.
- The billing-sheet charge writer validates distinct charge IDs, verifies all charges belong to one approved sheet, rejects already-paid charges and charges with a non-rejected linked payment, and records a Payment with a `BillingSheetChargeId` for each charge. It uses a Serializable transaction when it owns the transaction. Existing tests cover batch atomicity, pending approval and reuse of one reference across distinct charges.
- The generic `RecordPayment` pre-check similarly excludes BillingSheet from payable/reference duplicate checking. The charge-specific identity is therefore essential. Do not reintroduce a global uniqueness rule that breaks shared-reference batches.
- The source migrations establish intended schema constraints, not proof that the production database has applied those migrations. Live migration state, constraint presence and concurrency behavior remain to be inspected in an authorized environment.

## 4. Transaction boundaries and alternate operational writers

### 4.1 Purchase-order invoice

`CreatePurchaseOrderInvoice` checks manufacturer eligibility, maps the request, derives due date from PO terms and saves. `UpdatePurchaseOrderInvoice` maps new request values onto the existing entity and saves; `DeletePurchaseOrderInvoice` soft-deletes it. The selected methods do not show an invoice-number uniqueness check, explicit finance maker/checker approval, immutable submitted snapshot, legal supplier invoice attachment/digest or three-way receipt match. This is a bounded method observation; DTO, middleware, all callers and live settings must be qualified before calling it a defect.

### 4.2 Billing sheet and payment

`CreateBillingSheet` saves the sheet and then initializes approvals in a separate repository call. A failure between those calls can leave a saved sheet without initialized approvals; confirm recovery/idempotency and existing production state before designing repair.

The charge-payment path wraps its batch in Serializable isolation when it owns the transaction and calls `RecordPayment` inside that transaction. The inner payment repository detects the current transaction and does not open a second one. It saves the individual Payment rows and the charge links/paid flags at the end of the outer operation. This is a coherent transactional design in the inspected path; PostgreSQL race/crash tests and the exact production provider/schema remain unqualified.

### 4.3 Memo alternate writer

`MarkMemoItemAsPaid` sets `MemoItem.PurchasedAt`, creates a StockEntry and saves through `InventoryCommit.Save`. It does not call `PaymentRepository.RecordPayment` and does not create a `Payment` row in the inspected method. Thus “paid” in this memo workflow is an operational purchase/receipt flag, not bank-settlement evidence or a supplier AP allocation. The later StoreReceipt approval/automatic posting changes stock availability, not proof of supplier invoice liability or cash settlement.

This path must be mapped to source receipts, supplier cash evidence and legacy/Tally records independently. Do not silently include it in Payment register or assume it is already represented in supplier spend.

### 4.4 Store receipt

When a StoreReceipt workflow is configured, the receipt is routed for approval. When no workflow exists, `ReceiveAutomatically` calculates the item ledger balance, creates automatic approval and posts the stock entry. The inspected method saves each receipt through `InventoryCommit.Save`. The method comment states receipt, stock row and transaction log commit together, but this tranche did not execute crash/failure tests or inspect live PostgreSQL transactions. This is operational stock evidence, not supplier AP recognition.

### 4.5 Raw SQL, imports and repair pathways

Focused repository searches for finance-specific `ExecuteSqlRaw`, `FromSqlRaw`, bulk procurement/payment import and bank-statement reconciliation did not identify a further P2P posting writer in the indexed results. Search coverage is not exhaustive and does not establish absence. The wider codebase contains raw SQL for unrelated production, stock and repair operations; each must be classified by source aggregate before a future all-writer audit can close X01. No live import/job/repair configuration or external integration credentials were inspected.

The separate `oryx-live-desktop` repository was not established as an independent financial database writer by this pass. Desktop DTO/API compatibility and every direct or offline persistence path remain an X02 obligation, not a negative finding.

## 5. Supplier bank details and bank settlement

Supplier bank details are maintained through CRUD endpoints protected by `CanManageSupplierContracts`. The entity stores bank name, account number/name, SWIFT, IBAN, branch address and currency. A filtered unique key exists for `(SupplierId, AccountNumber, CurrencyId)` on non-deleted records. This is a duplicate-record constraint, not bank-account ownership verification.

The inspected update method changes the account fields but does not set `LastUpdatedById`; no approval stage, effective-dated prior version, independent beneficiary callback, bank confirmation evidence or dual-control verification is present in the inspected CRUD path. Create records `CreatedById`. Do not conclude these controls are absent from all external processes; the repository/API path itself does not establish them.

The Payment entity stores amount, currency, date, method, reference, notes, recorder, payable type/id, optional billing-charge link and approval status. It has no supplier bank-detail ID, bank account, bank statement line, bank value date, beneficiary verification status, settlement batch or bank-match identity. Payment approval is therefore not evidence of cash leaving the bank.

No bank statement import/reconciliation lifecycle was established in the inspected payment API/entity/source paths. Bank statement capture, matching, unmatched/partial/duplicate bank lines, bank fees, reversals, beneficiary validation and payment execution remain explicit gaps.

## 6. Reporting boundary

The supplier spend summary selects approved payments linked to BillingSheet, ShipmentInvoice and PurchaseOrderInvoice. It is an approved operational outflow report, not a gross procurement/accrual report, supplier statement, AP ageing ledger or bank-cleared cash report. It uses an effective-dated exchange rate on or before PaymentDate; missing conversion generates a warning and contributes zero to the base-currency total. Consumers must treat the warning as an incomplete report, not a complete zero-valued line.

The Payment register's `IsReceipt=false` is every non-CustomerInvoice payable, not an exclusively supplier-scoped category. Supplier and customer payments share the Payment abstraction and must be partitioned by payable type/party.

## 7. Additional proposed acceptance scenarios

These are proposed, not executed:
- R04-O77: memo item marked PurchasedAt and stock received without a Payment row; supplier cash/AP reconciliation must surface the memo as a separate operational source, not invent bank settlement.
- R04-O78: approved Payment with no bank statement match; show approved-but-unsettled/unreconciled state, not bank-cleared cash.
- R04-O79: one bank reference allocated to multiple distinct BillingSheetChargeIds; accept when each charge is unique and unpaid, reject duplicate charge identity.
- R04-O80: rejected non-BillingSheet payment reuses the same payable/reference; enforce documented reference lifecycle and do not bypass the unique key silently.
- R04-O81: Payment workflow absent/empty; preserve current documented auto-approval behavior in source regression, while separately testing the future finance policy gate for supplier disbursement.
- R04-O82: supplier bank detail changed; require maker/checker, independent verification and before/after audit evidence before the account is eligible for payment.
- R04-O83: PO invoice is updated or soft-deleted after finance review; preserve immutable submitted evidence and require controlled correction/reversal once recognized.
- R04-O84: StoreReceipt auto-posts with no workflow; prove one stock/ledger effect under retries and crash recovery, and do not infer AP recognition.

## 8. Closure and gates

Q07 advances bounded source qualification but does not close:
- FIN-R02 X01–X06 or FIN-R03 X01–X06/A01–A04.
- Exhaustive alternate writer, raw SQL, desktop/offline, import, background job, repair and migration qualification.
- Production database migration state, unique constraints, transaction isolation and concurrency.
- Supplier bank verification, bank statements, payment execution and reconciliation.
- Finance-approved supplier invoice, credit, advance, tax, ownership and posting policies.
- Signed Tally export, AP control/open-item reconciliation and FIN-R12 cutover.

FIN-D001 remains binding and unchanged. Tally remains the financial system of record until signed FIN-R12 cutover. This document is a coding-agent research aid, not an implementation assignment or authorization.
