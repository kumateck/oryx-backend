# FIN-R04-Q30 — Payment allocation integrity, concurrency and persistence failures

Date: 2026-12-23. Baseline: `9be8ccf7b67331e4248f8a7fc0a73cf8b1ab755d` (Q29 supplier invoice identity merged). Status: bounded source qualification; relational concurrency behavior and finance acceptance remain unexecuted.

## Scope and method

Q30 qualifies the generic Payment recording and approval balance checks, transaction isolation, per-currency allocation, outstanding-balance calculation and persistence exception handling. It builds on Q21 settlement, Q22 BillingSheet charge allocation, Q25 approval configuration, Q27 rejection/reversal and Q29 payable identity. Q22's dedicated BillingSheet charge writer is not redesigned here. No database, production data or bank/Tally records were accessed.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Serializable RecordPayment/ReviewPayment, overpayment rechecks and DbUpdateException mapping |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Approved payment aggregation by currency and outstanding clamp |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Per-source payable totals and currency components |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP payment sums grouped by payable type, ID and currency |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment amount, currency, approval and payable identity |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Payment recording/review endpoints and error translation |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | In-memory balance and AP aging tests; no RecordPayment/concurrency tests |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Approval workflow tests; no concurrent approval test in inspected file |
| `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs` | `e172d90031e7d293e7bb6b5b3faa76090d2c77a7` | Separate charge-level payment behavior; Q22 remains controlling |

## Source-qualified findings

### 1. Existing overpayment safeguards

RecordPayment rejects non-positive amounts, resolves the payable totals, requires the payment currency to match one of the payable's currency components, calculates current approved balances and rejects an amount above the remaining balance. ReviewPayment repeats the balance check when an approver approves a pending payment, so a pending request cannot rely solely on the balance that existed when it was recorded.

PaymentBalanceQuery aggregates approved payments by PayableType, PayableId and CurrencyId. It calculates OutstandingBalance as max(0, document total minus approved payments). This prevents negative outstanding balances, but the DTO does not establish an explicit unapplied-credit/overpayment allocation lifecycle. AmountPaid remains separately visible; an excess amount would need a controlled credit/unapplied-cash disposition rather than being treated as a negative payable.

### 2. Serializable transaction boundaries

For relational providers, RecordPayment starts a Serializable transaction when no current transaction exists. ReviewPayment starts a Serializable transaction, performs the pending-state/approval checks, recalculates payable balance for an approval decision, writes the approval action and state transition, saves and commits. This is a meaningful concurrency safeguard: the intended invariant is that concurrent payment recording/approval cannot collectively consume more than the outstanding amount.

The source alone does not prove the deployed provider's isolation behavior, retry strategy, serialization-failure handling or end-to-end behavior under contention. The inspected repository does not show a specific serialization/deadlock retry or conflict translation path for ReviewPayment. Do not claim concurrent safety is runtime-qualified until relational integration tests prove it.

### 3. Persistence exception classification

RecordPayment catches DbUpdateException around SaveChanges and returns Payment.Duplicate with the message that the payment was already recorded. DbUpdateException is a general EF persistence exception, not intrinsically proof of the duplicate-reference constraint. Other constraint or persistence failures in that SaveChanges block may therefore be reported to the caller as a duplicate. The catch is bounded to this method and does not establish which failures occur in production.

ReviewPayment does not have an equivalent DbUpdateException classification block. Its relational Serializable transaction can encounter a serialization failure or another persistence exception; the inspected method contains no explicit retry/translation. The desired user-facing conflict/retry behavior is not specified by source evidence.

### 4. Test execution and provider limitation

PaymentRepositoryTests uses EF Core InMemory and covers balance arithmetic, pending-payment exclusion, aging buckets and an AP aging FX example. It does not invoke RecordPayment or ReviewPayment and does not exercise relational transaction isolation, concurrent writers, duplicate constraint failures or persistence exception classification. PaymentApprovalTests covers configured/missing approval workflows and final approval, but the inspected file does not establish concurrent approvals against one payable. The BillingSheet charge tests remain a separate Q22 path.

These are test-definition observations. No tests were executed in Q30, and no live PostgreSQL test environment was used.

## Proposed acceptance scenarios — not executed

- **R04-O210 — Concurrent payment recording:** two relational transactions attempt to record payments against the same remaining payable balance; the combined approved/pending exposure must respect the approved reservation/approval policy and never overpay.
- **R04-O211 — Concurrent pending approvals:** two approvers attempt to approve separate pending payments whose combined amount exceeds the balance; serializable isolation must allow at most the permitted amount and return a controlled conflict for the losing approval.
- **R04-O212 — Overpaid historical balance:** seed or import approved payments above the payable total; preserve AmountPaid evidence, expose the excess as an explicit supplier credit/unapplied amount or exception, and do not silently treat it as ordinary zero outstanding.
- **R04-O213 — Multi-currency payable allocation:** a payable with charge components in multiple currencies accepts payments only against the matching currency component; no cross-currency netting occurs without an approved conversion/allocation event.
- **R04-O214 — Persistence failure classification:** duplicate-reference constraint maps to a duplicate conflict, while unrelated FK/constraint/persistence failures remain distinguishable and traceable rather than being mislabeled as duplicates.
- **R04-O215 — Serialization/deadlock failure:** concurrent review/recording produces a bounded retry or explicit conflict response; no payment is silently lost, duplicated or left with contradictory approval state.

## Gates

- **Q30-G01:** Define whether pending payment requests reserve payable balance immediately or only on approval; apply one consistent reservation model across recording, approval, reports and settlement.
- **Q30-G02:** Validate Serializable behavior against the actual supported PostgreSQL version with concurrent payment recording and concurrent approval integration tests.
- **Q30-G03:** Define controlled handling of overpayments, unapplied cash, supplier credit balances and refund/offset application; retain original Payment amounts.
- **Q30-G04:** Classify persistence exceptions by constraint/provider error and define retryable versus terminal failures; do not label every DbUpdateException as duplicate.
- **Q30-G05:** Define multi-currency payable allocation and precision/rounding policy for split-currency source documents.
- **Q30-G06:** Independent Finance/QA approval of the six synthetic scenarios and sanitized bank/AP examples; no evidence accessed in this tranche.

## Disposition

Q30 records both existing safeguards (record/approval rechecks, Serializable transactions, per-currency grouping) and unqualified risks (no relational concurrency tests, broad DbUpdateException-to-duplicate mapping, no explicit overpayment/unapplied-credit lifecycle, no verified serialization retry). It does not authorize a code change or close Q21, Q22, Q27, Q29, FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04 or FIN-R04 X01–X06. FIN-D001 remains binding. Tally remains the financial system of record pending signed FIN-R12 cutover. No application code, schema, migration, production data or financial posting changed; no tests were executed.
