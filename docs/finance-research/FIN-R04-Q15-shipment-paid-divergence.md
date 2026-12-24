# FIN-R04-Q15 — Shipment invoice legacy PaidAt versus shared Payment divergence

Date: 2026-12-23. Baseline: `5a2f7dbb0ddf15fdc2f986be19003eac8106b107` (Q14 merged). Status: bounded source qualification; corrective extension to Q14's writer inventory.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | Single and bulk ShipmentInvoice PaidAt direct writers |
| `API/Controllers/ProcurementController.cs` | `910816592ace96b63acc03f9b4362298fdc598a8` | Single and bulk paid endpoints, CanRecordPayment |
| `APP/IRepository/IProcurementRepository.cs` | `94d73cfced72e65e7e61e881cccd1f9cec8dc1df` | Single/bulk repository contract |
| `DOMAIN/Entities/Shipments/ShipmentDocument.cs` | `015b3254b73fda526b5a855ce0b20221bdf117ea` | ShipmentInvoice.PaidAt, TotalCost, CurrencyId, DueDate and no-charge kind |
| `DOMAIN/Entities/Shipments/ShipmentDocumentDto.cs` | `505d00f79fa814370baa87b51418246dec973fec` | DTO exposes PaidAt alongside AmountPaid and OutstandingBalance |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Shared ShipmentInvoice payable resolver uses same ShipmentInvoices entity |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP report loads ShipmentInvoices and subtracts approved Payment sums |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Balance derives AmountPaid from approved Payment rows only |
| `docs/finance-research/FIN-R02-events.md` | `5882f7e605fbde0dc9b819a243067811825c1341` | Existing E103 direct-paid finding and E104 separate item invoice route |
| `docs/cashflow-srm-crm-roadmap.md` | `8acf3433542b08cb1f1a5b6a167fede4af177d28` | Historical design rationale and original paid-flag gap |

## Source-confirmed direct writes

`ProcurementRepository.MarkShipmentInvoiceAsPaid` loads the ShipmentInvoice, rejects a missing invoice and rejects the no-charge shortage make-up kind. It then sets a linked generic BillingSheet status to Paid, writes ShipmentInvoice.PaidAt and LastUpdatedById, and saves. It does not create a Payment row, validate total/currency/outstanding balance, require a bank/cash reference or method, check prior PaidAt, or verify that the linked billing sheet is approved. The single endpoint is protected by CanRecordPayment.

`MarkMultipleShipmentInvoicesAsPaid` rejects an empty ID list and any selected no-charge make-up invoice, then bulk updates matching ShipmentInvoices.PaidAt/LastUpdatedById and linked BillingSheets.Status=Paid. It does not verify that every supplied ID exists, reject duplicate IDs, reject already-paid records, validate amount/currency/outstanding balance, create Payment rows, capture reference/method, or use an explicit transaction in the inspected method. The bulk endpoint also uses CanRecordPayment.

Unlike the distinct ItemShipmentInvoice described in Q14, this ShipmentInvoice is the exact entity supported by PayableType.ShipmentInvoice. Therefore the same invoice can simultaneously have a legacy PaidAt marker and a shared Payment-derived AmountPaid/OutstandingBalance. The DTO exposes all three concepts.

The shared resolver obtains invoice TotalCost/CurrencyId; PaymentBalanceQuery derives AmountPaid exclusively from approved Payment rows. AP report lines include the same ShipmentInvoice and subtract only approved Payment sums. A legacy mark-paid call therefore changes PaidAt (and linked BillingSheet status) but does not reduce shared Payment outstanding balance or AP report outstanding. This creates a source-confirmed divergence and can leave a fully paid operational marker alongside a fully outstanding shared payable. Conversely, an approved Payment can reduce the shared balance while PaidAt remains null. No production rows were inspected; actual overlap/value is unknown.

The existing FIN-R02 E103 already identifies manual shipment invoice paid single/bulk as an operational status writer and calls for reconciliation with Payment rows and bank evidence. Q15 pins and expands that finding; it does not claim a new runtime test result. The earlier Q14 inventory should be read as bounded at its time and is corrected here to include this fifth legacy direct-write family.

## Proposed acceptance scenarios — not executed

- R04-O123: single legacy MarkShipmentInvoiceAsPaid sets PaidAt without Payment; AP must expose the unresolved divergence and block treating PaidAt as settlement proof.
- R04-O124: bulk mark-paid request mixes valid, nonexistent, duplicate and already-paid IDs; reject atomically or report per-item results without silent partial success.
- R04-O125: shared Payment approved while legacy PaidAt is null, or PaidAt set while Payment is absent/pending/rejected; derive a consistent, explicitly separated status and prevent duplicate payment.
- R04-O126: generic BillingSheet.Status is set Paid through linked shipment invoice mark-paid; reconcile charge-level Payment rows and preserve partial allocations instead of treating parent status as settlement.
- R04-O127: a no-charge make-up invoice is included in single/bulk mark-paid; reject consistently and prove no related billing status or paid marker changes.

## Gates

- Q15-G01: Finance/product owner selects authoritative status semantics for ShipmentInvoice.PaidAt versus Payment and BillingSheet.Status.
- Q15-G02: obtain sanitized live cases for single/bulk direct-paid operations and match Payment rows, bank statements and Tally.
- Q15-G03: establish migration/repair strategy for historical PaidAt rows with no Payment reference; do not infer bank settlement from PaidAt.
- Q15-G04: define atomic bulk request contract, duplicate/missing-ID behavior and per-invoice audit evidence.
- Q15-G05: reconcile billing-sheet parent Paid status with charge-level Payment approvals and partial payment allocation.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
