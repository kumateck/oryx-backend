# FIN-R04-Q28 — Supplier invoice identity and duplicate-prevention boundary

Date: 2026-12-23. Baseline: `755b5e2c01067b04a8621c164a2204e4e9c9b315` (Q27 payment rejection/retry/reversal research merged). Status: bounded source qualification; deployed database uniqueness and production duplicate exposure not verified.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/ItemGrns/ItemGrn.cs` | `a840dc3fc5474c9d8e37f96e64ee75c44b6f3855` | Supplier + InvoiceNumber + Item + QuantityReceived |
| `DOMAIN/Entities/ItemGrns/CreateItemGrnRequest.cs` | `089cc079b5b2d70a352dfc49c74d5218ab533711` | Required API invoice number and quantity fields |
| `APP/Repository/ItemGrnRepository.cs` | `8847cec6d1e621c2fab2ccc7934939c39c402c0f` | Create/update performs no inspected duplicate invoice-number check |
| `INFRASTRUCTURE/Migrations/20260316134036_AddItemProcurementProcessAndGrn.cs` | `4a273e118bb283a5eeefddf7e9d4f308a965d135` | ItemGrn InvoiceNumber column and indexes |
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrderInvoice.cs` | `aa39616db29f7ca0075d9235d8656abecd073bbc` | PO invoice Code, PO link, batch items and charges |
| `DOMAIN/Entities/PurchaseOrders/Request/CreatePurchaseOrderInvoiceRequest.cs` | `8eb86384377e542b2f7c2a2311a517ee5d04e2d3` | PO invoice Code and PO/charge request |
| `DOMAIN/Entities/Shipments/ShipmentDocument.cs` | `015b3254b73fda526b5a855ce0b20221bdf117ea` | ShipmentInvoice Code, SupplierId, line PO link and FulfillmentRequestKey |
| `DOMAIN/Entities/Shipments/Request/CreateShipmentDocumentRequest.cs` | `64c926f753a29c03481f60a94d475b586372f123` | ShipmentInvoice Code/SupplierId and PO line request; no supplier legal invoice number field |
| `DOMAIN/Entities/PurchaseOrders/BillingSheet.cs` | `c37c1aec4435145c078c080568460f492a993300` | BillingSheet Code, InvoiceId and charge collection |
| `DOMAIN/Entities/PurchaseOrders/Request/CreateBillingSheetRequest.cs` | `6db7f1089592e8572009b32b537bb9cb5d2afd04` | BillingSheet Code and ShipmentInvoice InvoiceId |
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | PO invoice creation and BillingSheet duplicate precheck |
| `APP/Services/Procurement/ShipmentInvoiceCreation.cs` | `98a85c704b787c98e65f560c9aaaf598222dd952` | ShipmentInvoice Code duplicate precheck |
| `INFRASTRUCTURE/Context/ApplicationDbContext.cs` | `4bf05f3bb46b370f916518ac3cf889ab5a704fa9` | EF index configuration: FulfillmentRequestKey unique; no inspected unique Code/InvoiceId/InvoiceNumber index |
| `tests/APP.Tests/Repository/ShipmentInvoiceCreationTests.cs` | `73eeedb267a98841e43733e03e4b1f72b3728e98` | ShipmentInvoice creation tests; no duplicate-Code test in inspected file |

## Source-confirmed behavior

### Store ItemGrn captures a supplier invoice number but not a valued AP obligation

ItemGrn contains SupplierId, InvoiceNumber, ItemId and QuantityReceived. The API request marks InvoiceNumber required, but the migration column is nullable. CreateItemGrn validates that the item and supplier exist, then inserts; it does not check whether the same supplier InvoiceNumber already exists. UpdateItemGrn maps the request onto the existing row without a duplicate-number check. The migration creates indexes for supplier/item foreign keys but no unique supplier/invoice-number index. ItemGrn does not store invoice amount, currency, tax, supplier credit, payment identity or a link to PurchaseOrderInvoice/ShipmentInvoice.

### Three main P2P invoice records use different identity fields

PurchaseOrderInvoice has Code, PurchaseOrderId, batch items and charges. CreatePurchaseOrderInvoice validates approved manufacturers, calculates due date and inserts; the inspected method has no duplicate Code check and the model does not expose a separate supplier legal invoice-number field.

ShipmentInvoice has Code and optional SupplierId. ShipmentInvoiceCreation checks for an existing Code before insert. ApplicationDbContext configures a unique index on FulfillmentRequestKey, but the inspected model configuration does not declare a unique index on Code. The application-level AnyAsync precheck is not a database concurrency guarantee; concurrent requests may both pass the check unless a deployed constraint or external control exists. No deployed schema was inspected.

BillingSheet has Code and InvoiceId (a ShipmentInvoice FK). CreateBillingSheet checks whether a BillingSheet already exists for that InvoiceId before insert. The inspected model configuration/migrations did not reveal a unique index on InvoiceId; the precheck alone is vulnerable to concurrent creation unless the deployed database adds a constraint not represented in the inspected source.

### No common supplier legal invoice identity is demonstrated

ItemGrn.InvoiceNumber is the only explicit supplier invoice-number field in these inspected P2P contracts. The other invoice entities use Code, and BillingSheet links to a ShipmentInvoice by InvoiceId. There is no shared normalized supplier legal invoice identity, invoice date, supplier tax identifier, document type/series, correction/supersession link or cross-source uniqueness rule connecting ItemGrn, PurchaseOrderInvoice and ShipmentInvoice. Q19's separate payable identity and Q18's GRN boundary remain controlling: separate records may represent related stages or the same economic purchase, and source evidence does not establish whether they are duplicate obligations.

### Limitations

- This is source/model/migration inspection, not a live PostgreSQL constraint or data audit.
- The EF model and named migration search was bounded; no deployed tenant schema was queried.
- No production supplier invoices, GRNs, duplicates, credit notes or Tally extracts were accessed.
- Search for dedicated ItemGrn duplicate tests returned no test path; the inspected ShipmentInvoice creation test file does not cover duplicate Code or concurrent create.
- No tests were executed; no claim is made that all database triggers, external integrations or manual controls are absent.

## Proposed acceptance scenarios — not executed

- R04-O198: create two ItemGrns for the same supplier and normalized InvoiceNumber (including case/spacing variants); reject or route as an explicit duplicate/line-split case without silent duplicate receipt evidence.
- R04-O199: create duplicate PurchaseOrderInvoice Code for the same or different PO/supplier; enforce a defined identity rule and concurrency-safe uniqueness.
- R04-O200: concurrently create ShipmentInvoices with the same Code; database/idempotency control must prevent duplicate source documents despite application prechecks.
- R04-O201: concurrently create BillingSheets for the same ShipmentInvoice InvoiceId; enforce one authoritative billing-sheet relationship under race and retry.
- R04-O202: same supplier legal invoice is represented in ItemGrn, PurchaseOrderInvoice and/or ShipmentInvoice/BillingSheet; canonical cross-document identity detects duplicate AP while preserving receipt/charge evidence.
- R04-O203: supplier issues corrected/replacement invoice or credit note using the same legal invoice number; preserve original document, correction reason, supersession/credit linkage and tax/AP adjustment without either duplicate recognition or loss of audit trail.

## Gates

- Q28-G01: Finance/Procurement define the legal supplier invoice identity by supplier legal entity, normalized number/series, date, jurisdiction and document type; distinguish it from internal Code.
- Q28-G02: define one canonical invoice/receipt identity across ItemGrn, ShipmentInvoice, PurchaseOrderInvoice, BillingSheet and store-vendor legacy documents; determine parent/child versus alternative records.
- Q28-G03: define database-backed uniqueness and concurrency/idempotency rules, including soft-deleted, rejected, corrected and legitimately reissued documents.
- Q28-G04: define supplier invoice correction, credit note, replacement and duplicate exception workflow with immutable history.
- Q28-G05: obtain sanitized examples of supplier legal invoices, GRNs, duplicates, corrections and matching Tally entries; none accessed.
- Q28-G06: inspect deployed PostgreSQL constraints/triggers and all desktop/import/offline/job writers before closing duplicate-prevention qualification.

FIN-D001 unchanged. FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04 and FIN-R04 X01–X06 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
