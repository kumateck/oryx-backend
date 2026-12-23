# FIN-R04-Q28 — Supplier invoice identity and duplicate payable prevention

Date: 2026-12-23. Baseline: `755b5e2c01067b04a8621c164a2204e4e9c9b315` (Q27 payment rejection/reversal qualification merged). Status: bounded source qualification; legal invoice identity and economic obligation classification remain unresolved.

## Scope and method

Q28 advances Q19-G04, which left open whether PurchaseOrderInvoice, ShipmentInvoice and BillingSheet are distinct obligations, parent/child records or alternative representations of one supplier purchase. It inspects the three document models, create/update paths, Payment payable resolvers, current EF model snapshot and relevant test definitions. Q16 remains authoritative for mutation/deletion after Payment; Q28 focuses on document identity, duplicate code constraints and parallel payable-source identity. This is not a complete migration/runtime or production-data audit.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrderInvoice.cs` | `aa39616db29f7ca0075d9235d8656abecd073bbc` | PO invoice Code, PO link, batch items, charges and due date |
| `DOMAIN/Entities/PurchaseOrders/Request/CreatePurchaseOrderInvoiceRequest.cs` | `8eb86384377e542b2f7c2a2311a517ee5d04e2d3` | Caller-supplied PO invoice Code, PO ID, batch items and charges |
| `DOMAIN/Entities/PurchaseOrders/BillingSheet.cs` | `c37c1aec4435145c078c080568460f492a993300` | BillingSheet Code, InvoiceId, SupplierId and charge/payment links |
| `DOMAIN/Entities/Shipments/ShipmentDocument.cs` | `015b3254b73fda526b5a855ce0b20221bdf117ea` | ShipmentInvoice Code, SupplierId, total, currency, PaidAt and due date |
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | PO invoice create/update/delete, BillingSheet duplicate guard/create, ShipmentInvoice update |
| `APP/Services/Procurement/ShipmentInvoiceCreation.cs` | `98a85c704b787c98e65f560c9aaaf598222dd952` | ShipmentInvoice create-time duplicate Code check and PO-line source validation |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Separate BillingSheet, ShipmentInvoice and PurchaseOrderInvoice payable resolvers |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Separate PayableType values and polymorphic source identity |
| `INFRASTRUCTURE/Migrations/ApplicationDbContextModelSnapshot.cs` | `ea72b561847efde8c6f49c5d1d97e4e85f31264f` | Current model indexes: no unique PO invoice Code, ShipmentInvoice Code or BillingSheet InvoiceId index |
| `API/Controllers/ProcurementController.cs` | `910816592ace96b63acc03f9b4362298fdc598a8` | PO invoice create/update/delete and ShipmentInvoice endpoints/permissions |
| `tests/APP.Tests/Repository/BillingSheetPricingTests.cs` | `9e2c6e8ae3566e03b6fecb4c519e1c44f5e7868e` | BillingSheet read/pricing behavior; no duplicate InvoiceId case in inspected file |
| `tests/APP.Tests/Repository/ShipmentInvoiceCreationTests.cs` | `73eeedb267a98841e43733e03e4b1f72b3728e98` | PO quantity/price/partial receipt cases; no duplicate Code case in inspected file |

## Source-qualified findings

### 1. PurchaseOrderInvoice identity

PurchaseOrderInvoice stores Code, PurchaseOrderId, BatchItems, Charges and DueDate. Its request accepts a caller-supplied Code. CreatePurchaseOrderInvoice validates approved manufacturer eligibility, maps and inserts the invoice, and derives DueDate from PO payment terms. The inspected create path contains no duplicate-Code lookup. The inspected update path maps the request onto the existing invoice without a duplicate-Code check. The current EF model snapshot shows a PurchaseOrderId index and audit indexes, but no index on Code and no unique Code constraint.

This means duplicate PurchaseOrderInvoice.Code values are not prevented by the inspected application path or current model-level unique index. The Code is an ORYX document field; the source does not establish that it is the supplier's legal invoice number. Do not silently equate it with an external tax invoice identity.

### 2. ShipmentInvoice identity

ShipmentInvoice stores Code, SupplierId, TotalCost, CurrencyId, PaidAt and DueDate. ShipmentInvoiceCreation checks whether any existing ShipmentInvoice has the requested Code before creating the record. The current model snapshot has no unique index on ShipmentInvoice.Code; it has a unique FulfillmentRequestKey index and ordinary SupplierId/CurrencyId/audit indexes. The create-time check is therefore application-level and can race under concurrent requests unless another transaction/locking guarantee exists. The inspected UpdateShipmentInvoice path maps the request without a duplicate-Code check.

The source supports a create-time duplicate check, but not a database-enforced uniqueness guarantee or consistent update-time enforcement. This finding does not claim that a duplicate has occurred in production.

### 3. BillingSheet identity

CreateBillingSheet checks whether any BillingSheet already references the supplied ShipmentInvoiceId and returns BillingSheet.Duplicate if one exists. The current model snapshot shows an ordinary (non-unique) InvoiceId index on BillingSheets. There is no model-level unique constraint enforcing one BillingSheet per ShipmentInvoice. Concurrent create requests can therefore race past the application-level AnyAsync check unless another uninspected serialization/locking boundary prevents it.

BillingSheet.Code is a separate field and its InvoiceId relationship points to a ShipmentInvoice. This is a parent/source relationship, not evidence that the BillingSheet Code is a supplier legal invoice number.

### 4. Parallel payable identities and no-double-count boundary

PaymentRepository.Payables resolves BillingSheet, ShipmentInvoice and PurchaseOrderInvoice as separate PayableType values with separate total calculations. Payment stores one PayableType/PayableId pair. The three documents can therefore produce independently payable balances in the application model.

Q19 already established that PurchaseOrderInvoice is PO-linked with batch/charge details, ShipmentInvoice is PO-line-linked with frozen price/UOM/currency, and BillingSheet is tied to a ShipmentInvoice. The inspected models do not provide one shared supplier legal invoice identity or a common cross-document parent/child identifier that proves whether these records represent distinct economic obligations or overlapping representations. Do not sum all three totals, merge their Payment balances or suppress one based on similar codes without supplier/Finance evidence.

### 5. Test and verification limits

The inspected ShipmentInvoiceCreationTests cover PO quantity cap, price/UOM snapshot and partial receipt behavior; they do not include a duplicate Code test. BillingSheetPricingTests covers read/pricing/legacy data behavior; it does not include duplicate BillingSheet-per-invoice or concurrent creation coverage. The filtered test directory contains no dedicated PurchaseOrderInvoice identity test file. This is a bounded inspection of the named test files and directory, not proof that no related test exists elsewhere.

No concurrency tests were run. No production supplier invoices, BillingSheets, PO invoices, duplicate codes, bank payments or Tally vouchers were inspected. The EF model snapshot is evidence of the current model configuration, not proof of the deployed database's exact migration state.

## Proposed acceptance scenarios — not executed

- **R04-O198 — Duplicate PurchaseOrderInvoice Code:** create two PO invoices with the same Code for different purchase orders/suppliers; apply the approved document-code scope and return a deterministic conflict where uniqueness is required.
- **R04-O199 — Concurrent ShipmentInvoice Code:** create concurrent ShipmentInvoices with the same Code; enforce uniqueness at the authoritative persistence boundary, not only through a pre-insert AnyAsync check.
- **R04-O200 — Concurrent BillingSheet per ShipmentInvoice:** create two BillingSheets for the same InvoiceId concurrently; enforce one-per-invoice if confirmed as the business rule, with deterministic conflict and no duplicate payable exposure.
- **R04-O201 — Update-time code collision:** update a PO invoice or ShipmentInvoice to another active document's Code; apply the same identity policy as creation and preserve audit history.
- **R04-O202 — Cross-document same supplier invoice:** represent one supplier legal invoice through PurchaseOrderInvoice, ShipmentInvoice and/or BillingSheet; identify canonical legal invoice identity and ensure only the approved economic obligations become AP.
- **R04-O203 — Soft-deleted code and source identity:** recreate or reuse a Code/InvoiceId after a source document is soft-deleted; preserve historical identity and prevent a deleted-but-paid source from being silently replaced or hidden.

## Gates

- **Q28-G01:** Procurement/Finance define what each document represents: ORYX operational code, supplier legal invoice number, shipment document, landed-cost charge sheet or a distinct payable.
- **Q28-G02:** Define uniqueness scope for each code: global, document-type, supplier, supplier-plus-fiscal-year or another signed rule; define case/whitespace normalization and historical duplicate treatment.
- **Q28-G03:** Define and enforce one-BillingSheet-per-ShipmentInvoice semantics, including concurrency and migration of existing duplicates if any.
- **Q28-G04:** Resolve Q19-G04's canonical supplier invoice identity and cross-document parent/child mapping; specify no-double-count behavior across the three PayableType routes.
- **Q28-G05:** Define code change and soft-delete behavior when Payment, receipt, stock, tax or supplier statement evidence already exists; Q16 mutation gates remain controlling.
- **Q28-G06:** Obtain sanitized samples of supplier legal invoices, PO invoices, shipment invoices, billing sheets and Tally AP vouchers; independent Procurement/Finance acceptance remains outstanding.

## Disposition

Q28 is a bounded source qualification of supplier invoice/document identity, create/update duplicate checks, database uniqueness and parallel payable identities. It advances Q19-G04 but does not resolve the business meaning of the three document types or close it. Q16 remains controlling for payable mutation after Payment. Q27 rejection/reversal, Q26 PO lifecycle, Q25 maker-checker, Q24 tax, Q21 settlement and all inherited FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04 and FIN-R04 X01–X06 remain open. FIN-D001 remains binding. Tally remains the financial system of record pending signed FIN-R12 cutover. No application code, schema, migration, production data or financial posting changed; no tests were executed.
