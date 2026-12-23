# FIN-R04-Q27 — Payment rejection, retry, reversal and payable integrity

Date: 2026-12-23. Baseline: `33d42aa0d210247f469d31df99e2e89011a9fb3c` (Q26 partially linked PO lifecycle merged). Status: bounded source qualification; payment/treasury policy and external settlement evidence remain unresolved.

## Scope and method

This tranche continues from Q21 (approval versus external settlement), Q22 (BillingSheet charge allocation), Q25 (no-workflow auto-approval), Q26 (partially linked PO lifecycle) and Q24 (supplier tax/withholding). It inspects the current Payment model, API mutation surface, repository state transitions, balance query, database migrations and existing payment tests. It does not repeat those earlier findings or claim exhaustive coverage of every desktop, SQL, job, import or repair writer.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment fields, payable identity, approval flag and three-state enum |
| `DOMAIN/Entities/Payments/PaymentRequests.cs` | `0b6dfb062acfc97a2bcf08eb1d61aa5c7948fe73` | Record and review request contracts |
| `DOMAIN/Entities/Payments/PaymentDtos.cs` | `709d9763f44ee1b2adf93752e2f5a09b7a780920` | Read DTO does not expose reversal/settlement evidence |
| `DOMAIN/Entities/Payments/PaymentRegister.cs` | `873a527ca8b2312bb6285445ea2d8e4a304ad2e0` | Register filters by status and receipt/payable classification |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | RecordPayment, duplicate checks, workflow approval and rejection/approval transitions |
| `APP/Repository/PaymentRepository.Read.cs` | `232caec229f940779fc9c08c7f56acd06b3d1766` | Payment detail read shape |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Approved flag alone reduces payable balance |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Exposed payment read, record and review routes; no dedicated cancel/void/reverse route in this controller |
| `INFRASTRUCTURE/Migrations/20260902065334_AddCashflowPayments.cs` | `346fdceb361bdfcb31c12a290ef4ceb911f75429` | Payments table, polymorphic payable columns, ordinary FK/index creation |
| `INFRASTRUCTURE/Migrations/20260903121205_LinkBillingSheetChargePayments.cs` | `44d4a9eb961289b3f0b8edb945e77eceadf1f169` | Optional BillingSheetCharge link and FK |
| `INFRASTRUCTURE/Migrations/20261025160000_AllowSharedBillingChargeReference.cs` | `e324b353808738c6fe455f7d3cf7cf41db14221d` | Unique reference index filtered to exclude BillingSheet payable type |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Recorder/approver separation, final approval, auto-approval and configured pending workflow tests |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | 156-line inspected report/balance test file; no rejection, void, delete or retry test found in this file |
| `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs` | `e172d90031e7d293e7bb6b5b3faa76090d2c77a7` | Charge-linked payment, pending approval, rejection of invalid batch and shared bank-reference cases |

## Source-qualified findings

### 1. State model and mutation surface

The Payment entity stores Amount, CurrencyId, PaymentDate, Method, Reference, RecordedById, PayableType, PayableId, optional BillingSheetChargeId, Approved, Status and approval stages. The PaymentStatus enum contains Pending, Approved and Rejected only. The inspected entity/request/DTO do not expose a dedicated cancellation, void, bank-return, reversal, refund, settlement-state or linked-reversal identity.

The inspected PaymentController exposes payment listing/detail, recording and approval review, plus currency and reporting routes. It exposes no dedicated payment cancellation, void, reversal or returned-settlement route. This is a bounded controller inspection, not proof that no other internal or legacy writer can alter Payment records.

### 2. Rejection and balance effect

RecordPayment creates a pending payment when a non-empty workflow is configured, or an approved payment when the workflow is missing/empty under the documented repository-wide convention qualified separately in Q25. ReviewPayment only accepts Pending records and accepts Approved or Rejected decisions. A rejection sets Status to Rejected and writes an approval action log/notification; the inspected branch does not create a compensating cash movement or settlement record.

PaymentBalanceQuery sums rows where Approved is true. Thus a normally created pending payment does not reduce AP; a rejected pending payment remains outside the approved-payment balance. Final approval makes the payment immediately effective against the payable balance. This is an internal payable-balance convention, not proof of external bank settlement; Q21 remains controlling for that distinction.

### 3. Retry and duplicate-reference identity

RecordPayment's application-level duplicate query for non-BillingSheet payables searches existing rows by PayableType, PayableId and normalized Reference without restricting PaymentStatus. The initial AddCashflowPayments migration created a unique composite index over those same three columns. The later AllowSharedBillingChargeReference migration changes the unique index to a filtered index excluding PayableType 0 (BillingSheet), preserving shared bank references for distinct BillingSheet charges as qualified in Q22.

Consequently, a rejected or pending non-BillingSheet record continues to occupy its payable/reference identity in both the inspected query and filtered database uniqueness rule. The inspected API does not provide a retry/resubmission action that reuses the original payment identity. Whether a genuine failed external instruction should reuse the same reference, use a distinct attempt identity, or create a linked replacement is an unresolved policy and integration decision. Do not delete the rejected record to make a retry possible.

BillingSheet remains a special case: the filtered index excludes it, and Q22's dedicated charge writer/charge-link behavior remains authoritative. Q27 does not redefine that behavior.

### 4. Reversal, returned settlement and audit lineage

The inspected Payment schema has no explicit reversal-of Payment ID, bank statement line, returned-payment identity, reversal date/reason or settlement status. A bank return after an approved payment therefore cannot be represented as a distinct linked lifecycle event through the inspected Payment contract. Silently changing Approved/Status or deleting the original row would lose the original approval and payable history. A future design should preserve the original payment and represent any returned/failed settlement and AP restoration through linked, independently evidenced events, subject to approved treasury/accounting policy.

### 5. Polymorphic payable integrity

Payment stores PayableType and PayableId as scalar columns. The initial Payments migration creates the Currency and RecordedBy/audit-user foreign keys, but no direct FK from PayableId to BillingSheets, ShipmentInvoices, PurchaseOrderInvoices or Invoices. BillingSheetChargeId has its own optional FK added later. The polymorphic source identity therefore depends on application-level resolution and reconciliation; database referential integrity does not by itself prove that every Payment still points to a valid payable source.

The balance query also uses Approved as its inclusion predicate rather than cross-validating Status. The normal writer updates both consistently, but an inconsistent legacy/imported/repair row could cause the status register and payable balance to disagree. No production rows were inspected, so prevalence is unknown.

### 6. Test coverage limitation

PaymentApprovalTests covers an unauthorized recorder acting as approver, successful final approval, auto-approval when no workflow exists and creation of a pending payment when a workflow exists. The inspected PaymentRepositoryTests file contains no test named or asserting rejection, void, delete, retry or returned-settlement handling. This is a test-file observation only; it is not a claim that no related test exists anywhere in the repository. No tests were executed in this research tranche.

## Proposed acceptance scenarios — not executed

- **R04-O192 — Reject pending payment:** rejection leaves the original immutable payment and review evidence visible, does not reduce AP, and does not claim cash settlement.
- **R04-O193 — Retry after external failure:** a failed/returned transfer is linked to the original payment attempt; the approved retry identity policy prevents duplicate cash/AP effects and does not erase the rejected/failed attempt.
- **R04-O194 — Duplicate reference across statuses:** pending, approved and rejected non-BillingSheet records enforce the approved payable/reference identity rule under concurrent retries; the user receives an explicit conflict rather than a silent duplicate.
- **R04-O195 — Bank return after approval:** preserve the original approved payment; record the returned settlement with bank evidence and linked reversal/adjustment; restore supplier AP only once under approved policy.
- **R04-O196 — Orphan polymorphic payable:** a Payment whose PayableType/PayableId does not resolve to an eligible source is quarantined/reported and cannot silently disappear from AP reconciliation.
- **R04-O197 — Status/Approved disagreement:** inconsistent PaymentStatus and Approved values are detected as a control exception; balance reports and register cannot silently present contradictory financial states.

## Gates

- **Q27-G01:** Finance/Treasury defines payment-attempt identity, rejected-payment reference reuse and safe retry rules.
- **Q27-G02:** Finance/Treasury defines bank return, failed instruction, recall, refund and chargeback evidence and the exact point at which AP is restored.
- **Q27-G03:** Define immutable linked reversal/adjustment events; no destructive edit/delete of approved payment history.
- **Q27-G04:** Define canonical payable-source identity and integrity/reconciliation for the polymorphic PayableType/PayableId pair, including soft-delete and source amendment behavior.
- **Q27-G05:** Define and validate consistency invariants between PaymentStatus, Approved, approval stages and balance/report inclusion.
- **Q27-G06:** Independent Finance/QA review approves synthetic scenarios and obtains sanitized bank, supplier and Tally examples. None were accessed in this tranche.

## Disposition

Q27 is a bounded source qualification of the payment state/retry/reversal contract and payable identity integrity. It does not close Q21 settlement evidence, Q22 charge allocation, Q24 tax withholding, Q25 auto-approval/maker-checker, Q26 PO partial-link lifecycle, inherited FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04, or FIN-R04 X01–X06. FIN-D001 remains binding. Tally remains the financial system of record pending signed FIN-R12 cutover. No application code, schema, migration, production data or financial posting was changed; no tests were executed.
