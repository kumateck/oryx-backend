# FIN-R04-Q14 — Legacy payment writers and shared settlement-register boundary

Date: 2026-12-23. Baseline: `d006d89d504376801a6db90de245757fef0ecb33` (Q13 merged). Status: bounded source qualification; research only.

## Exact source pins

| Source | Blob SHA | Boundary |
|---|---|---|
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment fields and four PayableType values |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Record, approval/rejection, auto-approval |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Four shared payable resolvers |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Approved-payment balance aggregation |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP/AR report sources and paid sums |
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | Generic billing-sheet charge-to-Payment adapter |
| `APP/Repository/ItemRepository.cs` | `cf10bb0af29fb3b9fa211dfdaba70ef5708d4cd2` | ItemShipmentInvoice PaidAt and ItemBillingSheetCharge Paid direct writers |
| `DOMAIN/Entities/ItemShipments/ItemShipmentEntities.cs` | `94126d6169a4ec6a3c5cb2b4917b12f4977244b6` | Distinct item shipment and billing sheet entities |
| `API/Controllers/ItemController.cs` | `5eaad251b9d20c57675afe563775eb6f2d67de01` | Legacy mark-paid routes and CanRecordPayment |
| `DOMAIN/Entities/Memos/Memo.cs` | `ae1a330c7dfff87727e4606530babc977846d495` | Memo.Paid and MemoItem.PurchasedAt |
| `APP/Repository/InventoryProcurementRepository.Memos.cs` | `386a1067e82a3b667681e4c5124c024dd3e8e1da` | Memo item paid marker plus StockEntry creation |
| `API/Controllers/InventoryProcurementController.cs` | `6750327c812944dac26e203ed9c5d4030039fae7` | Memo-item mark-paid endpoint and source-specific permissions |
| `DOMAIN/Entities/JobRequests/ServiceMemo.cs` | `e51c2fca2f6b7600e43486ab9dbf059544ec16e8` | ServiceMemo Paid flag |
| `APP/Repository/ServiceMemoRepository.cs` | `67fadc3f47b1d433c05394f86b90f27b33f3abd4` | Service memo mark-paid state transition |
| `API/Controllers/ServiceMemoController.cs` | `ebb0c65803df8a890a90cb4520a589c894fe20d9` | Service memo paid endpoint |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Shared Payment approval and auto-approval test definitions |
| `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs` | `e172d90031e7d293e7bb6b5b3faa76090d2c77a7` | Generic billing charge adapter test definitions |
| `tests/APP.Tests/Repository/StoreProcurementIntegrityTests.cs` | `bdd11b0308e0e057cd4b3236047e4b7565545db9` | Store memo item idempotency, parent Paid state and StockEntry receipt test definitions |
| `tests/APP.Tests/Authorization/StorePermissionTests.cs` | `d64350471975440fddda6380e9d9604c1058883b` | Item shipment mark-paid permission declaration |
| `tests/APP.Tests/Authorization/ServicePermissionTests.cs` | `72ad723fa2f131e41315da3afa26fa0c0f5e4eef` | Service memo paid permission expectation |
| `docs/payment-register.md` | `f66bd2ce5565e749ebcbb68e8b30ca8a39349267` | Shared payment register guidance |

## Shared Payment register

The Payment entity supports only BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice. It records amount, currency, date, method, reference, recorder, payable identity and approval status, but not bank-statement identity, settlement confirmation, cashbook posting, reversal state or external transaction ID.

RecordPayment uses a serializable relational transaction when it owns the transaction. It validates positive amount, reference, currency, payable totals, currency match and outstanding balance; non-billing-sheet types reject duplicate reference per payable. It creates Payment and approval stages. Missing/empty workflow auto-approves and records a system action log; this is not evidence of cash/bank settlement. ReviewPayment rechecks balance at final approval and records decisions. Approved Payment rows alone feed PaymentBalanceQuery and AP/AR report sums.

The AP report's inspected source rows are generic BillingSheets, ShipmentInvoices and PurchaseOrderInvoices. The distinct ItemShipmentInvoice/ItemBillingSheet entities, Store Memo/MemoItem and ServiceMemo are absent from the four PayableType resolvers and inspected AP line builder.

## Direct legacy writers

**Generic ShipmentInvoice (corrective addition from Q15):** The separate generic ShipmentInvoice entity also has single and bulk MarkShipmentInvoiceAsPaid writers. These set PaidAt and linked generic BillingSheet.Status=Paid without creating Payment rows; the bulk path can silently update only matching IDs. Unlike ItemShipmentInvoice below, this generic ShipmentInvoice is the same model supported by PayableType.ShipmentInvoice, so legacy PaidAt can diverge directly from shared Payment-derived AmountPaid/OutstandingBalance and AP reports. See [Q15](FIN-R04-Q15-shipment-paid-divergence.md) for exact pins, routes and cases O123–O127.

**ItemShipmentInvoice:** ItemRepository.MarkItemShipmentInvoiceAsPaid writes PaidAt and LastUpdatedById; if a linked ItemBillingSheet exists, it sets its Status=Paid. The ItemController route uses CanRecordPayment. The inspected writer creates no Payment row, validates no invoice total/currency/outstanding balance, records no bank/cash reference or method, and has no already-paid guard; a repeat can overwrite PaidAt. The enum ShipmentInvoice refers to a separate ShipmentInvoice model, not this ItemShipmentInvoice.

**ItemBillingSheetCharge:** MarkItemBillingSheetChargeAsPaid loads matching IDs, rejects only if zero rows were found, then ExecuteUpdateAsync sets Paid=true and updater/time for all supplied IDs. It creates no Payment row and does not verify every requested ID was found, duplicates, already-paid state, common parent sheet, approval, amount/currency, reference/date/method, or use an explicit transaction. A mixed valid/missing ID list can update the found subset while returning success. Targeted search did not locate a named behavior test for this writer; not an exhaustive test inventory.

**Store Memo:** Memo has Paid and each MemoItem has PurchasedAt. MarkMemoItemAsPaid prevents repeat purchase on the same line, stamps PurchasedAt/updater, creates a StockEntry attributed to the actor, and marks parent Memo.Paid when all other lines were already purchased. StoreReceipt may require approval or be automatically received when no workflow is configured. This is a procurement/receiving state transition, not a shared Payment or bank settlement. StoreProcurementIntegrityTests define per-line idempotency, parent paid-state and receipt behavior; not executed here.

**ServiceMemo:** MarkServiceMemoAsPaid rejects missing/already-paid records and requires Issued or Completed, then sets Paid=true. The inspected repository method accepts only memo ID, so it persists no actor, date, reference, method, currency or Payment row. The controller is permission protected. Q12/Q13 already establish that this marker is not AP settlement evidence.

## Control interpretation and limits

Keep distinct: operational paid flag; item purchase timestamp; stock receipt and receipt approval; shared Payment pending/approved/rejected; actual bank/cash disbursement; statement reconciliation; Tally posting. The word "paid" in these legacy records cannot prove settlement. Shared Payment reports will not automatically include those flags. No production rows were inspected, so volume and overlap are unknown. Targeted search did not prove absence of raw SQL, import, background-job or direct database writers; exhaustive writer inventory remains open.

## Proposed acceptance scenarios — not executed

- R04-O115: repeated ItemShipmentInvoice mark-paid/date correction preserves event history and requires authorized correction/reversal.
- R04-O116: item charge batch with missing, duplicate, already-paid or cross-sheet IDs is atomic or returns explicit per-item outcomes; no silent partial update.
- R04-O117: legacy item paid markers remain separately visible and do not double-count or imply settlement in AP/Payment balances.
- R04-O118: Store Memo item purchase creates/attributes receipt; receipt approval and parent Paid derivation remain distinct from cash settlement, including single-line memo.
- R04-O119: ServiceMemo paid transition requires actor/date/reference/payment linkage or is explicitly classified operational-only.
- R04-O120: one supplier obligation across legacy documents and shared Payment is deduplicated by stable source identity and reconciled for tax, credits, retention, currency and settled amount.
- R04-O121: no-workflow auto-approved Payment cannot be represented as bank/cash settlement.
- R04-O122: rejected Payment remains excluded from balances/reports; any actual disbursement is separately reversed/reconciled.

## Gates

- Q14-G01: Finance/product owner confirms current/legacy scope of item shipment invoice and item billing charge flows.
- Q14-G02: match item invoice/charge, supplier invoice, GRN and Tally source evidence.
- Q14-G03: define Store Memo PurchasedAt and ServiceMemo Paid semantics separately from payment instruction, approval and settlement.
- Q14-G04: sanitized production extracts and supplier statements quantify legacy flags and overlap; no production data accessed.
- Q14-G05: bank/cash evidence, reversals, partial allocations, FX and value dates.
- Q14-G06: exhaustive desktop/API/import/job/migration/SQL/database writer inventory.
- Q14-G07: resolve no-workflow Payment auto-approval under inherited maker-checker gates.
- Q14-G08: independent authorization and actor/audit review for all mark-paid endpoints.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
