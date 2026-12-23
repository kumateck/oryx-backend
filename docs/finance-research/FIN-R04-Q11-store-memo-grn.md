# FIN-R04-Q11 — Store memo purchase and ItemGRN evidence boundary

Date: 2026-12-23. Target: `desmond-latest`, baseline `d7661367a67d7f21e8feb1e498c0f3f3826f8f5a` (merged PR #2214). Status: bounded source qualification for R02 E029–E030. Research only; no code, database or production data changes.

## 1. Source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/Memos/Memo.cs` | `ae1a330c7dfff87727e4606530babc977846d495` | Memo.Paid, MemoItem.PurchasedAt, price/quantity and vendor quotation links |
| `APP/Repository/InventoryProcurementRepository.Memos.cs` | `386a1067e82a3b667681e4c5124c024dd3e8e1da` | MarkMemoItemAsPaid and stock receipt creation |
| `DOMAIN/Entities/StockEntries/StockEntry.cs` | `453b6ba097f20724e16d5510de32720199a6612a` | StockEntry links Item and Memo |
| `DOMAIN/Entities/VendorQuotations/VendorQuotation.cs` | `02f30f925655c877f0622e48f8730f0698c36c6e` | Vendor quotation and source inventory requisition |
| `DOMAIN/Entities/ItemGrns/ItemGrn.cs` | `a840dc3fc5474c9d8e37f96e64ee75c44b6f3855` | Supplier, invoice number and received quantity only |
| `DOMAIN/Entities/ItemGrns/CreateItemGrnRequest.cs` | `089cc079b5b2d70a352dfc49c74d5218ab533711` | ItemGRN request contract |
| `APP/Repository/ItemGrnRepository.cs` | `8847cec6d1e621c2fab2ccc7934939c39c402c0f` | ItemGRN create/update/delete repository |
| `API/Controllers/ItemGrnController.cs` | `87f67bc4257b92c5fff97994c1b0262a92b7f840` | ItemGRN API permission boundary |
| `DOMAIN/Entities/ItemShipments/ItemShipmentEntities.cs` | `94126d6169a4ec6a3c5cb2b4917b12f4977244b6` | Separate ItemShipmentInvoice and ItemBillingSheet records |
| `APP/Repository/ItemRepository.cs` | `cf10bb0af29fb3b9fa211dfdaba70ef5708d4cd2` | Store-item paid flags and ItemGRN-adjacent item procurement |

## 2. Memo purchase lifecycle

The `Memo` entity contains a `Paid` Boolean and child `MemoItem` rows. Each MemoItem carries item, UOM, quantity, price per unit, optional VendorQuotationItem or MarketRequisitionVendor source, and `PurchasedAt`. The DTO describes PurchasedAt as the time the item was paid for and it is then in the store's receiving area. A memo's total value is derived as the sum of quantity multiplied by price per unit.

`MarkMemoItemAsPaid`:
1. loads the memo item and parent memo;
2. rejects if it is already marked as purchased/paid;
3. sets `PurchasedAt` and updater;
4. creates a StockEntry for the memo item quantity;
5. sets parent `Memo.Paid = true` when all other memo items have PurchasedAt;
6. announces StoreReceipt approval and saves through `InventoryCommit.Save`;
7. if no approval is awaiting, calls `ReceiveAutomatically`.

The method does not create a Payment row or capture payment method, bank/cash reference, bank account, settlement date or beneficiary. It combines a paid flag with stock-receipt creation, so the finance model must separate the purchase/payment evidence from physical receipt and receipt approval. `Memo.Paid` is an aggregate status derived from all items' PurchasedAt flags, not independently verified cash settlement.

## 3. ItemGRN lifecycle

The `ItemGrn` entity stores:
- ItemId;
- SupplierId;
- InvoiceNumber;
- QuantityReceived.

The request validates item, supplier, invoice number and positive received quantity. `ItemGrnRepository.CreateItemGrn` validates that the item and supplier exist, maps the request and saves the GRN. It does not carry amount, currency, unit price, tax, payment reference, bank evidence, purchase order or explicit payment status. Update maps request values onto the existing GRN; delete soft-deletes.

ItemGRN is therefore receipt/invoice-reference evidence, not a complete supplier invoice or payable. Match it to a legally supported invoice, purchase source, accepted quantity, ownership and payment evidence before creating AP. Do not derive financial value from quantity alone.

## 4. Distinct but potentially related records

Store-item procurement now has at least these distinct records:
- Vendor quotation and market requisition source;
- Memo and MemoItem price/quantity/PurchasedAt;
- StockEntry and StoreReceipt approval;
- ItemShipmentInvoice and ItemBillingSheet / charge flags;
- ItemGRN supplier/invoice-number/quantity receipt record;
- separate Vendor and Supplier masters.

Some may refer to the same economic purchase or receipt. Their existence does not establish separate liabilities or separate cash movements. Require stable source lineage and a canonical purchase/receipt/payment identity. A memo, GRN and shipment invoice must not each create a full expense, inventory asset or AP balance for the same goods.

## 5. Additional proposed acceptance scenarios

Not executed:
- R04-O100: MemoItem.PurchasedAt set and StockEntry created; require distinct payment evidence and receipt evidence, do not infer Payment row.
- R04-O101: Memo.Paid becomes true after all MemoItems have PurchasedAt; verify this aggregate status is not mistaken for bank-cleared settlement.
- R04-O102: ItemGRN records InvoiceNumber and QuantityReceived but no amount/currency; reject use as a complete AP source without matching invoice evidence.
- R04-O103: same store purchase appears in vendor quotation, memo, ItemGRN and/or ItemShipmentInvoice; deduplicate by economic purchase and quantity/receipt lineage.
- R04-O104: ItemGRN updated or soft-deleted after finance matching; retain audit evidence and require controlled correction if it has contributed to a recognized open item.

## 6. Gates

- Q11-G01: reconcile Memo.Paid and MemoItem.PurchasedAt against independent cash/bank evidence, vendor statement and Tally.
- Q11-G02: link memo price/UOM/currency source to VendorQuotationItem or MarketRequisitionVendor; qualify missing currency and FX evidence.
- Q11-G03: treat ItemGRN as quantity/receipt evidence only until legal invoice, value, tax, ownership and matching are established.
- Q11-G04: build source alias rules across Memo, StockEntry, StoreReceipt, ItemGRN, ItemShipmentInvoice and ItemBillingSheet.
- Q11-G05: qualify item GRN and memo import, repair, desktop/offline and authorization paths before X01/X02 closure.

FIN-D001 remains binding and unchanged. Tally remains authoritative until signed FIN-R12 cutover. No implementation or Payment backfill is authorized.
