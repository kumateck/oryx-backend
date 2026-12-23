# FIN-R04-Q19 — Receipt-to-invoice matching and parallel payable lineage

> **Correction (2026-12-23):** raw and packaging materials use a separate receipt route (distribution, checklist, material batch, GRN) that is linked to the shipment invoice. The receiving path described below serves store items. See [RV01-C01](FIN-REVIEW-01-corrections.md).

Date: 2026-12-23. Baseline: `4728b96206bc41d1ef76e960d94b8bb41732a4b5` (Q18 merged). Status: bounded source qualification; no implementation authorization.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Services/Procurement/ShipmentInvoiceCreation.cs` | `98a85c704b787c98e65f560c9aaaf598222dd952` | ShipmentInvoice creation, PO quantity cap, caller-supplied receipt quantity, PO price snapshot |
| `DOMAIN/Entities/Shipments/Request/CreateShipmentDocumentRequest.cs` | `64c926f753a29c03481f60a94d475b586372f123` | ShipmentInvoice item request: expected/received quantities, reason, price and currency fields |
| `DOMAIN/Entities/Shipments/ShipmentDocument.cs` | `015b3254b73fda526b5a855ce0b20221bdf117ea` | ShipmentInvoiceItem PO link, quantities, discrepancy link and frozen price fields |
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | PurchaseOrderInvoice, ShipmentDocument, BillingSheet creation and links |
| `DOMAIN/Entities/PurchaseOrders/Request/CreatePurchaseOrderInvoiceRequest.cs` | `8eb86384377e542b2f7c2a2311a517ee5d04e2d3` | Separate PO invoice request with batch items and charges |
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrderInvoice.cs` | `aa39616db29f7ca0075d9235d8656abecd073bbc` | PO invoice batch/charge document model |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment payable identity |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Independent payable resolvers for BillingSheet, ShipmentInvoice and PurchaseOrderInvoice |
| `APP/Repository/InventoryProcurementRepository.Receiving.cs` | `76f424a63f57d8bfe0121d2a8eb5ef7827174eaf` | StoreReceipt approval/automatic receipt applies StockEntry and inventory ledger |
| `API/Controllers/ProcurementController.cs` | `910816592ace96b63acc03f9b4362298fdc598a8` | Shipment invoice/document endpoints and permissions |
| `tests/APP.Tests/Repository/ShipmentInvoiceCreationTests.cs` | `73eeedb267a98841e43733e03e4b1f72b3728e98` | Existing tests for PO quantity cap, partial receipt and PO price snapshot |
| `tests/APP.Tests/Repository/ShipmentInvoiceCreationFixture.cs` | `49b2a40490a462cbe7047039f565fea06d611ea1` | Fixture seeds PO/material/vendor and caller request without a StoreReceipt/GRN source |

## Source-confirmed behavior

### ShipmentInvoice creation is PO-linked, but receipt evidence is request-supplied

The request accepts ShipmentInvoice Code, optional SupplierId, TotalCost, and per-line MaterialId, UoMId, ManufacturerId, PurchaseOrderId, ExpectedQuantity, ReceivedQuantity, Reason, Price, PriceUoM and TotalCost. The creation method rejects duplicate PO/material pairs and duplicate invoice code, checks approved manufacturer eligibility, loads the selected POs, and validates that each material exists on the PO. It enforces the cumulative PO quantity ceiling using PurchaseOrderItem.QuantityInvoiced + request.ReceivedQuantity <= PurchaseOrderItem.Quantity. It freezes the PO line price, price UOM and currency onto the invoice item and increments QuantityInvoiced.

The inspected method does not query a StoreReceipt, StockEntry, ItemGrn, supplier delivery note, ShipmentDocument, or independently recorded warehouse receipt before accepting the request. It does not itself validate ReceivedQuantity is positive or no greater than ExpectedQuantity. The existing fixture seeds purchase orders and constructs the request; the tests exercise the PO quantity cap and partial receipt but do not seed a physical receipt record. This is source/test-definition evidence, not proof of production data or runtime outcomes. Therefore the current check is a PO quantity ceiling and price snapshot, not demonstrated three-way matching to independent receipt evidence.

### Physical receiving and ShipmentDocument are separate paths

InventoryProcurementRepository.Receiving approves a StockEntry, validates positive whole-number quantity and the current inventory ledger, then posts the StockEntry, item balance and ItemTransactionLog through InventoryCommit.Save. When no StoreReceipt workflow is configured, ReceiveAutomatically processes entries individually; a ledger mismatch leaves that entry in the receiving area. The inspected receipt path does not establish a link to ShipmentInvoiceItem or PurchaseOrderItem.

ShipmentDocument is separately created against an existing ShipmentInvoice, and the repository prevents a second ShipmentDocument from using the same ShipmentInvoice. ShipmentDocument/ShipmentDiscrepancy can link discrepancy items to ShipmentInvoiceItem and carry declared/received quantity snapshots. That is a shipment/discrepancy evidence route, but the inspected ShipmentInvoice creation path does not require a completed ShipmentDocument or approved discrepancy before creating the invoice.

### Parallel payable source identity remains unresolved

PurchaseOrderInvoice is created directly from a PurchaseOrderId, BatchItems and Charges; the inspected creation method checks approved manufacturers and assigns terms-based DueDate, then inserts the invoice. ShipmentInvoice is separately created from PO material lines and carries frozen PO price data. BillingSheet is created against a ShipmentInvoice and the Payment payable resolver treats BillingSheet, ShipmentInvoice and PurchaseOrderInvoice as three separate payable types.

This proves separate model identities and separate payment balance resolvers, not that they are duplicates. Business ownership and intended economic purpose of PurchaseOrderInvoice versus ShipmentInvoice/BillingSheet must be confirmed before accounting mapping. Without a canonical supplier invoice/document identity and source linkage, the research cannot prove whether the three open-item routes represent distinct liabilities, a parent/child charge structure, or alternative/legacy representations of one purchase. Do not add all three totals together or backfill cross-links by inference.

## Limitations

- Source inspection was bounded to the listed API/service/repository/entity/test paths.
- No live database, production GRN, supplier delivery note, signed supplier invoice or shipment packet was inspected.
- Existing test source was read but no tests were executed.
- No complete desktop/offline/import/job/raw-SQL writer inventory is claimed.
- The StoreReceipt path may represent store consumables and should not be presumed equivalent to pharmaceutical raw/packaging material receipt without domain-owner confirmation.

## Proposed acceptance scenarios — not executed

- R04-O143: create ShipmentInvoice with PO quantity available but no independently approved receipt evidence; reject or route through an explicitly authorized receipt exception, not treat caller-supplied ReceivedQuantity as proof.
- R04-O144: request ReceivedQuantity is zero, negative, greater than ExpectedQuantity, or split across partial deliveries; enforce approved tolerance, partial receipt and evidence rules.
- R04-O145: create ShipmentInvoice after physical receipt/ShipmentDocument/discrepancy; reconcile PO, supplier invoice, delivery/receipt, discrepancy resolution, lot/UOM and frozen PO price at the correct line/slice.
- R04-O146: create PurchaseOrderInvoice and ShipmentInvoice/BillingSheet for the same PO/supplier/invoice identity; identify whether distinct obligations or duplicate representations and prevent duplicate AP/payment exposure.
- R04-O147: partial deliveries and supplier invoice revisions across multiple shipment documents; ensure cumulative received, invoiced, accepted and payable quantities reconcile without double counting.

## Gates

- Q19-G01: Procurement/Stores/Finance define authoritative physical receipt evidence for each procurement class and whether ShipmentInvoice creation must wait for receipt or an approved exception.
- Q19-G02: define expected-versus-received quantity semantics, tolerance, partial delivery, UOM conversion, discrepancy and rejected-quantity treatment.
- Q19-G03: map ShipmentInvoiceItem, PurchaseOrderItem.QuantityInvoiced, ShipmentDocument, ShipmentDiscrepancy, StockEntry/StoreReceipt and ItemGrn to a canonical receipt/lot event.
- Q19-G04: Finance owner confirms whether PurchaseOrderInvoice, ShipmentInvoice and BillingSheet are distinct obligations, parent/child representations or legacy alternatives; define unique supplier invoice identity and no-double-count policy.
- Q19-G05: obtain sanitized PO, supplier invoice, delivery note, GRN, discrepancy, billing-sheet and Tally samples for one complete and one partial-delivery case.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
