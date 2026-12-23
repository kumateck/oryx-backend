# FIN-R05-Q07 — Customer account statement, AR completeness and reconciliation

Date: 2026-12-23. Baseline: `desmond-latest` at `f68b50a46a1cd34e0aeb0afdd4b5221c02426afa`. Status: **source-qualified reporting behavior and reconciliation gaps; not approved accounting policy, customer statement format, historical reporting acceptance or implementation authorization.**

## 1. Questions

1. Do the customer invoice register, payment register, AR aging and credit-status query reconcile to one customer account balance?
2. Which invoice populations and status rules feed each report?
3. Are customer receipts, approved credit notes, unapplied balances and overpayments represented consistently?
4. Does the AR `asOf` parameter reconstruct the balance as it existed on the requested date?
5. Is a dedicated customer account statement endpoint/document present in the inspected API and reporting paths?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `APP/Repository/ReportRepository.CustomerInvoices.cs` | `554d8828abad353abdaa6c4994d147402b28aaed` | Current and legacy customer invoice register population and line fallback |
| `DOMAIN/Entities/Reports/CustomerInvoices.cs` | `28a490907ba9e7fb89ede09fa82436e80ba673d0` | Customer invoice report filter and output fields |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AR open-line population, payment aggregation and outstanding clamp |
| `APP/Repository/PaymentRepository.Reports.cs` | `0e596230c07bfae3629c4b40ceea8acb8d813c14` | AR aging buckets, as-of date and FX conversion |
| `APP/Repository/PaymentRepository.Register.cs` | `bb798de2b042cd8ac007852537a3bc982a2fe985` | Customer receipt filter and payment register projection |
| `APP/Repository/CustomerRepository.Credit.cs` | `9ce158dab8961798d947dd6166b819fe59cf5241` | Customer outstanding/available-credit population and FX |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Single-payable balance arithmetic |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Payment, receipt register and AR aging API routes |
| `API/Controllers/ReportController.cs` | `dbcbe4c85ca837446c4bc1d49e02de475a5fc144` | Customer invoice report API route |
| `tests/APP.Tests/Reporting/CustomerInvoicesReportTests.cs` | `608815bb4c0e527a7abe61ef7961194c16cf7a7c` | Invoice register population, period and permission tests |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | Generic payment balance and AP aging tests |
| `tests/APP.Tests/Repository/CustomerRepositoryTests.cs` | `d565d10b1209246380127c3709ccac50be17bd54` | Customer credit calculation and legacy invoice/payment fixtures |
| `docs/report-history.md` | `dce8ba2f4d7ebd07eb7512f17c4e3fcdb39cbbdc` | Recorded-state report-history contract and coverage constraints |
| `docs/finance-research/FIN-R02-discovery.md` | current inherited source reference | Historical cutoff F01: source invoices and approved payments were not filtered to the requested as-of date |

The code/test blob hashes above were retrieved from the stated baseline. The Q01/Q03/Q05 findings are carried forward, not duplicated. Search for dedicated `CustomerStatement` and `StatementOfAccount` symbols and the inspected Payment/Report controller routes did not identify a dedicated customer statement endpoint. This is a bounded search result, not proof that no manual, desktop, external or uninspected statement workflow exists.

## 3. Observed source behavior

### 3.1 Customer invoice register

`ReportRepository.GetCustomerInvoices` requires a customer, year and optional month and the dedicated customer-invoice-report permission. Its result contains invoice date/number, department, currency and amount. It does not contain receipt allocations, paid amount, credit notes, outstanding balance, due-date bucket, bank settlement or opening/closing balance.

The register combines:
- approved CommercialTransaction rows with invoice code and generation date, using commercial line amounts; and
- earlier non-voided legacy Invoice rows, using saved InvoiceAmount totals. Proforma line detail is used only if per-currency line totals agree with the saved invoice totals within the source tolerance; otherwise the saved invoice totals are used.

The report groups by invoice date/number, department and currency. It is an invoice activity register, not a customer account statement or open-item reconciliation.

### 3.2 AR aging population and document identity

`GetArLines` enumerates non-voided legacy `Invoice` entities and their frozen `InvoiceAmount` rows. It does not enumerate CommercialTransaction invoice records. It does not filter invoice rows by a creation/issue cutoff or by an explicit Approved status in the inspected query.

The displayed AR document code is `invoice.ProformaInvoice?.Code`, falling back to `Unnumbered invoice`; it is not the legacy `Invoice.Code` used by the customer invoice register. A reconciliation therefore needs stable source IDs and legal invoice identity, not display code alone.

Approved Payment rows of PayableType.CustomerInvoice are grouped by payable ID and currency and subtracted. The payment aggregate has no PaymentDate, approval-effective date or settlement-date cutoff. The raw outstanding calculation clamps `DocumentTotal - AmountPaid` at zero. An excess amount is not carried as a customer credit or unapplied receipt by this AR line.

### 3.3 Customer credit status

`GetAvailableCredit` reads approved, non-voided legacy InvoiceAmount rows and subtracts approved CustomerInvoice payments. It does not include CommercialTransaction invoices or CreditNote amounts in the selected query. Paid amount is capped at the invoice amount with `Math.Min`, so overpayment does not create a negative invoice balance or explicit customer credit in this calculation.

It converts invoice balances to the customer's preferred currency using exchange rates effective at the current UTC time. There is no as-of parameter. This is a current credit-control calculation, not a historical account statement. Q05 separately records the missing commercial invoice due-date snapshot and the unapproved enforcement policy.

### 3.4 Payment register

`GetPayments` supports an `IsReceipt` filter by selecting CustomerInvoice payable rows. The list includes payment ID, amount, PaymentDate, reference, method, PayableType, PayableId, status and currency. It does not return the linked invoice number/customer name, allocation parent, statement line, cleared status or resulting invoice balance in the inspected projection.

Thus the receipt register is a payment-event list; the invoice report is an invoice-event list; AR aging is a legacy open-item calculation; and credit status is a legacy credit exposure calculation. Their current DTOs do not supply a single reconciled account ledger.

### 3.5 As-of and historical reporting

`GetArAging(asOf)` passes the requested date into aging bucket calculations and FX rate resolution. However, `GetArLines(asOf)` does not use it to filter invoices, and `LoadPaymentSums` aggregates every approved payment regardless of PaymentDate or approval date. A payment recorded after the requested date can therefore reduce the historical outstanding balance. Later invoices/voids may also affect a prior-date result. The endpoint's date parameter does not, by itself, make the underlying balance historically correct.

FIN-R02 F01 already identified this historical-cutoff defect candidate for both AP and AR. Q07 preserves that inherited gate; it does not claim to resolve it. The separate recorded-state report-history mechanism documents historical reads for marked endpoints, consistent database snapshots and coverage start limits. The inspected sources do not establish that the customer invoice report and AR aging endpoint are both enrolled in that mechanism or that its RecordedState basis is equivalent to accounting-effective history.

### 3.6 Test coverage

The customer invoice report tests verify the combined current/legacy invoice population, period selection, legacy saved-amount fallback and permission requirements. Customer repository tests verify zero/partial/full credit calculations against legacy invoice/payment fixtures. The inspected PaymentRepositoryTests cover generic payable balance arithmetic and AP aging; they do not contain a dedicated GetArAging end-to-end reconciliation case in the retrieved test file.

The focused search did not identify a test that reconciles, for one customer and currency, invoice register totals, AR open items, payment register allocations, approved credit notes, customer credit status, statement opening/closing balance and Tally balance. No tests were executed in this research tranche.

## 4. Qualification conclusion

Within the inspected code:
- the customer invoice register includes both invoice populations but reports invoiced amounts only;
- AR aging and credit status use the legacy Invoice population and approved CustomerInvoice payments;
- credit notes and current CommercialTransaction invoices are absent from the selected AR/credit calculations;
- payment register entries are not presented as invoice allocations or statement lines;
- overpayments are clamped from invoice outstanding rather than carried as explicit customer credit in these calculations;
- the AR as-of date changes buckets and FX, but not the source invoice/payment population;
- the inspected API/report DTOs do not establish a complete customer account statement.

This is a source-level completeness and reconciliation gap. It does not prove the customer was actually under/over-billed, that Tally has a different balance, or that no separate statement is generated manually or externally. No customer production data, signed customer statement, bank statement, credit note print, Tally customer ledger or opening balance was inspected.

## 5. Required next research

1. Trace all customer invoice, payment, credit-note, refund and commercial transaction writers/readers, including desktop exports and any statement generation outside the selected API routes.
2. Obtain sanitized one-customer evidence for opening balance, invoices from both lineages, partial receipts, credit note, unapplied advance, refund, closing balance, customer statement, bank evidence and Tally customer ledger.
3. Determine legal invoice identity, effective dates and open-item mapping across current CommercialTransaction revisions and legacy Invoice/ProformaInvoice IDs.
4. Resolve FIN-R02 F01 with an approved event-time model: invoice issue/recognition, payment receipt/approval/reversal, credit-note approval/effect, void/supersession and FX rates as at the reporting cutoff.
5. Define whether statements are transaction-date, accounting-effective-date or recorded-state views; distinguish restated historical balances from what users knew at the time.
6. Obtain Finance approval for treatment of customer advances, unapplied cash, overpayments, disputed items, refunds, credit notes and write-offs.
7. Reconcile the resulting statement by customer, legal entity, currency and period to AR control, bank/receipt evidence and Tally before any implementation/cutover.

## 6. Proposed controls (not decisions)

- Build a canonical customer open-item/account activity model with immutable source type/ID, legal invoice ID, line/allocation IDs, currency, original amount, due-date basis and revision lineage.
- Present invoice, receipt, credit, refund, write-off and reversal as separately linked events; do not infer a statement balance by adding unrelated report totals.
- Enforce per-currency equations: opening balance + debit events − credit/receipt allocations ± approved adjustments = closing open balance; separately reconcile unapplied customer credit.
- Require allocations to reference an exact invoice/open item and stable external receipt/credit identity. Keep unapplied amounts visible until explicitly allocated/refunded.
- Never silently clamp excess receipts or credits into zero and lose the customer's residual credit.
- Provide source document IDs and stable invoice codes in aging and statement detail; distinguish legal invoice code from proforma reference.
- Use explicit event-time cutoffs and FX basis for historical reporting. Label recorded-state and accounting-effective-state views separately.
- Reconcile invoice register, AR subledger, receipt/credit register, customer statement, control account and Tally with visible unexplained differences.
- Preserve FIN-D001 operational FG costing and all existing packing-list/customer-document outputs.

## 7. Proposed status

Q07 source qualification: **bounded tranche documented**. Full writer/desktop/export inventory, sanitized customer/Tally evidence, historical cutoff resolution, statement semantics, Finance acceptance and implementation authorization: **outstanding**.
