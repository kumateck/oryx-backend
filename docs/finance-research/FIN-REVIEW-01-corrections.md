# FIN-REVIEW-01 — Corrections to the FIN-R02 to FIN-R04 research

Date: 2026-12-23. Baseline: `9be8ccf7b67331e4248f8a7fc0a73cf8b1ab755d` (FIN-R04-Q29 present). Status: source review; no accounting policy is approved and no implementation is released by this document.

Where this document and an earlier FIN document differ, use this one. It has its own scenario IDs (`RV01-…`) so that it does not collide with the running R04 numbering.

## 1. Source pins

| Source | Blob | Used for |
|---|---|---|
| `APP/Repository/WarehouseRepository.cs` | `7802801553b5b2705ce95738e7dfcbf233cce27c` | `CreateChecklist`, `CreateGrn` |
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | `ConfirmDistribution` |
| `APP/Repository/MaterialRepository.cs` | `eea81b4a5437753fd84b1c5697be099b4825e5b4` | `CreateMaterialBatchWithoutBatchMovement` |
| `APP/Services/Procurement/ShortageReceiptPreparation.cs` | `1599f6d82e560560a4bca0ef4bdbe33d0e4bce9e` | Make-up delivery quantity check |
| `DOMAIN/Entities/Warehouses/Warehouse.cs` | `0b0ea38d12d4bd0defdd784c24d13cf61b1d5948` | `DistributedRequisitionMaterial`, `MaterialItemDistribution` |
| `DOMAIN/Entities/Checklists/Checklist.cs` | `00c31ef751a3ed7b5317ca69d38da1229115ae6f` | Checklist to shipment invoice link |
| `DOMAIN/Entities/Materials/Batch/MaterialBatch.cs` | `dff60e8e90a2beb2bef069acae4c23b3c70389d7` | Batch to checklist and GRN links |
| `APP/Services/CommercialTransactions/CommercialTransactionService.CustomerOrders.cs` | `4edb16f7ec44f7cebaf14b68494313974f892f1b` | `GenerateInvoice` |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | `RecordPayment`, `ReviewPayment` |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Supported payables |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP and AR lines |
| `APP/Repository/PendingApprovalQueries.cs` | `9722762bad0283271ca92aed627b543f0215f10b` | Who may decide a payment |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Recorder test |
| `tests/APP.Tests/Repository/PaymentApprovalQueueTests.cs` | `0ace243238ec418e76a68c93fcab3e2e04aa97b4` | Recorder's own payment in the queue |
| `docs/approvals.md` | `9aefac5bbaf7091e5fad855b1c1dd0629e639804` | "Own work" owner decision, 2026-12-19 |
| `DOMAIN/Entities/PurchaseOrders/BillingSheet.cs` | `c37c1aec4435145c078c080568460f492a993300` | Charge fields |
| `docs/report-history.md` | `dce8ba2f4d7ebd07eb7512f17c4e3fcdb39cbbdc` | Existing recorded-state reporting |
| `INFRASTRUCTURE/Reporting/ReportHistoryCatalog.cs` | `668180a8eeff3eb1928300e098aea7e4f961da7d` | Tables it lists |

## 2. Corrections

### RV01-C01 — Raw and packaging materials do have a receipt route linked to the shipment invoice (corrects Q19)

Q19 looked for receipt evidence in `StoreReceipt`, `StockEntry` and `ItemGrn`. Those serve store items. Raw and packaging materials use a different route:

1. `ConfirmDistribution` needs an approved shipment document. It creates a `DistributedRequisitionMaterial` holding `ShipmentInvoiceId`, with `MaterialItemDistribution` rows holding `ShipmentInvoiceItemId` and `Quantity`.
2. `CreateChecklist` records the arrival check and creates the material batches with their counted quantities. The checklist points to the distribution, and has its own optional `ShipmentInvoiceId`.
3. `CreateGrn` puts the batches in quarantine and sets `MaterialBatch.GrnId`.

So the path is: shipment invoice line → distribution → checklist → material batch → GRN. A canonical receipt identity should be built on it, not invented beside it.

What is still missing on this route:

- **No general quantity match.** `ShortageReceiptPreparation` compares counted with allocated quantity only for make-up deliveries. In the inspected methods an ordinary checklist does not compare batch totals with the distributed or invoiced quantity.
- **Two invoice references.** `Checklist.ShipmentInvoiceId` comes from the request, is optional, and is not compared with the distribution's invoice in `CreateChecklist`. Prefer the distribution's line link until that is resolved.
- **One distribution can cover several invoice lines**, so a batch does not always identify a single line.
- **Order of events.** The invoice exists before the checklist. Q19 is still right that `ReceivedQuantity` on the shipment invoice is typed in and is not proof of receipt.
- **Two saves in `CreateGrn`.** The GRN is saved before its batches are checked and linked, without an explicit transaction in the method.

### RV01-C02 — Commercial-transaction invoices cannot receive a payment (extends G39, G47, E105)

`GenerateInvoice` stores the invoice number on the `CommercialTransaction`. It does not create an `Invoice` row. `PayableType.CustomerInvoice` resolves only `Invoices`, and AR aging and customer credit read only that population. In the inspected paths, therefore, these invoices have no shared-payment receipt route, do not appear in AR aging, and do not use up a customer's credit limit. This is more than a reporting difference: receivables needs one open-item identity covering both kinds before order-to-cash design starts.

### RV01-C03 — A recorder named in the workflow can approve their own payment (corrects Q25, O184)

Q25 and O184 say the existing test covers rejection of recorder self-review. It does not. `ReviewPayment_RejectsRecorderAsApprover` never creates the billing sheet, so the review stops at `BillingSheet.NotFound`.

The correction author reports a temporary local test (in-memory database, not committed) that ran the same review twice. This reviewer has not independently reproduced that temporary test; the source and existing test fixture were inspected:

| Billing sheet present | Result |
|---|---|
| No | Refused, `BillingSheet.NotFound`, still Pending |
| Yes | **Succeeded, payment Approved by its recorder** |

This follows the owner's "Own work" decision in `docs/approvals.md`, and `PaymentApprovalQueueTests` expects the recorder's own payment in their queue. The approve endpoint still needs `CanApprovePayment`, and approval through somebody else's delegation stays refused.

FIN-R03 (contract rule 4, F03-D12) proposes no self-approval. That conflicts with the owner decision and must be put to the owner as an explicit exception for payments, not assumed. The misleading test should be corrected when payment approval is next changed.

### RV01-C04 — Import charges are aged under the billing sheet's supplier (sharpens E007, R04-G13)

`BillingSheetCharge` has no payee. `GetApLines` puts every charge under `BillingSheet.SupplierId`. Freight, duty, port and clearing charges owed to other parties therefore appear in that supplier's balance. Each charge needs its own payee before supplier statements can be reconciled.

### RV01-C05 — Sales invoices carry no tax (sharpens G15)

A search of `DOMAIN`, `APP` and `API` C# source (migrations excluded) found no VAT, NHIL or GETFund field. Q24 covers the supplier side; the customer side has the same gap. If products are taxable, tax lines may change invoice totals and layouts protected by FIN-D001, which needs an approved exception. If they are exempt, the exemption evidence and its effect on input tax still have to be recorded.

### RV01-C06 — ORYX already has recorded-state reporting (extends Q08)

`docs/report-history.md` describes append-only row capture with reads at a past instant. Q08 should be read with it. Limits:

- the finance endpoints do not use it, and the payment, billing-sheet, customer-invoice, shipment-invoice and exchange-rate tables are not in the catalogue's listed roots. Tables those roots refer to are captured as dependencies, so actual coverage must be checked in the database;
- it shows what was **recorded** by a date, not what was **effective** on an accounting date, and it cannot go back before capture began.

It may help prove what a report showed. It does not replace dated open items, allocations and period locks.

### RV01-C07 — The VAT withholding residual is probably not a live conflict (narrows Q03, Q24-G01)

Withholding 7 points from 12.5% VAT leaves 5.5%. Withholding 7 points from 15% leaves 8%. The 5.5% text on the [GRA page](https://gra.gov.gh/?p=8032) is therefore consistent with an earlier VAT rate, and that page still cites Act 870. This is arithmetic, not tax advice. The gate stays open for the adviser to confirm, together with Entrance's appointment as an agent and the base used.

## 3. Topics missing from the register

| ID | Topic | Goes to |
|---|---|---|
| RV01-T01 | Corporate income tax and deferred tax (IAS 12) | R09, R11 |
| RV01-T02 | Employee benefits beyond payroll (IAS 19); provisions and contingencies (IAS 37) | R10, R11 |
| RV01-T03 | Year-end close to retained earnings and opening of the next year | R11 |
| RV01-T04 | Petty cash and mobile money accounts, with counts and reconciliation | R08 |
| RV01-T05 | Foreign-currency advances: under [IFRIC 22](https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifric22.html) the related asset or expense uses the rate at the date the advance was recognised; a non-monetary advance is not revalued | R04, R08 |
| RV01-T06 | Presentation from 2027: IFRS 18 under full IFRS, or the [third edition of IFRS for SMEs](https://www.ifrs.org/news-and-events/news/2025/02/iasb-issues-major-update-smes-accounting-standard/), including comparatives. Depends on the framework decision | R11 |

## 4. Decisions needed from the owner

None of these is decided. Recommendations are proposals.

| ID | Question | Recommendation |
|---|---|---|
| RV01-D01 | May anyone approve a payment they recorded? | No, as an exception to "Own work" for payments only |
| RV01-D02 | What happens to a payment when no workflow exists? | Hold it as pending, after a workflow has been set up |
| RV01-D03 | May tax lines be added to protected invoice layouts? | Decide after the tax adviser confirms product treatment |
| RV01-D04 | May the first release post stock value from a month-end summary? | Yes, if the accountant agrees |
| RV01-D05 | Who signs the accounting policies, and when is the Tally export available? | Name one person and a date before design continues |

## 5. Proposed order of work

1. Obtain the Tally export and the policy decisions (X03, X05).
2. Close today's payment gaps: C02, C03, direct "mark paid" writers (Q15) and edits after payment (Q16).
3. Chart of accounts, journals, periods, trial balance and opening balances.
4. Bank, payables, receivables and tax together.
5. Stock value and landed cost, then work in progress and cost of sales.
6. Payroll posting, fixed assets and financial statements.
7. Run beside Tally for at least two month-ends, then switch on signed approval.

Short versions of R05, R08, R09 and R12 should come before further R04 addenda, because they decide what the first release contains.

## 6. Proposed acceptance scenarios — not executed

- RV01-S01: an ordinary raw-material checklist counts less, the same, or more than its distributed quantity; the difference is shown and routed, not silently accepted.
- RV01-S02: a checklist names a different shipment invoice from its distribution; it is refused or flagged.
- RV01-S03: one distribution covers two invoice lines; receipt value is split once and adds up to the invoice.
- RV01-S04: a commercial-transaction invoice is part-paid; the receipt, AR aging and credit limit all agree.
- RV01-S05: a named recorder reviews their own payment with a valid payable; the result follows the RV01-D01 decision.
- RV01-S06: one billing sheet holds charges for a carrier, a clearing agent and a tax authority; each balance sits with its own payee.

## 7. Limits

Selected source and existing test definitions were read. The C03 temporary in-memory test is author-reported and was not independently reproduced during this documentation merge. No tests were run as part of this rebase. No production data, Tally data or deployed configuration was seen. FIN-D001 is unchanged, all earlier gates stay open, and Tally remains the financial system of record.
