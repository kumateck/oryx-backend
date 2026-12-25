# FIN-R04-Q13 — Service proforma-to-memo value lineage and acceptance boundary

Date: 2026-12-23. Target: `desmond-latest`, baseline `62246123c52f2188f0b3a2bd7197d43ef4b4a64f` (merged Q12 PR #2216). Status: bounded source qualification. Research only; no code, schema, migration, production data or financial posting changes.

## 1. Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/JobRequests/ServiceProformaInvoice.cs` | `871c4da76ba99bdfef84180726d6b128cc5f6ac1` | Service proforma header, currency, item quantities/prices, derived total and status |
| `DOMAIN/Entities/JobRequests/ServiceProformaInvoiceRequests.cs` | `284f8e053eb476d4e8ca24e53926800a018303f7` | Request/response/approval DTO validation annotations |
| `APP/Repository/ServiceProformaInvoiceRepository.cs` | `780c295f329c87aa7ce6682bd6aa50576a6a5a6e` | Request, response, price/quantity mutation, automatic and explicit approval |
| `API/Controllers/ServiceProformaInvoiceController.cs` | `e1c7c5150414c9cf82a767e158de7b4036f6526d` | Request/respond/approve endpoint and permission boundaries |
| `DOMAIN/Entities/JobRequests/ServiceMemoRequests.cs` | `7e796d8b3f1d53c6c8d34844c0f8a15195270e55` | Caller-supplied service memo agreed amounts and dates |
| `APP/Repository/ServiceMemoRepository.cs` | `67fadc3f47b1d433c05394f86b90f27b33f3abd4` | Approved-proforma prerequisite, quotation/provider checks and memo creation |
| `DOMAIN/Entities/JobRequests/ServiceMemo.cs` | `e51c2fca2f6b7600e43486ab9dbf059544ec16e8` | Agreed amount fields, approval, status and paid flag |
| `APP/Mapper/OryxMapper.cs` | `43fc0962c68a7bb9f5e50652d1d635ea67f3b181` | Request-to-ServiceMemo field mapping |
| `DOMAIN/Entities/JobRequests/JobOrderExecution.cs` | `87f5fcd46ebc9924df0ad9fce2cc026e2930e648` | Execution, consumed items, supervisor verification and requester approval fields |
| `APP/Repository/JobOrderRepository.cs` | `cb8cce762ad9488b158e978464a8be4ab3356715` | Execution start, activity/consumption capture, completion, verification and approval |
| `API/Controllers/JobOrderController.cs` | `ca4a31502a2027c851a8794e5a8a1a69ed6f8368` | Execution endpoint and action permissions |
| `APP/Services/Approvals/DirectApprovals.cs` | `29350304876436ef450e5e9689fb6c16666aaff4` | Direct approval persistence helper; automatic path called by proforma response |
| `tests/APP.Tests/Repository/ServiceWorkflowIntegrityTests.cs` | `779d3162ed92b71a2924dc8619739242fd476b19` | Existing proforma response, auto-approval and service memo integrity tests |
| `tests/APP.Tests/Authorization/ServicePermissionTests.cs` | `72ad723fa2f131e41315da3afa26fa0c0f5e4eef` | Service action permission assertions |
| `docs/approvals.md` | `9aefac5bbaf7091e5fad855b1c1dd0629e639804` | General automatic approval convention and service proforma approval reference |

## 2. Service proforma request and response

The request writer requires a job order in `QuotationSelected`, a quotation belonging to that job order and selected, and a valid requesting user. It creates a ServiceProformaInvoice from the selected quotation: service charge, currency and copied item quantity/UOM/unit-price lines. It links the proforma to the job order and changes job-order status to `ProformaInvoiceRequested` in the same `SaveChangesAsync` call.

After persistence, it attempts to email the provider. The email exception is swallowed and does not roll back the persisted request. This means a successful API result is not proof that the provider received the request. No outbox/delivery receipt was identified in the inspected method; full notification infrastructure inventory is not claimed.

The provider response records invoice number, response date, notes and document URL. It can also update selected existing proforma item quantities and prices. Repository validation rejects an unknown item, negative price and non-positive quantity before applying updates. The response then changes the proforma to `ResponseReceived`, job order to `ProformaInvoiceReceived`, and invokes `DirectApprovals.Automatic`. If no configured workflow applies, the helper marks the proforma approved; the existing test confirms an automatic approval log with no user. This is an operational configuration fallback, not evidence that a finance controller reviewed the price.

With a configured workflow, the response remains pending approval until the explicit approval action records the decision. The controller requires ViewPurchaseOrders plus ApproveProformaInvoice. The request and response endpoints have their own view/task permission pairs.

A proforma is a pre-service commercial/request document. Its approval does not establish that service was rendered, accepted, accrued as an expense/asset, or paid.

## 3. Service memo value lineage gap

Creating a ServiceMemo requires an approved ServiceProformaInvoice, the same job order and selected quotation, the provider associated with that quotation, one memo per job order, non-negative agreed service/material amounts and valid expected dates.

However, `CreateServiceMemoRequest` independently supplies `AgreedServiceCharge` and `AgreedMaterialsCost`. `ServiceMemoRepository.CreateServiceMemo` validates these values but does not compare them with the approved proforma's service charge, item lines, quantities or derived total. The mapper copies the caller's amounts into the ServiceMemo. The memo therefore can be created with a value that differs from the approved proforma snapshot while satisfying the inspected validations.

This is a source-confirmed missing reconciliation check, not proof that live records differ or that the existing operational process intends strict equality. Some differences may be legitimate negotiated scope, accepted quantity or revised terms. The authoritative final contract/value and who approves a variance require owner/Finance confirmation. No production service memos were inspected.

The service memo itself has no currency, provider invoice number, tax/withholding, retention, payment reference, payment date or Payment ID in the inspected entity. Q12 separately records that its Paid flag does not create a Payment row.

## 4. Service execution and acceptance boundary

The JobOrderExecution model separates execution start and completion; recorded activities and consumed items; supervisor verification with actor/time/comments; and requester approval with a separate actor/time/comments and satisfaction flag.

The repository permits start only after memo creation. Completion captures activities and consumed-item rows and changes the job-order/job-request operational statuses. Supervisor verification requires Completed. Requester approval requires VerifiedBySupervisor and rejects the same actor who verified the work, then marks the execution approved.

These are meaningful operational service-delivery/acceptance facts. The inspected completion, verification and requester-approval methods do not create a provider invoice, compare actual consumption with the memo's materials allowance, calculate a final accepted payable, create a Payment row or establish bank settlement. This does not establish that no other service invoice path exists elsewhere; the conclusion is bounded to the inspected service workflow and current Payment payable types.

The service P2P event sequence must keep distinct: selected quotation, proforma request, provider proforma response, proforma approval, memo, service execution, consumed materials, supervisor verification, requester acceptance, provider legal invoice, accepted liability, payment instruction, cash/bank settlement and Tally reconciliation.

## 5. Existing test evidence and limitations

The inspected `ServiceWorkflowIntegrityTests` include:
- proforma response rejects unknown item IDs, negative unit prices and zero quantities;
- a valid response updates its own line and, with no configured workflow, is automatically approved;
- a configured workflow waits for an approver;
- memo creation requires the approved proforma, matching selected quotation/provider, valid dates and prevents duplicate job-order memo creation.

These are source-level test definitions, not executed results in this research tranche. The inspected tests do not assert proforma-to-memo amount reconciliation, final accepted service value, actual consumed-material valuation, provider invoice matching, tax/withholding or payment settlement. Test coverage conclusions are limited to this named file.

## 6. Proposed acceptance scenarios

Not executed:
- R04-O110: approved proforma service charge/items/quantities/currency differ from caller-supplied service memo agreed amounts; surface a controlled variance and require an authorized reason/approval rather than silently accepting or forcing equality.
- R04-O111: provider response is persisted but email delivery throws/fails; retain request state and expose delivery failure/retry evidence without duplicate proforma creation.
- R04-O112: no configured service-proforma approval workflow; confirm the product owner's intended auto-approval policy and prove that it cannot be mistaken for finance/treasury approval.
- R04-O113: execution completes, supervisor verifies and requester approves, while actual consumed materials differ from the memo allowance; reconcile source quantities/UOM/valuation and accepted service amount before AP recognition.
- R04-O114: proforma/memo/accepted execution/provider invoice represent one service obligation; match invoice currency, scope, accepted value, credits/retention/withholding and avoid duplicate AP recognition.

## 7. Gates

- Q13-G01: Finance/product owner defines whether memo value must equal approved proforma value or follow a controlled variance/accepted-work adjustment process.
- Q13-G02: qualify proforma request email delivery, retry/outbox and audit evidence; a persisted request must not imply delivery.
- Q13-G03: approve the risk treatment for automatic proforma approval when no workflow is configured; operational approval is not financial approval.
- Q13-G04: define how execution, supervisor verification, requester acceptance and consumed-material evidence determine final service liability and valuation.
- Q13-G05: obtain representative sanitized provider invoices, acceptance evidence and Tally/bank matches to validate source-to-open-item completeness.

FIN-D001 remains binding and unchanged. Tally remains authoritative until signed FIN-R12 cutover. No implementation, posting or Payment backfill is authorized.
