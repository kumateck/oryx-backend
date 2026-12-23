# FIN-R04-Q25 — Partially linked purchase-order mutation and cancellation

Date: 2026-12-23. Baseline: `3f7352061b89f456cf2e1e2143f4d32f9952fb57` (Q24 supplier tax/withholding settlement merged). Status: bounded source qualification; no implementation authorization.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | PO update, first-step update, revision, cancel and soft-delete methods |
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrder.cs` | `60c742a3d7d5fe65876b2faef30a2d8c8941ca80` | PurchaseOrderStatus, PurchaseOrderItem.QuantityInvoiced and revision history |
| `DOMAIN/Entities/PurchaseOrders/RevisedPurchaseOrder.cs` | `c21ba12d1f8fc77741093d4e43959048e5d85906` | Before/after revision values and Add/Update/Remove/ChangeSource/ReassignSupplier operations |
| `API/Controllers/ProcurementController.cs` | `910816592ace96b63acc03f9b4362298fdc598a8` | Update/cancel/revise/delete endpoints and permission boundaries |
| `APP/Services/Procurement/ShipmentInvoiceCreation.cs` | `98a85c704b787c98e65f560c9aaaf598222dd952` | Cumulative PO quantity invoicing and PartiallyLinked/Linked status transitions |
| `DOMAIN/Entities/Shipments/ShipmentDocument.cs` | `015b3254b73fda526b5a855ce0b20221bdf117ea` | ShipmentInvoiceItem PO/material and received-quantity lineage |
| `APP/Repository/MaterialPipelineQuery.cs` | `7ca1b271ac4f113344a343c89df451ab9bd3d09b` | Pipeline excludes Cancelled and Revised purchase orders |
| `tests/APP.Tests/Repository/MaterialPipelineQueryTests.cs` | `108c52f4bb22e5fc38c46cc1dc9904d62136b20c` | Partial delivery pipeline fixture with PO QuantityInvoiced and ShipmentDocument |
| `tests/APP.Tests/Repository/ShipmentInvoiceCreationTests.cs` | `73eeedb267a98841e43733e03e4b1f72b3728e98` | PO quantity cap, partial receipt and status transition test definitions |

## Source-confirmed behavior

### Partial linkage is a normal purchase-order state

ShipmentInvoiceCreation increments PurchaseOrderItem.QuantityInvoiced by each request line's ReceivedQuantity. It sets the order status to Linked only when every PO item has QuantityInvoiced equal to Quantity; otherwise it sets PartiallyLinked. The existing tests cover partial receipt retaining an open PO quantity and a pipeline fixture with QuantityInvoiced below the ordered quantity plus a ShipmentDocument.

### Mutation guards distinguish Linked from PartiallyLinked

UpdatePurchaseOrder, UpdatePurchaseOrderSFirstStep and RevisePurchaseOrder reject only when the current order status is exactly Linked. A PartiallyLinked order passes those status guards. UpdatePurchaseOrder maps the supplied request and resets status to PendingCheck; the first-step method updates commercial/delivery terms. RevisePurchaseOrder supports source reassignment, source change, add item, update item and remove item. UpdateItem writes new quantity/UOM/price without comparing the new quantity with existing QuantityInvoiced. RemoveItem deletes the PurchaseOrderItem row without an inspected guard for prior invoiced quantity, shipment invoice lines, receipt or payment evidence.

Consequently, an order can be partially invoiced/received and still enter update/revision paths. Reducing its ordered quantity below QuantityInvoiced can make the source order quantity lower than already invoiced quantity. Removing or changing a line can weaken the trace from the original PO line to ShipmentInvoiceItem and related shipment/receipt evidence. The inspected source does not show a controlled debit/credit amendment or an immutable commercial revision gate tied to invoiced/received quantities.

### Cancellation has no inspected lifecycle guard

CancelPurchaseOrder loads the order, sets Status=Cancelled and saves. The inspected method does not restrict cancellation by current status or check QuantityInvoiced, ShipmentInvoice, ShipmentDocument, receipt/stock, PurchaseOrderInvoice, BillingSheet or Payment links. A fully or partially linked order can therefore be marked Cancelled through this method unless another external workflow/permission control prevents it. The endpoint has separate local/foreign cancellation permissions, but the repository method does not perform a linked-obligation check.

DeletePurchaseOrder is a soft delete and blocks only Status=Linked. PartiallyLinked orders are not blocked by that guard. MaterialPipelineQuery excludes Cancelled and Revised orders; normal soft-delete query filters also hide deleted purchase orders from ordinary queries. ShipmentInvoice/AP source records are separate and may remain visible after the PO is cancelled or deleted. The source paths do not prove that the AP liability is removed, but they do show that the procurement pipeline can omit the order while invoice/payment evidence persists.

### Limitations

- Inspection is bounded to named repository/entity/controller/pipeline/test files.
- No production PO, supplier acknowledgement, invoice, receipt, Payment or Tally record was inspected.
- Existing tests were read but not executed; no test was found in the inspected test files for cancelling, deleting or revising a partially linked PO with downstream invoice/receipt evidence.
- No claim is made that every desktop/offline/import/job writer or external contract is covered.

## Proposed acceptance scenarios — not executed

- R04-O181: cancel a PartiallyLinked PO with ShipmentInvoice/ShipmentDocument/receipt evidence; block cancellation or preserve explicit residual, received, invoiced and payable obligations with audit.
- R04-O182: cancel a fully Linked PO with outstanding AP or Payment history; prevent cancellation from hiding the procurement source or changing liability/settlement evidence.
- R04-O183: revise a PartiallyLinked PO line quantity below QuantityInvoiced; reject or require controlled amendment that preserves the original quantity and already invoiced slice.
- R04-O184: remove, reassign or change-source a PO line with existing ShipmentInvoice/receipt/stock evidence; retain immutable line lineage and linked source records.
- R04-O185: soft-delete a PartiallyLinked PO; preserve procurement, invoice and receipt history in search, AP and audit views, or block deletion.
- R04-O186: attempt further ShipmentInvoice creation after PO cancellation/revision; enforce a consistent open-quantity and lifecycle policy without exceeding the approved residual or duplicating received/invoiced quantity.

## Gates

- Q25-G01: Procurement/Finance define whether partially linked POs may be edited, revised, cancelled or deleted and the permitted residual-quantity rules.
- Q25-G02: define immutable PO line revisions and amendment treatment after any invoiced, shipped, received, accepted or paid quantity.
- Q25-G03: require cross-document checks for ShipmentInvoice, ShipmentDocument, discrepancy, StockEntry/GRN, PurchaseOrderInvoice, BillingSheet and Payment before cancellation/deletion.
- Q25-G04: define how cancelled/revised/deleted POs remain discoverable in procurement pipeline, AP, audit and historical reporting.
- Q25-G05: obtain sanitized examples of full/partial PO fulfilment, cancellation, supplier change, invoice correction and Tally/AP reconciliation; none accessed.
- Q25-G06: independent Procurement and Finance review approves transition matrix and regression oracles before implementation.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. FIN-R04 X01–X06 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
