# FIN-R04-Q32 — GRN atomicity, invoice lineage and receipt quantity

Date: 2026-12-23. Baseline: `993114907b8c4c2a123513dede6f9691a47d8a59` (Q31, Q32 initial tranche and FIN-REVIEW-01 corrections present). Status: bounded source qualification; no runtime failure injection or production GRN reconciliation performed.

## Scope and method

Q32 advances R04-G06 and Q14-G06 by qualifying the raw/packaging material GRN creation route, its caller, batch linkage and alternate GRN writers. It distinguishes supplier material receipt GRNs from internal production GRNs, StoreReceipt stock entries and ItemGRN receiving-area records. Source search and exact file inspection were used; this is not an exhaustive raw-SQL, offline-client, migration or deployed-database audit.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/WarehouseRepository.cs` | `7802801553b5b2705ce95738e7dfcbf233cce27c` | CreateGrn header save, material-batch lookup, later batch-link/status save |
| `API/Controllers/WarehouseController.cs` | `f91a315bd96c4c3bbe8faccdf11d6584d48bafd9` | POST /warehouse/grn caller and material-kind permission |
| `DOMAIN/Entities/Grns/Grn.cs` | `9ebba994c18b91ae00275a02d1071c31edc3b59a` | GRN header fields, status and batch collection |
| `DOMAIN/Entities/Materials/Batch/MaterialBatch.cs` | `dff60e8e90a2beb2bef069acae4c23b3c70389d7` | GrnId, quarantine status, receipt dates and batch quantities |
| `APP/Services/Materials/WhitePlaceboService.Posting.cs` | `bf5622a9ac5cb160cac764ece5fcb1276c7ddae8` | Separate internal-production GRN creation under Serializable transaction |
| `APP/Repository/InventoryProcurementRepository.Receiving.cs` | `76f424a63f57d8bfe0121d2a8eb5ef7827174eaf` | StoreReceipt approve/auto-post and single InventoryCommit save |
| `APP/Repository/InventoryProcurementRepository.Memos.cs` | `386a1067e82a3b667681e4c5124c024dd3e8e1da` | Memo paid flag, StockEntry creation and receipt posting |
| `APP/Repository/ItemGrnRepository.cs` | `8847cec6d1e621c2fab2ccc7934939c39c402c0f` | Separate ItemGRN CRUD record |
| `API/Controllers/InventoryProcurementController.Receiving.cs` | `1d84531164cf3f8143802de925bbc9c056907419` | Store receipt approve/reject endpoints |
| `API/Controllers/ItemGrnController.cs` | `87f67bc4257b92c5fff97994c1b0262a92b7f840` | ItemGRN receiving-area endpoints and permissions |
| `tests/APP.Tests/Authorization/WarehousePermissionTests.cs` | `67860eea0fdf48f1326885b01284cf004ee8b12c` | GRN material-kind authorization only |
| `tests/APP.Tests/Repository/GrnListQueryTests.cs` | `02912a433abdcab67dbe7d48a2d59c563aa8a063` | GRN list query behavior |
| `tests/APP.Tests/Repository/GrnListReadTests.cs` | `9b8edae75743268ca7efa0b02b6cbe6bd3c08a67` | GRN list read projection, not writer atomicity |

## Source-qualified findings

### 1. Supplier material GRN writer has two separately committed saves

WarehouseController exposes POST `/warehouse/grn`, applies raw/packaging material-kind permission and calls WarehouseRepository.CreateGrn with request.MaterialBatchIds. The repository maps and inserts a Grn header, then immediately calls SaveChanges. Only after that commit does it query the requested MaterialBatch rows. If the number found differs from the number requested, it returns MaterialBatch.NotFound; the already-saved GRN header is not rolled back.

If all batches exist, the repository sets each batch.GrnId, changes its status to Quarantine, marks its distributed-requisition material as GrnGenerated and records GrnGeneratedAt, then performs a second SaveChanges. No explicit transaction surrounds the two saves in the inspected method. A failure between them can leave a persisted GRN header without the intended batch links/status changes. A request containing duplicate batch IDs also makes the unique query result count smaller than the requested list count and can return NotFound after the header was saved.

### 2. Replay and reassignment are not guarded in the inspected writer

The selected batch query does not filter out batches that already have GrnId, and the method does not reject a batch already linked to another GRN. Repeating the same request can therefore create another GRN and overwrite MaterialBatch.GrnId, leaving the earlier GRN without its original batch association. No idempotency key or request replay identity is visible in the inspected request/model contract. This is a source-derived risk, not evidence that a duplicate occurred in production.

### 3. GRN is receipt/QC evidence, not a complete supplier payable

Grn stores carrier, vehicle, remarks, GRN number, declaration number, status and a MaterialBatch collection. MaterialBatch stores GrnId, batch/quantity/UOM, DateReceived, QC status and related inventory fields. The inspected GRN header does not itself carry supplier legal invoice identity, PO invoice amount, currency, tax, payment or bank settlement evidence. MaterialBatch is placed in Quarantine and the related distributed requisition is marked GRN-generated. Therefore GRN creation must not, by itself, be treated as supplier AP recognition or proof that title/risk transferred; the required PO/contract, supplier invoice, eligible receipt slice, ownership and QC/title policy remain separate.

### 4. Alternate GRN and receiving paths are not interchangeable

The inspected WhitePlaceboService.RecordOutput creates a GRN and MaterialBatch for internal production output and commits them within a Serializable transaction. Its remarks and carrier identify internal production, not a supplier purchase. It must not enter supplier AP or be mistaken for a vendor receipt.

InventoryProcurementRepository uses StockEntry/StoreReceipt for store/vendor memo items. ApproveItem/ReceiveAutomatically stage the stock entry, item balance and ItemTransactionLog and call InventoryCommit.Save; MarkMemoItemAsPaid sets PurchasedAt, creates a StockEntry, records memo Paid when all lines are marked, announces receipt approval and may auto-post if no workflow exists. Q23/Q10/Q11 remain controlling for those separate pathways.

ItemGrnRepository creates and updates an ItemGRN receiving-area record with its own SaveChanges call. ItemGrn is not the raw-material Grn/MaterialBatch relation and its inspected record does not itself demonstrate invoice value, tax or supplier settlement. Q11 remains controlling.

### 5. Test and verification limits

The inspected WarehousePermissionTests qualify the raw/packaging permission attribute, not CreateGrn persistence behavior. GrnListQueryTests and GrnListReadTests cover read/query projections. No dedicated CreateGrn writer, missing-batch rollback, duplicate-ID, replay, reassignment or concurrent-create test was found in the inspected test paths. No tests or failure injection were executed. GitHub code search for CreateGrn( identified the WarehouseController, IWarehouseRepository and WarehouseRepository; searches for context.Grns.Add identified WarehouseRepository and WhitePlaceboService.Posting. This is bounded indexed evidence, not proof that raw SQL, migration, generated, offline or unindexed paths do not exist.

## Proposed acceptance scenarios — not executed

- **R04-O222 — Missing/duplicate batch IDs:** invalid, missing or repeated MaterialBatchIds must leave no persisted empty GRN header and no partial status changes.
- **R04-O223 — Failure between header and batch linking:** inject failure after GRN creation but before batch linkage; transaction rollback must leave neither orphan header nor partial batch/checklist mutation.
- **R04-O224 — GRN request replay:** replay the same request after timeout/success; return the original GRN or a deterministic conflict without creating a second header or reassigning batches.
- **R04-O225 — Concurrent GRN assignment:** two concurrent GRN requests for the same MaterialBatch cannot both succeed or overwrite the authoritative GrnId.
- **R04-O226 — Internal production GRN isolation:** WhitePlacebo/internal production output retains its internal source classification and creates no supplier AP or supplier invoice liability.
- **R04-O227 — Receipt versus AP recognition:** pending/quarantined GRN alone does not recognize supplier AP; apply approved PO/receipt/title/invoice/QC matching policy and preserve partial accepted quantities.

## Gates

- **Q32-G01:** Make GRN header creation, batch assignment, checklist state and audit events one atomic relational transaction.
- **Q32-G02:** Define idempotency/replay behavior and reject already-linked batches unless a governed correction/revision path is used.
- **Q32-G03:** Define duplicate/missing batch validation before any persistence; verify request cardinality and batch eligibility.
- **Q32-G04:** Define the receipt/title/QC/ownership slice that can support GRNI/AP recognition; GRN is not itself a supplier invoice or settlement.
- **Q32-G05:** Maintain explicit source classification for supplier receipts, internal production GRNs, StoreReceipt and ItemGRN.
- **Q32-G06:** Execute PostgreSQL integration/failure-injection/concurrency tests and obtain sanitized GRN, supplier invoice, PO and Tally receipt/AP evidence; none accessed in Q32.

## Disposition

Q32 identifies a source-confirmed two-save GRN creation boundary, missing-batch/replay/reassignment risks, invoice-linked distribution lineage, caller-supplied invoice mismatch and the absence of general ordinary receipt quantity matching. It preserves the separate transactional internal-production GRN and StoreReceipt paths. It advances R04-G06/Q14-G06 but does not close them: alternate writer, offline/import/raw SQL, deployed DB, production reconciliation, ordinary receipt quantity policy, invoice-line allocation and external supplier/title evidence remain unresolved. Q23/Q10/Q11 remain authoritative for store receiving; Q19 remains authoritative for receipt-to-invoice matching. FIN-D001, FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04 and FIN-R04 X01–X06 remain open. Tally remains the financial system of record pending signed FIN-R12 cutover. No code/schema/migration/production data/posting changes; no tests executed.


## Correction RV01-C01 — upstream receipt lineage and quantity qualification

The raw/packaging receipt chain is now explicitly qualified from its upstream distribution source. ProcurementRepository.ConfirmDistribution creates DistributedRequisitionMaterial with ShipmentInvoiceId and MaterialItemDistribution rows carrying ShipmentInvoiceItemId and allocated quantity. The chain is:

`ShipmentInvoiceItem → MaterialItemDistribution → DistributedRequisitionMaterial → Checklist → MaterialBatch → GRN`.

A distribution can contain several invoice-line allocations. MaterialBatch has a ChecklistId/GrnId path rather than a direct ShipmentInvoiceItemId, so line-level receipt attribution must be derived through the distribution allocation and cannot be guessed from a batch alone.

WarehouseRepository.CreateChecklist starts a relational transaction, creates the checklist, creates the material batches, marks the distribution Checked and saves; MaterialRepository.CreateMaterialBatchWithoutBatchMovement saves within that ambient context transaction. However, CreateChecklist accepts a caller-supplied optional Checklist.ShipmentInvoiceId and the inspected method does not compare it with the authoritative DistributedRequisitionMaterial.ShipmentInvoiceId. The distribution's invoice link should be authoritative.

ShortageReceiptPreparation compares counted batch quantity to the allocated invoice-line quantity only for a make-up delivery, requiring a single discrepancy-linked invoice line and preventing over-count. Ordinary checklist creation does not perform a general sum-of-batches versus distributed/invoice quantity match. ShipmentInvoiceItem.ReceivedQuantity is a separately maintained field and is not proof that physical quantity was received. This corrects the earlier Q19 framing; see [FIN-REVIEW-01 RV01-C01](FIN-REVIEW-01-corrections.md).

### Additional source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | ConfirmDistribution; creates invoice-linked distributions and line allocations |
| `APP/Repository/WarehouseRepository.cs` | `7802801553b5b2705ce95738e7dfcbf233cce27c` | CreateChecklist transaction, caller invoice field and batch creation |
| `APP/Repository/MaterialRepository.cs` | `eea81b4a5437753fd84b1c5697be099b4825e5b4` | Batch creation and batch-number validation |
| `APP/Services/Procurement/ShortageReceiptPreparation.cs` | `1599f6d82e560560a4bca0ef4bdbe33d0e4bce9e` | Make-up-only physical quantity reconciliation |
| `DOMAIN/Entities/Warehouses/Warehouse.cs` | `0b0ea38d12d4bd0defdd784c24d13cf61b1d5948` | ShipmentInvoiceId and per-invoice-line distribution quantity |
| `DOMAIN/Entities/Checklists/Checklist.cs` | `00c31ef751a3ed7b5317ca69d38da1229115ae6f` | Optional caller-supplied ShipmentInvoiceId and distribution link |
| `DOMAIN/Entities/Shipments/ShipmentDocument.cs` | `015b3254b73fda526b5a855ce0b20221bdf117ea` | ShipmentInvoiceItem.ReceivedQuantity field |

### Additional proposed acceptance scenarios — not executed

- **R04-O228 — Ordinary receipt quantity mismatch:** sum the physical batch quantities against the distributed quantity and invoice-line allocations; under/over receipt follows explicit tolerance and shortage/overage routing rather than silently marking the whole allocation received.
- **R04-O229 — Checklist invoice-link mismatch:** if request.Checklist.ShipmentInvoiceId differs from DistributedRequisitionMaterial.ShipmentInvoiceId, reject it or derive the value from the authoritative distribution; do not create contradictory lineage.
- **R04-O230 — Multi-line distribution attribution:** one distribution covering several ShipmentInvoiceItems retains exact per-line allocation of accepted physical batch quantities; no invoice line is double-counted or left without a disposition.

### Additional gates

- **Q32-G07:** Define ordinary raw/packaging physical count versus distributed/invoice quantity, partial receipt, overage/shortage, tolerance, rejected quantity and make-up delivery behavior.
- **Q32-G08:** Make the distribution's ShipmentInvoiceId authoritative for Checklist and validate any optional caller-supplied invoice reference.
- **Q32-G09:** Define exact per-invoice-line allocation of batches when a distribution spans multiple ShipmentInvoiceItems; reconcile ShipmentInvoiceItem.ReceivedQuantity as derived evidence rather than proof of physical receipt.
