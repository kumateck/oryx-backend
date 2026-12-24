# FIN-R05-Q11 — Customer advances, unapplied receipts, refunds and chargebacks

Date: 2026-12-23. Baseline: `desmond-latest` at `962f452fffd853b284e25ac91797483174a84d9c`. Status: **source-qualified capability gap; not approved customer deposit, refund, chargeback or accounting policy.**

## 1. Questions

1. Can ORYX record customer money received before an invoice exists?
2. Can a receipt remain unapplied or be allocated later across customer invoices?
3. Can a customer overpay an invoice and retain a visible credit balance?
4. Can ORYX authorize, execute and reconcile a customer refund, returned cheque or bank chargeback?
5. How do approved sales-return credit notes affect the customer balance and cash refund?
6. What source evidence connects these events to customer statements, bank records and Tally?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment fields and the Pending/Approved/Rejected state model |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Positive-only receipt, exact payable link, overpayment block and approval |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | CustomerInvoice payable resolves only to a non-voided legacy Invoice |
| `APP/Repository/PaymentRepository.Register.cs` | `bb798de2b042cd8ac007852537a3bc982a2fe985` | Receipt register filter and payment event projection |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Approved-payment subtraction and zero-floor outstanding balance |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Payment API route inventory; no refund/advance action in inspected controller |
| `APP/Repository/CustomerRepository.Credit.cs` | `9ce158dab8961798d947dd6166b819fe59cf5241` | Customer exposure and payment cap against invoice amount |
| `APP/Services/Costing/CreditNoteService.cs` | `08233a7aacb3a176c73dd50c3044f5ff73183688` | Operational sales-return/re-work credit-note lifecycle |
| `DOMAIN/Entities/Costing/CreditNote.cs` | `f48ba03b7007e2aeee52fffbb181903fd7d5a41d` | Credit note has no inspected AR allocation/refund identity |
| `docs/credit-notes.md` | `437ab4ba450be990c1afb695f970ff02950d50e0` | Explicit statement that credit notes do not change customer outstanding |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | Generic balance arithmetic and AP aging tests |
| `tests/APP.Tests/Repository/CustomerRepositoryTests.cs` | `d565d10b1209246380127c3709ccac50be17bd54` | Legacy customer invoice/payment credit calculation fixtures |
| `tests/APP.Tests/Costing/CreditNoteTests.cs` | `a4912b5a50b0d2d9ff11b14c70b51213fd01626d` | Operational credit-note amount, quantity and approval behavior |
| `docs/finance-research/FIN-R05-Q03-customer-receipt-settlement.md` | prior merged tranche | Receipt identity, single-payable allocation and settlement boundary |
| `docs/finance-research/FIN-R05-Q04-credit-note-lifecycle.md` | prior merged tranche | Sales-return credit note and missing AR application |

Focused repository symbol searches for `CustomerAdvance`, `CustomerDeposit`, `CustomerRefund`, `UnappliedReceipt`, `UnappliedPayment` and customer `Chargeback` returned no matching source paths. This is a bounded search result; it does not exclude manual bank processes or external customer-account systems. Tests were inspected, not executed in Q11.

## 3. Observed source behavior

### 3.1 Customer receipt must target an existing payable

`RecordPayment` requires Amount greater than zero, a reference, a known currency, a supported PayableType/PayableId and an amount no greater than the current outstanding balance in that currency. CustomerInvoice is resolved by `GetCustomerInvoiceTotals` to an existing, non-voided legacy `Invoice` with frozen InvoiceAmount rows. The resolver has no customer-level advance payable, pre-invoice deposit or unallocated receipt target. The current CommercialTransaction invoice population is also not a supported CustomerInvoice payable in this path (Q03).

Consequently, the inspected payment API cannot record an independent customer deposit before invoice creation. A payment must be attached to a specific payable at entry.

### 3.2 Overpayment is refused and residual credit is not represented

The payment writer rejects a payment greater than the invoice's current outstanding balance. The balance query sums approved payments by payable and currency, then calculates `Math.Max(0, document total - paid)`. Customer credit status caps paid amount at invoice amount. These rules prevent the selected paths from showing a negative open invoice balance, but they do not create a separate customer credit/unapplied balance.

A partial payment is supported. A receipt split across invoices is not represented by one receipt parent and allocation children in the inspected Payment model; each Payment row references one payable. Q03 records that allocation identity gap.

### 3.3 Payment lifecycle has no refund/reversal state

The Payment entity stores a positive amount, currency, PaymentDate, method, reference, notes, recorder, one PayableType/PayableId, Approved flag and status. PaymentStatus contains Pending, Approved and Rejected. It has no Refund, Reversed, Chargeback, ReturnedCheque, Settled, BankMatched or Unapplied state; no parent receipt/refund ID; and no bank account/statement-line reference in the inspected model.

The PaymentController exposes list/detail, record, review, AR/AP aging, currency configuration, cashflow summary and exchange-rate actions. The inspected controller has no customer refund, advance, receipt-allocation or chargeback endpoint. A negative refund cannot be entered through RecordPayment because Amount must be greater than zero.

### 3.4 Credit note is not a cash refund or AR credit

The approved CreditNote is a Costing record for returned batches. SalesReturn lines snapshot the original invoice price; Rework lines carry zero value. The CreditNote model contains customer, waybill numbers, currency, total amount, approval/rejection/cancellation state and batch/invoice text snapshots. It does not carry a CustomerInvoice open-item ID, receipt ID, refund ID, bank evidence ID or allocation ID.

The operational documentation explicitly says a credit note changes neither stock nor customer outstanding balance. Q04 already records that the selected AR/credit calculations do not apply it. No refund or cash-disbursement flow is linked from CreditNoteService in the inspected source.

### 3.5 Test coverage

PaymentRepositoryTests cover zero/partial/full generic payable arithmetic, pending-payment exclusion and AP aging. CustomerRepositoryTests cover basic customer credit status on legacy invoices and approved payments. CreditNoteTests cover sales-return valuation, re-work, returned quantity, approval/rejection and cancellation.

The focused test set does not qualify pre-invoice customer advances, unapplied receipt balances, cross-invoice allocations, overpayment carry-forward, customer cash refunds, returned cheques, chargebacks, refund approvals, bank statement evidence or Tally customer-credit reconciliation. No tests were executed in this tranche.

## 4. Qualification conclusion

The inspected ORYX customer receipt path is invoice-payable based: a positive payment is recorded against one existing legacy Invoice, cannot exceed its outstanding balance and affects the balance only when approved. The selected balance calculations floor outstanding at zero rather than preserving a customer credit balance.

No customer advance/unapplied receipt, refund, chargeback or returned-cheque lifecycle was identified in the bounded model/API search. Approved sales-return credit notes remain operational Costing documents and do not create an AR credit or cash refund in the documented path.

This is a source capability gap, not proof that Entrance does not receive deposits, issue refunds or process returned cheques outside ORYX. No bank statement, cashbook, customer remittance, Tally receipt/refund voucher or signed customer-account policy was inspected.

## 5. Required next research

1. Obtain sanitized customer evidence for advance/deposit received before invoice, partial receipt, unapplied remainder, overpayment, credit-note offset, cash refund, bank transfer refund, returned cheque and chargeback.
2. Trace bank account/cashbook, bank statement import, refund payment approval and Tally receipt/payment vouchers through any external or manual workflow.
3. Define customer-advance liability and recognition, allocation, refund and retention rules with Finance.
4. Define whether approved credit notes are applied to original invoices, retained as customer credit, offset against future invoices or refunded, including cancellation after approval.
5. Define refund maker/checker, beneficiary verification, original payment method/account, reference, bank evidence and idempotency controls.
6. Preserve original receipt and credit note as immutable events; represent reversal/refund/chargeback as linked events, not edits or negative receipt rows.
7. Reconcile customer statement, AR subledger, unapplied credit, cash/bank ledger and Tally by customer/currency.

## 6. Proposed controls (not decisions)

- Introduce a customer receipt identity separate from invoice allocations; permit one receipt to be split across open items and preserve unapplied remainder.
- Support customer advances/deposits before invoice with customer, currency, receipt evidence and liability classification.
- Keep received, approved, settled, bank-matched, allocated, refunded, reversed and charged-back states distinct.
- Require explicit refund/chargeback records linked to original receipt, invoice/credit note, beneficiary, bank transaction and approval evidence.
- Do not permit an overpayment to disappear into a zero-floor invoice balance; expose the unapplied credit or reject it with an explicit supported workflow.
- Treat credit-note approval, AR allocation and cash refund as separate linked events.
- Reconcile all customer receipt/refund/credit events to Tally and bank evidence without double-counting cash.

## 7. Proposed status

Q11 source qualification: **bounded tranche documented**. External cash/bank process, customer advance policy, refund authority, chargeback evidence, AR application and Tally reconciliation: **outstanding**.
