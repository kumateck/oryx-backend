# FIN-R04-Q19 — Supplier statement reconciliation and AP control

Date: 2026-12-23. Baseline: `4728b96206bc41d1ef76e960d94b8bb41732a4b5` (Q18 present on desmond-latest). Status: bounded source qualification; research only.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP report line construction and payment-sum selection |
| `APP/Repository/PaymentRepository.Reports.cs` | `0e596230c07bfae3629c4b40ceea8acb8d813c14` | AP aging and cashflow report aggregation, FX conversion and warnings |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Payable balance calculation from approved Payment totals |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Supported payable source types and source totals |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment fields, approval state, payable identity and methods |
| `DOMAIN/Entities/Payments/PaymentReports.cs` | `873c9a9f51d32d192b876800011389198e34b54c` | Aging DTO is supplier-party grouped with document lines and FX base totals |
| `APP/Repository/SupplierRelationshipRepository.Spend.cs` | `3107ce7710dc43d156fa06ca91d97248ff296bda` | Supplier spend summary aggregates approved outgoing payment amounts |
| `DOMAIN/Entities/Procurement/Suppliers/SupplierPerformance.cs` | `22215217ee986b0bad0e2a9a4b2e36dce0b67cff` | SupplierSpendSummary DTO is period/month totals, not statement reconciliation |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | AP aging endpoint and CanViewCashflowReports permission |
| `API/Controllers/SupplierController.Performance.cs` | `edcdeb4b6252209bf30bda9217292442747db355` | Supplier spend-summary endpoint and permission |
| `APP/IRepository/IPaymentRepository.cs` | `bbb5c7f76ea4d30f63659722f1f09e64e0a9a913` | Exposes AP aging, AR aging, cashflow summary; no statement-reconciliation contract |
| `APP/IRepository/ISupplierRelationshipRepository.cs` | `cb702dc574313984aba82c5da28b29f57451d4e5` | Exposes supplier spend summary; no statement import/reconciliation method |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | AP aging FX and aging bucket tests; no supplier-statement reconciliation test identified in this file |
| `docs/payment-register.md` | `f66bd2ce5565e749ebcbb68e8b30ca8a39349267` | Payment register, approval and currency configuration behavior |

## Source-qualified findings

### 1. What the AP aging report actually reconciles

The AP aging line builder currently reads BillingSheet charges with a SupplierId, ShipmentInvoices with a SupplierId and currency (excluding NoChargeShortageMakeUp), and PurchaseOrderInvoice charges through the purchase order's supplier. It warns and excludes billing sheets without supplier, charges without currency, and shipment invoices missing supplier or currency. The report groups the resulting lines by supplier identity/name and displays document code, due date, currency, original-currency outstanding and base-currency outstanding.

Approved Payment rows are summed by PayableType, PayableId and CurrencyId. Pending and rejected payments do not reduce AP balances. The shared payable resolver supports BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice. No supplier statement document, statement line, import, matching, dispute, or reconciliation entity/API was identified in the inspected contracts.

### 2. As-of cutoff qualification

The AP report accepts an `asOf` date and passes it to the report line builder. However, the inspected `GetApLines` implementation does not use that argument to qualify source invoice dates or payment dates. `LoadPaymentSums` sums every approved Payment for the selected payable types, with no PaymentDate cutoff. Therefore a payment approved/dated after the requested historical date can reduce the outstanding balance shown for that earlier date. The source invoice queries likewise load the current source records without an as-of creation/recognition cutoff. This is a source-confirmed historical-report qualification gap, not a claim about a live production result.

### 3. Supplier spend is not AP reconciliation

Supplier `spend-summary` selects approved Payments in the requested PaymentDate range and resolves supplier membership through BillingSheet, ShipmentInvoice and PurchaseOrderInvoice IDs. It totals payment outflows by month and currency and converts using exchange rates effective on the PaymentDate. It is a payment-spend report, not a statement of supplier invoices, credits, advances, outstanding balances, or supplier statement reconciliation. The bounded path does not show an invoice-to-statement matching workflow or independent settlement proof.

### 4. FX and overpayment presentation boundaries

AP aging converts positive outstanding amounts using the latest rate effective on or before the requested as-of date. Missing FX rates add data-quality warnings and set the affected line's base-currency rate to zero in the inspected builder, leaving its original-currency outstanding visible but its base total understated unless consumers honor warnings. The balance helper clamps outstanding at zero, so overpayments are not presented as supplier debit/credit balances and no refund receivable or unapplied supplier credit is derived by that helper.

### 5. Evidence limitations

This is a bounded inspection of named repository paths, controller contracts, DTOs and one existing payment repository test file. No supplier statements, AP ledger extracts, bank statements, Tally extracts, live supplier balances or production data were accessed. The search did not establish the absence of an external spreadsheet, email, manual treasury process, or unindexed integration. Existing unit tests were read but not executed in this tranche.

## Required reconciliation model questions

Finance must define the authoritative statement date and balance basis, statement currency, opening balance, invoice/credit/debit/payment line identities, document references, cash-discount/withholding/retention handling, FX translation and settlement date. Reconciliation must distinguish timing differences (invoice not received, payment in transit, credit note not received), disputed items, duplicate invoices, unallocated cash, supplier debit balances and unapplied credits. Every match and adjustment needs source evidence, actor, date, reason, approval, and a non-destructive audit trail. A supplier statement is an external corroborating control; it must not silently overwrite the internal AP subledger.

## Proposed acceptance scenarios — not executed

- R04-O143: request AP aging as of a historical date before a later-approved Payment; exclude the later Payment from the historical balance while retaining it in current-period reporting.
- R04-O144: reconcile supplier statement opening balance, invoices, credits, payments and closing balance; report matched, unmatched, disputed, duplicate and timing-difference lines with evidence links.
- R04-O145: supplier statement includes an invoice/credit absent from ORYX; create a controlled investigation item, not an automatic AP posting or silent balance adjustment.
- R04-O146: AP aging has a missing FX rate; preserve original-currency amounts, clearly flag unconverted lines and prevent users from mistaking a zero base amount for zero liability.
- R04-O147: approved payments exceed source payable amount; expose the overpayment/unapplied amount as a separately governed supplier debit/receivable or allocation candidate rather than silently clamping it to zero.
- R04-O148: supplier spend summary is compared with AP invoices and bank/Tally settlement for a period; identify that spend is payment outflow only and reconcile timing, currency and source-document differences without double counting.
- R04-O149: supplier statement contains payment in transit or bank-cleared payment after statement date; classify the timing difference using payment reference, value date and bank evidence without changing the source payable.

## Gates

- Q19-G01: Finance defines the supplier statement format, statement date/balance semantics, currency, opening/closing balance and required evidence.
- Q19-G02: define AP historical cutoff rules for source recognition, approval date, payment date, bank value date and FX rate date.
- Q19-G03: define invoice/credit/payment matching, tolerance, duplicate detection, disputes, unapplied cash/credits and adjustment approval.
- Q19-G04: obtain sanitized supplier statements with matching ORYX invoice/payment data, bank statements and Tally balances for representative local and foreign-currency suppliers.
- Q19-G05: Finance/Engineering reconcile AP aging source types and supplier spend scope, including legacy item/store/service writer coverage and soft-delete/correction lineage.
- Q19-G06: independent Finance review approves the expected reconciliation equations and historical-as-of cases before any implementation or execution claim.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. FIN-R04 X01–X06 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
