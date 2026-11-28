# Finished goods packing styles, ordered quantities and revision history

Status: agreed rule (2026-11-28), not yet implemented. The implementation brief is
`docs/briefs/finished-goods-live-packing-prompt.md`. Read-only checks:
`docs/diagnostics/diagnose_packing_consistency.sql`.

## Why

A Blopen Gel order showed **200 shippers**, but its packing list showed **10 shippers**, both
for "3,600 packs". The workflow currently has several sources for packing quantities:

| Reader | Source today |
| --- | --- |
| Backend `FinishedGoodsUnits.PacksPerShipper` (`APP/Utils/PackConversion.cs`) | The current packing style, then the FGTN copy |
| Desktop packing list (`fg-dispatch/schemas/dispatch-schema.ts`) | The FGTN copy (`PacksPerShipperSnapshot`), then the style |
| Production order line (`ProductionOrderProducts`) | Its own stored `TotalOrderQuantity` (packs), `Shippers` and `Loose` |

The count the customer ordered and the count warehouse stock can supply are separate facts. A
packing style save also overwrites the row in place, so nothing records what the style used to say.

## The rule

1. **Stock is held in base units** such as tubes, bottles and tablets. Stock, reservations,
   allocations and dispatch movements use actual base units.
2. **An order for 200 shippers remains an order for 200 shippers.** Keep the quantities in the units
   the customer ordered, including any separately ordered loose packs. For the undispatched quantity,
   the current packing style determines what those shippers and packs contain. Use it consistently on
   orders, packing lists, proformas, invoices, loading, costing and prints. FGTN, stock and bin card
   views convert physical base-unit balances to packs and shippers using the same current style.
3. **Every packing style change is history.** Each create or update writes an append-only revision
   with who, when, the reason, and the full style before and after. Revisions are never edited or
   deleted.
4. **Dispatch pins the quantities and layout.** Each dispatched line records the style revision,
   units per pack, packs per shipper, actual shipper and loose counts, and base units shipped.
   Dispatched and delivered records read those pinned values.
5. **A change to ordered contents triggers re-pricing.** A change to units per pack triggers
   re-pricing for affected undispatched lines. A change to packs per shipper also triggers re-pricing
   for undispatched quantities ordered in shippers, even if units per pack stays the same. Mark the
   affected order lines, packing lists, proformas and invoices *re-pricing required*. Invoice issue,
   commercial clearance and dispatch are blocked until Finance confirms pricing against the current
   revision and follows the existing document correction and reissue workflow where applicable.
   Keep the original agreed quantities and issued document versions for audit.

The existing operating rule "Preserve the original conversion" in `finished-goods-workflow.md` is
replaced by this document.

## Worked example

Style "18x20x30g": Shipper = 18 outer cartons, outer carton = 20 tubes, PackPerShipper = 360.
`PackConversion.UnitsPerPack` finds 18 × 20 = 360 at the tube level, so **the pack is the tube**,
with 1 tube per pack and 360 tubes per shipper.

- The customer orders 200 shippers. The order line records 200 shippers and 0 loose packs.
  The current style gives a requirement of 72,000 packs and 72,000 tubes.
- The FGTN for a batch of 75,000 tubes shows 208 shippers + 120 packs from the same style.
- The packing list for the full order reserves 72,000 tubes and shows 200 shippers of 360 tubes.

The style is then edited to PackPerShipper = 18, which makes the outer carton the pack (20 tubes per
pack). Units per pack changed from 1 to 20, so:

- the order and packing list now show 3,600 packs = 200 shippers, still 72,000 tubes;
- the open order line, packing list and any issued proforma or invoice are marked *re-pricing required*,
  because $2.00 per tube is not $2.00 per carton;
- the revision history shows the change, who made it and why;
- a consignment dispatched before the edit still shows 200 shippers × 360 tubes.

If a later revision changes the physical contents to 400 tubes per shipper (20 packs of 20), the
200 shippers require 4,000 packs and 80,000 tubes. A reservation for 72,000 tubes still holds those
72,000 tubes. It now covers 180 shippers, leaving 20 shippers and 8,000 tubes to reconcile before
dispatch. This change also requires re-pricing. A 75,000-tube FGTN now shows 187 shippers and
10 loose packs, reflecting how much stock it can supply.

## Data model (target)

| Entity | Change |
| --- | --- |
| `ProductPackingRevision` (new, append-only) | `ProductPackingId`, `RevisionNumber`, `Name`, `Description`, `PackPerShipper`, `BasePackingUomId`, `BasePackingQuantity`, unit rows (JSON: UoM id, name, symbol, quantity, order), computed `UnitsPerPack` (null when it cannot convert), `ChangedById`, `ChangedAt`, `Reason`. Unique (`ProductPackingId`, `RevisionNumber`). |
| `ProductPacking` | Gains `CurrentRevisionNumber`. Edits require a reason. |
| Customer quotation and `ProductionOrderProducts` | Preserve the original quantity and unit of entry through quotation acceptance and order conversion. Store explicitly ordered shippers and loose packs, or an explicitly ordered pack quantity. Derive the open pack and base-unit requirements from these quantities and the current revision. Retain legacy fields during migration. |
| `ProductionOrderProductQuantity`, `AllocateProductQuantity` | `YieldQuantity` records the actual base units reserved from each batch. Derive the open allocation's pack and shipper equivalents with the current style. Retain the recorded conversion for audit. |
| Dispatched line pin (on `AllocateProductQuantity`) | Store the packing revision, units per pack, packs per shipper, actual shipper and loose counts, and base units shipped in the dispatch transaction. Record fulfilment in the order's entered units so remaining demand accounts for earlier dispatches. |
| `FinishedGoodsTransferNote` | `PackingStyleSnapshot`, `PacksPerShipperSnapshot` and `QuantityPerPack` become "as transferred" history only. They are never a display or calculation source while the note has a linked style. They remain the fallback only for legacy notes with no `ProductPackingId`. |
| Re-pricing flag | `RepricingRequiredAt` and `RepricingRevisionId` on affected undispatched order lines, packing list lines and proforma lines. Surface the state on associated invoices. A finance action confirms pricing for the flagged revision. |

## Single resolver

Backend: one function, `FinishedGoodsUnits.Layout(record)`, returns `{ revision, unitsPerPack,
packsPerShipper, styleName }`:

- **dispatched line:** its pin;
- **otherwise:** the linked style's current values through `PackConversion.UnitsPerPack`;
- **legacy record with no linked style:** the FGTN copy, labelled as such.

Every query, DTO, print and report uses the same layout. Convert stock from actual base units.
Convert open order demand from the entered quantities. Packing lists show the ordered, allocated
and outstanding quantities so a partial allocation never overwrites the order count.

Desktop: one shared resolver with the same rule (`shared/packing`). The `?? snapshot` chains in
`fg-dispatch` and `production-orders` are removed.

## Invariants

- Each on-hand balance, existing reservation and posted dispatch keeps its physical base units
  through a style edit. Recompute open demand and show any shortage or excess. Changes to a
  reservation go through the existing allocation workflow, with stock and approval checks.
- Remaining shippers and loose packs come from the order's entered counts less fulfilment in the
  corresponding units. For a partial dispatch, use the pinned counts already shipped and apply the
  current layout only to the open quantity. For a pack-only order, apply the same rule in packs.
- A style edit never changes a dispatched or delivered line.
- A style that cannot convert (its rows never reach PackPerShipper) cannot be saved while any undispatched
  stock or order uses it.
- Every style save writes exactly one revision in the same transaction, including a save that only
  changes the name.
- A change to units per pack, or to packs per shipper for open shipper demand, flags affected lines in
  the style-save transaction. Confirming an older revision cannot clear a newer flag. Dispatch,
  invoice issue and commercial clearance check the flag server-side.
- Invoice issue, commercial clearance and dispatch require the quantities on the consignment to
  reconcile with its intended fulfilment. An open order can be fulfilled across multiple consignments.
  Keep entered loose packs as entered and display any physical base-unit remainder exactly.

## Permissions

Follow `docs/agent-guide.md`. Expected keys (confirm none exists first):

- **Editing a packing style:** keeps its existing keys, `CanEditProductionProductPackingStyles`,
  `CanEditQaProductPackingStyles` and `CanEditApprovedProductPackingStyle`, chosen as today. The reason
  becomes mandatory.
- **Style history:** one view key per product-page variant, following the existing Production/QA split
  (proposed `CanViewProductionProductPackingStyleHistory` and `CanViewQaProductPackingStyleHistory`).
  Granted to roles that hold the matching packing-style edit key today.
- **`CanConfirmFinishedGoodsRepricing`** (proposed): clear the re-pricing flag. Granted to roles holding
  `CanConfirmFinishedGoodsCosting`.

## Migration

1. Create revision 1 for every existing style from its current values, marked "baseline".
2. Recover entered quantities from existing orders, accepted quotations or other recorded order
   evidence. Some stored `Shippers` and `Loose` values are calculated from pack totals during quotation
   conversion. A calculated split alone cannot establish what the customer entered. Report ambiguous
   lines and styles that cannot convert by order code for authorised review before progression.
3. Pin already-dispatched lines from their recorded quantities and packing evidence and mark the
   pin `legacy`. Report missing or conflicting dispatch evidence for review.
4. Run `docs/diagnostics/diagnose_packing_consistency.sql` before and after, and attach the output to
   the PR. The query reports differences in legacy data, including expected differences in historical
   copies. Verify live behavior and progression gates with the tests below.

## Tests

- A change from 18 to 20 packs per shipper at 20 tubes per pack keeps a 200-shipper order at 200 and
  changes the open requirement from 72,000 to 80,000 tubes across screens and prints. A pack-only
  order keeps its pack quantity and its pricing approval on that same change.
- Changing units per pack flags affected open lines even when tubes per shipper stays the same.
  Changing packs per shipper flags open shipper quantities. Invoice issue, clearance and dispatch
  remain blocked until Finance confirms the latest revision and the consignment quantities reconcile.
- Dispatch 50 of 200 shippers, then change the style. The 50 shipped keep their pinned counts and
  contents. The remaining 150 use the new contents. Repeat with an order that includes loose packs.
- Existing batch reservations keep their base units during a style edit. A smaller shipment can
  progress against the reconciled stock once Finance confirms pricing, leaving the rest outstanding.
- Quotation conversion carries entered shippers and loose packs across to the order. Migration
  sends ambiguous legacy quantities for review.
- Every save writes one revision, with the reason, the actor and before/after values. A revision cannot be edited or deleted.
- The Blopen example runs end to end. The full order and full packing list show 200 shippers and
  72,000 tubes when each shipper contains 360 tubes. At 18 packs per shipper they show 3,600 packs.
- Permission deny and allow tests for each new key.
