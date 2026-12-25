# Finished goods: transfer through delivery and recall

Authorised scope (21 November 2026): implement the complete discussed workflow,
starting at FGTN generation. Preserve Entrance's customer-order operation and
allow loading while commercial paperwork/waybill preparation continues. Reuse
existing desktop components, FormWizard, tables, approvals and print primitives.
No return to upstream production redesign. No deployment is implied.

## Operating rules

- Generating an FGTN records an intended transfer, not a confirmed warehouse receipt.
- Receipt records the actual quantity, receiver and time; shortages require a reason.
  Original sent quantities remain immutable. Transfer approval and store acceptance
  are distinct. Configured approval stages remain authoritative for release.
- Received/released stock is tracked in base units by product, batch, packing style and location.
  Expired, recalled or held batches are ineligible for new allocation, loading or dispatch.
- The planned behavior in `finished-goods-live-packing.md` preserves entered order quantities, uses
  the current style for open demand and stock views, and pins actual quantities and layout at dispatch.
  Changes to units per pack, or to packs per shipper on quantities ordered in shippers, require
  Finance to confirm pricing before invoice issue, commercial clearance or dispatch.
- A packing list reserves stock; loading retains custody on site. Neither event
  means dispatch. Exit requires verified commercial documents and a waybill.
- Proforma -> customer PO verification -> issued invoice -> linked waybill ->
  dispatch -> evidenced delivery. Loading can occur in parallel after allocation
  approval. Document uploads alone must never issue an invoice.
- Keep physical on-site, reserved, available, dispatched/in-transit, delivered and
  held stock distinct. Adjustments must affect the same balances and audit ledger.
  Reject duplicate posting, stale writes and over-allocation.
- QA owns quality/release/recall disposition; costing owns approved pack prices
  and cost information; finance owns invoice/commercial clearance; FG/logistics
  owns counting, custody, transport and delivery evidence. Do not invent a cost
  or an exchange rate where none has been recorded.
- Recall locates every affected batch in storage, loading, transit and deliveries,
  blocks further issue, tracks notifications, recoveries and effectiveness, and
  keeps returns quarantined until authorised disposition. Financial settlement is
  separate from physical recovery. Regulatory classification is a human decision.

## Customer orders and schedules (15 December 2026)

- Customer quotations and production orders are a CRM task, usually done by the general manager.
  They cover every product, whatever the department of the person preparing them: quotation create,
  read and conversion, and production order create, list, read and update, ignore the production
  department product limit (`ApplicationDbContext.SeeProductsOfAllDepartments`). A quotation
  line's packing style must belong to its product.
- CRM's customer order list and detail (`/api/v1/production-orders`, `CanViewOrder`) show every
  product, with each product's department. Departments read their part through department production
  orders, below.
- Production plans a schedule from its department production orders (each approved customer part still
  to make becomes a line with the customer as market), from a wanted quantity, or by hand as before. `POST /api/v1/production-schedule/batch-plan` (`CanCreateProductSchedule`) works
  out the batches for the packs wanted: packs x base units per pack / the packing style's expected
  yield per batch. Full batches cover the whole part; what is left is a half batch when half a batch
  is enough, otherwise one more full batch. It saves nothing and says why when a style has no
  expected yield or unit breakdown. The schedule's market type stays optional, and the server still
  accepts the same product more than once on a schedule.
- **Goods for a customer** (25 December 2026). A finished goods transfer may name the customer the goods were made for
  (`CustomerId`, nullable). A transfer that names nobody is general stock, as before. Repackaged goods that are sent again
  stay with the customer.
- Goods held for a customer go only to that customer: another customer's packing list, batch substitution, loading
  replacement and order amendment do not offer or accept them, and they are not earlier stock in another customer's FEFO check.
- `POST /api/v1/production-orders/allocate/from-transfer-note/{id}` (`CanGeneratePackingList`) builds packing lists from a
  received transfer that names a customer. It fills that customer's approved, open orders for the product and packing style,
  earliest promised delivery first, one list per order, in whole packs, up to what each order still needs. Each list belongs
  to the product's department and customer request, passes the checks of a hand-made list and is submitted to Costing.
  All lists are saved together, or none. Packs left over become general stock (`CustomerHoldReleasedAt`); the customer stays
  on record. With no open order, everything becomes general stock.
- Migration `AddFinishedGoodsTransferNoteCustomer` adds the two nullable columns, an index and a restricting foreign key.
  No key is added.
- Department production orders sit on top of customer orders (`/api/v1/department-production-orders`).
  `GET sources`, `POST preview` and `POST` (generate) need `ConvertCustomerQuotation`; the list and
  `GET {id}` need `CanViewOrder`. Generating takes quotation ids and open customer order ids and runs in
  one serializable transaction. It reads the caller's `ConvertCustomerQuotation` grant again first. Each
  quotation is checked as conversion checks it and becomes a customer order (`ProductionOrder`, prices
  and discounts kept, approvals started), marked converted. Then one `DepartmentProductionOrder` per
  product department is created under one generation code (`PRD-yyMMdd-nnn`, orders
  `PRD-yyMMdd-nnn-DEPT`). Its demand rows point at customer order lines, and quantities are read live
  from those lines, so packing and fulfilment are not duplicated. A unique index on (customer order,
  product, packing style) keeps a line on one production order. Preview saves nothing. A product with
  no department is refused.
- Users of a production department read only their own department's production orders. Others read
  every department and can filter by one. Packing lists, invoices, waybills, dispatch and recalls stay
  on the customer order.
- No key is added. Migration `20261215152638_AddDepartmentProductionOrders` adds two tables,
  `DepartmentProductionOrders` and `DepartmentProductionOrderDemands`, and changes no data.

## Revised packing lists (15 December 2026)

From the first packing list until the goods leave, a customer changes their order only by amending its quotation.

- **Amend** (`POST customers/quotations/{id}/amendments`, `CanAmendCustomerQuotation`). The original converted
  quotation gets its next revision (`{code}-R{n}`), listing every line the order should now have, with a reason.
  It is sent for quotation approval at once; one amendment waits at a time. A line without a price keeps the
  order line's price and price-list link.
- **Refusals**, checked when the amendment is made and again when it is approved: no line below the packs that
  have left the premises, and, once the order has a packing list, any increase must be covered by free finished
  goods stock now (released, in date, not on hold, not on another list, in whole packs of that packing style).
  An increase that is not in stock cannot be made until there is stock.
- **Approval** changes the customer order: quantities, shippers and loose, prices and discounts. New lines are
  added; a removed line with nothing packed is deleted with its department-order demand, and one with packs on a
  list stays at zero until that list is revised. Every packing list still on site is flagged
  (`RevisionRequiredAt`, the amendment and the reason). The previous revision is marked superseded.
- **Held**: a flagged list cannot be edited, invoiced, loaded, waybilled, costed, cleared or dispatched, and the
  order gets no new packing list until it is revised.
- **Revise** (`POST finished-goods/allocations/{id}/revise`, `CanReviseFinishedGoodsPackingList`). Needs the
  count-back evidence. Increases are checked against stock again; if stock has gone, the list is kept. A paid
  invoice blocks it; an unpaid invoice and its waybills are voided. The packs go back to their batches and the
  order, and the list is cancelled and marked revised. The order's next packing list records `RevisionOfId` and
  `RevisionNumber`, and starts the fulfilment process again from the beginning.

Both keys are granted to nobody; an administrator assigns them. Migration `AddPackingListRevisions` adds the
columns only.

## Customer packing lists per department (20 December 2026)

- A packing list is per customer and department and fulfils one customer request (the department's CPO made when the
  quotation was submitted). Every product must be of the list's department and asked for by the request.
- `GET /api/v1/production-order/allocate/requests?customerId=&departmentId=` (`CanGeneratePackingList`) gives the dialog
  the customer's open requests for the department, each requested product with packs still requested, packs available
  and its released batches earliest expiry first (the Auto-allocate FEFO proposal is taken in that order).
- **No quantity limit** (21 December 2026). A list can hold more or fewer packs than the order, when it is made, edited or
  topped up: a customer who quoted 2,500 packs can agree to 2,600. Only the stock limits it. The order and quotation keep
  what was ordered; costing, the PFI and the invoice charge the packs on the list. A fully packed request stays in the
  dialog with Requested at zero, after the requests still needing packs, so a further list can be made for extra packs,
  also after the customer's PO is matched and the first list is locked. The quotation can be edited or amended while
  more than was ordered is packed, but its quantity is not lowered below what is packed.
- `POST allocate` and `PUT allocate/{id}` take `departmentId`, `departmentProductionOrderId`, `packingDate`, `notes` and
  `submit`. Save as Draft (`submit: false`) reserves the stock but starts no review; Submit to Costing stamps
  `SubmittedAt` and starts the packing list approval (automatic when no workflow is configured).
- Editing (`PUT allocate/{id}`) needs `CanEditPackingList` (granted by migration to every holder of
  `CanGeneratePackingList`) and is allowed until the list is in a live commercial transaction; editing a submitted list
  sends it for approval again.
- Costing's Pending Packing Lists show only submitted, approved lists. Lists made before drafts existed were marked
  submitted by `AddCustomerPackingListDraftsAndDepartments`, which also gave a list its department when all its
  products share one.
- The list (`GET allocate`) filters by `customerId` and `departmentId` and returns the department, the request code,
  total packs and the commercial transaction code (Costed) for the status column.

## Loading, Batch Substitution, Waybills and Delivery (20 December 2026)

`/api/v1/shipping` serves the finished goods page of that name. Quantities are packs; each loading line keeps the units
per pack it was loaded at, and dispatch issues base units from it.

- **Ready for loading** (`GET ready-for-loading`, `CanViewFinishedGoodsShipping`): commercial transactions
  with packs still to load, line by line (packing list, product, batch, planned packs). Goods can be loaded before or after
  the transaction is approved to customer orders; `orderApproved` says which. Before approval only settled packing lists
  (submitted, approved and not awaiting revision) are offered. A cancelled transaction is never loaded. A transaction with a
  loading record already is Partially Loaded.
- **Create Loading Record** (`POST loading-records`, `CanLoadFinishedGoods`): vehicle or truck, optional container ref,
  loading supervisor (an active user, from `GET loading-supervisors` under the same key), driver name and telephone, and the actual packs loaded per planned line. Loaded packs are
  whole and at most planned; a short line needs its reason; unloaded packs stay ready for another loading. Generates
  `LD-yyMMdd-nnn` and marks the packing lists Loaded. "Container capacity" is the vehicle and container ref only.
  Packs **damaged while loading** are entered on their line. They leave the stock (`FgLoadingDamage` in the ledger) and the
  packing list, and go back to the department as a repackaging record. The customer is still owed them: they can be replaced in
  the same loading or a later one, from the same batch or another released batch of the same product and packing style
  (`replacements`). Until then the transaction stays in Ready for loading and the packing list is not fully dispatched.
- **Unload** (`PUT loading-records/{id}/unload`, `CanUnloadFinishedGoods`, granted by the migration to holders of
  `CanLoadFinishedGoods`): until the vehicle is dispatched, with a reason. The loading record and its waybill are withdrawn
  (kept as deleted records with who, when and why) and the packs can be loaded again. A transaction with goods on a vehicle
  cannot be cancelled until they are unloaded. While damaged packs are owed, the packing list cannot be edited or costed
  again; cancelling the transaction ends what is owed, and a new one prices what each packing list holds.
- The waybill and dispatch wait until the transaction is approved to customer orders (`Shipping.NotApproved`).
- **Generate Waybill** (`POST waybills`, `CanCreateWaybillForFgw`): one per loading record, from the loaded packs, with the
  delivery method (Company Transport, Customer Pickup, Third Party Carrier). Generates `WB-yyMMdd-nnn`; moves no stock.
- **Dispatch** (`PUT waybills/{id}/dispatch`, `CanDispatchFinishedGoods`): issues the loaded packs from each batch once,
  with bin card and ledger entries, and sets the shipment In Transit. A packing list is Dispatched when all its packs
  have left.
- **Record POD** (`PUT waybills/{id}/pod`, `CanDeliverFinishedGoods`): shipment status, POD reference, received by, packs
  received per line and delivery notes. In Transit only updates the status; any other status marks the waybill
  Delivered. Delivered needs every pack received; Partially Delivered and Delivery Exceptions need notes. A packing list
  is Delivered once every waybill carrying it is delivered.
- **Batch substitution** (`POST batch-substitutions`, `CanRequestBatchSubstitution`): packing list, original batch,
  eligible replacement (same product and packing style, released, packs free), packs and reason; `BS-yyMMdd-nnn`.
  Allowed until the packs are dispatched. It changes nothing until approved through its approval document
  (`CanApproveBatchSubstitution` / `CanRejectBatchSubstitution`, granted to nobody); approval moves the list's packs and
  reservation and any loading or waybill line not yet dispatched to the replacement batch. History:
  `GET batch-substitutions` (`CanViewBatchSubstitutions`).
- The migration `AddFinishedGoodsShipping` grants `CanViewFinishedGoodsShipping` and `CanViewBatchSubstitutions` to
  holders of `CanViewWaybillForFgw`, and `CanRequestBatchSubstitution` to holders of `CanLoadFinishedGoods`.

## Benchmark

WHO TRS 1025 Annex 7, especially sections 9, 10, 13, 17 and 18:
https://cdn.who.int/media/docs/default-source/medicines/norms-and-standards/guidelines/distribution/trs1025-annex7-%281%29.pdf

Ghana FDA Product Recall Guideline FDA/OPS/GDL-02/02 (effective 7 August 2023):
https://fdaghana.gov.gh/wp-content/uploads/2024/09/02-GUIDELINES-FOR-PRODUCT-RECALLdocx-1.pdf

These are process/control benchmarks, not a certification of this application.
The customer's commercial sequence is retained; the standards do not prescribe
that exact invoice sequence. QA must validate operating procedures and release
stage configuration before rollout.

## Implementation and validation log

| Workstream | Status | Evidence / checks |
| --- | --- | --- |
| FGTN creation, receipt, discrepancy and immutable sent count | Implemented | Cumulative final-packing capacity, actual counted receipt, zero/short receipt evidence, saved packing conversion |
| Consistent stock balances, adjustments and all-batch summaries | Implemented | Canonical received-stock balances; one adjustment posting; reserved-stock protection; no per-row stock requests |
| Reservation, loading, departure and delivery | Implemented | Serializable writes; loading before paperwork; evidenced departure; exact delivery reconciliation |
| Structured PO, invoice and waybill links | Implemented | Verified saved pack prices/currencies; actual invoices; void/reissue history; issued-invoice reporting and printing |
| Expiry, holds, recall, recovery and disposition | Implemented | Batch-wide hold, trace, authority decision, contacts, quarantine, disposition, close/reopen and print |
| Permissions, schema/data compatibility and generated contracts | Implemented | Specific endpoint policies, fresh write checks, catalog, grant migration, scoped generated contract |
| Automated and PostgreSQL verification; operator documentation | Validation recorded below | Disposable PostgreSQL migrations/concurrency, endpoint policy matrix, UI controls, contract regression, builds and visual checks |

Historical data needs an explicit, auditable reconciliation. Do not infer customer
delivery, QA release or missing PO evidence from legacy status names. Retain
historical document references and surface unresolved records for review.

### Working implementation notes

- Generation no longer posts a movement, distributed-product arrival or receipt bin card.
  Actual acceptance posts the counted receipt, receiver, timestamp and discrepancy reason.
- Quantity sent remains immutable; approved adjustments use a separate received-stock delta.
- Allocation/loading/departure recheck QC release (Approved or Available), holds and expiry.
  FEFO exceptions require a recorded justification. Departure enforces customer authorisation
  evidence, remaining shelf life, commercial clearance and linked invoice/waybill.
- Loading keeps stock on site; dispatch posts an issue once. Delivery reconciles accepted,
  damaged and short quantities with receiver and proof reference. Cancellation releases
  reservations after documented unloading; unpaid undeparted invoices can be explicitly voided.
- Customer PO attachment is evidence only. Verification matches each saved pack price,
  quantity and currency. Issuance produces the actual invoice, not a relabelled upload.
- Recalls place every transfer in the batch on hold, identify consignees/vehicles, capture
  notifications and effectiveness, quarantine returns, and require QA destruction evidence.
  Closure accounts for any unrecoverable quantity explicitly and does not release stock for sale.
- Existing stock must be marked for reconciliation by the schema migration. It is blocked
  from new progression until an authorised operator records actual counts, conversion and
  departure evidence. No old delivery/loaded flag is silently converted into departure proof.
- Migration application belongs to the user's build/deployment pipeline (confirmed in chat).
  Only disposable test databases may be migrated by the agent for validation.


## Operator flow

1. **Production generates the FGTN** against the final packing record. The saved
   product/packing style belongs to the batch's product; cumulative transfers cannot
   exceed the final packed yield. Generation records the intended transfer only.
2. **Confirm Receipt in the FG store.** No approval document is raised for a
   transfer: the receipt is its approval (Final Finished Goods Processes, P4).
   Enter the physical count, then the **damaged** and **no label** shippers. Notes are
   required when the count is short or anything is set aside. The saleable rest becomes
   stock. Damaged and unlabelled packs are not stock: the receipt creates a repackaging
   record (`RPK-yyMMdd-nnn`) for the department that sent them (`CanApproveFgtn`).
   Quarantine and reject are no longer entered at receipt (founder ruling, 21 December
   2026); older receipts keep theirs, and Adjust can only lower them.
   **Adjust** reopens the same dialog on a received transfer (`CanAdjustFgtnReceipt`).
   Its notes give the reason. It keeps the previous figures, posts only the
   difference, changes the repackaging record with it, and cannot leave less stock than
   packing lists hold or fewer packs than the department has already sent again.
   **Return to department** (`PUT finished-goods-transfer-note/{id}/return`, `CanReturnFgtn`)
   sends back a whole transfer made by mistake, with a reason, only before receipt. No stock
   moves, the note cannot be received any more, and the production step opens again.
   **Repackaging** (`GET /api/v1/finished-goods-repackaging`, `CanViewFinishedGoodsRepackaging`):
   a production department sees its own records, everyone else sees all. The department
   requests new material through the existing extra material request, linked by
   `repackagingId`, and sends the packs again as an ordinary transfer carrying
   `repackagingId`: same batch, whole packs, at most what is left on the record. A resend
   does not count as new output of the batch.
   Packs a customer returned are repackaged here too but go straight back to that customer:
   see [returns and customer transfers](returns-and-customer-transfers.md).

3. **QA release and stock eligibility:** stock becomes available only after receipt,
   transfer approval, released BMR status (Approved/Available), a future expiry,
   completed historical reconciliation and no hold. A physical receipt can exist
   while quality progression is blocked. Do not equate store acceptance with QA release.
4. **Generate and approve the packing list.** It reserves exact batches and packing
   styles against the customer's remaining order quantity. FEFO is checked on the
   server; taking later-expiring stock while earlier eligible stock remains needs
   an explicit exception reason. An unapproved packing list can still be corrected
   through the existing review workflow.
5. **Prepare in parallel:** FG can load a suitable truck and record the driver,
   contact and inspection while commercial paperwork continues. All loading happens
   at Entrance, so the loading location is recorded as Entrance without being asked. Finance sends
   the proforma through the customer's existing communication process, attaches the
   customer's PO, verifies every line's quantity, saved pack price and currency,
   then completes the configured proforma approval before issuing the actual invoice.
   The UI's sent action records the event; it does not send an email automatically.
6. **Costing confirms the approved manufacturing cost per complete pack**, its
   currency and approved batch/valuation reference for each product/packing style.
   This is a saved consignment cost basis, not an automatic manufacturing-cost
   calculation and not the selling price. Finance separately records the approved
   payment/credit basis, customer authorisation/licence reference and minimum
   remaining shelf life. These controls can be completed independently of loading.
7. **Create the waybill** against that actual invoice. Record the actual delivery
   address, driver/contact and vehicle. The transporter (when not the company's own
   vehicle), the goods' storage and transport conditions (pre-filled from the products'
   label storage conditions) and the seal number are optional.
   The loaded vehicle and waybill vehicle must match. Print the waybill using the
   existing preview and print flow; a prepared document does not itself prove departure.
8. **Record departure** only when loading, costing, commercial clearance and the
   linked invoice/PO/waybill are complete. Recheck release, hold, expiry, shelf life,
   vehicle suitability and exact reserved/physical stock. Record the gate reference.
   This is the stock-issue event. Repeating it cannot issue the stock twice.
9. **Record delivery:** capture the customer receiver, signed POD reference, product
   and transport condition, and each batch's accepted, damaged and short quantities.
   Their sum must exactly equal the dispatched quantity. Enter fractional pack
   equivalents where a damaged quantity is smaller than a complete pack. Delivery
   never creates warehouse stock for short or damaged goods automatically.

### Counts and document corrections

- All stock arithmetic uses the product's packing **base-unit count**, not its dosage
  volume (a 100 ml bottle is one bottle). Units/pack, packs/shipper and the style name
  are saved when the transfer is created; later master-data edits cannot reinterpret it.
- Stock basis = actual received + approved adjustment + any explicitly released
  returned stock. Physical on-site = stock basis - departed + quarantined returns.
  Reserved = allocated - departed, bounded at zero. Available excludes holds,
  expiry, missing release and reconciliation blocks, and then subtracts allocations.
  Quarantined returns are never saleable stock in this workflow.
- Loading keeps stock physically on site and reserved. It never posts a receipt,
  sale or warehouse issue. Dispatch posts the issue, bin card, ledger and movement
  together. Stock adjustments update the same basis and preserve the sent count.
  A stale count or adjustment consuming a customer reservation is refused.
- Proforma, actual invoice and waybill are separate documents. Uploading a file
  does not create an invoice. Issued invoices use the verified proforma's frozen
  pack amounts and currencies; no later price list or exchange rate changes them.
- Sent/verified proformas and issued invoices cannot be overwritten or deleted.
  Finance may void an unpaid, undeparted invoice with evidence. Its old waybill
  becomes invalid, commercial clearance is reset, and Finance can issue a replacement
  invoice and waybill. Both invoice records remain in history. Voided invoices are
  excluded from payment, credit exposure and invoiced-product report totals.
- Cancel an undeparted packing list only after recording unloading/count-back
  evidence and voiding any live invoice. Cancellation releases its reservations
  and rebuilds the order's packed quantities; it does not issue stock.
- The old quantity-only FGTN creation and status-only loaded/delivered mutations
  refuse progression and direct callers to the evidenced tasks. Deploy the desktop
  and API together so users have the new forms.

## Recall and Finance responsibilities

**QA** initiates the batch recall immediately, even while an authority classification
or notification is pending. Every existing transfer is held and later transfers
inherit the hold. Record the authority's classification/reference using **Record
 authority decision**; prior values and evidence remain in the decision history.
Classification is never assigned automatically by the application.

The recall lists stock on site and all reserved, loaded, in-transit, delivered and
cancelled consignments with batch, packing style, consignee/contact and transport
references. Historical customer records remain traceable. Record recipient
notifications, acknowledgements and documented effectiveness/follow-up outcomes.
Recoveries identify the original consignment and transfer note, cannot exceed its
unrecovered dispatched quantity, and require a unique receipt reference, condition
and quarantine evidence. Recovery increases quarantined on-site stock only.

**QA disposition** destroys quarantined recoveries through their own recorded task.
Disposing original held stock requires cancellation/unloading of its reservations
first. Closure requires received/reconciled transfers, completed consignment
follow-up, disposition of recoveries, no stock left on site, and exact accounting
of dispatched quantities as recovered or explicitly unrecoverable with a justified
final report. Closure never releases recalled stock for resale. Late evidence or
newly found goods require **Reopen recall**, preserving prior closure reports.

**Finance** separately records the approved external credit note, refund or
replacement reference against the affected issued invoice and original currency.
Replacement resolutions link an approved order for the same customer/product.
These records link financial evidence to the recall; they **do not post a second
credit/refund into receivables, create inventory, or ship a replacement**. Complete
those commercial/accounting actions through the organisation's approved Finance
process. An amount is bounded by the original invoiced amount for that resolution
type; currencies are not combined or silently converted. Financial evidence can be
recorded after physical recall closure without changing its stock reconciliation.

## Migrations and rollout

The user/pipeline applies migrations after the build. No application database was
migrated during this work. The new FG migrations, in order, are:

1. `20261121154213_HardenFinishedGoodsWorkflow`: stock/receipt/transport/document/
   recall fields and tables. **Every existing FGTN is marked as requiring stock
   reconciliation.** Original quantities and document evidence are preserved;
   old loaded/delivered status names are not inferred to be departure evidence.
2. `20261121154214_GrantFinishedGoodsWorkflowTasks`: data-only preservation of
   existing task grants, listed below. Down does not erase later administrator grants.
3. `20261121185126_AddFinishedGoodsCostBasisAndRecallSettlements`: saved approved
   manufacturing cost bases and external recall Finance resolutions.

The earlier costing migrations remain predecessors. Back up and use the normal
pipeline migration process. Before operational rollout, configure the existing
transfer/packing-list/proforma approval and review stages, assign the new sensitive
permissions, and have QA/FG/Finance validate their operating procedures.

### Historical reconciliation

An authorised reconciler opens the received transfer note's **Reconcile stock**
form, verifies its physical on-site count, base units per pack, complete packs per
shipper and packing style name, and cites signed count/reconciliation evidence.
The form lists linked allocations. Confirm each actual historical departure with
its real date and evidence; old delivery flags alone are insufficient. Resolve
cancelled lists and count goods back as appropriate before entering available stock.
The server rebuilds allocations/order counters and appends an explicit bin-card
baseline correction. It preserves sent/received evidence and refuses a count that
cannot cover still-reserved goods. Historical stock stays blocked until this is done.
Do not bulk-clear the reconciliation flag or manufacture departure/PO evidence.

## Permission and endpoint map

Each new action has one named backend policy; fresh grants are loaded immediately
before writes inside the stock transaction. UI visibility and FormWizard submission
use the same task keys. Existing permissions continue to gate transfer receipt,
packing-list creation, loading, delivery, proforma generation/sending, actual invoice
creation/viewing and waybill creation.

| Preserved task key | Migration source (same access types) |
| --- | --- |
| `CanVerifyFinishedGoodsCustomerPo` | `CanSendProformaInvoice` |
| `CanDispatchFinishedGoods` | `CanDeliverFinishedGoods` |
| `CanPrintFinishedGoodsWaybill` | `CanViewWaybillForFgw` |
| `CanApplyFinishedGoodsStockAdjustment` | `CanCreateMaterialStockAdjustment`, `CanApprovePendingApproval` |
| `CanViewApprovedProducts` | `CanViewFgtn` |
| `CanViewInvoice` | `CanViewPayments`, `CanViewCashflowReports` (previous issued-invoice list guards) |

New clearance, costing confirmation, hold/release, reconciliation, cancellation,
invoice void, and recall/authority/settlement powers are **granted to nobody** by
these migrations. Administrators assign them explicitly to the correct QA, FG,
Costing or Finance responsibilities. Permission names alone never bypass stock,
record state, approval, customer or source-document checks.

| API task (under `/api/v1`) | Named permission |
| --- | --- |
| `POST /finished-goods/proformas/{id:guid}/verify-po` | `CanVerifyFinishedGoodsCustomerPo` |
| `POST /finished-goods/allocations/{id:guid}/clearance` | `CanClearFinishedGoodsDispatch` |
| `POST /finished-goods/allocations/{id:guid}/dispatch` | `CanDispatchFinishedGoods` |
| `POST /finished-goods/allocations/{id:guid}/delivery` | `CanDeliverFinishedGoods` |
| `POST /finished-goods/transfers/{id:guid}/hold` | `CanHoldFinishedGoods` |
| `POST /finished-goods/transfers/{id:guid}/release-hold` | `CanReleaseFinishedGoodsHold` |
| `GET /finished-goods/recalls` | `CanViewProductRecalls` |
| `GET /finished-goods/recalls/{id:guid}` | `CanViewProductRecalls` |
| `GET /finished-goods/recalls/{id:guid}/print` | `CanPrintProductRecall` |
| `POST /finished-goods/recalls` | `CanCreateProductRecall` |
| `POST /finished-goods/recalls/{id:guid}/contacts` | `CanNotifyProductRecall` |
| `POST /finished-goods/recalls/{id:guid}/recoveries` | `CanRecordProductRecallRecovery` |
| `POST /finished-goods/recalls/{id:guid}/recoveries/{recoveryId:guid}/dispose` | `CanDisposeProductRecallRecovery` |
| `POST /finished-goods/recalls/{id:guid}/close` | `CanCloseProductRecall` |
| `POST /finished-goods/invoices/{id:guid}/void` | `CanVoidFinishedGoodsInvoice` |
| `POST /finished-goods/allocations/{id:guid}/cancel` | `CanCancelFinishedGoodsAllocation` |
| `POST /finished-goods/recalls/{id:guid}/dispose-stock` | `CanDisposeRecalledFinishedGoodsStock` |
| `POST /finished-goods/transfers/{id:guid}/reconcile` | `CanReconcileFinishedGoodsStock` |
| `POST /finished-goods/allocations/{id:guid}/load` | `CanLoadFinishedGoods` |
| `GET /finished-goods/allocations/{id:guid}/documents` | `CanViewInvoice` |
| `GET /finished-goods/recall-batches` | `CanViewProductRecalls` |
| `GET /finished-goods/transfers/{id:guid}/reconciliation` | `CanReconcileFinishedGoodsStock` |
| `POST /finished-goods/allocations/{id:guid}/costing` | `CanConfirmFinishedGoodsCosting` |
| `POST /finished-goods/recalls/{id:guid}/settlements` | `CanRecordProductRecallSettlement` |
| `GET /finished-goods/allocations/{id:guid}/waybill-print` | `CanPrintFinishedGoodsWaybill` |
| `GET /finished-goods/recalls/{id:guid}/settlement-options` | `CanRecordProductRecallSettlement` |
| `GET /finished-goods/recalls/{id:guid}/replacement-orders` | `CanRecordProductRecallSettlement` |
| `POST /finished-goods/recalls/{id:guid}/reopen` | `CanReopenProductRecall` |
| `POST /finished-goods/recalls/{id:guid}/authority-decision` | `CanUpdateProductRecallDecision` |

## Verification record (21 November 2026)

- API/backend compile through `dotnet test tests/APP.Tests` with the finished-goods,
  invoice-pricing, payment/credit, permission-catalog, costing and QA-material filters:
  **122 passed, one PostgreSQL costing test skipped in that combined invocation**.
  That costing test was then run separately with its connection variable: **one passed**.
  The finished-goods PostgreSQL migration/concurrency test ran and passed in the
  combined invocation. Only randomly named disposable databases were migrated.
- PostgreSQL checks execute both new FG schema migrations and the task-grant data
  migration, preserve historical sent quantities, flag legacy stock, verify inherited
  and ungranted sensitive permissions, and race two serializable reservations so
  only one can consume the same stock. Costing separately validates unique/open
  revisions, pack lines, optimistic writes and narrow price queries.
- Endpoint tests check named policy attributes, registration, current-grant allow,
  missing-grant deny and revoked-grant deny. Workflow tests cover actual/zero receipt,
  cumulative final-packed transfer capacity, stock holds/expiry, departure posting
  once, delivery reconciliation, cancellation, historical conversion/count/departure
  reconciliation, adjustment delta/idempotency/reservation protection, recall closure/
  reopening/authority history, invoice void/reissue and live-invoice report semantics.
- `dotnet ef migrations has-pending-model-changes --project INFRASTRUCTURE
  --startup-project API --no-build`: **no pending model changes**.
- Desktop/API generation and route checks passed. Contract regression preserves the
  approved predecessor after removing only the recorded FG contract scope. Repository
  checks: **200 passed, 18 pre-existing platform/optional checks skipped**.
- Focused UI suites covering FG, recalls, transfer notes, approved products, production
  orders, approvals and costing: **82 passed**. The final delivery-evidence/control
  suite was rerun after adding its display assertion: **23 passed**. Forms test precise
  deny/allow controls and loading without a PO/waybill; issued invoices read actual
  invoice endpoints and print frozen values without current-price lookups.
- Desktop production build and TypeScript passed. React Doctor reported **no issues**
  on the changed scope (score 89/100). The existing build still reports large bundle
  chunks and the pre-existing craft-preview static/dynamic import warning. Backend
  restores still report existing AutoMapper package advisories and nullable warnings.
- A temporary headless browser reviewed the real built app with mocked business
  records at 1440px and 390px: packing-list documents/actions, recall details and
  waybill preview. No browser runtime errors were observed. This is interface
  validation; it is not a live customer-data acceptance test or pharma certification.

No application/demo database migrations, deployment, customer messages or regulator
notifications were performed. Migration execution remains with the user's pipeline;
role assignment, historical reconciliation and QA/Finance procedure acceptance are
operational rollout tasks.
