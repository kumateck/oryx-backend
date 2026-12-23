# FIN-R05-Q12 — Tally handoff, ledger boundary and customer subledger reconciliation

Date: 2026-12-23. Baseline: `desmond-latest` at `e1615e67cbd9824995b2b501b6c60f9d80f94487`. Status: **source-qualified accounting integration boundary; not approved native ledger, Tally integration, migration or cutover.**

## 1. Questions

1. Does the inspected ORYX backend create general-ledger journals or maintain a chart of accounts/trial balance?
2. Is there a verified Tally connector, voucher export or customer subledger synchronization?
3. Are operational invoices, commercial transactions, payments and credit notes linked to posted accounting identities?
4. Are the existing AR/AP aging and cashflow reports ledger-based or operational projections?
5. What must be proven before Tally can cease to be the financial system of record?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `DOMAIN/Entities/Invoices/Invoice.cs` | `5943f6370dbebea85604608882dc3ce6e7bcf2a4` | Legacy legal invoice fields and amounts |
| `DOMAIN/Entities/CommercialTransactions/CommercialTransaction.cs` | `40940999cd670eb5633729256552d2ea20a9c355` | PFI/invoice, PO, approval, pricing and revision facts |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment payable identity and approval state |
| `DOMAIN/Entities/Costing/CreditNote.cs` | `f48ba03b7007e2aeee52fffbb181903fd7d5a41d` | Operational return credit note fields |
| `APP/Repository/PaymentRepository.Reports.cs` | `0e596230c07bfae3629c4b40ceea8acb8d813c14` | AR/AP aging and projected cashflow calculation |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | Underlying open-item and payment aggregation |
| `APP/Repository/ReportRepository.CustomerInvoices.cs` | `554d8828abad353abdaa6c4994d147402b28aaed` | Operational customer invoice register |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Payment/cashflow API route inventory |
| `docs/finance-research/FIN-R02-discovery.md` | `a01dfb2b2024ad2403efede00e4338e4e3f28981` | F07 no-demonstrated-GL finding and explicit evidence limits |
| `docs/finance-research/FIN-R02-gaps.md` | `12ae678986dd37aa7468c88e253a5cc20c578b60` | Tally migration G20 and source-coverage/acceptance residuals |
| `docs/finance-research/FIN-R02-events.md` | `5882f7e605fbde0dc9b819a243067811825c1341` | Candidate economic event catalogue and E076–E079 finance/migration subjects |
| `docs/finance-research/FIN-R03-architecture.md` | `69267f5efcc57a4b316ec7cadbcb36e03ded8bf0` | Proposed native accounting boundary and Tally transition option |
| `docs/finance-research/FIN-R03-decision-gates.md` | `f24f42c15e61cb5eec7059a4a9f60810a3527aef` | Unaccepted architecture and open X01–X06/A01–A04 gates |
| `docs/finance-research/FIN-R03-event-routing.md` | `621e88027455c1d55e9c423a984ddb2074bd5415` | Proposed 119 event routes, not approved postings |
| `docs/finance-research/FIN-R03-ledger-contract.md` | `8dcada392d77ff9ec247581ffe688fa47fbe3826` | Conceptual ledger/journal/open-item/cash movement contract |
| `docs/finance-research/FIN-R03-posting-oracles.md` | `078ac3f61a034a0930cd45ea3a2254ed50d2ddc8` | Illustrative conditional journals, not executed or approved |
| `docs/finance-research/FIN-D001-protected-fg-costing.md` | `2450f3a12c9eaa9540c8f2d6dda77b122610760b` | Binding preservation boundary for existing FG costing and documents |

These hashes identify retrieved source blobs at the stated baseline. Repository searches for `Tally`, `JournalEntry`, `GeneralLedger`, `ChartOfAccounts`, `LedgerAccount`, `AccountingVoucher`, `VoucherNumber`, `ExportInvoice` and `ExportPayments` returned no matching application-code path for a Tally connector or GL posting engine. Tally matches were in finance-research documentation. This is a bounded source search, not proof about deployed binaries, manual procedures, external scripts or a differently named integration.

## 3. Observed source behavior

### 3.1 Operational records are not general-ledger postings

The inspected Invoice model stores invoice code, customer, ProformaInvoice, status, terms, due date, void fields and amounts by currency. CommercialTransaction stores priced packing-list lines, PFI/invoice codes and dates, approval/PO state, price source and revision snapshots. Payment stores amount, currency, payment date/method/reference, one payable identity and approval state. CreditNote stores returned-batch, invoice-price snapshot and approval/cancellation facts.

The inspected models do not carry a ledger/book, chart account, journal ID/line, accounting period, posted status, Tally voucher ID, accounting event ID or financial control-account reconciliation identity. They remain operational/commercial source records and cannot be treated as posted accounting journals.

### 3.2 Existing finance reports are operational projections

The customer invoice register combines commercial and legacy invoice activity, but it is an invoice report. AR/AP aging builds open items from operational invoices/charges and approved Payment rows. The cashflow summary reuses those open lines and groups outstanding balances into projected inflows/outflows by due-date bucket, translated to the reporting base currency at the report date.

That cashflow summary is a projection of open receivables/payables, not bank cash, bank statement reconciliation, a posted cash ledger, a trial balance or a statement of cash flows derived from a GL. It inherits the population and historical-cutoff limitations already documented in Q03/Q07 and FIN-R02 F01.

### 3.3 No verified Tally handoff was found in application source

The bounded search found no application-code Tally client/connector, voucher export route, journal import, Tally customer-ledger synchronization or Tally posting identity. The inspected API exposes operational payment and report endpoints, not a verified accounting export contract. No Tally data export, production voucher, trial balance, customer ledger, chart of accounts or migration mapping was inspected.

FIN-R02 F07 previously recorded no demonstrated general ledger. FIN-R02 G20 requires an approved Tally export and reconciliation of chart, trial balance, open AP/AR, bank, stock/WIP, assets, taxes and payroll without a balancing plug. These remain explicit residuals, not closed findings.

### 3.4 FIN-R03 is a proposal, not the current system

FIN-R03 proposes a native accounting module, explicit source adapters, transactional intents, immutable journals, subledgers, open-item allocations, bank evidence, period controls and reconciliation. Its event routing and journal examples are conditional research artifacts. The decision-gate register explicitly says architecture acceptance, source writer proof, policy approval, independent golden oracles, Tally export and implementation release remain open.

No R05 research result authorizes a parallel GL, Tally dual-posting, migration, cutover, journal mapping or replacement of existing management reports.

### 3.5 FIN-D001 remains binding

Any future finance integration must preserve the existing finished-goods packing-list workflow, commercial costing, price resolution, PFI/invoice documents, batch/stock allocation, partial receipts and customer-confirmed management cost outputs. Statutory accounting valuation must be separately governed and reconciled; it must not silently rewrite the protected management outputs or operational documents.

## 4. Qualification conclusion

The inspected backend is an operational commercial and subledger-like source system, not a demonstrated general ledger. No Tally voucher integration or accounting export was identified in the bounded source search. Current AR/AP aging and cashflow summary are derived from operational documents and payment approvals, not posted GL balances.

Tally remains the financial system of record until the client supplies complete source exports, signed reconciliation and an independently approved cutover. FIN-R03 remains a proposed architecture with open acceptance and release gates. The absence of a source path does not prove what Entrance users may do manually or through external tooling.

## 5. Required next research

1. Obtain a read-only, approved Tally export containing chart of accounts, trial balance, customer/supplier ledgers, open items, bank accounts/statements, stock/WIP values, tax and payroll balances, plus voucher-level history and identifiers.
2. Reconcile sample ORYX invoices, receipts, credit notes, refunds and customer balances to the exact Tally vouchers and control accounts.
3. Obtain Entrance Finance's approved account mapping, entity/book, currency, fiscal period, tax and revenue/credit policies; do not infer accounts from operational departments.
4. Prove source writer completeness, canonical event identity, transaction boundaries, alternate writers, replay and correction behavior under FIN-R02 X01/X02.
5. Obtain independent finance acceptance and execute the FIN-R03 golden posting oracles in an approved sanitized environment; no illustrative journal is authority.
6. Define a shadow comparison and exception workflow, opening-balance reconciliation, authority-switch criteria, rollback and Tally retirement only under FIN-R03 X03–X06/A01–A04 and FIN-R02 G20.
7. Keep Tally as authority until every cutover gate is signed; prohibit unapproved simultaneous posting or balancing plugs.

## 6. Proposed controls (not decisions)

- Treat ORYX invoice/receipt/credit/dispatch records as operational source evidence until a separately approved posting engine commits accounting entries.
- Use immutable source identity and event/recognition slots to prevent duplicate economic postings across legacy/current invoice aliases and alternate writers.
- Reconcile AR/AP subledgers to GL control accounts, bank movements to statements and opening balances to Tally by customer/supplier/item/currency, not only aggregate totals.
- Keep operational report totals, statutory valuation, posted journals and Tally balances separately labelled with an explicit reconciliation bridge.
- Require source completeness, policy, approval, balanced journal, replay, as-of and reconciliation tests before financial authority changes.
- Preserve FIN-D001 management costing and all existing operational outputs.

## 7. Proposed status

Q12 source qualification: **bounded tranche documented**. Tally exports, ledger architecture acceptance, source writer closure, finance policies, independent posting oracles, opening-balance reconciliation and cutover authorization: **outstanding**.
