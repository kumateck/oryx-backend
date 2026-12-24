# FIN-R04-Q21 — Payment approval versus bank settlement evidence

Date: 2026-12-23. Baseline: `b07c93d80377f39e66032cbdba97a058026c22be` (Q20 merged). Status: bounded source qualification; research only.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Payment recording, approval workflow, automatic approval and balance recheck |
| `DOMAIN/Entities/Payments/PaymentRequests.cs` | `0b6dfb062acfc97a2bcf08eb1d61aa5c7948fe73` | Record request contains amount, currency, PaymentDate, method, reference, notes and payable identity |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment stores Approved/Status and payable identity; no settlement evidence fields |
| `APP/Repository/PaymentApprovalQueue.cs` | `590c28d8bbd09583ed375c93fcae0461cc2347e5` | Pending approval queue |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Record/review endpoints and payment permissions |
| `INFRASTRUCTURE/Migrations/20260902065334_AddCashflowPayments.cs` | `346fdceb361bdfcb31c12a290ef4ceb911f75429` | Payment table initial schema |
| `INFRASTRUCTURE/Migrations/20260903121205_LinkBillingSheetChargePayments.cs` | `44d4a9eb961289b3f0b8edb945e77eceadf1f169` | Optional BillingSheetCharge link |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Approval/auto-approval tests and financial-effective state |
| `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs` | `e172d90031e7d293e7bb6b5b3faa76090d2c77a7` | Charge payment creation and Paid flag after approval |
| `docs/payment-register.md` | `f66bd2ce5565e749ebcbb68e8b30ca8a39349267` | Documentation states only approved payments affect balances |

## Source-qualified findings

### Approval is treated as financial effectiveness
RecordPayment validates positive amount, currency, payable identity, duplicate reference (except BillingSheet), and outstanding balance. If a Payment approval workflow exists with stages, it creates a Pending Payment; without a workflow or with zero stages, it auto-approves and writes an ApprovalActionLog reason. ReviewPayment marks the Payment Approved after the final approval stage and rechecks the current outstanding balance. PaymentBalanceQuery and AP reporting count Approved Payment rows, not pending or rejected ones. For BillingSheet charge payments, the charge Paid flag is updated after final approval.

### The Payment record is not proof of bank settlement
The inspected Payment model/request contain Amount, CurrencyId, PaymentDate, Method, Reference, Notes, RecordedById, PayableType, PayableId, optional BillingSheetChargeId, Approved/Status and approval history. The inspected schema/model has no bank account transaction identifier, bank statement line ID, bank value date, clearing date, beneficiary snapshot, settlement status, rejection/return reason from bank, cheque clearance date, cash receipt voucher link or settlement evidence attachment reference. PaymentDate is supplied by the caller and is not source-confirmed as the bank's value date.

### Consequence for reconciliation
An approved Payment is immediately included in payable balance reductions even though the inspected workflow does not establish that a bank transfer cleared, cheque was honored, cash was physically disbursed or card settlement completed. The code therefore distinguishes internal approval but does not independently represent external settlement. This can make AP look paid before bank/cash evidence confirms settlement. This is a source-level capability gap; no production payment was inspected and no assertion is made about external treasury controls.

### Method-specific evidence is undefined
PaymentMethod includes BankTransfer, Cheque, Cash, CreditCard and Other. The same generic Reference and Notes fields apply to all methods. The inspected Payment request has no method-specific required evidence contract. Finance must define minimum proof for each method: bank transaction/statement reference and value date for transfers; cheque number, issue and clearance status for cheques; signed voucher and recipient acknowledgement for cash; acquirer settlement reference for cards; and controlled description/evidence for Other.

### Scope and limitations
The bounded source inspection covered Payment entity, request, repository record/review, approval queue, controller, initial migration, charge-link migration and two test files. Existing tests were read but not executed. No bank statements, cheque images, cash vouchers, payment files, treasury logs, live supplier data or Tally extracts were accessed. No exhaustive inventory of bank integrations, external portals, offline controls or attachments is claimed.

## Proposed acceptance scenarios — not executed

- R04-O155: Payment reaches final internal approval but bank transfer has not cleared; AP must distinguish approved/pending settlement from settled and must not claim bank settlement.
- R04-O156: bank statement contains a transfer with no matching ORYX Payment; create an unmatched bank transaction for investigation without auto-creating or posting a payable.
- R04-O157: ORYX Payment has no matching bank transaction by the reconciliation cutoff; retain outstanding/in-transit status with age, owner and evidence rather than silently treating it as settled.
- R04-O158: bank transfer is returned/reversed after prior approval; preserve original Payment and record linked reversal/return evidence and restore payable balance through a controlled event.
- R04-O159: cheque is issued but not cleared at statement date, then clears or is voided later; distinguish issue, outstanding cheque, clearance and void with date-specific reconciliation.
- R04-O160: cash payment is recorded; require approved cash voucher, recipient acknowledgement and cashbook reconciliation before classifying it as settled.
- R04-O161: payment uses a method-specific evidence package; enforce evidence type, reference, amount, currency, beneficiary and date consistency without exposing bank secrets.

## Gates

- Q21-G01: Finance/Treasury define whether approval, payment instruction, value date and settlement are distinct states and which state reduces AP.
- Q21-G02: define evidence requirements and reconciliation source for BankTransfer, Cheque, Cash, CreditCard and Other.
- Q21-G03: define bank statement import/matching, duplicate detection, unmatched transactions, fees, FX, value dates and cutoff.
- Q21-G04: define returned/reversed payment treatment, linked reversal events, supplier notification and AP restoration.
- Q21-G05: obtain sanitized bank statement, transfer advice, cheque, cash voucher, card settlement and Tally examples; none accessed.
- Q21-G06: independent Finance/Treasury review approves settlement-state model and method-specific acceptance cases.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. FIN-R04 X01–X06 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
