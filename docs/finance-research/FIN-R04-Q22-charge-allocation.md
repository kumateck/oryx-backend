# FIN-R04-Q22 — Billing-sheet charge allocation and parent payable balance

Date: 2026-12-23. Baseline: `0a4d855df910de06cc7742ded27cc6c155d6c4ee` (Q21 merged). Status: bounded source qualification; research only.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | Billing-sheet charge payment writer, per-charge Payment creation and Paid status |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Generic Payment recording and payable-level balance validation |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Approved Payment sums grouped by payable and currency, not charge |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | BillingSheet payable total built from all sheet charges |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Parent PayableType/PayableId and optional BillingSheetChargeId |
| `DOMAIN/Entities/PurchaseOrders/Request/MarkBillingSheetChargePaymentsRequest.cs` | `4345f03d3f2adccd1176f0ab68bd00376aff5fe9` | Bulk request selects charge IDs and references; no explicit split amount |
| `INFRASTRUCTURE/Migrations/20260903121205_LinkBillingSheetChargePayments.cs` | `44d4a9eb961289b3f0b8edb945e77eceadf1f169` | Nullable Payment-to-charge FK |
| `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs` | `e172d90031e7d293e7bb6b5b3faa76090d2c77a7` | One Payment per charge, pending/approved status and shared reference test |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | Parent payable/currency balance tests |
| `docs/services.md` | `31432d7c407b476830d4bca4af5a4e2ea9c91733` | Service contract for billing-sheet charge payment |

## Source-qualified findings

### Dedicated charge payment path
The dedicated billing-sheet charge writer requires at least one selected charge, a payment date, valid method, non-empty unique charge IDs and non-empty references. All selected charges must exist on one approved billing sheet, be unpaid, have a currency and positive amount. It rejects charges with an existing non-rejected Payment linked by BillingSheetChargeId. It creates one Payment per selected charge using the full charge amount, the parent BillingSheet as PayableId and the charge ID as BillingSheetChargeId. It commits the batch transactionally. The charge Paid flag is set immediately only when Payment is auto-approved; otherwise it remains unpaid until final approval. The response separates PaidChargeIds and PendingChargeIds. Existing tests cover one Payment per charge, pending-to-approved status, rejection of an unapproved parent sheet, all-or-nothing missing charge and shared reference across multiple charges. Tests were read, not executed.

### Parent payable balance is not charge allocation
PaymentBalanceQuery sums approved Payment rows by PayableType, PayableId and CurrencyId. It does not group by BillingSheetChargeId. GetBillingSheetTotals sums every charge on the parent BillingSheet by currency. Thus the common Payment balance is a parent-sheet/currency aggregate, while the dedicated writer separately tracks charge identity through the nullable Payment.BillingSheetChargeId link and charge Paid flag.

### Generic payment route and charge-level ambiguity
The generic RecordPayment route accepts PayableType.BillingSheet and BillingSheet PayableId without requiring a BillingSheetChargeId. That route can therefore create a parent-level Payment with no charge allocation link. The dedicated charge writer's duplicate check only detects Payments whose BillingSheetChargeId matches the selected charge; a parent-level Payment without that link is not charge-attributed by the check. Parent payable balance validation still subtracts all approved payments at sheet/currency level, but it cannot establish which charge the generic payment settled. Consequently the system can present a charge as unpaid even when a parent-level payment has reduced the aggregate balance, and cannot prove charge-level application of that payment from the link alone.

### Multi-currency and partial-payment implications
BillingSheet totals and approved payments are grouped by currency. The charge writer uses the full charge amount and has no per-charge amount field in its request, so this dedicated route does not express a partial payment against one charge. Generic parent-level Payment can be partial but lacks charge allocation. A parent sheet with charges in multiple currencies maintains separate currency balances; no FX netting is performed by this helper. Allocation order, residual balance, credit/discount/withholding and partial charge settlement require explicit Finance policy.

### Limitations
This is a bounded inspection of the named payment writer, generic payment writer, balance helper, request/entity/migration, service contract and focused test file. No database, production billing sheet, supplier remittance, bank statement, Tally extract or live payment record was accessed. No tests were executed. No claim is made that no manual allocation or external treasury practice exists.

## Proposed acceptance scenarios — not executed

- R04-O162: generic parent BillingSheet Payment recorded without BillingSheetChargeId; prevent it from silently settling a specific charge and require explicit allocation or show as unapplied.
- R04-O163: a charge has a parent-level unallocated Payment and a charge-specific payment is requested; prevent duplicate economic settlement and require allocation resolution.
- R04-O164: multiple charge-specific payments share one bank reference; preserve one Payment per charge and reconcile the shared bank transaction to the aggregate without duplicate bank matching.
- R04-O165: one charge is partly paid; define whether partial charge allocations are supported and ensure Paid flag means fully settled/approved according to approved policy.
- R04-O166: parent BillingSheet has charges in multiple currencies; maintain separate currency allocations and prevent cross-currency offset without approved conversion.
- R04-O167: payment rejection after a charge-specific pending Payment; keep charge unpaid and permit a corrected replacement without retaining a false Paid status.
- R04-O168: parent charge amount is amended after charge-specific Payment; preserve original allocation and require a controlled adjustment/reversal rather than silently recomputing charge settlement.

## Gates

- Q22-G01: Finance defines whether BillingSheet Payment is always charge-specific or may be parent-level; define allocation rules for generic route.
- Q22-G02: define full versus partial charge payment semantics, Paid flag meaning and pending/rejected replacement behavior.
- Q22-G03: define shared bank reference matching for one bank transfer covering multiple charge Payment rows.
- Q22-G04: define multi-currency charge allocation, discounts, withholding, fees and unapplied amounts.
- Q22-G05: reconcile historical parent-level Payments lacking BillingSheetChargeId against charge balances using sanitized billing sheet and bank/Tally evidence.
- Q22-G06: independent Finance review approves charge allocation equations and regression oracles before implementation.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. FIN-R04 X01–X06 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
