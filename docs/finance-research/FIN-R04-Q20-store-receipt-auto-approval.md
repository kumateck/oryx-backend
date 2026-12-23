# FIN-R04-Q20 — StoreReceipt auto-approval and batch posting outcomes

Date: 2026-12-23. Baseline: `c73203da630a04cad4c75327253a7a4ea5f62f41` (Q19 merged). Status: bounded source qualification; no implementation authorization.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/InventoryProcurementRepository.cs` | `063da660337f612f684c255640ff834b84c0eba4` | Bulk stock-entry upload, batch persistence and auto-receipt invocation |
| `APP/Repository/InventoryProcurementRepository.Memos.cs` | `386a1067e82a3b667681e4c5124c024dd3e8e1da` | Memo item PurchasedAt, StockEntry creation, StoreReceipt workflow and automatic receipt |
| `APP/Repository/InventoryProcurementRepository.Receiving.cs` | `76f424a63f57d8bfe0121d2a8eb5ef7827174eaf` | Explicit approval/rejection and per-entry automatic posting |
| `DOMAIN/Entities/StockEntries/StockEntry.cs` | `453b6ba097f20724e16d5510de32720199a6612a` | StockEntry source identity, quantity and approval state |
| `APP/Services/Approvals/DirectApprovalTypes.cs` | `6a5f42ac680fff3731aea89d129b5e84c3cbb20a` | StoreReceipt workflow keys and waiting-document source |
| `APP/Services/Approvals/DirectApprovals.cs` | `29350304876436ef450e5e9689fb6c16666aaff4` | No-workflow automatic approval log and configured workflow behavior |
| `APP/Services/Inventory/InventoryCommit.cs` | `cb7aaf028d48997e7d023f5ebfa92ee2c26b40fd` | Inventory SaveChanges conflict handling |
| `tests/APP.Tests/Repository/InventoryReceivingTests.cs` | `15be74c122e5448140a436f7af15c40820eb571b` | Explicit approve/reject, quantity and ledger checks |
| `tests/APP.Tests/Repository/InventoryReceivingAccessTests.cs` | `eacb3929e09787e6a3e145c47383685d88bb0545` | Store-specific receipt approval permission tests |
| `tests/APP.Tests/Repository/InventoryConcurrencyTests.cs` | `96a51d6213d0f7d5b5d919deeebf25556781b853` | Stale approval and inventory write conflict tests |

## Source-confirmed behavior

### Configured workflow versus automatic approval

StoreReceipt is a DirectApproval type for StockEntry. With a configured workflow, submission announces approval stages and entries remain pending for an authorized store approver. With no workflow, DirectApprovals.Automatic writes a system approval action log with no human UserId and returns an auto-approval decision; the caller then posts the inventory receipt. The policy is intentionally generic and applies to this direct approval type. Whether this is acceptable for each Entrance store, supplier purchase class and financial-control context remains an owner decision; system auto-approval is not evidence of supplier invoice approval or bank settlement.

### Bulk upload has a split save and per-entry auto-post path

UploadStockItems parses the workbook and validates all rows before persistence. It creates a list of StockEntry rows against a fixed memo code, calls AnnounceSubmissions, saves the StockEntry rows, then if no workflow is configured calls ReceiveAutomatically for all IDs. ReceiveAutomatically loops one entry at a time: it reloads the StockEntry and Item, calculates NewBalance, skips an entry when the inventory ledger check fails, otherwise writes automatic approval, posts stock and calls InventoryCommit.Save for that entry. UploadStockItems then returns Result.Success without collecting or returning the skipped IDs, failures or per-row final statuses.

Therefore a successful upload response can coexist with a mixture of posted/approved and pending/unposted receipts if one or more rows fail the ledger check or an individual save conflict is swallowed by the helper's result handling. The import's initial StockEntry batch save and later inventory posts are separate commits; the entire workbook is not one atomic receipt transaction. The method's explicit validation is all-rows-before-create, but the subsequent inventory posting is per-row.

### Memo PurchasedAt and receipt posting are distinct but adjacent writes

MarkMemoItemAsPaid sets MemoItem.PurchasedAt and LastUpdatedById, creates a StockEntry for the memo item quantity, updates Memo.Paid when the other memo items are already marked purchased, announces StoreReceipt approval and calls InventoryCommit.Save. If no workflow is configured and that save succeeds, it calls ReceiveAutomatically. ReceiveAutomatically can skip posting when NewBalance fails, while MarkMemoItemAsPaid returns the earlier InventoryCommit.Save result. Thus a successful method result can mean the memo paid marker and pending StockEntry were saved, not necessarily that inventory was posted. Q07/Q11's standing rule remains: PurchasedAt is an operational marker, not proof of bank settlement.

### Explicit approval path and existing tests

ApproveItem validates pending state, positive whole-number quantity, ledger reconciliation and overflow before applying the StoreReceipt decision and posting stock/ledger in InventoryCommit.Save. RejectItem requires a pending entry and records rejection without posting stock. Existing test definitions cover explicit approval, invalid quantities, terminal states, rejection, stale balances, cross-store code collisions, overflow and authorization. They do not exercise the private ReceiveAutomatically loop, the no-workflow bulk upload partial-post outcome or a memo method returning success while the automatic inventory post is skipped. These are source/test-coverage observations; no tests were executed.

## Limitations

- Source inspection is bounded to the listed application methods and tests.
- No current tenant StoreReceipt workflow configuration or production StockEntry rows were accessed.
- No production Excel upload, ledger conflict or failed posting was executed.
- No external purchase invoice, supplier payment or bank evidence was inspected.
- This concerns store inventory receiving; it does not prove the same receipt route is authoritative for pharmaceutical raw/packaging procurement.

## Proposed acceptance scenarios — not executed

- R04-O148: bulk upload includes several valid receipts where one item ledger is unreconciled; return explicit per-row outcomes and preserve clear pending/unposted status without reporting an undifferentiated success.
- R04-O149: no StoreReceipt workflow is configured; system auto-approval is recorded with actor/provenance and policy scope, while remaining distinct from purchase invoice approval and payment settlement.
- R04-O150: MarkMemoItemAsPaid saves PurchasedAt and StockEntry but automatic receipt cannot post due to ledger mismatch; expose the pending receipt and do not imply stock is available merely because the memo method succeeded.
- R04-O151: one receipt in a batch conflicts during per-entry InventoryCommit.Save after earlier rows posted; report partial commit deterministically and make safe retry idempotent.
- R04-O152: StoreReceipt workflow is configured; entries remain pending until the authorized stage completes, and rejected entries never affect stock quantity or inventory ledger.

## Gates

- Q20-G01: Finance/Stores owner decides whether StoreReceipt auto-approval without configured stages is acceptable by store and procurement class; define mandatory workflow policy where needed.
- Q20-G02: Engineering defines batch upload atomicity or explicit partial-success contract, per-entry status/result reporting and retry/idempotency behavior.
- Q20-G03: define reconciliation queue/escalation for pending StockEntry rows where ledger validation prevents automatic posting.
- Q20-G04: separate memo PurchasedAt, supplier payment approval, bank settlement and physical stock receipt in user-facing status and reconciliation.
- Q20-G05: obtain live tenant workflow configuration and sanitized examples of successful, rejected and ledger-blocked receipts; none accessed.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
