# FIN-R04-Q08 — Reverification of AP/AR historical cutoff and payment-writer inventory

> **Correction (2026-12-23):** ORYX already has recorded-state report history. The finance endpoints do not use it, its finance-table coverage is unconfirmed, and it does not give accounting-date balances. See [RV01-C06](FIN-REVIEW-01-corrections.md).

Date: 2026-12-23. Target: `desmond-latest`, baseline `4c1a8bbc51961a00048800780c6f9c8d926f1463` (merged PR #2211). Status: source-confirmed defect candidate and bounded writer inventory. Research only; no code changes or tests executed.

## 1. Source pins

| Source | Blob SHA | Finding |
|---|---|---|
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP/AR source lines and payment sums |
| `APP/Repository/PaymentRepository.Reports.cs` | `0e596230c07bfae3629c4b40ceea8acb8d813c14` | asOf entry points, aging and cashflow |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment has PaymentDate and current Approved/Status fields |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | AP aging FX test; no historical cutoff test in inspected file |
| `docs/finance-research/FIN-R02-discovery.md` | `a01dfb2b2024ad2403efede00e4338e4e3f28981` | Earlier F01 historical cutoff finding, now reverified |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Single Payment AddAsync path identified by focused writer search |
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | BillingSheet charge writer delegates to RecordPayment |
| `APP/Repository/InventoryProcurementRepository.Memos.cs` | `386a1067e82a3b667681e4c5124c024dd3e8e1da` | Memo PurchasedAt path creates stock receipt, not Payment |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Payment API RecordPayment endpoint |

## 2. Reverified historical-cutoff defect candidate

`GetApAging(asOf)`, `GetArAging(asOf)` and `GetCashflowSummary(asOf)` pass the selected date into `GetApLines(asOf)` / `GetArLines(asOf)` and subsequently into due-date bucketing and FX-rate resolution.

However, the inspected data assembly does not apply that cutoff to the underlying documents or payments:
- `GetApLines` loads all currently query-visible BillingSheets, ShipmentInvoices and PurchaseOrderInvoices; it does not constrain their creation/recognition dates to `asOf`.
- `GetArLines` loads current non-voided Invoices; it does not reconstruct whether an invoice was valid at the requested historical date.
- `LoadPaymentSums` filters only `Approved` and the requested payable types. It does not filter `PaymentDate <= asOf`, approval effective time, bank settlement date or historical state.
- `Payment` carries `PaymentDate`, current `Approved` and current `Status`; no payment-level historical approval/settlement snapshot is used by this query.
- A payment dated after the reporting cutoff can therefore reduce an earlier period's reported outstanding amount. A currently voided invoice may be omitted from an earlier as-of view even if it existed and was valid then. A payment approved after the cutoff may be treated as approved in a report for a date before its approval.

This is a direct source-confirmed historical semantics defect candidate, not merely an absence-of-feature inference. It was already recorded as FIN-R02 F01; Q08 revalidates it against the current target source pins. No real balances were inspected and no production report was run.

### Consequence

Do not rely on current AP/AR aging or cashflow projections as historical close evidence, prior-period snapshots or audit-grade as-of reports until the date semantics are fixed and independently tested. Current operational views may still be useful, but the selected historical date must not be represented as a reconstructed historical financial position.

### Required design boundary

Finance owner and accountant must choose the correct time model:
- document recognition/effective date versus creation/recorded date;
- payment date versus approval time versus actual bank value/settlement date;
- later void, rejection, credit, reversal and correction effective dates;
- immutable history/versioning required to reconstruct state at a cutoff;
- timezone, inclusive/exclusive date boundaries and late-arriving records.

A query filter on PaymentDate alone is insufficient if approval, void or recognition can occur after the historical cutoff. Do not prescribe a patch until these policies and event timestamps are approved.

## 3. Existing test coverage gap

The inspected `PaymentRepositoryTests.ApAging_ConvertsOutstandingUsingLatestEffectiveExchangeRate` uses an in-memory provider and checks a single AP charge, approved payment and historical FX-rate selection. It does not test:
- a payment with PaymentDate after asOf;
- approval after asOf;
- invoice/document created after asOf;
- invoice voided or credit/reversal after asOf;
- a late-arriving/backdated payment;
- parity between AP aging, AR aging and cashflow projections.

No test was executed during this research pass. PostgreSQL behavior and historical event reconstruction remain unqualified.

## 4. Payment writer inventory — bounded result

Focused indexed search for `context.Payments.AddAsync`, `context.Payments.Add`, `Payments.AddRange`, `new Payment` and `RecordPayment(` surfaced:
- one application production insertion path: `PaymentRepository.RecordPayment`;
- the API controller calls that repository method;
- the ProcurementRepository billing-sheet charge writer delegates to the same method inside its outer transaction;
- memo `MarkMemoItemAsPaid` creates a `StockEntry`, not a Payment;
- direct `new Payment` insertions surfaced elsewhere in the search results were test fixtures, not application writers.

The desktop repository focused searches for Payment, RecordPaymentRequest, PayableType and billing-sheet charge payment returned no matching paths. This is a bounded search-index observation, not proof of no offline, generated, reflection, integration or unindexed writer. X01/X02 remain open pending a complete source tree, caller and persistence-path audit.

## 5. Additional proposed acceptance scenarios

Not executed:
- R04-O85: AP asOf date precedes PaymentDate; the later payment must not reduce the earlier AP balance.
- R04-O86: PaymentDate precedes asOf but approval occurs after asOf; report must follow signed recognition/approval-time policy, not current Approved flag.
- R04-O87: Invoice/document is created after asOf; it must not appear in the earlier historical position.
- R04-O88: Invoice is voided or credited after asOf; earlier historical position must reflect the state effective at that earlier date, with subsequent correction shown in its later period.
- R04-O89: AP aging, AR aging and cashflow projections use one consistent, approved historical cutoff model and reconcile to the same source/open-item snapshots.

## 6. Disposition

- Reopen/retain FIN-R02 F01 as an explicit high-priority historical-reporting qualification gate; do not mark it solved by the earlier R02 closure package.
- Add the missing scenarios to the FIN-R04 proposed oracle register.
- Carry temporal semantics, event history and PostgreSQL regression into FIN-R03 X03/X04/A02/A03 and FIN-R04 acceptance.
- No implementation authorization, migration, production access, financial data inspection or Tally cutover is granted.
- FIN-D001 remains binding and unchanged. Tally remains authoritative until signed FIN-R12 cutover.
