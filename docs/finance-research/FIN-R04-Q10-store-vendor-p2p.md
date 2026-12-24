# FIN-R04-Q10 — Store-item vendor procurement and legacy paid flags

Date: 2026-12-23. Target: `desmond-latest`, baseline `288a45c17951b1bdbb90d1d574f9f80a78509a9a` (merged PR #2213). Status: bounded source qualification of the separate store-item procurement domain. Research only; no code or production data changes.

## 1. Source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/ItemShipments/ItemShipmentEntities.cs` | `94126d6169a4ec6a3c5cb2b4917b12f4977244b6` | ItemShipmentInvoice, ItemBillingSheet and charge paid flags |
| `APP/Repository/ItemRepository.cs` | `cf10bb0af29fb3b9fa211dfdaba70ef5708d4cd2` | Store-item invoice and billing-sheet paid writers |
| `API/Controllers/ItemController.cs` | `5eaad251b9d20c57675afe563775eb6f2d67de01` | Item procurement endpoints and permissions |
| `DOMAIN/Entities/Vendors/Vendor.cs` | `35c8a659c4ddbdbaac31d8eb1ff93874a170e01c` | Separate Vendor identity and currency |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | PayableType has no ItemShipmentInvoice or ItemBillingSheet |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Supported payment payable dispatcher |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP report source set |
| `APP/Repository/SupplierRelationshipRepository.Spend.cs` | `3107ce7710dc43d156fa06ca91d97248ff296bda` | Supplier spend source set |
| `INFRASTRUCTURE/Migrations/20260316134036_AddItemProcurementProcessAndGrn.cs` | `4a273e118bb283a5eeefddf7e9d4f308a965d135` | Separate item procurement/GRN schema |

## 2. Separate vendor and store-item purchase domain

The application has a distinct `ItemShipmentInvoice`:
- vendor party is `VendorId` (not `SupplierId`);
- it stores invoice code, item lines, `TotalCost`, optional currency, arrival date and `PaidAt`;
- its associated `ItemBillingSheet` points to the ItemShipmentInvoice and has separate charges;
- each `ItemBillingSheetCharge` stores amount, currency and a Boolean `Paid` flag.

The `Vendor` entity is a separate master with name, address, phone, email, country, currency and vendor-item associations. No SupplierId bridge or canonical party identity is established by the inspected model. Do not assume Vendor and Supplier are interchangeable.

## 3. Legacy paid writers

### 3.1 Item shipment invoice

The `MarkItemShipmentInvoiceAsPaid` writer:
1. loads the ItemShipmentInvoice;
2. loads the associated ItemBillingSheet, if any, and sets `ItemBillingSheet.Status = Paid`;
3. sets `ItemShipmentInvoice.PaidAt` to supplied date or current UTC;
4. sets updater and saves.

It does not create a Payment row, amount/method/reference record, bank settlement evidence or payable allocation.

### 3.2 Item billing-sheet charges

The `MarkItemBillingSheetChargeAsPaid` writer loads the requested charge IDs and uses `ExecuteUpdateAsync` to set `Paid = true`, `LastUpdatedById` and `LastUpdatedOn`. It does not create Payment rows or record a payment amount, currency settlement, reference, method or bank evidence. The method only rejects when no matching charges are found; it does not prove that every supplied ID matched.

### 3.3 Reporting exclusion

The Payment payable enum contains only BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice. The payable dispatcher, AP report and supplier spend report use those types and Supplier identities. No ItemShipmentInvoice or ItemBillingSheet payable class is present in the inspected dispatcher/report paths. Consequently, store-item vendor paid flags and charge Paid booleans do not enter the current Payment register, supplier spend summary or AP aging through those paths.

This is a separate P2P coverage gap, not proof that a store vendor has not actually been paid. The actual evidence may exist in cash, bank, petty cash, vendor statements or Tally and must be reconciled before migration.

## 4. Boundary with raw-material procurement

Do not collapse the two procurement aggregates:
- Raw-material/packaging supplier flow uses Supplier, PurchaseOrder, ShipmentInvoice, BillingSheet and the current Payment abstraction.
- Store-item flow uses Vendor, ItemShipmentInvoice, ItemBillingSheet, ItemBillingSheetCharge, ItemGRN and store stock issues/returns.

Both may represent procurement liabilities and settlement, but their party identity, source documents, quantities, receipt evidence and legacy paid markers differ. A future native AP design needs a canonical supplier/vendor party model or controlled party mapping, source-specific adapters, and a traceable opening-item bridge. Do not duplicate an invoice into two payable sources simply to make it appear in one report.

## 5. Additional proposed acceptance scenarios

Not executed:
- R04-O95: ItemShipmentInvoice.PaidAt is set without a Payment row; preserve operational paid flag separately and reconcile actual settlement from independent evidence.
- R04-O96: ItemBillingSheetCharge.Paid is set without Payment; do not interpret Boolean Paid as an amount, currency or bank settlement.
- R04-O97: Vendor and Supplier records refer to the same or different legal party; require verified canonical party mapping and prevent duplicate open items.
- R04-O98: ItemGRN, ItemShipmentInvoice and ItemBillingSheet refer to one store-item purchase; match source lineage and avoid duplicate inventory/AP recognition.
- R04-O99: consolidated AP aging and supplier/vendor spend include store-item obligations only when legal party, source amount, currency, due date and settlement evidence are qualified and reconciled.

## 6. Gates

- Q10-G01: map Vendor identities and vendor bank/beneficiary details to verified legal parties; no inferred merge with Supplier.
- Q10-G02: reconcile all ItemShipmentInvoice.PaidAt and ItemBillingSheetCharge.Paid flags to bank/cash, vendor statements and Tally.
- Q10-G03: classify ItemGRN, ItemShipmentInvoice, ItemBillingSheet and store memo as distinct evidence layers; define recognition and duplicate prevention.
- Q10-G04: decide whether store-item vendor P2P joins the shared AP subledger or remains a bounded adapter; do not omit it silently from enterprise finance.
- Q10-G05: qualify all store-item import, receipt, repair and offline paths before closing X01/X02.

FIN-D001 remains binding and unchanged. Tally remains authoritative pending signed FIN-R12 cutover. This document does not authorize implementation or Payment backfill.
