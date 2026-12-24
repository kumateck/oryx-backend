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


## FIN-R04-Q02 source qualification addendum

Additional exact source pins:
| Source | Blob SHA | Qualified use |
|---|---|---|
| `APP/Repository/InventoryProcurementRepository.Requisitions.cs` | `67e6cd3ee34a3158642a1c3702460f8dbca58b64` | Requisition lifecycle and trusted/open-market sourcing |
| `APP/Services/Materials/SupplierQuotationPriceRecorder.cs` | `1413a171bde454639950e33eb738876718741175` | AVL, quote UOM and partial response controls |
| `APP/Repository/InventoryProcurementRepository.Memos.cs` | `386a1067e82a3b667681e4c5124c024dd3e8e1da` | Trusted vendor memo and alternate receipt path |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP/AR aging source assembly and exclusions |
| `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs` | `e172d90031e7d293e7bb6b5b3faa76090d2c77a7` | Charge payment atomicity and shared-reference test cases |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Auto-approval convention and approval recheck tests |
| `docs/approvals.md` | `9aefac5bbaf7091e5fad855b1c1dd0629e639804` | Repository-wide missing/empty workflow convention |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Payment routes and permissions |
| `API/Controllers/ProcurementController.cs` | `910816592ace96b63acc03f9b4362298fdc598a8` | Procurement invoice routes and permissions |

Clarifications:
- Payment auto-approval with no/empty workflow is intentional and documented/tested; suitability for supplier disbursements remains a finance control decision, not a confirmed software defect.
- Generic BillingSheet duplicate-reference checking is skipped because the dedicated route enforces charge-level idempotency and allows a shared bank reference across distinct charges. The test explicitly proves the shared-reference case. Verify DB constraints and all other callers before closure.
- BillingSheet creation saves the document before calling approval initialization, creating a split failure boundary that requires recovery/idempotency qualification.
- PO invoice create/update methods establish an operational object with PO, batch and charge data; legal supplier tax invoice verification and exact receipt matching are not proven by these methods.
- AP aging aggregates approved operational Payment rows across BillingSheet, ShipmentInvoice and PurchaseOrderInvoice. It excludes malformed source rows with warnings and is not bank reconciliation or GL AP control reconciliation.

## FIN-R04-Q03 statutory source pins
- GRA VAT Administrative Guidelines for Act 1151, GRA/AG/25/002, issued 31 Dec 2025: https://gra.gov.gh/wp-content/uploads/2026/01/VAT-Guidelines-for-VAT-ACT-1151.pdf
- GRA VAT page and 2026 reform notice: https://gra.gov.gh/domestic-tax/tax-types/vat/
- GRA VAT withholding page: https://gra.gov.gh/domestic-tax/tax-types/vat-withholding/
- GRA WHT page: https://gra.gov.gh/domestic-tax/tax-types/withholding-tax/
- GRA import VAT page: https://gra.gov.gh/domestic-tax/tax-types/vat-on-imports-and-exports/
- Ghana BRR portal summary of Companies Act 2019 (Act 992), s127: https://www.brr.gov.gh/search_detail.php?indexes_id=NTQ3Ng%3D%3D~The+Companies+Act,+2019+(+ACT+992)+~108~53

A material inconsistency was identified: GRA's Act 1151 administrative guideline (31 Dec 2025) describes 7% VAT withholding and 8% residual taxable value, while the GRA VAT withholding web page still contains a 5.5% residual and legacy Act 870 references. Do not configure residual percentages until tax owner confirms current implementation and payer appointment status.


## FIN-R04-Q02 additional treasury source pins

| Source | Blob SHA | Finding |
|---|---|---|
| `APP/Repository/SupplierRelationshipRepository.Banking.cs` | `f841f14c9fe86ec9229dd3a7c011ed4d5347f284` | Supplier bank-detail CRUD; update has no explicit approval/version/LastUpdatedBy write in selected method |
| `API/Controllers/SupplierController.Banking.cs` | `458c1fedc22aad86e95d1c6d2f84dcb50478a949` | All bank-detail routes use CanManageSupplierContracts |
| `DOMAIN/Entities/Procurement/Suppliers/SupplierCommercial.cs` | `504aaf71ca5275934050680bc293fd5da102e58d` | SupplierBankDetail fields and bank-account request/DTO |
| `INFRASTRUCTURE/Migrations/20260902121047_AddSupplierRelationshipManagement.cs` | `3fd1ccba7ae92a5c8fdefd4a94eb37874ed6150b` | Unique supplier/account/currency index |
| `APP/Repository/PaymentRepository.Configuration.cs` | `e8b4ba71439c1225479780c3b965467b60fd6c5b` | Base currency and exchange-rate create/read behavior |
| `APP/Repository/PaymentRepository.Reports.cs` | `0e596230c07bfae3629c4b40ceea8acb8d813c14` | AP/AR aging and cashflow report conversion |
| `DOMAIN/Entities/Currencies/ExchangeRate.cs` | `43c773c84c0ec00c3e7aabf184a5be83385563ab` | RateToBase + EffectiveDate schema |

The earlier "no supplier bank details" search inference is corrected: the model and CRUD routes exist. No dedicated bank statement import/reconciliation writer was found in the targeted code search. Bank master CRUD is not proof of beneficiary verification or settlement.


## FIN-R04-Q05 supplier-credit and advance qualification

Additional source pins:
| Source | Blob SHA | Qualification |
|---|---|---|
| `APP/Services/Costing/CreditNoteService.cs` | `08233a7aacb3a176c73dd50c3044f5ff73183688` | Customer sales-return/rework credit note service |
| `DOMAIN/Entities/Costing/CreditNote.cs` | `f48ba03b7007e2aeee52fffbb181903fd7d5a41d` | CreditNote belongs to CustomerId |
| `API/Controllers/CreditNoteController.cs` | `350285816b894706efaf7588ec00fd4bc101b6a2` | Costing customer-return API |
| `docs/credit-notes.md` | `437ab4ba450be990c1afb695f970ff02950d50e0` | Customer credit note does not affect stock or customer outstanding balance |
| `APP/Repository/PaymentRepository.Register.cs` | `bb798de2b042cd8ac007852537a3bc982a2fe985` | IsReceipt=false includes every non-CustomerInvoice payable |
| `DOMAIN/Entities/Payments/PaymentRegister.cs` | `873a527ca8b2312bb6285445ea2d8e4a304ad2e0` | Register response shape |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Four supported payable types; no supplier advance |
| `APP/Repository/SupplierRelationshipRepository.Spend.cs` | `3107ce7710dc43d156fa06ca91d97248ff296bda` | Supplier spend is approved payment outflow, not AP accrual or bank settlement |

Disposition:
- Customer credit note is not a supplier credit; no supplier-credit entity/allocation found in targeted search.
- No supplier-advance payable class or advance allocation lifecycle found in targeted payment dispatcher.
- Outgoing payment register includes every non-AR payable; it is not supplier-only.
- Supplier spend report is paid outflow and can understate base totals when FX warnings are ignored.


## FIN-R04-Q06 event crosswalk baseline

Q06 maps inherited R02 events E001–E017 to R03 route classes and Q02–Q05 source observations. It explicitly preserves the distinction between operational events, supplier legal invoices, AP obligations, payment approvals, bank settlement, supplier credits and advances. It does not close FIN-R03 X01–X06/A01–A04 or authorize posting.


## FIN-R04-Q07 alternate writer and settlement evidence

Q07 adds exact pins for ProcurementRepository, PaymentRepository, payment and supplier-bank models/controllers, cashflow and shared-reference migrations, memo and StoreReceipt writers, supplier spend and existing tests. It qualifies the memo `PurchasedAt` path as an operational receipt flag that does not create a Payment row, confirms the filtered non-BillingSheet payment-reference index, and separates Payment approval from bank settlement. Q07 also records the bounded supplier-bank CRUD control limitations and the still-open raw SQL/import/desktop qualification. No production schema or live database was inspected.


## FIN-R04-Q08 historical cutoff reverification

Q08 reverified FIN-R02 F01 against current `desmond-latest` source. `GetApLines` / `GetArLines` do not apply their `asOf` argument to source-document selection; `LoadPaymentSums` sums currently approved payments without a PaymentDate or historical approval cutoff. Current invoice void state is also used rather than historical state. The inspected AP aging test covers FX conversion only, not temporal cutoff. Treat historical AP/AR aging and cashflow as not audit-grade until temporal policy, event history and regression tests are approved and completed. See Q08 for exact pins.


## FIN-R04-Q09 legacy PaidAt alternate writer

Q09 identifies two active Procurement API endpoints (single and bulk) that set `ShipmentInvoice.PaidAt` and associated `BillingSheet.Status` without creating Payment rows. The current ShipmentInvoice balance, AP aging and supplier spend paths instead derive paid amounts from approved Payment rows. This can produce an operational “paid” state with a full Payment-derived outstanding balance. The mismatch is source-confirmed; production use and data impact are unknown. Do not backfill Payment from PaidAt without independent amount/currency/bank/Tally evidence.


## FIN-R04-Q10 store-item vendor P2P

Q10 identifies a separate ItemShipmentInvoice / ItemBillingSheet / ItemBillingSheetCharge path whose party is Vendor rather than Supplier. ItemShipmentInvoice.PaidAt and ItemBillingSheetCharge.Paid are written without Payment rows; the current Payment payable dispatcher, AP report and supplier spend report do not include these store-item vendor aggregates. The party mapping, actual cash/bank/Tally evidence and opening-item treatment remain unqualified. Do not merge Vendor and Supplier identities or backfill Payment from flags alone.


## FIN-R04-Q11 store memo and ItemGRN evidence

Q11 qualifies R02 E029–E030 store procurement evidence. `MarkMemoItemAsPaid` sets PurchasedAt, creates a StockEntry and routes StoreReceipt approval but does not create a Payment row or bank evidence. `Memo.Paid` is derived from all child PurchasedAt flags. ItemGRN contains supplier, invoice number and quantity received only; it is receipt evidence, not a valued AP document. Memo, GRN, shipment invoice and billing sheet may alias the same economic purchase and must not create duplicate AP/inventory/cash effects.


## FIN-R04-Q12 service-provider memo paid flag

Q12 revalidates R02 E073–E074. `ServiceMemoRepository.MarkServiceMemoAsPaid` sets only Boolean Paid for Issued or Completed memos; it does not create Payment rows or bank/withholding evidence. The controller permission pair is ViewMemo + CreatePurchaseOrder, not a treasury settlement record. The older Oct 22 repair note says Issued-only, while current code permits Issued or Completed. See Q12 exact pins; no production memo rows were inspected.


## FIN-R04-Q13 — service proforma-to-memo value lineage

Q13 source pins:
- `ServiceProformaInvoice.cs` `871c4da76ba99bdfef84180726d6b128cc5f6ac1`; request/response contracts `ServiceProformaInvoiceRequests.cs` `284f8e053eb476d4e8ca24e53926800a018303f7`.
- `ServiceProformaInvoiceRepository.cs` `780c295f329c87aa7ce6682bd6aa50576a6a5a6e`; controller `ServiceProformaInvoiceController.cs` `e1c7c5150414c9cf82a767e158de7b4036f6526d`.
- `ServiceMemoRequests.cs` `7e796d8b3f1d53c6c8d34844c0f8a15195270e55`; `ServiceMemoRepository.cs` `67fadc3f47b1d433c05394f86b90f27b33f3abd4`; mapper `OryxMapper.cs` `43fc0962c68a7bb9f5e50652d1d635ea67f3b181`.
- `JobOrderExecution.cs` `87f5fcd46ebc9924df0ad9fce2cc026e2930e648`; `JobOrderRepository.cs` `cb8cce762ad9488b158e978464a8be4ab3356715`; controller `JobOrderController.cs` `ca4a31502a2027c851a8794e5a8a1a69ed6f8368`.
- `ServiceWorkflowIntegrityTests.cs` `779d3162ed92b71a2924dc8619739242fd476b19`; `ServicePermissionTests.cs` `72ad723fa2f131e41315da3afa26fa0c0f5e4eef`; `docs/approvals.md` `9aefac5bbaf7091e5fad855b1c1dd0629e639804`.

Q13 confirms that a service memo requires an approved proforma and matching selected quotation/provider, but caller-supplied memo agreed amounts are not compared with the approved proforma's service charge/item totals. This is a missing reconciliation check in the inspected path; legitimate scope/acceptance variance is possible and the policy is unresolved. Proforma response can auto-approve when no workflow exists; this is not finance approval. Email failure after request persistence is swallowed. Execution completion, supervisor verification and requester acceptance capture operational service facts but do not create AP or Payment in the inspected path. Five proposed cases R04-O110–O114; no tests executed.


## FIN-R04-Q14 — legacy payment writer boundary
Exact source pins and bounded findings are recorded in [Q14](FIN-R04-Q14-legacy-payment-writers.md). Shared Payment has four payable types and approved Payment rows alone feed shared balances/AP reports. Distinct ItemShipmentInvoice/ItemBillingSheetCharge, Store Memo/MemoItem and ServiceMemo paid markers are written directly without creating shared Payment rows. The item charge writer permits a partial subset update; item invoice PaidAt can be overwritten. Store memo item purchase creates a StockEntry; service memo sets an operational Paid flag. Eight proposed cases R04-O115–O122. Tests not executed; targeted search is not an exhaustive writer inventory.


## FIN-R04-Q15 — generic ShipmentInvoice PaidAt divergence

Q15 source pins: ProcurementRepository `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7`; ProcurementController `910816592ace96b63acc03f9b4362298fdc598a8`; IProcurementRepository `94d73cfced72e65e7e61e881cccd1f9cec8dc1df`; ShipmentDocument model `015b3254b73fda526b5a855ce0b20221bdf117ea`; DTO `505d00f79fa814370baa87b51418246dec973fec`; shared payable resolver `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a`; report data `b0457f582cedc97df38ee84be7c4080296240318`; balance query `bb2812445b7090918ff1f5ce78ac0951405d4b16`; R02 event register `5882f7e605fbde0dc9b819a243067811825c1341`.

Q15 expands existing FIN-R02 E103. Single/bulk MarkShipmentInvoiceAsPaid writes PaidAt and linked BillingSheet.Status=Paid without creating Payment. Critically, this is the same ShipmentInvoice model supported by PayableType.ShipmentInvoice (unlike Q14's separate ItemShipmentInvoice). AP and balance reports subtract approved Payment rows only, so legacy PaidAt can coexist with full outstanding balance; approved Payment can also coexist with null PaidAt. Bulk writer does not verify all IDs exist or provide per-item results. Five proposed cases O123–O127; no tests executed.


## FIN-R04-Q16 — payable mutation and deletion after payment

Q16 source pins: ProcurementRepository `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7`; PurchaseOrderInvoice `aa39616db29f7ca0075d9235d8656abecd073bbc`; BillingSheet `c37c1aec4435145c078c080568460f492a993300`; ShipmentInvoice `015b3254b73fda526b5a855ce0b20221bdf117ea`; Payment `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; PaymentRepository `220ea3efa8b63ffae8ab70ed39b916adbc95907e`; payable resolver `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a`; balance query `bb2812445b7090918ff1f5ce78ac0951405d4b16`; report data `b0457f582cedc97df38ee84be7c4080296240318`; ApplicationDbContext `4bf05f3bb46b370f916518ac3cf889ab5a704fa9`; ProcurementController `910816592ace96b63acc03f9b4362298fdc598a8`.

The inspected update/delete methods for PurchaseOrderInvoice, ShipmentInvoice and BillingSheet do not check for existing Payment rows. Their soft-delete query filters hide the source records from normal AP source queries while Payment rows have separate persistence; AP lines use current source totals and approved Payment sums. BillingSheet top-up charges can be added after approval/Paid, requiring distinct obligation/allocation policy. Five proposed cases O128–O132; no tests executed.


## FIN-R04-Q17 — supplier beneficiary controls

Q17 exact pins: SupplierCommercial `504aaf71ca5275934050680bc293fd5da102e58d`; Supplier `d14e61e4ed8a2a8d3dc6ff30812cfa50bff05274`; SupplierRelationshipRepository.Banking `f841f14c9fe86ec9229dd3a7c011ed4d5347f284`; SupplierController.Banking `458c1fedc22aad86e95d1c6d2f84dcb50478a949`; supplier relationship migration `3fd1ccba7ae92a5c8fdefd4a94eb37874ed6150b`; Payment `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; PaymentController `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b`; ApplicationDbContext `4bf05f3bb46b370f916518ac3cf889ab5a704fa9`.

Supplier bank details support CRUD and duplicate account/currency checks, but inspected entity/schema lacks verified/approved/effective/version fields. Update changes the existing row; delete soft-deletes. All GET/POST/PUT/DELETE routes use CanManageSupplierContracts and GET returns full account number. Payment has no supplier bank-detail FK or beneficiary snapshot. Five proposed cases O133–O137; no tests executed. External bank portal/manual treasury controls not qualified.


## FIN-R04-Q18 — supplier-return, internal-return and GRN boundary

Q18 exact pins: ItemGrn model `a840dc3fc5474c9d8e37f96e64ee75c44b6f3855`; request `089cc079b5b2d70a352dfc49c74d5218ab533711`; repository `8847cec6d1e621c2fab2ccc7934939c39c402c0f`; controller `87f67bc4257b92c5fff97994c1b0262a92b7f840`; migration `4a273e118bb283a5eeefddf7e9d4f308a965d135`; MaterialReturnNote `c5e1c714307de7bf09c511ebb1f103d2fcf23a2a`; ProductionScheduleRepository `d64f1eb84dca4fb48d7d048987bed534a44d08ea`; ProductionFullReturn `63de6e2e71de2ddfe824d2538ba7965fdca75fc9`; leftover receipt `057d3f0503a04a7f0b78b6265b84330e56b15f35`; full-return receipt `d1044a9a8718697dacfb7bb9e8a92f6098cb93de`; RecoverableItemReport `7d5910e0fe629158e27ee930b0cb7fb457fd5b7b`; repository `8e36d69acf3392db96ec53dc5039a6bb956fdca7`; Payment `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; payable resolver `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a`.

ItemGrn is receipt metadata (item, supplier, invoice number, quantity); create/update/soft-delete do not link or reconcile the GRN with a supplier credit, payment or stock-return document. MaterialReturnNote and RecoverableItemReport are internal production/store returns, not supplier-return or AP-credit records. Targeted supplier-return/credit/refund search yielded no source paths; this is bounded, not exhaustive. Five proposed cases O138–O142; no tests executed.


## FIN-R04-Q19 — receipt-to-invoice matching and parallel payable identity

Q19 exact pins: ShipmentInvoiceCreation `98a85c704b787c98e65f560c9aaaf598222dd952`; CreateShipmentInvoice request `64c926f753a29c03481f60a94d475b586372f123`; ShipmentDocument model `015b3254b73fda526b5a855ce0b20221bdf117ea`; ProcurementRepository `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7`; CreatePurchaseOrderInvoice request `8eb86384377e542b2f7c2a2311a517ee5d04e2d3`; PurchaseOrderInvoice `aa39616db29f7ca0075d9235d8656abecd073bbc`; Payment `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; payable resolver `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a`; StoreReceipt path `76f424a63f57d8bfe0121d2a8eb5ef7827174eaf`; ProcurementController `910816592ace96b63acc03f9b4362298fdc598a8`; ShipmentInvoiceCreationTests `73eeedb267a98841e43733e03e4b1f72b3728e98`; fixture `49b2a40490a462cbe7047039f565fea06d611ea1`.

ShipmentInvoiceCreation checks PO cumulative quantity and freezes PO price but accepts caller-supplied ReceivedQuantity without querying independent receipt evidence; tests seed PO/request, not a StoreReceipt/GRN. StoreReceipt, ShipmentDocument and ShipmentDiscrepancy are separate evidence routes. PurchaseOrderInvoice, ShipmentInvoice and BillingSheet are distinct payable resolver types; their economic relationship remains unconfirmed. Five proposed cases O143–O147; no tests executed.


## FIN-R04-Q20 — supplier statement reconciliation and AP control

Q20 exact pins: PaymentRepository.ReportData `b0457f582cedc97df38ee84be7c4080296240318`; PaymentRepository.Reports `0e596230c07bfae3629c4b40ceea8acb8d813c14`; PaymentBalanceQuery `bb2812445b7090918ff1f5ce78ac0951405d4b16`; PaymentRepository.Payables `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a`; Payment `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; PaymentReports `873c9a9f51d32d192b876800011389198e34b54c`; SupplierRelationshipRepository.Spend `3107ce7710dc43d156fa06ca91d97248ff296bda`; SupplierPerformance DTO `22215217ee986b0bad0e2a9a4b2e36dce0b67cff`; PaymentController `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b`; SupplierController.Performance `edcdeb4b6252209bf30bda9217292442747db355`; IPaymentRepository `bbb5c7f76ea4d30f63659722f1f09e64e0a9a913`; ISupplierRelationshipRepository `cb702dc574313984aba82c5da28b29f57451d4e5`; PaymentRepositoryTests `d9d8f2b8015336a5b8950805645beea26b694333`; payment-register doc `f66bd2ce5565e749ebcbb68e8b30ca8a39349267`.

AP aging reads BillingSheet charges, ShipmentInvoices and PurchaseOrderInvoice charges, offset by approved Payment sums. The inspected asOf date does not constrain source-document dates or PaymentDate in GetApLines/LoadPaymentSums, so later approved payments may affect historical balances. Supplier spend summary reports approved payment outflows for three payable classes and does not reconcile supplier statement invoices/credits/opening balances. Missing FX rate warnings coexist with zero base conversion; payable balances clamp overpayment to zero. Seven proposed cases O148–O154; no tests executed.


## FIN-R04-Q21 — payment approval versus bank settlement

Q21 exact pins: PaymentRepository `220ea3efa8b63ffae8ab70ed39b916adbc95907e`; PaymentRequests `0b6dfb062acfc97a2bcf08eb1d61aa5c7948fe73`; Payment `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; PaymentApprovalQueue `590c28d8bbd09583ed375c93fcae0461cc2347e5`; PaymentController `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b`; AddCashflowPayments migration `346fdceb361bdfcb31c12a290ef4ceb911f75429`; LinkBillingSheetChargePayments migration `44d4a9eb961289b3f0b8edb945e77eceadf1f169`; PaymentApprovalTests `3fb506b9ba0840f026a73c7b033c2e92c807f8f7`; BillingSheetChargePaymentTests `e172d90031e7d293e7bb6b5b3faa76090d2c77a7`; payment-register doc `f66bd2ce5565e749ebcbb68e8b30ca8a39349267`.

Payment approval makes a Payment financially effective for AP balance reduction. The inspected Payment record/request/schema contain no bank transaction ID, statement line, bank value/clearing date, settlement state or method-specific evidence reference. Therefore internal approval is not independently evidenced external settlement. Seven proposed cases O155–O161; no tests executed.


## FIN-R04-Q22 — billing-sheet charge allocation

Q22 exact pins: ProcurementRepository `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7`; PaymentRepository `220ea3efa8b63ffae8ab70ed39b916adbc95907e`; PaymentBalanceQuery `bb2812445b7090918ff1f5ce78ac0951405d4b16`; PaymentRepository.Payables `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a`; Payment `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; MarkBillingSheetChargePaymentsRequest `4345f03d3f2adccd1176f0ab68bd00376aff5fe9`; LinkBillingSheetChargePayments migration `44d4a9eb961289b3f0b8edb945e77eceadf1f169`; BillingSheetChargePaymentTests `e172d90031e7d293e7bb6b5b3faa76090d2c77a7`; PaymentRepositoryTests `d9d8f2b8015336a5b8950805645beea26b694333`; services doc `31432d7c407b476830d4bca4af5a4e2ea9c91733`.

Dedicated charge writer creates one full-amount Payment per charge and links BillingSheetChargeId; generic RecordPayment can create parent-level BillingSheet Payment without charge link. PaymentBalanceQuery aggregates approved payments by parent payable/currency, not charge. Thus a parent-level payment can reduce sheet outstanding without proving which charge it settles; charge-level duplicate checks only find linked payments. Seven proposed cases O162–O168; no tests executed.


## FIN-R04-Q23 — StoreReceipt auto-approval and batch posting

Q23 exact pins: InventoryProcurementRepository `063da660337f612f684c255640ff834b84c0eba4`; Memos `386a1067e82a3b667681e4c5124c024dd3e8e1da`; Receiving `76f424a63f57d8bfe0121d2a8eb5ef7827174eaf`; StockEntry `453b6ba097f20724e16d5510de32720199a6612a`; DirectApprovalTypes `6a5f42ac680fff3731aea89d129b5e84c3cbb20a`; DirectApprovals `29350304876436ef450e5e9689fb6c16666aaff4`; InventoryCommit `cb7aaf028d48997e7d023f5ebfa92ee2c26b40fd`; tests InventoryReceiving `15be74c122e5448140a436f7af15c40820eb571b`, Access `eacb3929e09787e6a3e145c47383685d88bb0545`, Concurrency `96a51d6213d0f7d5b5d919deeebf25556781b853`.

Without a StoreReceipt workflow, DirectApprovals writes a system auto-approval log and receipt posting is invoked. Bulk UploadStockItems persists the batch then processes each receipt separately; ledger failures are skipped and per-row saves are separate, while the method returns Success without itemized outcomes. MarkMemoItemAsPaid persists PurchasedAt and StockEntry before automatic posting; a subsequent ledger-blocked auto-post can leave the memo marker saved while stock remains pending. Explicit approval tests exist, but the automatic loop/bulk partial-success path was not covered by inspected tests. Five proposed cases O169–O173; no tests executed.


## FIN-R04-Q24 — supplier tax identity and withholding settlement

Q24 exact pins: Supplier `d14e61e4ed8a2a8d3dc6ff30812cfa50bff05274`; SupplierCommercial `504aaf71ca5275934050680bc293fd5da102e58d`; PurchaseOrderInvoice `aa39616db29f7ca0075d9235d8656abecd073bbc`; CreatePurchaseOrderInvoiceRequest `8eb86384377e542b2f7c2a2311a517ee5d04e2d3`; BillingSheet `c37c1aec4435145c078c080568460f492a993300`; CreateBillingSheetRequest `6db7f1089592e8572009b32b537bb9cb5d2afd04`; ShipmentDocument `015b3254b73fda526b5a855ce0b20221bdf117ea`; CreateShipmentDocumentRequest `64c926f753a29c03481f60a94d475b586372f123`; Payment `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; PaymentRequests `0b6dfb062acfc97a2bcf08eb1d61aa5c7948fe73`; Ghana tax research Q03 `33753b8dce7be5aa2bddc852ead0b623f64a4fe8`; PaymentRepository.Payables `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a`; PaymentBalanceQuery `bb2812445b7090918ff1f5ce78ac0951405d4b16`.

The inspected supplier, payable and Payment contracts do not expose tax identity, line tax components, gross/net remittance, WHT liability, retention or certificate/remittance fields. Q03 statutory applicability/rate conflicts and tax-owner approval remain open. Seven proposed cases O174–O180; no tests executed.


## FIN-R04-Q25 — Payment no-workflow auto-approval

Q25 exact pins: PaymentRepository `220ea3efa8b63ffae8ab70ed39b916adbc95907e`; PaymentController `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b`; Payment `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; PaymentRequests `0b6dfb062acfc97a2bcf08eb1d61aa5c7948fe73`; PaymentApprovalTests `3fb506b9ba0840f026a73c7b033c2e92c807f8f7`; payment-register doc `f66bd2ce5565e749ebcbb68e8b30ca8a39349267`; approvals guide `9aefac5bbaf7091e5fad855b1c1dd0629e639804`.

RecordPayment immediately sets Approved when Payment workflow is missing or has zero stages, logs a system reason without a human approver, and the approved row reduces AP/AR balances. Configured stages instead create Pending rows; final approval rechecks current outstanding, but a recorder named on the open stage can approve their own payment ([RV01-C03](FIN-REVIEW-01-corrections.md)). One shared workflow applies to CustomerInvoice receipts and outgoing P2P payments. Existing tests explicitly assert auto-approval; tests were not run. This is intentional generic behavior whose supplier-disbursement suitability remains unresolved. Q25 adds five cases O181–O185 and carries Q07-G08/Q14-G07.


## FIN-R04-Q26 — partially linked PO mutation and cancellation

Q26 exact pins: ProcurementRepository `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7`; PurchaseOrder `60c742a3d7d5fe65876b2faef30a2d8c8941ca80`; RevisedPurchaseOrder `c21ba12d1f8fc77741093d4e43959048e5d85906`; ProcurementController `910816592ace96b63acc03f9b4362298a8`; ShipmentInvoiceCreation `98a85c704b787c98e65f560c9aaaf598222dd952`; ShipmentDocument `015b3254b73fda526b5a855ce0b20221bdf117ea`; MaterialPipelineQuery `7ca1b271ac4f113344a343c89df451ab9bd3d09b`; MaterialPipelineQueryTests `108c52f4bb22e5fc38c46cc1dc9904d62136b20c`; ShipmentInvoiceCreationTests `73eeedb267a98841e43733e03e4b1f72b3728e98`.

ShipmentInvoiceCreation increments PO line QuantityInvoiced and sets PartiallyLinked until every line is fully invoiced. Update/revise/delete guards reject only Linked, so PartiallyLinked POs remain mutable; line quantity revisions do not check QuantityInvoiced, and RemoveItem deletes the line. CancelPurchaseOrder sets Cancelled without inspected downstream invoice/receipt/payment checks. MaterialPipelineQuery excludes Cancelled/Revised POs. Six proposed cases O186–O191; no tests executed.


## FIN-R04-Q27 — payment rejection, retry, reversal and payable integrity

Baseline: `33d42aa0d210247f469d31df99e2e89011a9fb3c`; Q26 partially linked PO lifecycle is present on target. Exact source pins:
| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment state and payable identity |
| `DOMAIN/Entities/Payments/PaymentRequests.cs` | `0b6dfb062acfc97a2bcf08eb1d61aa5c7948fe73` | Record/review contracts |
| `DOMAIN/Entities/Payments/PaymentDtos.cs` | `709d9763f44ee1b2adf93752e2f5a09b7a780920` | Detail DTO |
| `DOMAIN/Entities/Payments/PaymentRegister.cs` | `873a527ca8b2312bb6285445ea2d8e4a304ad2e0` | Register state filters |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Record/review state transitions and duplicate query |
| `APP/Repository/PaymentRepository.Read.cs` | `232caec229f940779fc9c08c7f56acd06b3d1766` | Payment detail read |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Approved-only balance reduction |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Exposed payment mutation routes |
| `INFRASTRUCTURE/Migrations/20260902065334_AddCashflowPayments.cs` | `346fdceb361bdfcb31c12a290ef4ceb911f75429` | Payment table, FK/index baseline |
| `INFRASTRUCTURE/Migrations/20260903121205_LinkBillingSheetChargePayments.cs` | `44d4a9eb961289b3f0b8edb945e77eceadf1f169` | Optional charge FK |
| `INFRASTRUCTURE/Migrations/20261025160000_AllowSharedBillingChargeReference.cs` | `e324b353808738c6fe455f7d3cf7cf41db14221d` | Filtered unique reference index |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Existing approval tests; no actual rejection test in inspected file |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | 156 lines; no rejection/void/delete/retry test found in this file |
| `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs` | `e172d90031e7d293e7bb6b5b3faa76090d2c77a7` | Dedicated BillingSheet payment path; Q22 remains controlling |

Observed: PaymentStatus has Pending/Approved/Rejected only; the controller's payment mutation surface is record and review; rejected/pending non-BillingSheet references remain in the duplicate identity query and unique index; PaymentBalanceQuery sums Approved rows only; PayableType/PayableId is polymorphic and has no direct FK to each payable table. Q27 is bounded and does not establish deployed data impact, exhaustive internal writers or external settlement outcomes. No tests executed.


## FIN-R04-Q28 — FX rate provenance and report valuation completeness

Q28 exact pins: PaymentRepository.Reports `0e596230c07bfae3629c4b40ceea8acb8d813c14`; PaymentRepository.ReportData `b0457f582cedc97df38ee84be7c4080296240318`; SupplierRelationshipRepository.Spend `3107ce7710dc43d156fa06ca91d97248ff296bda`; PaymentRepository.Configuration `e8b4ba71439c1225479780c3b965467b60fd6c5b`; PaymentRepository.Register `bb798de2b042cd8ac007852537a3bc982a2fe985`; Currency `60f7c3e16be132bed3399f68a86a5a2f50057590`; ExchangeRate `43c773c84c0ec00c3e7aabf184a5be83385563ab`; PaymentController `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b`; PaymentRepositoryTests `d9d8f2b8015336a5b8950805645beea26b694333`; PaymentRegisterTests `19db193033c8bf422ae9066505d80502803de2f0`; migration `346fdceb361bdfcb31c12a290ef4ceb911f75429`.

ExchangeRate records only currency, RateToBase and EffectiveDate plus inherited creation audit; no source, rate purpose, approval or correction lineage. Base currency is a mutable current flag. Rate creation and base-currency change use CanRecordPayment. AP/AR aging and cashflow use the report asOf rate, while supplier spend uses PaymentDate. Missing rates are handled inconsistently: aging uses rate zero, cashflow skips the line, spend sums null base amounts as zero while warning. Six proposed cases O198–O203; no tests executed.


## FIN-R04-Q29 — supplier invoice identity and duplicate payable prevention

Baseline: `884def319f365b4740b95ec33089e7496e7f1108`; Q28 FX valuation/completeness is present on target. Exact source pins:
| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrderInvoice.cs` | `aa39616db29f7ca0075d9235d8656abecd073bbc` | PO invoice code, PO link, batch and charges |
| `DOMAIN/Entities/PurchaseOrders/Request/CreatePurchaseOrderInvoiceRequest.cs` | `8eb86384377e542b2f7c2a2311a517ee5d04e2d3` | Caller-supplied PO invoice code and lines |
| `DOMAIN/Entities/PurchaseOrders/BillingSheet.cs` | `c37c1aec4435145c078c080568460f492a993300` | BillingSheet code and InvoiceId link |
| `DOMAIN/Entities/Shipments/ShipmentDocument.cs` | `015b3254b73fda526b5a855ce0b20221bdf117ea` | ShipmentInvoice code/supplier/amount |
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | PO invoice create/update and BillingSheet create checks |
| `APP/Services/Procurement/ShipmentInvoiceCreation.cs` | `98a85c704b787c98e65f560c9aaaf598222dd952` | ShipmentInvoice create-time Code check |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Three separate supplier payable resolvers |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Distinct PayableType identities |
| `INFRASTRUCTURE/Migrations/ApplicationDbContextModelSnapshot.cs` | `ea72b561847efde8c6f49c5d1d97e4e85f31264f` | No unique PO invoice Code/ShipmentInvoice Code/BillingSheet InvoiceId index |
| `API/Controllers/ProcurementController.cs` | `910816592ace96b63acc03f9b4362298a8` | PO invoice create/update/delete routes |
| `tests/APP.Tests/Repository/BillingSheetPricingTests.cs` | `9e2c6e8ae3566e03b6fecb4c519e1c44f5e7868e` | Read/pricing tests, no duplicate InvoiceId case in inspected file |
| `tests/APP.Tests/Repository/ShipmentInvoiceCreationTests.cs` | `73eeedb267a98841e43733e03e4b1f72b3728e98` | Creation tests, no duplicate Code case in inspected file |

Observed: PO invoice create/update has no duplicate Code check and the model snapshot has no unique Code index; ShipmentInvoice create has an application-level duplicate Code check but no unique database index and update has no duplicate check; BillingSheet create checks InvoiceId in application code but snapshot index is non-unique. Payment resolves the three document types as separate payable classes. These findings establish bounded source behavior, not production duplicates or deployed index state. No tests executed.


## FIN-R04-Q30 — payment allocation integrity, concurrency and persistence failures

Baseline: `9be8ccf7b67331e4248f8a7fc0a73cf8b1ab755d`. Exact source pins:
| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Serializable record/review and overpayment checks; broad DbUpdateException mapping |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Approved payment aggregation by currency; OutstandingBalance clamp |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Source payable totals/currency components |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP payment sums by payable identity/currency |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment amount/currency/approval identity |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Payment recording/review API |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | In-memory balance/AP aging tests, no record/concurrency tests |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Approval workflow tests, no concurrent approval test in inspected file |
| `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs` | `e172d90031e7d293e7bb6b5b3faa76090d2c77a7` | Dedicated charge payment tests; Q22 controls |

RecordPayment and ReviewPayment both use Serializable transactions for relational providers and recheck outstanding balances; PaymentBalanceQuery aggregates by currency and clamps outstanding at zero. RecordPayment maps any DbUpdateException from SaveChanges to Payment.Duplicate, which is broader than a duplicate-key error. Existing PaymentRepositoryTests use EF InMemory and do not exercise relational isolation/concurrency. No tests executed.


## FIN-R04-Q31 — supplier credits, advances, returns and refunds

Baseline: `6bd36bda516a4e566e82d6418a1479c29331f070`. Exact source pins:
| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/Costing/CreditNote.cs` | `f48ba03b7007e2aeee52fffbb181903fd7d5a41d` | CustomerId, customer invoice and sales-return/rework lines |
| `APP/Services/Costing/CreditNoteService.cs` | `08233a7aacb3a176c73dd50c3044f5ff73183688` | Customer sold-batch and original-price credit rules |
| `APP/Services/Costing/CreditNoteService.Queries.cs` | `6e0fb0ca41c85be9ebc5962761b7804f76ad0b10` | Customer shipment/invoice/batch linkage |
| `API/Controllers/CreditNoteController.cs` | `350285816b894706efaf7588ec00fd4bc101b6a2` | Customer credit-note API and permissions |
| `DOMAIN/Entities/Materials/MaterialReturnNote.cs` | `c5e1c714307de7bf09c511ebb1f103d2fcf23a2a` | Internal production-linked return |
| `APP/Repository/MaterialRepository.FullReturnReceipt.cs` | `d1044a9a8718697dacfb7bb9e8a92f6098cb93de` | Internal return receipt/stock ledger |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | PayableType enum |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Supported payable source dispatcher |
| `APP/Repository/CustomerRepository.Credit.cs` | `9ce158dab8961798d947dd6166b819fe59cf5241` | Customer credit limit and invoice payments |
| `DOMAIN/Entities/Procurement/Suppliers/Supplier.cs` | `d14e61e4ed8a2a8d3dc6ff30812cfa50bff05274` | Supplier master |
| `APP/Repository/VendorRepository.cs` | `693d6ecfec3fe1568a5d4977fecf37d7539356c1` | Separate store Vendor master |

The CreditNote entity/service/controller is customer-only and links returned batches to customer invoices/original selling prices; MaterialReturnNote is an internal production return; Payment supports three supplier payable document classes and CustomerInvoice only. No supplier advance/credit/refund/debit-note entity appeared in the inspected supplier/payment directories; indexed code searches for SupplierAdvance, SupplierCreditNote, VendorCredit, SupplierRefund, SupplierDebitNote and SupplierReturn returned no code matches. This is bounded negative evidence, not exhaustive proof of absence. No tests executed.

## FIN-REVIEW-01 correction cross-reference
RV01-C03 corrects the recorder self-review interpretation in Q25: the existing test's refusal is caused by a missing BillingSheet, not a self-review prohibition. A temporary local test with a valid BillingSheet succeeded in approving the recorder's own payment. See [FIN-REVIEW-01](FIN-REVIEW-01-corrections.md). This is a source-review correction, not a committed regression test or independent acceptance.



## FIN-R04-Q32 — GRN creation atomicity, replay and supplier-receipt boundary

Baseline: `be0144153b78426003352a8150d81a0eb956ec11`. Exact source pins:
| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/WarehouseRepository.cs` | `7802801553b5b2705ce95738e7dfcbf233cce27c` | Two-save CreateGrn header/batch-link writer |
| `API/Controllers/WarehouseController.cs` | `f91a315bd96c4c3bbe8faccdf11d6584d48bafd9` | POST /warehouse/grn caller |
| `DOMAIN/Entities/Grns/Grn.cs` | `9ebba994c18b91ae00275a02d1071c31edc3b59a` | GRN header fields and status |
| `DOMAIN/Entities/Materials/Batch/MaterialBatch.cs` | `dff60e8e90a2beb2bef069acae4c23b3c70389d7` | GrnId, quarantine, receipt dates and batch quantity |
| `APP/Services/Materials/WhitePlaceboService.Posting.cs` | `bf5622a9ac5cb160cac764ece5fcb1276c7ddae8` | Internal GRN writer with Serializable transaction |
| `APP/Repository/InventoryProcurementRepository.Receiving.cs` | `76f424a63f57d8bfe0121d2a8eb5ef7827174eaf` | StoreReceipt posting and inventory commit |
| `APP/Repository/InventoryProcurementRepository.Memos.cs` | `386a1067e82a3b667681e4c5124c024dd3e8e1da` | Memo payment flag and StockEntry creation |
| `APP/Repository/ItemGrnRepository.cs` | `8847cec6d1e621c2fab2ccc7934939c39c402c0f` | Separate ItemGRN record |
| `API/Controllers/InventoryProcurementController.Receiving.cs` | `1d84531164cf3f8143802de925bbc9c056907419` | Store receipt approve/reject endpoints |
| `API/Controllers/ItemGrnController.cs` | `87f67bc4257b92c5fff97994c1b0262a92b7f840` | ItemGRN receiving-area API |
| `tests/APP.Tests/Authorization/WarehousePermissionTests.cs` | `67860eea0fdf48f1326885b01284cf004ee8b12c` | GRN permission tests only |
| `tests/APP.Tests/Repository/GrnListQueryTests.cs` | `02912a433abdcab67dbe7d48a2d59c563aa8a063` | Read query tests |
| `tests/APP.Tests/Repository/GrnListReadTests.cs` | `9b8edae75743268ca7efa0b02b6cbe6bd3c08a67` | Read projection tests |

CreateGrn commits the GRN header before loading/validating all MaterialBatchIds, then separately links batches and changes quarantine/checklist state. Missing or duplicate IDs can therefore return after the header save; failure on the second save can leave a persisted header without intended links. Already-linked batches are not excluded and can be reassigned on replay. The inspected header has no supplier invoice/amount/currency/settlement data. Internal WhitePlacebo GRNs are created inside Serializable transaction; StoreReceipt and ItemGRN are distinct paths. No tests executed.


## FIN-R04-Q32 correction RV01-C01 — upstream raw/packaging receipt lineage and quantity

Correction baseline: `993114907b8c4c2a123513dede6f9691a47d8a59`. Source pins: `APP/Repository/ProcurementRepository.cs` `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7`; `APP/Repository/WarehouseRepository.cs` `7802801553b5b2705ce95738e7dfcbf233cce27c`; `APP/Repository/MaterialRepository.cs` `eea81b4a5437753fd84b1c5697be099b4825e5b4`; `APP/Services/Procurement/ShortageReceiptPreparation.cs` `1599f6d82e560560a4bca0ef4bdbe33d0e4bce9e`; `DOMAIN/Entities/Warehouses/Warehouse.cs` `0b0ea38d12d4bd0defdd784c24d13cf61b1d5948`; `DOMAIN/Entities/Checklists/Checklist.cs` `00c31ef751a3ed7b5317ca69d38da1229115ae6f`; `DOMAIN/Entities/Shipments/ShipmentDocument.cs` `015b3254b73fda526b5a855ce0b20221bdf117ea`.

The verified chain is ShipmentInvoiceItem → MaterialItemDistribution → DistributedRequisitionMaterial → Checklist → MaterialBatch → GRN. A distribution may span several invoice lines. Checklist accepts an optional ShipmentInvoiceId that the inspected create path does not compare with the distribution's invoice. General ordinary receipt creation does not reconcile the sum of physical batches to the distribution/invoice quantity; ShortageReceiptPreparation performs a specific make-up-delivery check only. See FIN-REVIEW-01 RV01-C01. No tests executed.


## FIN-R04-Q33 — cashflow migration backfills and approval/direct mutation classification

Baseline: `cc8c33e6ad05d53293816a5aa2858d67ef7492fd`. Exact source pins:
| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `INFRASTRUCTURE/Migrations/20260902065334_AddCashflowPayments.cs` | `346fdceb361bdfcb31c12a290ef4ceb911f75429` | DueDays parser, invoice currency inference and PO/shipment/billing due-date backfills |
| `docs/cashflow-production-migration.md` | `1bb816e4eeaedbd7bf6745014ad0e63afa42bff4` | Expand-only runbook and read-only validation |
| `APP/Repository/ApprovalRepository.cs` | `1df9bfbb74811e10839fba482bfd90c6210b629e` | RepeatableRead workflow update |
| `APP/Services/Approvals/PendingApprovalAssignees.cs` | `0a83c2e31c19d20dfb5470ef55a7fd359d4ab630` | Pending approval-stage reassignment |
| `APP/Repository/ItemRepository.cs` | `cf10bb0af29fb3b9fa211dfdaba70ef5708d4cd2` | Previously registered legacy ItemBillingSheetCharge.Paid writer |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Payment state transition boundary |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Existing approval tests; no workflow reassignment test in inspected file |

The migration only fills null fields. TermsOfPayment names are mapped only for due-on-receipt/COD and net-N; ShipmentInvoice currency is inferred only from complete homogeneous item currencies; PO, shipment and BillingSheet due dates use different base dates and require all-lines agreement where applicable. The runbook's current validation queries omit unresolved PurchaseOrderInvoice/ShipmentInvoice/BillingSheet due dates and ShipmentInvoice.CurrencyId. Approval workflow reassignment changes pending PaymentApproval assignees only, not Payment.Status/Approved. Bounded set-based/raw SQL searches found no runtime direct update/delete of Payment or supplier payable tables; the known ItemBillingSheetCharge.Paid path remains Q14. No tests or migrations executed.


## FIN-R04-Q34 — PO invoice valuation, line matching and due-date basis

Exact source pins: ProcurementRepository `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7`; PurchaseOrderInvoice `aa39616db29f7ca0075d9235d8656abecd073bbc`; CreatePurchaseOrderInvoiceRequest `8eb86384377e542b2f7c2a2311a517ee5d04e2d3`; PurchaseOrder `60c742a3d7d5fe65876b2faef30a2d8c8941ca80`; PaymentRepository.Payables `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a`; ProcurementController `910816592ace96b63acc03f9b4362298fdc598a8`; Initial migration `db928092db2db6bd87b89e36d10becdc41d27b3b`; ApprovedVendorListTests `e12311614dde431452bbc3c58c964fbc5128d3c5`.

PurchaseOrderItem has material/UOM/ordered and invoiced quantity/price/price-UOM/currency. PurchaseOrderInvoice.BatchItem has batch/manufacturer/quantity only and no direct PO item link. PurchaseOrderCharge stores description/amount/nullable currency; the payable resolver calculates PO invoice totals from charges only. CreatePurchaseOrderInvoice checks approved manufacturer eligibility but does not perform ordered/invoiced quantity, price or currency matching. DueDate is derived from record-creation date plus PO terms; the request/entity has no supplier invoice date. Q29 remains controlling for legal supplier invoice identity. No tests executed.


## FIN-R04-Q35 — BillingSheet charge payee attribution and AP integrity

Exact source pins: BillingSheet `c37c1aec4435145c078c080568460f492a993300`; Charge `400d75c6f2eeac6aab10c1fd24737c310101e6b2`; PaymentRepository.ReportData `b0457f582cedc97df38ee84be7c4080296240318`; PaymentRepository.Payables `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a`; ProcurementRepository `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7`; Payment `f0627a7079b809dea0d3b945b9f6653f5d38d60f`; BillingSheetChargePaymentTests `e172d90031e7d293e7bb6b5b3faa76090d2c77a7`; BillingSheetPricingTests `9e2c6e8ae3566e03b6fecb4c519e1c44f5e7868e`; FIN-REVIEW-01 `fd0aeb050d883a5bb55c3b6b4d60a4cfc2196d01`.

BillingSheetCharge has ChargeId, BillingSheetId, Amount, CurrencyId, Paid, audit fields and Payment rows, but no payee identity. Charge catalog has Name/Description only. GetApLines assigns every charge to BillingSheet.SupplierId; Payment sums are grouped by BillingSheet payable ID and currency. MarkBillingSheetChargeAsPaid links each Payment to BillingSheetChargeId, but Payment stores no payee/beneficiary snapshot. The tests allow one bank reference across distinct charges; Q22 remains protected. No multi-payee AP tests executed.
