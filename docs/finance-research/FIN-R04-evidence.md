# FIN-R04 — Pinned source evidence and verification register

Date: 2026-12-23. Research-only. Target branch: `desmond-latest`. Research branch base: FIN-R03 merge commit `f89cd11a185bf0e46d45cec73ad734a75466ef38`.

## Research package baseline

| Artifact | Verified state |
|---|---|
| FIN-R02 consolidated closure | `docs/finance-research/FIN-R02-closure.md`, blob `5e4a6b3f47b63a590e7ba5cec934b1b695739ea6` |
| FIN-R02 individual event dispositions | `docs/finance-research/FIN-R02-event-disposition.md`, existing branch artifact |
| FIN-R03 architecture | `docs/finance-research/FIN-R03-architecture.md`, blob `69267f5efcc57a4b316ec7cadbcb36e03ded8bf0` |
| FIN-R03 ledger contract | `docs/finance-research/FIN-R03-ledger-contract.md`, blob `8dcada392d77ff9ec247581ffe688fa47fbe3826` |
| FIN-R03 event routing | `docs/finance-research/FIN-R03-event-routing.md`, blob `621e88027455c1d55e9c423a984ddb2074bd5415` |
| FIN-R03 posting oracles | `docs/finance-research/FIN-R03-posting-oracles.md`, blob `078ac3f61a034a0930cd45ea3a2254ed50d2ddc8` |
| FIN-R03 decision gates | `docs/finance-research/FIN-R03-decision-gates.md`, blob `f24f42c15e61cb5eec7059a4a9f60810a3527aef` |
| FIN-D001 | `docs/finance-research/FIN-D001-protected-fg-costing.md`, blob `2450f3a12c9eaa9540c8f2d6dda77b122610760b` |

FIN-R03 PR #2206 is merged to `desmond-latest`; merge commit `f89cd11a185bf0e46d45cec73ad734a75466ef38`. The target branch currently points to this verified commit at the time of this research. Recheck before PR creation/merge.

## Selected ORYX source files retrieved from desmond-latest

| Source | Blob SHA | Use and limits |
|---|---|---|
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Record/review payment path; selected methods only |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Payable total resolution for four polymorphic types |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment, approval, method and payable type model |
| `APP/Repository/InventoryProcurementRepository.Receiving.cs` | `76f424a63f57d8bfe0121d2a8eb5ef7827174eaf` | Selected receipt approve/reject and automatic receipt behavior |
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | Procurement/supplier/PO behavior; file is broad and not fully audited |
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrder.cs` | `60c742a3d7d5fe65876b2faef30a2d8c8941ca80` | Existing PO aggregate; selected schema evidence |
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrderInvoice.cs` | `aa39616db29f7ca0075d9235d8656abecd073bbc` | PO invoice, batch items and charges |
| `DOMAIN/Entities/PurchaseOrders/RevisedPurchaseOrder.cs` | `c21ba12d1f8fc77741093d4e43959048e5d85906` | PO revision entity; methods require full caller/transaction qualification |
| `APP/Services/Procurement/ShipmentInvoiceCreation.cs` | `98a85c704b787c98e65f560c9aaaf598222dd952` | Shipment invoice creation and price snapshot; prior SCM research pin |
| `APP/Services/Materials/SupplierPurchaseUnitPolicy.cs` | `1e94ffd8f728b3cbbedcc696755e7ce412790b77` | Supplier purchase unit normalization policy |
| `APP/Services/Materials/SupplierPurchaseUnitReadModel.cs` | `e5354d477028be1e3fe998bbe99d07207427c389` | Supplier unit display/read model |
| `docs/procurement-proforma-request.md` | `ff4c7b87c6945c503a5297d99c2ecc0b309778e2` | Existing PI request/verification context |
| `docs/purchase-order-recheck-approval-2026-10-23.md` | `0e4aa0973f4bbb36c1566f1958ae4bb918fde615` | Prior PO approval recheck evidence |

## Verified method-level observations

1. `Payment` is a polymorphic operational record with `PayableType` values BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice. It carries amount, currency, payment date/method/reference, payable identity, recorder, status and approval rows. The schema itself does not prove bank settlement.
2. `PaymentRepository.RecordPayment` uses a Serializable transaction for relational providers; validates positive amount, reference, currency, payable existence/totals, currency match and overpayment. It checks duplicate reference for non-BillingSheet payables only in the inspected method. It auto-approves when no Payment workflow or no workflow stages exist and logs the reason. This behavior needs policy/tenant-configuration qualification; do not call it a confirmed live control failure.
3. `PaymentRepository.Payables.GetPayableTotals` resolves totals from BillingSheet charges, ShipmentInvoice total, PurchaseOrderInvoice charges and CustomerInvoice amounts. This is a source-specific payable balance calculation, not proof that all supplier open items, credits, advances, allocations or bank evidence are covered.
4. `InventoryProcurementRepository.Receiving` posts a purchased item transaction and updates stock quantity when a receipt is approved. When no StoreReceipt approval workflow is configured, `ReceiveAutomatically` can automatically approve/post pending receipts. The comment and selected method state receipt, stock row and item transaction log save together through `InventoryCommit.Save`. Verify all entry points, configuration and database transaction semantics before asserting full atomicity.
5. `PurchaseOrderInvoice` includes batch items, charges and due date; the selected model does not by itself demonstrate invoice-line matching to exact accepted receipt slices or full AP subledger completeness.
6. Existing PO and procurement research SCM-11–15 contains prior source findings on quote/award, PO revisions, invoice creation, landed charges and matching. Reuse those records; do not duplicate their general inventories.

## Evidence not yet qualified

- All payment, invoice, receipt, GRN, billing-sheet, shipment, import, return, credit/refund, advance and settlement writers across API, desktop, jobs, raw SQL, imports, repairs and migrations.
- Database uniqueness/FK constraints and race behavior for source aliases, invoice numbers, payment references, allocations and partial quantities.
- Tenant-specific approval configuration and complete role/permission matrix.
- Exact bank statement import, payment instruction, beneficiary verification and reconciliation lifecycle.
- Actual supplier statements and sanitized customer process artifacts.
- Full live database behavior or execution tests; none were run in this tranche.

## External evidence to qualify

Use primary official accounting, legal and regulatory material in FIN-R04-Q03. IFRS IAS 2, IAS 21, IFRS 9 and applicable financial reporting standards may inform policy but do not establish that a particular standard or tax rule applies to Entrance. Ghana Revenue Authority, Customs/ICUMS and other competent primary authorities must be checked for current applicability and effective dates. Incoterms and contract terms require exact edition, named place and legal interpretation. No rate, threshold or statutory conclusion is made in this document.
