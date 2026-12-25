# FIN-R05-Q02 — Dispatch, proof of delivery and invoice-report lineage

Date: 2026-12-23. Baseline: `desmond-latest` at `72ea6f10591477432f393bc23941d7aaf425c1c3`. Status: **source-qualified observation; not accounting policy, runtime acceptance or implementation authorization.**

## 1. Questions

1. Does the customer-invoice report include both current CommercialTransaction invoices and the older Invoice/ProformaInvoice population?
2. What exact evidence separates loading, waybill issue, dispatch, in-transit status, POD, partial delivery and full delivery?
3. How does the current CommercialTransaction shipping path relate to the older invoice-linked finished-goods workflow?
4. Does the sold-batch/credit-note lookup retain original invoice and batch price lineage across both paths?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `APP/Repository/ReportRepository.CustomerInvoices.cs` | `554d8828abad353abdaa6c4994d147402b28aaed` | Combined customer-invoice report populations and amount fallback |
| `tests/APP.Tests/Reporting/CustomerInvoicesReportTests.cs` | `608815bb4c0e527a7abe61ef7961194c16cf7a7c` | Report status, period, void and saved-amount fallback tests |
| `APP/Services/Shipping/ShippingService.cs` | `0a50fd44b3c9057c88bb733d55bdabc15f6af5e9` | CommercialTransaction loading, partial loading and pre-approval rules |
| `APP/Services/Shipping/ShippingService.Waybills.cs` | `39aa9741d48363c7b9c6ca9877747fb04150bf90` | Waybill issue, dispatch, POD and packing-list state projection |
| `DOMAIN/Entities/Shipping/Shipping.cs` | `d7bba0827a887f221feb5ff199ef82e9322cadae` | LoadingRecord, ShipmentWaybill and line identities |
| `API/Controllers/ShippingController.cs` | `ce1ecbbfe029a874b5dc1688b6f0839ae6daf9bc` | Current shipping API and permission boundaries |
| `tests/APP.Tests/FinishedGoods/ShippingTests.cs` | `9084f2f1598068bec14edd9095fffd7db1e695a2` | Loading, waybill, dispatch, POD, partial delivery and pre-approval tests |
| `APP/Services/FinishedGoods/FinishedGoodsWorkflow.cs` | `8e9b5d948fbea1bdbd492926cac25b6605c64815` | Older invoice-linked waybill, commercial clearance, dispatch and delivery |
| `APP/Services/FinishedGoods/FinishedGoodsWorkflow.Corrections.cs` | `e97c499871a1cc34fffe400e7631f54c15d81e53` | Legacy invoice void restrictions and dispatched/paid correction boundary |
| `APP/Services/Costing/CreditNoteService.Queries.cs` | `6e0fb0ca41c85be9ebc5962761b7804f76ad0b10` | Sold batch quantities and price lookup across both invoice paths |
| `DOMAIN/Entities/Invoices/Invoice.cs` | `5943f6370dbebea85604608882dc3ce6e7bcf2a4` | Legacy Invoice/ProformaInvoice identity |
| `DOMAIN/Entities/CommercialTransactions/CommercialTransaction.cs` | `40940999cd670eb5633729256552d2ea20a9c355` | Commercial invoice code and transaction identity |
| `docs/finished-goods-workflow.md` | `3d9ac3903a697f6581e58024e3149f44c405d8a1` | Operationally documented current and legacy FG sequence |

These are exact retrieved blob hashes at the stated target baseline. This selection is not an exhaustive audit of every deployed caller, migration or customer transaction.

## 3. Findings

### 3.1 The customer-invoice report already combines both invoice populations

The selected customer-invoice report is not the AR aging report. It includes:
- CommercialTransaction invoices where customer matches, transaction status is Approved, InvoiceCode exists, and InvoiceGeneratedAt falls in the requested period.
- Earlier `Invoice` records where customer matches, the invoice is not voided, and CreatedAt falls in the requested period.

For CommercialTransaction rows it uses invoice-generation time and the commercial transaction's saved line amounts/currencies. For the earlier Invoice route, it uses the saved InvoiceAmounts as the amount owed. Proforma product lines are used for department/product detail only when their per-currency totals agree with saved invoice amounts within the implementation tolerance; otherwise it falls back to the saved invoice amounts.

The tests cover commercial transaction status filtering, period boundaries, department/currency grouping, exclusion of voided legacy invoices, and fallback to saved invoice totals when proforma lines do not reconcile.

**Correction in scope:** Q01's finding concerns the selected PaymentRepository AR aging and CustomerRepository credit exposure paths, not every customer invoice report. This customer-invoice report does include both populations. The divergence between invoice register, AR aging and credit exposure remains a critical completeness gate.

### 3.2 Current CommercialTransaction shipping path

The current source lineage is:

`CommercialTransaction → LoadingRecord → LoadingRecordLine → ShipmentWaybill → ShipmentWaybillLine`

Each loading line retains packing-list, product, packing style, transfer-note/batch and loaded-pack quantity. One transaction can be fulfilled through multiple loading records. Loading can happen before the transaction is approved to customer orders; the source tests verify that waybill issue and dispatch remain blocked until approval.

One waybill is created per loading record from packs actually loaded. Issuing a waybill does not move stock. Dispatch issues the loaded base quantity from each referenced batch, sets the waybill to Dispatched/InTransit and is protected against repeat dispatch. Thus:
- loading is custody on site, not dispatch;
- waybill issue is transport documentation, not dispatch;
- dispatch is the physical stock issue/departure event;
- POD is subsequent evidence of what the customer received.

The current ShipmentWaybill entity links to LoadingRecord and does not expose a direct InvoiceId. LoadingRecord links to CommercialTransaction, which stores invoice code/generation metadata. Preserve this source chain; do not manufacture an Invoice entity or infer revenue solely from a waybill.

### 3.3 POD and partial delivery semantics

POD requires a reference, receiver and one delivered-pack quantity for every waybill line. A Delivered request is valid only when delivered packs equal all loaded packs. PartiallyDelivered requires a positive quantity below the loaded total and explanatory notes. DeliveryExceptions also requires explanatory notes. The line quantity must be whole and cannot exceed loaded packs.

For any POD status other than InTransit, the implementation sets the waybill's coarse `Status` to `Delivered`; the separate `ShipmentStatus` retains Delivered, PartiallyDelivered or DeliveryExceptions. The packing-list `DeliveredAt` is set once all its waybills have the coarse status Delivered. Consequently, that packing-list timestamp means all carrying waybills have completed a POD/status submission, not that every pack was accepted by the customer. For partial or exception PODs, accepted quantity remains the per-line DeliveredPacks value and must be reconciled separately.

### 3.4 Older invoice-linked finished-goods path

The older FinishedGoodsWorkflow creates a `ProductionOrderWaybill` linked directly to a legacy `Invoice`. It requires that invoice to belong to the packing-list allocation and that the customer's PO is verified. Commercial clearance requires an issued invoice, confirmation of payment or credit terms, reason and customer authorization reference. Dispatch additionally requires loading, costing confirmation, commercial clearance, the invoice-linked waybill, eligible batch stock and exit evidence.

Its delivery method records receiver, POD reference, condition and accepted/damaged/short quantities, requiring those quantities to sum exactly to the dispatched amount. The legacy void path refuses a simple invoice void after dispatch or after a non-rejected CustomerInvoice payment exists; dispatched or paid invoices require financial credit/reversal instead.

This is a second source lineage, not a synonym for the current ShipmentWaybill workflow. Its operational usage and migration status still require qualification.

### 3.5 Credit-note sold-batch lookup

The sold-batch query derives quantity from non-ready shipment waybills (using delivered packs when a POD has advanced the waybill, otherwise loaded packs) or from dispatched packing lists without waybills. Its pricing lookup uses approved CommercialTransaction invoice lines when invoice code and generation timestamp exist; otherwise it falls back to the latest non-voided legacy Invoice linked to the proforma. Sales-return quantities awaiting approval or approved are counted against the previously sold quantity to prevent a further return beyond the remaining eligible packs.

This provides batch and original selling-price lineage across both routes. It does not itself allocate the approved credit amount to an AR open item, record a cash refund, or prove bank settlement.

## 4. Qualification conclusion

Within the inspected source and tests:
- the customer-invoice report includes both current and earlier invoice populations;
- selected AR aging and customer-credit queries remain based on legacy Invoice/InvoiceAmount and CustomerInvoice Payment rows;
- the current shipping path is CommercialTransaction-linked, while the older FG workflow is legacy-Invoice-linked;
- loading, waybill issue, dispatch and POD are distinct;
- coarse DeliveredAt/status may mean all PODs have been recorded even where a waybill reports partial delivery or delivery exceptions;
- credit-note batch lookup can resolve invoice price from either route, but the credit note is not an AR allocation or refund.

These findings do not decide legal transfer of control, revenue recognition date, receivable recognition, treatment of short/damaged goods, or customer-specific contract terms. No customer contracts, signed PODs, production database, live tenant configuration, bank records or Tally vouchers were inspected.

## 5. Required next research

1. Inspect every current and legacy invoice/report/AR caller and establish a reconciled invoice register → open-item → customer statement map.
2. Trace each current and legacy dispatch writer, packing-list release/revision, waybill/POD correction, return and recall; prove which workflow is active for which records.
3. Obtain sanitized examples pairing commercial invoice, customer PO, packing list, batch, loading records, waybills, full/partial/exception POD, credit note, payment and Tally voucher.
4. Obtain customer contract terms and Finance/legal approval for transfer-of-control, partial acceptance, shortage/damage, revenue and AR dates.
5. Reconcile credit-note sold quantity, delivered quantity, original invoice price, AR credit allocation and actual refund/offset separately.
6. Qualify historical as-of behavior and source migration before any ledger or Tally cutover.

## 6. Proposed controls (not decisions)

- Keep commercial invoice register, legal receivable/open item, revenue recognition, physical dispatch, POD acceptance and bank settlement as separate records/events.
- Canonicalize shipment slices by source workflow, transaction/invoice, packing-list, batch, waybill line, loaded quantity and delivered quantity; preserve both current and legacy lineage.
- Treat full delivery, partial delivery and delivery exception as separate evidence states; never derive full acceptance from a generic DeliveredAt marker alone.
- Link sales-return credit to the original open item using stable source IDs plus batch/quantity/value lineage, not invoice number text alone.
- Preserve FIN-D001 packing-list, customer invoice and dispatch outputs; all future changes require exact regression equivalence.
- Journal and revenue outcomes remain blocked pending approved legal entity, contract, policy, rule version, period, tax and Finance acceptance.

## 7. Proposed status

Q02 source qualification: **bounded tranche documented**. Independent review, customer/Tally evidence, Finance/legal policy acceptance and implementation authorization: **outstanding**.
