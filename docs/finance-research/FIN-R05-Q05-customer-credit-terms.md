# FIN-R05-Q05 — Customer terms, invoice due dates and credit-limit enforcement

Date: 2026-12-23. Baseline: `desmond-latest` at `45c6b6258a135cae7b5819bfb17bc456cff3dbc0`. Status: **source-qualified observation; not approved credit policy, revenue/AR policy or implementation authorization.**

## 1. Questions

1. How are customer payment terms selected and frozen on legacy customer invoices?
2. Does the current CommercialTransaction invoice path capture payment terms or a due date?
3. Is the customer's credit limit enforced during order creation/approval, or only exposed as a query?
4. What does current credit-limit conversion use for FX, and what is the tested behavior?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `APP/Repository/ProductionOrderRepository.cs` | `dc342d65a7c058c7071d8cd9c58f3c7492012459` | Legacy CreateInvoice terms selection, status, due-date and amount snapshot |
| `DOMAIN/Entities/Customers/Customer.cs` | `9e5f8f9041e0f84d3ca85cfedf5675c7de70fb9c` | Customer credit limit, preferred currency and default terms |
| `DOMAIN/Entities/Base/TermsOfPayment.cs` | `114937a94be278111ada8d149dacf047bfd31769` | Terms name, description and nullable DueDays |
| `APP/Services/CommercialTransactions/CommercialTransactionService.CustomerOrders.cs` | `4edb16f7ec44f7cebaf14b68494313974f892f1b` | Current commercial invoice generation |
| `DOMAIN/Entities/CommercialTransactions/CommercialTransaction.cs` | `40940999cd670eb5633729256552d2ea20a9c355` | Commercial invoice and revision fields |
| `APP/Repository/CustomerRepository.Credit.cs` | `9ce158dab8961798d947dd6166b819fe59cf5241` | Credit exposure, available credit and FX date |
| `APP/Repository/PaymentRepository.Reports.cs` | `0e596230c07bfae3629c4b40ceea8acb8d813c14` | AR aging due-date buckets |
| `tests/APP.Tests/Repository/InvoicePricingTests.cs` | `1fd840f4e68ebc3156511e2b8ef7adae4e76b095` | Invoice amount/currency snapshot tests |
| `tests/APP.Tests/Repository/CustomerRepositoryTests.cs` | `d565d10b1209246380127c3709ccac50be17bd54` | Basic customer credit balance tests |
| `docs/workflows.md` | `f4f3b26368a265b9b606e2886893add6c122dca8` | Due-date snapshot and legacy terms migration rules |
| `docs/services.md` | `31432d7c407b476830d4bca4af5a4e2ea9c91733` | Customer create/update and invoice API contract |
| `docs/cashflow-srm-crm-roadmap.md` | `8acf3433542b08cb1f1a5b6a167fede4af177d28` | Original credit-limit method scope and explicit no-auto-enforcement instruction |

These are exact retrieved source blob hashes at the stated baseline. The focused caller search found no production call to `IsWithinCreditLimit` outside its interface/implementation; this is a bounded source-search result.

## 3. Observed source behavior

### 3.1 Customer default terms and legacy invoice due date

The Customer entity stores nullable CreditLimit, TermsOfPaymentId and preferred CurrencyId. TermsOfPayment stores a name, description and nullable DueDays.

The legacy `ProductionOrderRepository.CreateInvoiceCore` selects terms from the explicit `CreateInvoice.TermsOfPaymentId` request first, otherwise from the customer's current TermsOfPaymentId. It verifies that a supplied terms record exists, then writes the selected TermsOfPaymentId to the Invoice. It sets InvoiceStatus.Approved at creation and calculates DueDate as `DateTime.UtcNow.Date + DueDays`; if DueDays is null or no terms are selected, DueDate remains null. Invoice amounts are frozen per currency from the verified PO/proforma prices and saved as InvoiceAmounts.

The workflow documentation says the due date is a snapshot and is not recalculated when terms later change. The migration derives DueDays only for unambiguous legacy names such as `Net N`, due on receipt and cash on delivery; ambiguous values remain null and flow into the DueDateUnknown report bucket. This is a documented legacy Invoice contract.

### 3.2 Current CommercialTransaction invoice path has no due-date snapshot

The current `CommercialTransactionService.GenerateInvoice` stores InvoiceCode, InvoiceGeneratedAt and InvoiceGeneratedById on CommercialTransaction and moves it to AwaitingApproval. The inspected CommercialTransaction entity has no TermsOfPaymentId or DueDate field, and the invoice generation method does not load the customer's TermsOfPayment or calculate a due date.

The Customer master therefore has a default terms field, but the current commercial transaction invoice path does not snapshot it into the commercial invoice record. The customer-invoice register can list this invoice using InvoiceGeneratedAt, but the selected AR aging path reads legacy Invoice.DueDate and does not contain a CommercialTransaction due date. This is a direct source gap, not a decision about when the legal debt is due.

### 3.3 Credit-limit calculation is exposed but not enforced by the inspected order flows

`CustomerRepository.GetAvailableCredit` calculates outstanding balances from non-voided, Approved legacy InvoiceAmounts less Approved CustomerInvoice Payments. It converts each currency into the customer's preferred currency using the latest exchange rate effective as of `DateTime.UtcNow`. If no preferred currency is configured while a limit exists, or an FX rate is missing, it returns a validation error.

`IsWithinCreditLimit` wraps that calculation and compares the proposed additional order value with available credit. The focused repository search found only the interface declaration and implementation, with no production call from ProductionOrderRepository or CommercialTransactionService. The existing roadmap explicitly scoped this method as a query and said not to wire it into production order creation automatically because that was a separate business-process decision.

Accordingly, the presence of a credit limit and a query method does not establish that order creation or customer PO approval is currently blocked when credit is exceeded. This requires an explicit business decision and a complete exposure calculation first. The current exposure calculation also inherits Q01 gaps: CommercialTransaction invoices and approved credit notes are not included in the selected legacy invoice/payment query.

### 3.4 Test coverage

The inspected InvoicePricingTests verify frozen amount and currency from customer-agreed/list prices, but do not cover due-date selection, customer-term override, unknown DueDays or terms changes after invoice issue. CustomerRepositoryTests verify zero/partial/full credit calculations using one approved legacy Invoice and approved CustomerInvoice Payment; they do not test current CommercialTransaction exposure, credit-note offsets, bank-backed receipts, missing FX, order-entry enforcement or as-of conversion.

No tests were executed in this research tranche.

## 4. Qualification conclusion

Within the inspected source:
- legacy Invoice creation snapshots explicit request terms or customer default terms and a nullable DueDate;
- current CommercialTransaction invoice generation does not snapshot terms or DueDate, despite Customer carrying a default TermsOfPaymentId;
- AR aging's due-date contract is tied to legacy Invoice rows;
- customer credit exposure uses legacy approved invoices and approved payments, converted at current FX rates;
- a credit-limit query exists, but the focused call-site search and the original roadmap indicate no automatic order-entry enforcement is wired by that method.

This does not decide the right customer credit policy, due-date basis, revenue/AR recognition date, preferred FX basis, or whether credit should block quotation, PFI, customer PO approval, loading or dispatch. Those are Finance and management decisions requiring customer contract evidence.

## 5. Required next research

1. Trace every customer terms writer and determine whether terms can be changed while commercial documents are pending, approved or already issued.
2. Obtain customer examples pairing signed payment terms, invoice date, invoice, due date, receipt, statement and Tally voucher.
3. Reconcile the commercial invoice population to due-date and credit-limit reporting, including partial invoices and multi-currency customers.
4. Obtain management's explicit decision on where (if anywhere) credit-limit enforcement occurs and which statuses, deposits, disputes, credit notes and advances count.
5. Approve FX rate date and source for credit-limit conversion and historical/as-of reporting.
6. Add source-derived due-date and credit-control tests only after the business policy is signed.

## 6. Proposed controls (not decisions)

- Snapshot payment terms and due-date basis on every legal invoice/open item, including CommercialTransaction invoices, without rewriting existing commercial document layouts.
- Keep customer default terms separate from per-invoice override and preserve the actor/reason/evidence for overrides.
- Treat missing/ambiguous DueDays as unknown, not zero; do not infer terms from vague labels.
- Calculate credit exposure from a unified canonical open-item population, including approved credit allocation, unapplied receipts/advances and disputes according to signed policy.
- If management chooses to enforce credit, define the exact gate and override authority; do not silently insert a new block into existing order/dispatch workflows.
- Preserve FIN-D001 and the existing customer pricing/packing-list process.

## 7. Proposed status

Q05 source qualification: **bounded tranche documented**. Customer contract evidence, due-date policy, credit-limit enforcement decision, Finance acceptance and implementation authorization: **outstanding**.
