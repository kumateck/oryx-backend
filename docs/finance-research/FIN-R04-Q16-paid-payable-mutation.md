# FIN-R04-Q16 — Mutation and deletion of payables with existing Payments

Date: 2026-12-23. Baseline: `028ab3e328fe46cef96c6b1b8ce15de4dd907566` (Q15 merged). Status: bounded source qualification; research only.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | Update/delete PO invoice, billing sheet and shipment invoice methods |
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrderInvoice.cs` | `aa39616db29f7ca0075d9235d8656abecd073bbc` | PO invoice header and editable charge rows |
| `DOMAIN/Entities/PurchaseOrders/BillingSheet.cs` | `c37c1aec4435145c078c080568460f492a993300` | BillingSheet/charges and optional Payment collection |
| `DOMAIN/Entities/Shipments/ShipmentDocument.cs` | `015b3254b73fda526b5a855ce0b20221bdf117ea` | ShipmentInvoice totals, currency, PaidAt and due date |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Polymorphic PayableType/PayableId and optional charge link |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Payment records and approval lifecycle |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Payable totals resolved from current source documents |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Outstanding balance recalculated from current total less approved Payment |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP lines read current source documents and approved Payment sums |
| `INFRASTRUCTURE/Context/ApplicationDbContext.cs` | `4bf05f3bb46b370f916518ac3cf889ab5a704fa9` | Source query filters and Payment relationship constraints |
| `API/Controllers/ProcurementController.cs` | `910816592ace96b63acc03f9b4362298fdc598a8` | Exposed update/delete endpoints and permissions |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | Shared balance and pending-payment test definitions |

## Source-confirmed mutation behavior

### Purchase-order invoice

`UpdatePurchaseOrderInvoice` loads the invoice, rechecks approved manufacturer rules, maps the request onto the existing entity, records LastUpdatedById and saves. The inspected method does not check for pending or approved Payments before allowing changes to invoice charges/batch items. `DeletePurchaseOrderInvoice` sets DeletedAt/LastDeletedById and saves without checking Payments.

### Shipment invoice

`UpdateShipmentInvoice` prevents changes to no-charge make-up invoices and invoices with reported shipment discrepancies, rechecks approved manufacturer rules, maps the request and saves. It does not check whether shared Payments exist. `DeleteShipmentInvoice` has the same no-charge/discrepancy guards, then soft-deletes without checking Payments.

### Billing sheet

`UpdateBillingSheet` applies a review-state gate, maps the update request and saves. It does not check for existing Payment rows or charge-level Payment allocations. `AddChargesToBillingSheet` explicitly permits adding charges when the sheet is approved or Paid and marks additions as top-ups; this is a deliberate additional-charge path but the relationship to previously allocated Payments and the economic source obligation needs a controlled contract. `DeleteBillingSheet` soft-deletes without checking for Payments or charge allocations.

These are not hard deletes. The inspected source query filters hide soft-deleted PurchaseOrderInvoice, ShipmentInvoice and BillingSheet records from normal queries; the Payment filter hides only deleted Payment rows. The AP report builds lines by querying those source documents with normal filters and then joins approved Payment sums by PayableType/PayableId. Consequently, soft-deleting a payable can remove its AP line while the separate Payment row remains. No database FK exists from polymorphic Payment.PayableId to all payable types; the optional BillingSheetChargeId is a separate restricted FK.

## Accounting/control implication

Payment approval and source-document edit/delete are not equivalent to a posted immutable liability/settlement event. If an invoice amount/currency/source is changed after partial or full payment, PaymentBalanceQuery recomputes outstanding against the mutated total; this may create a different balance or apparent overpayment without a linked debit/credit/reversal event. If the source is soft-deleted, report visibility can disappear while Payment history remains. A top-up charge on an already paid billing sheet must be represented as a distinct source amount and not retroactively rewrite the paid obligation.

No production records were inspected. The research does not establish how often source mutations occur after payments or whether other UI/workflow controls prevent these API paths. The conclusions are bounded to the named repository methods and AP report path. Existing PaymentRepositoryTests cover balance math and pending-payment exclusion; they do not establish mutation/deletion lock behavior. No tests executed.

## Proposed acceptance scenarios — not executed

- R04-O128: update PO invoice charge amount/currency/batch lines after pending or approved Payment exists; preserve original payable snapshot and require controlled amendment/reconciliation.
- R04-O129: soft-delete PO invoice with pending/approved Payment; block or create linked reversal/retirement while retaining AP and Payment history.
- R04-O130: update shipment invoice total after partial/approved Payment; recompute only through a controlled amendment and expose resulting over/underpayment explicitly.
- R04-O131: soft-delete shipment invoice with Payment rows; prevent disappearance of AP source line and preserve payment allocation/reversal trace.
- R04-O132: update/delete BillingSheet with charge-level Payment rows or add a top-up after Paid; preserve charge-to-payment allocations and represent top-up as a separately controlled obligation.

## Gates

- Q16-G01: Finance/product owner defines immutability and amendment rules once a payable has any pending/approved Payment.
- Q16-G02: determine whether source edits after Payment should create a new payable revision, debit/credit adjustment or linked reversal; preserve original approved amounts.
- Q16-G03: define deletion policy for payables with Payment history and ensure AP reports cannot silently omit a paid/part-paid source.
- Q16-G04: define top-up billing-sheet semantics, allocation priority and approval when prior charges are already paid or partially paid.
- Q16-G05: obtain sanitized mutation histories and supplier statement/Tally evidence to quantify exposure.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
