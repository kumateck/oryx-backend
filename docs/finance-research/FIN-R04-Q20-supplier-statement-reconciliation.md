# FIN-R04-Q20 — Supplier statement reconciliation and AP control

Date: 2026-12-23. Baseline: `c73203da630a04cad4c75327253a7a4ea5f62f41` (Q19 receipt/invoice match present on desmond-latest). Status: bounded source qualification; research only.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP report line construction and payment-sum selection |
| `APP/Repository/PaymentRepository.Reports.cs` | `0e596230c07bfae3629c4b40ceea8acb8d813c14` | AP aging/cashflow aggregation, FX conversion and warnings |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Payable balance from approved Payment totals |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Supported payable source types and source totals |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment fields, approval state, payable identity and methods |
| `DOMAIN/Entities/Payments/PaymentReports.cs` | `873c9a9f51d32d192b876800011389198e34b54c` | Aging DTO grouped by party with document lines and FX base totals |
| `APP/Repository/SupplierRelationshipRepository.Spend.cs` | `3107ce7710dc43d156fa06ca91d97248ff296bda` | Supplier spend summary aggregates approved payment outflows |
| `DOMAIN/Entities/Procurement/Suppliers/SupplierPerformance.cs` | `22215217ee986b0bad0e2a9a4b2e36dce0b67cff` | Supplier spend DTO contains period/month totals, not statement matching |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | AP aging endpoint and CanViewCashflowReports |
| `API/Controllers/SupplierController.Performance.cs` | `edcdeb4b6252209bf30bda9217292442747db355` | Supplier spend-summary endpoint and permission |
| `APP/IRepository/IPaymentRepository.cs` | `bbb5c7f76ea4d30f63659722f1f09e64e0a9a913` | AP aging, AR aging and cashflow contract; no statement-reconciliation contract |
| `APP/IRepository/ISupplierRelationshipRepository.cs` | `cb702dc574313984aba82c5da28b29f57451d4e5` | Supplier spend contract; no statement import/reconciliation method |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | AP aging FX and bucket tests; no supplier-statement reconciliation test in this file |
| `docs/payment-register.md` | `f66bd2ce5565e749ebcbb68e8b30ca8a39349267` | Payment register, approval and currency behavior |

## Source-qualified findings

### AP aging scope
The AP line builder reads supplier-linked BillingSheet charges, ShipmentInvoices with supplier and currency (excluding no-charge shortage make-up), and PurchaseOrderInvoice charges through their purchase order supplier. It warns and excludes missing supplier/currency cases. It groups document lines by supplier and reports document code, due date, currency and outstanding balances. Approved Payment rows are summed by payable type, payable ID and currency; pending/rejected payments do not reduce AP. The shared payable resolver supports BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice.

### Historical as-of cutoff
The AP aging API accepts an asOf date, but the inspected GetApLines/LoadPaymentSums path does not use it to constrain source document dates or PaymentDate. All approved payments for the payable types are summed. A payment dated/approved after a requested historical date can therefore reduce the reported balance at that earlier date. Source queries also read current source rows rather than reconstructing historical document versions. This is a source-confirmed limitation, not a statement about a live production balance.

### Supplier spend is not statement reconciliation
Supplier spend summary selects approved Payments in the requested PaymentDate interval and resolves supplier membership through BillingSheet, ShipmentInvoice and PurchaseOrderInvoice IDs. It reports monthly payment outflows by currency and translates using rates effective on PaymentDate. It does not include invoice values, supplier credits, opening balances, closing statement balances, disputed items or invoice-to-statement matching.

### FX and debit-balance boundaries
AP aging uses the latest exchange rate effective on or before asOf. When no rate is available, it records a warning and sets the affected line's base rate to zero while retaining original-currency outstanding; consumers must not interpret zero base as zero liability. PaymentBalanceQuery clamps outstanding to zero when approved payments exceed document totals; the helper does not surface an overpayment, supplier debit balance or unapplied cash/credit.

### Reconciliation capability boundary
No supplier statement entity, statement-line import, matching workflow, dispute register or reconciliation endpoint was identified in the inspected DTO/API/repository contracts. The bounded search does not prove the absence of manual spreadsheets, email workflows, external bank portals or unindexed integrations.

## Limitations and external evidence
No supplier statements, AP ledger extracts, bank statements, Tally extracts, live supplier balances or production data were accessed. No test was executed. This tranche inspects named repository paths and one existing payment repository test file; it is not an exhaustive desktop/offline/import/job/raw-SQL writer inventory.

Finance must define statement date and balance semantics, currency, opening balance, invoice/credit/debit/payment identities, cash discount, withholding/retention, FX translation and bank value date. Matching must distinguish timing differences, invoices/credits not received, disputed items, duplicates, unallocated cash, supplier debit balances and unapplied credits. A supplier statement is corroborating evidence and must not silently overwrite the internal AP subledger.

## Proposed acceptance scenarios — not executed

- R04-O148: request AP aging as of a historical date before a later-approved Payment; exclude the later Payment from the historical balance while retaining it in current reporting.
- R04-O149: reconcile supplier statement opening balance, invoices, credits, payments and closing balance; report matched, unmatched, disputed, duplicate and timing-difference lines with evidence links.
- R04-O150: supplier statement includes invoice/credit absent from ORYX; create controlled investigation, not automatic posting or silent balance adjustment.
- R04-O151: AP aging line has missing FX rate; preserve original-currency amount, visibly flag unconverted line and prevent zero base amount being read as zero liability.
- R04-O152: approved payments exceed source payable; expose governed overpayment/unapplied amount separately instead of silently clamping it to zero.
- R04-O153: compare supplier spend with AP invoices and bank/Tally settlement for a period; identify payment-only scope and reconcile timing/currency/source differences without double counting.
- R04-O154: supplier statement date straddles payment initiation, approval and bank value date; classify in-transit timing difference using payment reference and bank evidence.

## Gates

- Q20-G01: Finance defines supplier statement format, statement date/balance semantics, currency, opening/closing balance and evidence.
- Q20-G02: define historical AP cutoff across source recognition, approval date, PaymentDate, bank value date and FX rate date.
- Q20-G03: define invoice/credit/payment matching, tolerances, duplicate detection, disputes, unapplied cash/credits and adjustment approval.
- Q20-G04: obtain sanitized supplier statements matched to ORYX invoices/payments, bank statements and Tally for local and foreign suppliers.
- Q20-G05: reconcile AP aging source coverage and supplier spend scope, including legacy item/store/service writers and soft-delete/correction lineage.
- Q20-G06: independent Finance review approves reconciliation equations and historical-as-of cases before implementation or execution.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. FIN-R04 X01–X06 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
