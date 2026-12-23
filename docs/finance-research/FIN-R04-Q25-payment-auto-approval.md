# FIN-R04-Q25 — Payment auto-approval when no approval stages are configured

> **Correction (2026-12-23):** the existing recorder self-review test does not prove self-approval is refused: its BillingSheet is missing. A valid payable lets the recorder approve their own payment under current source. See [RV01-C03](FIN-REVIEW-01-corrections.md).

> **Correction (2026-12-23):** the existing recorder test does not prove that self-approval is refused. A recorder named on the open stage can approve their own payment. See [RV01-C03](FIN-REVIEW-01-corrections.md).

Date: 2026-12-23. Baseline: `3f7352061b89f456cf2e1e2143f4d32f9952fb57` (Q24 merged). Status: bounded source qualification; policy suitability and owner acceptance remain open.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | RecordPayment automatic approval branch; configured workflow review and outstanding-balance recheck |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Record endpoint requires CanRecordPayment; review endpoint requires CanApprovePayment |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Approved/Status and stage collection |
| `DOMAIN/Entities/Payments/PaymentRequests.cs` | `0b6dfb062acfc97a2bcf08eb1d61aa5c7948fe73` | One payment amount/currency/date/method/reference and payable identity |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Existing auto-approval, configured workflow, recorder self-review and final-approval tests |
| `docs/payment-register.md` | `f66bd2ce5565e749ebcbb68e8b30ca8a39349267` | Documents no-workflow/no-stage auto-approval and approved-only balance effect |
| `docs/approvals.md` | `9aefac5bbaf7091e5fad855b1c1dd0629e639804` | Global no-workflow default and document-specific exceptions |

## Source-qualified behavior

### Record path

`PaymentController.RecordPayment` requires `CanRecordPayment`; it does not require the presence of a Payment approval workflow. `PaymentRepository.RecordPayment` validates positive amount, nonblank reference, currency, payable identity, matching currency and current outstanding balance. On relational databases it starts a serializable transaction when no outer transaction exists.

The repository loads the Approval record whose ItemType is Payment and its stages. If the Approval record is absent **or the configured stage collection is empty**, `isAutoApproved` is true. The new Payment is persisted immediately with `Approved=true`, `Status=Approved`, and no PaymentApproval stages. An ApprovalActionLog is written with a system reason explaining whether the workflow is absent or has no stages. The system log has no human approver identity. Because only approved Payment rows reduce balances, this path makes the payment financially effective for AP/AR balance helpers immediately after save.

When one or more stages are configured, the record is instead Pending and receives stages from `ApprovalSteps.Start`. The review endpoint requires `CanApprovePayment`; `ReviewPayment` requires a pending record and active assigned stage, checks current user/role assignment, and on final approval re-resolves payable totals and outstanding balance to reject a payment that would now overpay. The inspected test file defines a recorder review that fails only because its payable is missing (RV01-C03), final approval, no-workflow auto-approval and configured-stage pending behavior. Tests were not executed in this research tranche.

### Scope and interpretation

The same Payment entity, endpoint and workflow are used for incoming CustomerInvoice receipts and outgoing non-CustomerInvoice payments. The documented Payment register explicitly says both incoming receipts and outgoing payments use the same approval workflow and that no workflow/no stages automatically approves. Therefore a missing or accidentally emptied workflow can auto-approve supplier disbursements as well as customer receipts; the current source does not apply a separate mandatory maker-checker rule to outgoing P2P payments.

This is a source-confirmed configuration-dependent control behavior, not proof that a production tenant currently lacks a workflow or that an unapproved transfer reaches a bank. Payment approval itself is not bank execution or settlement (Q21). No production Settings, tenant workflow, user-role assignment, payment record, bank instruction, bank statement or Tally evidence was accessed.

### Existing control and residual gap

The global approvals convention intentionally auto-approves many document types when no workflow is configured, with document-specific exceptions. Existing Payment regression tests explicitly require no-workflow auto-approval to keep payment recording available. This established product behavior must not be silently called a coding defect or changed by research.

The unresolved Finance/Security decision is whether supplier disbursement may become balance-effective without an independent approver, whether incoming receipts need the same control, and what should happen when a workflow is missing or configured with zero stages. An audit log saying “system auto-approved” documents the path but does not provide independent authorization. Permission to record a Payment is not equivalent to independent approval of a disbursement.

## Proposed acceptance scenarios — not executed

- R04-O181: record an outgoing supplier AP Payment when no Payment workflow exists; default behavior currently marks it Approved immediately. Finance/Security must explicitly accept this risk or require a mandatory independent approval control before it can reduce AP.
- R04-O182: an Approval record exists but has zero stages; treat it as an absent workflow for current behavior, detect configuration drift and apply the approved fail-safe policy rather than silently bypassing maker-checker.
- R04-O183: record an incoming CustomerInvoice receipt with no workflow; explicitly decide whether receipt and supplier-disbursement approval policies may share the same automatic default.
- R04-O184: a configured workflow assigns the recorder as approver; apply the owner decision RV01-D01. Current source allows this approval, and no existing test covers it with a valid payable (RV01-C03).
- R04-O185: payable balance changes after Payment recording but before final approval; re-resolve current payable balance and reject an approval that would overpay. Existing source path performs this recheck; execution not claimed.

## Gates

- Q25-G01: Finance owner decides whether outgoing supplier payments require at least one independent approval stage in every tenant and whether no-workflow auto-approval is prohibited.
- Q25-G02: define fail-safe behavior for missing Approval configuration and an Approval record with zero stages; define monitoring/alerting for configuration drift.
- Q25-G03: decide whether incoming CustomerInvoice receipts may share the outgoing P2P approval policy or need distinct workflow types and permissions.
- Q25-G04: Security owner verifies CanRecordPayment/CanApprovePayment role assignments, separation of duties, delegation, self-review and privileged override across tenant roles.
- Q25-G05: obtain sanitized tenant workflow configuration and Payment approval/action-log samples, including any system-auto-approved outgoing payments; no production records accessed.
- Q25-G06: independently approve method-specific controls for BankTransfer, Cheque, Cash, CreditCard and Other, while keeping payment approval separate from bank settlement under Q21.

FIN-D001 unchanged. FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04 and FIN-R04 X01–X06 remain open. Q07-G08 and Q14-G07 are carried and sharpened, not closed. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
