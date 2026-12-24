# FIN-R05-Q03 — Customer receipts, payment application and bank-settlement boundary

Date: 2026-12-23. Baseline: `desmond-latest` at `4b0e0dbf8fde8a6ce19eefea6408baca245e03f9`. Status: **source-qualified observation; not accounting policy, bank reconciliation acceptance or implementation authorization.**

## 1. Questions

1. What constitutes a customer receipt in the current Payment model and when does it reduce an invoice balance?
2. Can one bank receipt be allocated across several invoices with a durable shared receipt identity?
3. Does approval mean the cash is settled and bank-reconciled?
4. What evidence and tests cover customer-specific receipt application, deposits/advances and reversals?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment fields, PayableType and PaymentStatus |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Approved-payment balance calculation |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | RecordPayment validation, duplicate check, approval and persistence |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Payable identity resolution, including CustomerInvoice |
| `APP/Repository/PaymentRepository.Register.cs` | `bb798de2b042cd8ac007852537a3bc982a2fe985` | Payment register and receipt filter |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | Approved payment sums consumed by AR aging |
| `APP/Repository/CustomerRepository.Credit.cs` | `9ce158dab8961798d947dd6166b819fe59cf5241` | Customer credit exposure and approved receipt subtraction |
| `INFRASTRUCTURE/Migrations/20261025160000_AllowSharedBillingChargeReference.cs` | `e324b353808738c6fe455f7d3cf7cf41db14221d` | Payment reference uniqueness scope |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | Generic payment balance and AP-aging tests |
| `tests/APP.Tests/Repository/CustomerRepositoryTests.cs` | `d565d10b1209246380127c3709ccac50be17bd54` | Customer credit calculation fixtures |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Payment approval and auto-approval fixtures |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Customer-facing payment and aging endpoints |

These are exact retrieved source blob hashes at the stated baseline. The focused search did not identify a bank-statement entity or bank-reconciliation writer in the selected payment paths; this is not proof that no separate integration or external process exists.

## 3. Observed source behavior

### 3.1 Payment is a payable-linked approval record

The `Payment` entity stores amount, currency, PaymentDate, method, free-text reference, notes, recorder, PayableType, PayableId, Approved and Status. It has no bank-account ID, bank-statement-line ID, bank transaction ID, settlement date, reconciliation state or parent receipt/allocation entity in the inspected model.

The current `PayableType` enum supports BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice. `GetCustomerInvoiceTotals` resolves CustomerInvoice only through a non-voided legacy `Invoice` and its frozen `InvoiceAmount` rows. A CommercialTransaction invoice is not a supported payable type; this was already recorded in Q01 and is not re-counted as a new Q03 finding.

### 3.2 Approval is what makes the payment reduce the balance

`PaymentBalanceQuery.GetAsync` sums Payment rows where `Approved == true`, matching exactly one PayableType and PayableId, grouped by currency. It subtracts that sum from the payable total and clamps the outstanding balance to zero. It does not inspect PaymentMethod, a bank statement, bank settlement or external receipt evidence.

`RecordPayment` requires a positive amount, non-empty reference, existing currency, supported payable, matching currency and amount no greater than the current outstanding balance. It starts a serializable transaction for relational databases. The duplicate check is scoped to the same payable type, payable ID and reference (BillingSheet is excluded from that application check). A configured approval workflow leaves the record pending; without configured stages, it auto-approves with an audit log. The final approval path rechecks the outstanding amount.

Accordingly, an approved Payment is treated as paid for the operational payable balance. That is an approval/accounting-effective flag in this implementation, not proof that the bank has settled the transfer, the cheque cleared, cash was deposited, or the receipt was matched to a statement. The no-workflow auto-approval policy is already covered by FIN-R04-Q25 and remains an inherited control gate; Q03 does not reopen it.

### 3.3 One Payment row applies to one payable identity

The Payment row has one PayableType and one PayableId; the balance query applies it to that single payable. There is no separate allocation table in the inspected payment model for one external receipt to be distributed across multiple invoices, or one invoice to be settled by multiple receipt portions with a shared bank transaction parent.

The database migration creates a unique index on `(PayableType, PayableId, Reference)` for non-BillingSheet rows, with BillingSheet excluded by filter. Therefore a reference is unique within one payable, not globally unique as bank evidence. The same reference may be used against different customer invoices. This can represent split allocations in practice, but the source does not provide a canonical receipt parent or total-allocation constraint to prove that several rows represent one actual bank receipt rather than duplicated receipt evidence.

### 3.4 Payment register and AR consumption

The payment register's `IsReceipt=true` filter selects only `PayableType.CustomerInvoice`; `IsReceipt=false` selects all other payable types. The AR report and customer credit query subtract approved CustomerInvoice Payment rows. They do not distinguish recorded, approved, settled, statement-matched and allocated states because only the approval state is represented in the current payment model.

### 3.5 Existing test coverage

The inspected `PaymentRepositoryTests` prove zero/partial/full balance arithmetic and that an unapproved payment does not reduce a generic payable; the fixtures use ShipmentInvoice and BillingSheet. The customer repository tests prove zero/partial/full customer-credit arithmetic against one legacy Invoice and approved CustomerInvoice payments. Payment approval tests cover configured approval and no-workflow auto-approval, with BillingSheet fixtures.

The inspected tests do not qualify customer receipt split-allocation across invoices, duplicate bank statement line prevention, settlement evidence, unapplied customer advances, cheque clearance, refund/chargeback, or AR receipt reconciliation against bank statements. No tests were executed in this research tranche.

## 4. Qualification conclusion

Within the inspected payment source:
- an approved Payment is immediately treated as paid against one payable;
- the model records method and free-text reference, not independent bank settlement or statement-match evidence;
- one Payment row targets one payable identity;
- the uniqueness boundary for reference is per payable, not per external bank transaction;
- the selected customer receipt register and AR/credit queries depend on legacy CustomerInvoice payments;
- the focused tests cover generic balance arithmetic and basic customer credit, not bank-backed customer receipt allocation.

This does not prove that actual cash was not received or reconciled outside ORYX, and does not decide whether cash/cheque/bank transfer may be recognized at authorization, receipt, bank value date or statement clearing under the customer's policy. No live bank statement, bank portal, customer receipt sample, production database or Tally receipt voucher was inspected.

## 5. Required next research

1. Search all application, desktop, integration, migration and scheduled-job paths for bank accounts, bank statement import, receipt allocation, cashbook, cheque clearing, deposits and refunds.
2. Obtain sanitized examples of one bank receipt allocated to multiple customer invoices, a partial payment, an unapplied advance, a cheque, a cash deposit, a refund and a chargeback.
3. Map the customer receipt register to bank statement lines and Tally receipt vouchers by stable external evidence ID, not free-text reference alone.
4. Determine whether customer advances are liabilities/unapplied credits or invoice receipts and how they are allocated/refunded.
5. Approve receipt date, bank value date, approval date, settlement date, allocation date, reversal date and FX policy separately.
6. Verify customer receipt behavior against both commercial transaction and legacy invoice pathways; retain Q01/R02 historical-cutoff and FIN-R04 bank-settlement gates.

## 6. Proposed controls (not decisions)

- Separate receipt identity from allocations: one immutable external receipt/bank statement identity may allocate portions to several open items, with deterministic total-allocation constraints and unapplied remainder.
- Keep recorded, approved, settled, bank-matched, allocated, rejected and reversed states distinct. Do not treat approval alone as bank reconciliation.
- Require idempotent external evidence identity and duplicate prevention across all invoice allocations; free-text reference remains descriptive, not sole proof.
- Support customer advances/unapplied receipts and overpayments explicitly, with approved application, refund or retention.
- Preserve currency and bank value-date evidence; distinguish receipt-currency amount from functional-currency FX effects.
- Keep credit-note entitlement, AR allocation and cash refund as distinct but linked economic events.
- Do not authorize posting rules until FIN-R03 and Finance/bank evidence gates pass.

## 7. Proposed status

Q03 source qualification: **bounded tranche documented**. Full bank/integration writer inventory, customer/Tally evidence, Finance policy acceptance and implementation authorization: **outstanding**.
