# FIN-R04-Q18 — Supplier-return, internal-return and GRN boundary

Date: 2026-12-23. Baseline: `73404fd5f7283ef5b1f7c62b16d1f13e76757f8b` (Q17 merged). Status: bounded source qualification; no implementation authorization.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/ItemGrns/ItemGrn.cs` | `a840dc3fc5474c9d8e37f96e64ee75c44b6f3855` | Item, Supplier, InvoiceNumber, QuantityReceived only |
| `DOMAIN/Entities/ItemGrns/CreateItemGrnRequest.cs` | `089cc079b5b2d70a352dfc49c74d5218ab533711` | GRN request has no amount, currency, tax, credit or return values |
| `APP/Repository/ItemGrnRepository.cs` | `8847cec6d1e621c2fab2ccc7934939c39c402c0f` | GRN create, update and soft-delete |
| `API/Controllers/ItemGrnController.cs` | `87f67bc4257b92c5fff97994c1b0262a92b7f840` | GRN permissions and receiving-area checks |
| `INFRASTRUCTURE/Migrations/20260316134036_AddItemProcurementProcessAndGrn.cs` | `4a273e118bb283a5eeefddf7e9d4f308a965d135` | Separate ItemGrns, ItemShipmentInvoices and ItemBillingSheets tables |
| `DOMAIN/Entities/Materials/MaterialReturnNote.cs` | `c5e1c714307de7bf09c511ebb1f103d2fcf23a2a` | Material return is keyed to ProductionScheduleProduct and batch |
| `APP/Repository/ProductionScheduleRepository.cs` | `d64f1eb84dca4fb48d7d048987bed534a44d08ea` | Creates production material return notes and completes after receipt |
| `APP/Repository/ProductionFullReturn.cs` | `63de6e2e71de2ddfe824d2538ba7965fdca75fc9` | Returns issued allocations from cancelled unconsumed production batch |
| `APP/Repository/MaterialRepository.LeftoverReceipt.cs` | `057d3f0503a04a7f0b78b6265b84330e56b15f35` | Production leftover returned to departmental shelves |
| `APP/Repository/MaterialRepository.FullReturnReceipt.cs` | `d1044a9a8718697dacfb7bb9e8a92f6098cb93de` | Full production return received to warehouse shelves |
| `DOMAIN/Entities/RecoverableItemsReports/RecoverableItemReport.cs` | `7d5910e0fe629158e27ee930b0cb7fb457fd5b7b` | Recoverable store-item return links to internal requisition line |
| `APP/Repository/RecoverableItemReportRepository.cs` | `8e36d69acf3392db96ec53dc5039a6bb956fdca7` | Internal return quantity cap and stock/ledger posting |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Shared Payment has no supplier-return credit or refund type |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Four payable classes; no supplier credit/advance balance |

## Findings

**ItemGrn is receipt metadata, not a valued AP credit document.** The model and request contain item, supplier, invoice number and received quantity only. They contain no invoice amount, currency, tax, rejected/returned quantity, credit-note identity or payment allocation. Create validates item and supplier then inserts; update maps onto the existing row; delete soft-deletes. The inspected writers do not reconcile the GRN with ItemShipmentInvoice, ItemBillingSheet, Payment, supplier credit or stock-return evidence. The migration creates ItemGrns separately from ItemShipmentInvoices and ItemBillingSheets. Separate tables do not prove separate economic purchases; Q11/Q14 source-overlap gates remain open.

**MaterialReturnNote is an internal production return.** It is keyed to ProductionScheduleProduct and BatchNumber and contains full/partial returns of reserved material batches or materials. ProductionScheduleRepository creates notes for production leftovers and departmental raw/packaging storage. Completion requires all lines received and shelved. ProductionFullReturn cancels an unconsumed batch and returns issued allocations to departmental storage. The inspected model has no SupplierId, supplier invoice, supplier credit amount, currency or AP link.

**RecoverableItemReport is an internal store requisition return.** It links an item to the ItemStockRequisitionItem that issued it. The repository requires the originating line, validates item identity and recoverable classification, caps return quantity at issued less prior returns, then credits store stock and the inventory transaction ledger atomically. It is not a supplier return.

**Supplier-return boundary.** The bounded source paths identify three return families: store GRN metadata, production material returns and recoverable store-item returns. None is a supplier-return document or creates a supplier AP credit, refund receivable, payable adjustment or bank refund evidence. Targeted searches for SupplierReturn, ReturnToSupplier, SupplierCreditNote, VendorCreditNote, SupplierDebitNote, SupplierAdvance, SupplierRefund and PurchaseReturn returned no source paths. This is a bounded search result, not proof that no manual/offline/external process exists. Q05's customer-owned CreditNote and four-type shared Payment payable resolver findings remain unchanged.

## Control implications and limitations

- A store GRN is not supplier invoice value, AP recognition or settlement proof.
- An internal production/store return must not automatically create a supplier credit or reduce AP.
- A genuine supplier return needs original supplier invoice/PO/receipt/lot linkage, returned quantity and valuation, supplier acceptance/claim evidence, tax-credit treatment, AP credit allocation and separate cash refund/offset evidence.
- GRN update/delete after linked invoice, Payment or stock movement requires correction/reversal and history controls; the inspected GRN writer does not enforce those linkage checks.
- No production records, supplier claims, credit notes, bank records or Tally extracts were accessed. No runtime test or database migration state was checked.

## Proposed acceptance scenarios — not executed

- R04-O138: production material returned to departmental store updates inventory only; no supplier AP credit absent a separately approved supplier-return document.
- R04-O139: recoverable store item returned against requisition enforces issued-minus-prior-return quantity and reconciles stock without changing supplier AP.
- R04-O140: ItemGrn updated/deleted after linked invoice, stock movement or Payment requires controlled correction/reversal and preserves source history.
- R04-O141: genuine supplier return against invoice, PO/GRN and lot requires supplier acceptance, valuation, tax decision, AP credit note and explicit allocation.
- R04-O142: supplier cash refund after AP credit/overpayment requires separate refund receipt and bank evidence; internal return or credit note alone is not settlement.

## Gates

- Q18-G01: Finance/Procurement/Stores define supplier-return initiation, supplier acceptance, disposition, valuation and AP credit-note ownership.
- Q18-G02: Tax owner defines supplier credit-note tax evidence, VAT/WHT adjustment and effective-date rules for local/imported goods.
- Q18-G03: Engineering maps ItemGrn, ItemShipmentInvoice, ItemBillingSheet, stock movements and Payment into one economic-purchase/receipt lineage and defines safe GRN correction/deletion.
- Q18-G04: obtain sanitized supplier-return, credit-note, refund and Tally/bank examples; none supplied/accessed.
- Q18-G05: establish external/manual/offline supplier-return workflow; targeted code search is not exhaustive.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
