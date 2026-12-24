# FIN-R05-Q04 — Sales-return credit-note lifecycle and original-sale lineage

Date: 2026-12-23. Baseline: `desmond-latest` at `d9d877b33579923465a2f7d833127d1e90596a83`. Status: **source-qualified operational behavior; not AR accounting policy, statutory tax treatment or implementation authorization.**

## 1. Questions

1. How does ORYX calculate credit-note quantity and value for current CommercialTransaction sales and older ProformaInvoice/Invoice sales?
2. How do sales returns differ from re-work returns?
3. How do pending, approved, rejected and cancelled credit notes affect further return eligibility?
4. Does the approved credit note create or reduce a customer receivable, customer account credit or cash refund?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `APP/Services/Costing/CreditNoteService.cs` | `08233a7aacb3a176c73dd50c3044f5ff73183688` | Create, approve, reject, number and cancel lifecycle |
| `APP/Services/Costing/CreditNoteService.Queries.cs` | `6e0fb0ca41c85be9ebc5962761b7804f76ad0b10` | Sold quantity, POD/dispatch source and original price lookup |
| `DOMAIN/Entities/Costing/CreditNote.cs` | `f48ba03b7007e2aeee52fffbb181903fd7d5a41d` | Credit-note header and line snapshot schema |
| `API/Controllers/CreditNoteController.cs` | `350285816b894706efaf7588ec00fd4bc101b6a2` | Create, approve, reject, cancel and sold-batch API boundaries |
| `tests/APP.Tests/Costing/CreditNoteTests.cs` | `a4912b5a50b0d2d9ff11b14c70b51213fd01626d` | Both invoice lineages, partial POD, price, quantity, re-work, rejection and cancellation fixtures |
| `docs/credit-notes.md` | `437ab4ba450be990c1afb695f970ff02950d50e0` | Documented operational credit-note behavior |
| `DOMAIN/Entities/Shipping/Shipping.cs` | `d7bba0827a887f221feb5ff199ef82e9322cadae` | Waybill coarse status and per-line delivered quantity |
| `APP/Services/Shipping/ShippingService.Waybills.cs` | `39aa9741d48363c7b9c6ca9877747fb04150bf90` | POD status and delivered quantity semantics |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AR population and approved CustomerInvoice payment subtraction |
| `APP/Repository/CustomerRepository.Credit.cs` | `9ce158dab8961798d947dd6166b819fe59cf5241` | Customer credit calculation |

These are exact retrieved source blob hashes at the stated baseline. The selected source paths do not establish all legal, tax, Tally or deployed customer behavior.

## 3. Observed source behavior

### 3.1 Sold quantity and invoice price

The sold-batch query uses two source paths:
- Current shipment path: waybill lines where the waybill is no longer ReadyForDispatch. When coarse waybill Status is Delivered it uses the per-line DeliveredPacks (falling back to LoadedPacks if null); otherwise it uses LoadedPacks.
- Earlier path: dispatched packing lists with no waybill carrying that list; it uses the fulfilled batch quantity.

It groups by packing list and finished-goods transfer note/batch. The price lookup prefers approved CommercialTransaction lines with InvoiceCode and InvoiceGeneratedAt, using the transaction's UnitPrice after its DiscountPercent. If no current commercial transaction line is found for a packing list, it falls back to the latest non-voided Invoice linked to that list's ProformaInvoice and uses the proforma line's stored unit price/currency.

The source tests demonstrate a partial POD: 30 packs loaded, 28 delivered, and 28 are returned as the sold/creditable quantity when the waybill has the POD-complete coarse status. They also demonstrate the older proforma route and its separate invoice price. A dispatched waybill with no POD counts loaded packs; ReadyForDispatch counts zero. This is an operational return-eligibility basis, not a revenue-recognition rule.

### 3.2 Sales return versus re-work

Credit-note creation requires a customer, return-waybill reference, one or more returned batches, whole positive quantities and a valid return type/unit. The batch must have been sent to that customer. Quantity across notes is bounded by sold packs less packs already counted on AwaitingApproval or Approved sales-return notes.

For SalesReturn, the source requires a recoverable original invoice price and currency, snapshots the original invoice number/date, uses the discount-adjusted unit price, and calculates quantity × price rounded to two decimal places with midpoint away-from-zero. One credit note can carry only one currency. For Rework, the line amount is zero; it represents repair and return to the customer, not a selling-price credit.

The note copies batch, product, packing style, packing-list, invoice number/date, quantity and unit price into its own line snapshots. The inspected model does not have a direct InvoiceId, CommercialTransactionId, AR open-item ID, Payment allocation or refund ID.

### 3.3 Approval, rejection and cancellation

Creation stores the note as AwaitingApproval and announces its direct approval. Only the final approval stage assigns the next annual serial/number and sets ApprovedAt/ApprovedBy. A rejected note requires a reason and receives no number. A note can be cancelled while AwaitingApproval or Approved; cancellation requires a reason and retains any number already assigned.

The sold-batch query counts SalesReturn lines from AwaitingApproval and Approved notes against the sold quantity. Rejected and Cancelled notes are excluded, making those packs eligible for another note. Tests verify that a rejected 50-pack note uses no number and releases the quantity; an approved note receives a number, can later be cancelled while retaining that number, and releases the quantity for another operational credit note.

### 3.4 Financial boundary

The credit-note document and its API are an operational Costing workflow. `docs/credit-notes.md` explicitly states that a credit note changes neither stock nor the customer's outstanding balance. The selected AR aging and customer credit calculations do not query CreditNotes/CreditNoteLines. Approval and numbering therefore do not constitute a proven AR credit allocation, customer-account credit, tax adjustment, bank refund or settlement.

A cancelled approved credit note preserves its original number and history, but the inspected financial queries have no linked receivable adjustment to reverse. This is an integration gap, not permission to treat cancellation as if no historical credit note existed.

## 4. Qualification conclusion

The operational return calculation is source-qualified for both current and legacy invoice pricing. It distinguishes sales returns from zero-value re-work, prevents pending/approved sales returns from exceeding the batch's sold quantity, and restores eligibility after rejection/cancellation. It retains invoice number/date as text snapshots and stable batch/packing-list IDs.

The finance boundary remains incomplete: no direct open-item identity, credit allocation, tax credit, refund or settlement link was found in the inspected model/path. This does not decide the legally required credit-note content, VAT adjustment date, accounting entry, customer statement treatment or whether a cancellation after approval requires a formal accounting reversal.

## 5. Required next research

1. Reconcile approved credit notes to original invoice/open-item IDs and customer statements, not only invoice-number snapshots.
2. Trace credit-note print/rendered output and customer delivery evidence, including waybill return reference and required signatures.
3. Obtain sanitized cases for partial delivery, shortage, damaged return, re-work, mixed currencies, pending approval, rejection, cancellation after approval and refund.
4. Finance/tax owner must approve whether the note reduces AR, becomes unapplied customer credit, is offset against future invoices, or triggers a refund; qualify Ghana tax evidence separately in FIN-R09.
5. Verify that customer statement, AR aging, credit limit, sales report, tax return and Tally all reconcile after approval/cancellation.
6. Keep operational quantity eligibility and statutory accounting recognition as separate contracts.

## 6. Proposed controls (not decisions)

- Use immutable invoice/open-item identity and batch/quantity lineage for each credit-note line; invoice-number text alone is not sufficient.
- Keep operational return eligibility, approved legal credit entitlement, AR allocation, tax adjustment, stock receipt/rework, and cash refund as distinct linked effects.
- Pending notes may reserve return quantity; rejected/cancelled notes release operational eligibility, but any approved financial effect must be reversed by an explicit linked adjustment, never erased.
- Preserve the original number and snapshot on an approved note cancelled later.
- Do not add a stock movement from the credit-note action alone; physical receipt/rework remains its own qualified process.
- No journal or tax treatment is approved by these operational source findings.

## 7. Proposed status

Q04 source qualification: **bounded tranche documented**. Independent review, statutory tax treatment, AR allocation, customer/Tally evidence and implementation authorization: **outstanding**.
