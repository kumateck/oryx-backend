# FIN-R04-Q12 — Service-provider memo paid flag and payable evidence

Date: 2026-12-23. Target: `desmond-latest`, baseline `0f2a0ddac2485a811414ae5fca13387718fcd351` (merged PR #2215). Status: bounded source qualification for FIN-R02 E073–E074. Research only; no code, database or production data changes.

## 1. Source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/ServiceMemoRepository.cs` | `67fadc3f47b1d433c05394f86b90f27b33f3abd4` | Service memo create/update/issue and paid-flag writer |
| `DOMAIN/Entities/JobRequests/ServiceMemo.cs` | `e51c2fca2f6b7600e43486ab9dbf059544ec16e8` | Agreed service/material amounts, status, approval and Paid fields |
| `API/Controllers/ServiceMemoController.cs` | `ebb0c65803df8a890a90cb4520a589c894fe20d9` | `PUT /api/v1/service-memos/paid/{id}` and permission attributes |
| `INFRASTRUCTURE/Migrations/20260114213641_AddPaidToServiceMemo.cs` | `c5be21b55e47d7d5d3266dc89052ae6c41e72ffc` | Boolean Paid column, default false |
| `DOMAIN/Entities/JobRequests/ServiceMemoDto.cs` | `1ba310f7ba7f4fc6b54b8892865ea7381a984658` | DTO exposes Paid but no settlement identity/date |
| `tests/APP.Tests/Repository/ServiceWorkflowIntegrityTests.cs` | `779d3162ed92b71a2924dc8619739242fd476b19` | Existing memo tests cover quotation/provider/date/one-per-job integrity; no paid-settlement test found in inspected file |
| `tests/APP.Tests/Authorization/ServicePermissionTests.cs` | `72ad723fa2f131e41315da3afa26fa0c0f5e4eef` | Paid endpoint requires CreatePurchaseOrder and ViewMemo |
| `docs/stores-services-hr-repair-2026-10-22.md` | `902e71cecd23331181f30d5b9206a93baab1d3f3` | Earlier repair contract says only issued memo can be marked paid |

## 2. Service memo lifecycle and valuation

A ServiceMemo is created only after the job order has an approved ServiceProformaInvoice. The selected quotation must be selected, belong to that job order and be the quotation used by the approved proforma; the service provider must match. One memo per job order is enforced in the inspected create method. The memo stores agreed service charge and materials cost, with `TotalAgreedCost` derived as their sum. These are agreed commercial amounts, not necessarily an accepted service invoice or an accrued liability.

The entity also stores IssuedDate/IssuedBy, expected start/completion, terms, status, Approved/ApprovedDate and a Boolean Paid. It does not contain supplier invoice number, tax components, payment amount/currency, payment method/reference, bank account, bank value date, settlement evidence or a Payment ID.

## 3. Paid-flag writer

`MarkServiceMemoAsPaid(id)`:
1. loads the ServiceMemo;
2. rejects if missing or if `Paid` is already true;
3. permits only status `Issued` or `Completed`;
4. sets `Paid = true`;
5. saves the entity.

It does not call `PaymentRepository.RecordPayment`, create a Payment row, allocate an amount to a payable, capture a supplier/provider invoice, record withholding/tax, or verify bank/cash settlement. It has no payment date or reference.

The controller exposes `PUT /api/v1/service-memos/paid/{id}`; the inspected action is authorized by `ServiceKeys.ViewMemo` and `ServiceKeys.CreatePurchaseOrder`. This is an operational service-memo permission pair, not evidence of treasury authorization, beneficiary validation or dual control. The endpoint does not accept a payment payload.

## 4. Documentation/code contract discrepancy

The earlier `docs/stores-services-hr-repair-2026-10-22.md` says “Only an issued memo can be marked paid.” Current source at the target branch permits both `Issued` and `Completed`. Treat the current method as the source for present code behavior and the repair note as a stale/narrower historical contract until the product owner confirms the intended rule. This research does not choose which state should be permitted.

The inspected ServiceWorkflowIntegrityTests cover memo quotation/provider/date and duplicate-per-job constraints, but do not include a paid-flag to Payment/bank settlement reconciliation case. The absence statement is limited to this inspected test file and search.

## 5. Reporting and reconciliation boundary

FIN-R02 E074 already records that service memo paid status is not bank evidence and that service memo payment is unsupported by the current Payment payable types. Q12 pins and revalidates the current source. Service provider identity is distinct from Supplier and Vendor in the inspected entity path; canonical legal-party mapping remains unqualified.

Do not infer that a Paid memo has been settled, or create a Payment row from Paid alone. Reconcile each memo to job completion/acceptance, provider's legal invoice, agreed versus accepted value, credit/retention/withholding, actual bank/cash evidence and Tally. Avoid double recognition where proforma, memo, execution, service completion, invoice and cash payment refer to one economic service.

## 6. Additional proposed acceptance scenarios

Not executed:
- R04-O105: mark an Issued service memo Paid without Payment or bank evidence; keep operational flag separate from AP and bank-settled balances.
- R04-O106: mark a Completed service memo Paid; verify current source allows it and require product-owner policy decision on intended permitted states.
- R04-O107: Paid service memo has no provider invoice, amount/currency settlement or withholding evidence; do not create a complete AP settlement from the flag.
- R04-O108: service provider is also represented as Supplier or Vendor; require verified legal-party mapping and prevent duplicate open items.
- R04-O109: one service obligation appears as proforma, service memo, execution/acceptance, provider invoice and paid flag; deduplicate recognition and preserve source lineage.

## 7. Gates

- Q12-G01: reconcile ServiceMemo.Paid records to provider invoices, completion/acceptance, cash/bank evidence and Tally.
- Q12-G02: decide the permitted Paid transition states; reconcile current Issued-or-Completed implementation with the older Issued-only repair note.
- Q12-G03: define service provider legal-party identity and mapping to Supplier/Vendor; prevent duplicate AP.
- Q12-G04: establish service invoice, tax/withholding, retention, accepted value and payment allocation evidence.
- Q12-G05: determine whether service memos remain a separate source adapter or join the shared AP subledger; no implementation or backfill is authorized.

FIN-D001 remains binding and unchanged. Tally remains authoritative until signed FIN-R12 cutover. No implementation or Payment backfill is authorized.
