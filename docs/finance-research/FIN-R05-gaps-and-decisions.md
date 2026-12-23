# FIN-R05 — Gaps and decision register

Status: proposed research gaps; none is an approved accounting policy or implementation authorization. Q01 adds the first eight gaps. Owners are role suggestions, not assignments.

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G01 | Critical, V: CommercialTransaction.GenerateInvoice stores invoice code on CommercialTransaction; selected Payment/AR paths read legacy Invoice only | Inventory all invoice writers and reports; identify legal invoice population and canonical open-item identity; prove no omission/duplication with sanitized customer/Tally records | Finance + Engineering / R05 |
| R05-G02 | Critical, V: Customer credit exposure reads approved InvoiceAmounts less approved CustomerInvoice payments | Include every eligible current and legacy open item, approved credit allocation, advances/unapplied receipts and historical cutoff; approve currency and FX policy | AR + Treasury / R05,R08 |
| R05-G03 | Critical, V: approved sales-return credit notes are documented not to change outstanding balance; selected AR query omits CreditNotes | Define legal credit-note entitlement, original invoice linkage, allocation/offset, refund, cancellation and accounting date; reconcile credit note register to AR and cash | AR + Finance / R05 |
| R05-G04 | Critical, V/S: invoice/PO approval and dispatch/delivery are separate lifecycle facts | Determine contract-specific transfer-of-control evidence and revenue/receivable recognition date; distinguish invoice issue, dispatch, POD and customer acceptance | Finance + Legal + Sales / R05 |
| R05-G05 | High, S: commercial transaction revision snapshots PFI/invoice codes and priced lines | Define supersession, cancellation, reissue, price change and partial dispatch effects on legal invoice/open-item identity; preserve original documents | Finance + Sales / R05 |
| R05-G06 | High, S: legacy Invoice carries DueDate/TermsOfPayment and multi-currency InvoiceAmount; commercial transaction inspected fields do not carry equivalent due-date/amount rows | Qualify customer terms, due-date calculation, discounts, tax, currency, FX and aging for both populations | AR + Tax / R05,R09 |
| R05-G07 | High, V: credit-note lines store original invoice number/date and price but no inspected direct invoice/transaction/payment/refund key | Prove source batch lineage and map exact credit value to original open item without relying on document number alone | AR + FG + Engineering / R05 |
| R05-G08 | High, S: selected AR/credit paths and synthetic tests do not prove production-wide coverage | Inventory all callers, alternate writers, database constraints, desktop workflows, migrations, historical reports and production/Tally reconciliation | Engineering + Finance / R05,R12 |

## Decisions requiring Finance/legal evidence

- D05-01: Which source document is the legal customer invoice for each workflow and what is its unique legal identity?
- D05-02: Which contract/customer terms establish receivable recognition, due date and revenue transfer-of-control date?
- D05-03: How are approved credit notes applied: original open item, customer account credit, future invoice offset, cash refund, or permitted combination?
- D05-04: How are deposits/advances, unapplied receipts, short/overpayments, deductions, chargebacks and write-offs represented?
- D05-05: What are functional currency, customer statement currency, rate source/date, rounding and realized/unrealized FX rules?
- D05-06: Which tax rules, exemption evidence, invoice numbering and credit-note requirements apply to each customer/product/delivery?
- D05-07: Which signed customer/Tally/dispatch evidence proves completeness and historical cutover opening AR?

## Inherited gates — explicitly retained

FIN-R05 does not close or waive:
- FIN-R02 X01–X06 discovery/source/acceptance gates and its unresolved gap/decision register.
- FIN-R03 architecture, event-routing, posting-oracle and independent acceptance/release gates.
- FIN-R04 Q01–Q35 bounded P2P findings, external evidence gaps and 248 unexecuted proposed oracles.
- FIN-D001 preservation and regression equivalence.
- FIN-R09 Ghana tax/statutory, FIN-R08 treasury/FX and FIN-R12 Tally migration/cutover dependencies.

Tally remains the financial system of record. No implementation, journal posting, policy adoption, deployment or authority switch is approved by this register.


## Q02 additions — dispatch, POD and report lineage

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G09 | Critical, V: CustomerInvoices report merges CommercialTransaction and legacy Invoice populations, but selected AR aging and customer-credit queries use legacy Invoice only | Reconcile invoice-register totals to AR open items by legal invoice identity, currency, customer, period and payment/credit state; no assumption that invoice report equals receivables | AR + Engineering / R05 |
| R05-G10 | Critical, V: current ShipmentWaybill links to LoadingRecord/CommercialTransaction; older ProductionOrderWaybill links to legacy Invoice | Map both shipment lineages to invoice, packing list, batch, customer and legal document; establish one canonical shipment/delivery slice without shadow invoices | FG + Finance + Engineering / R05 |
| R05-G11 | High, V: non-InTransit POD sets waybill coarse Status=Delivered; packing-list DeliveredAt means all waybills have POD, including partial/exception outcomes | Preserve granular ShipmentStatus and delivered quantities in financial source contract; never infer full customer acceptance from coarse DeliveredAt/Status | FG + AR / R05 |
| R05-G12 | Critical, V/S: dispatch and POD record separate batch quantities, but no accounting recognition policy is evidenced | Finance/legal approve contract-specific control-transfer event, acceptance/shortage/damage treatment, effective date and partial-delivery allocation | Finance + Legal / R05 |
| R05-G13 | High, V: credit-note sold-batch lookup uses waybill/POD or dispatched packing-list quantity and resolves commercial/legacy invoice price | Reconcile sales-return quantities and value to original invoice/open item, including partial delivery, multiple loading records and multiple waybills | AR + FG / R05 |
| R05-G14 | High, S: old and current dispatch workflows coexist with different invoice links and void/dispatch controls | Inventory active tenants, callers, migration history and deployed usage; obtain matched invoice, packing list, loading, waybill, POD, credit note and Tally examples | Engineering + Finance / R05 |
