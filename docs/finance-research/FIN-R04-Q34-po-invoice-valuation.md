# FIN-R04-Q34 — Purchase-order invoice valuation, line matching and due-date basis

Date: 2026-12-23. Research baseline: `135765c0fe07670086266e9872ad5c9ff5b3a35b` (Q33 merged); documentation delivery base: `074822886b4e2183ee698249d279faaaf8210af2`. Status: bounded source qualification; supplier invoice, matching and accounting policy remain open.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | Create/update PO invoice and derive DueDate from current date plus PO terms |
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrderInvoice.cs` | `aa39616db29f7ca0075d9235d8656abecd073bbc` | Header, batch item and charge fields |
| `DOMAIN/Entities/PurchaseOrders/Request/CreatePurchaseOrderInvoiceRequest.cs` | `8eb86384377e542b2f7c2a2311a517ee5d04e2d3` | Invoice creation payload |
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrder.cs` | `60c742a3d7d5fe65876b2faef30a2d8c8941ca80` | PO item quantity, price, UOM, currency and commercial totals |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | PurchaseOrderInvoice payable total derived exclusively from charge rows |
| `API/Controllers/ProcurementController.cs` | `910816592ace96b63acc03f9b4362298fdc598a8` | PO invoice create/update/delete permissions and routes |
| `INFRASTRUCTURE/Migrations/20250915232706_Initial.cs` | `db928092db2db6bd87b89e36d10becdc41d27b3b` | PO invoice, batch item, charge and PO item schema/indexes |
| `tests/APP.Tests/ApprovedVendorLists/ApprovedVendorListTests.cs` | `e12311614dde431452bbc3c58c964fbc5128d3c5` | Selected PO invoice test checks approved-manufacturer eligibility |

## Source-qualified findings

### 1. PO commercial lines and PO invoice batch lines are not directly linked

PurchaseOrderItem stores MaterialId, UoMId, Quantity, QuantityInvoiced, Price, PriceUoM and optional CurrencyId. PurchaseOrderInvoice.BatchItem stores only BatchNumber, ManufacturerId, Quantity and PurchaseOrderInvoiceId. It has no PurchaseOrderItemId, MaterialId, UoM, unit price, line amount or currency. The invoice header stores Code, PurchaseOrderId, BatchItems, Charges and DueDate. The inspected schema therefore does not establish a direct per-batch/per-invoice-line crosswalk to the ordered material, price unit or outstanding quantity.

A purchase order invoice can be associated with a PO and manufacturer eligibility can be checked, but the inspected create path does not compare BatchItem quantities with individual PO item remaining quantities or reconcile invoice line prices/currencies against PO prices. Q32 separately qualifies the upstream receipt distribution/checklist/GRN lineage; it does not supply the missing PurchaseOrderItem link on BatchItem.

### 2. Payable amount is charge-based, not derived from PO material lines

PurchaseOrderCharge stores Description, Amount and nullable CurrencyId. PaymentRepository.GetPurchaseOrderInvoiceTotals loads Charges and returns one payable total per charge currency; it does not calculate payable amount from PurchaseOrder.Items.Price, Quantity or TotalFobValue/TotalCifValue. The resolver rejects payment if any charge has no currency. The current contract does not type a charge as goods value, freight, insurance, duty, VAT, withholding or other ancillary amount, nor link a charge to a PO item, receipt, invoice line or cost object.

This is not proof that the user interface or a supplier attachment does not contain additional evidence; it is the boundary of the inspected API/entity and shared payable resolver. Finance must confirm whether charges are intended to hold the complete legal invoice value or only additional charges. No material-line payable value should be inferred from batch quantity alone.

### 3. DueDate is derived from record creation date, not supplier invoice date

CreatePurchaseOrderInvoiceRequest contains Code, PurchaseOrderId, BatchItems and Charges; it has no supplier invoice date, tax invoice number, invoice document attachment or explicit invoice currency. The entity stores DueDate but no invoice date. CreatePurchaseOrderInvoice reads PurchaseOrder.TermsOfPayment.DueDays and sets DueDate to DateTime.UtcNow.Date plus DueDays. Thus the due-date basis is the application record-creation date, not a captured supplier invoice date or a verified receipt/acceptance date. The migration's later historical backfill uses PurchaseOrder.CreatedAt plus terms when DueDate is null (Q33), which is a separate historical basis and must be reconciled rather than assumed identical to live creation behavior.

### 4. Validation and test scope

The create path checks approved manufacturer eligibility for requested batch manufacturers, maps the request, sets CreatedById, derives DueDate and saves. The selected ApprovedVendorList test confirms an unapproved manufacturer is rejected; it does not establish three-/four-way matching, ordered-versus-invoiced quantity validation, price/currency variance, tax validation or invoice-date terms. No tests were executed in this tranche.

The initial migration defines nullable PurchaseOrderInvoices.Code and indexes the PO FK and audit fields; it does not add a unique supplier/legal invoice identity. Q29 remains the controlling tranche for duplicate supplier invoice identity and cross-source duplicate-payable questions.

## Proposed acceptance scenarios — not executed

- R04-O237: each supplier invoice batch/receipt line is linked to one exact PO item/material/UOM and invoice line; partial deliveries/invoices consume the correct remaining quantity exactly once.
- R04-O238: compare invoiced unit price, PriceUoM and currency with approved PO item terms; differences require explicit tolerance, reason and authorized variance approval.
- R04-O239: payable value is built from explicit supplier invoice line values and typed charge/tax components; batch quantities alone do not create an inferred amount, and every component has a currency and source.
- R04-O240: a PO invoice charge has missing or mixed currency, or conflicts with PO/item invoice currency; block payment or require an explicitly supported multi-currency invoice contract and reconciliation.
- R04-O241: due date is derived from the approved contractual basis (supplier invoice date, receipt/acceptance date or other signed term), preserving the source date; record-creation date must not silently substitute.
- R04-O242: FOB/CIF, freight, insurance, duty, VAT/withholding and other ancillary charges are classified and allocated once to the appropriate payable/cost object without double counting or altering FIN-D001 protected FG costing outputs.

## Gates

- Q34-G01: Finance/Procurement defines the PO item → supplier invoice line → shipment/receipt batch → GRN crosswalk, including partial deliveries and multiple invoices.
- Q34-G02: approve quantity, UOM, price-UOM, currency, price variance tolerances and exception authorization.
- Q34-G03: define whether PurchaseOrderCharge contains full legal invoice value or ancillary charges only; classify tax, freight, insurance, duty and non-capitalizable amounts.
- Q34-G04: approve invoice date, receipt/acceptance date and contractual due-date basis for live creation and historical migration; reconcile Q33's differing backfill.
- Q34-G05: define deterministic charge allocation and prevent duplicate capitalization; preserve FIN-D001's protected finished-goods costing and packing-list behavior.
- Q34-G06: obtain sanitized supplier invoice, approved PO, distribution/GRN and Tally examples; Finance/QA independently approve expected quantity/value/currency outcomes.

FIN-D001 unchanged. FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04 and FIN-R04 X01–X06 remain open. R04-G03/G04/G13/G14 are expanded, not closed. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
