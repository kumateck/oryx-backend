# Agent prompt for live packing styles, ordered quantities and style history

Copy everything below the line into a new agent session started in the ERP folder that holds
`oryx-backend` and `oryx-live-desktop`.

---

You are implementing the finished goods packing rule agreed on 2026-11-28. Read these before
writing anything:

1. `oryx-backend/docs/finished-goods-live-packing.md`: the rule, target data model, invariants,
   permissions, migration and tests. It is the specification; follow it exactly.
2. `oryx-backend/docs/agent-guide.md` and `oryx-live-desktop/AGENTS.md`: branch, permission,
   migration and test rules. Every new key needs its constant, a single registration, `[Authorize]`,
   a grant migration, catalogue regeneration and deny/allow tests.
3. `oryx-backend/docs/finished-goods-workflow.md`: the workflow this change sits in.

## The problem you are fixing

A Blopen Gel order showed 200 shippers, but its packing list showed 10 shippers for the same 3,600 packs.
The entered count of 200 shippers is the commitment. The workflow reads packing quantities from
three places:
- the current style (`FinishedGoodsUnits` in `APP/Utils/PackConversion.cs`);
- the FGTN copy (`PacksPerShipperSnapshot`, preferred by the desktop's
  `apps/web/src/modules/fg-dispatch/schemas/dispatch-schema.ts`);
- the order line's stored `Shippers`/`Loose`.

Packing style saves (`ProductRepository.CreateProductPacking`) overwrite in place with no history.

## The rule, short form

- Preserve shippers, loose packs or packs in the units the customer entered. Convert only the open
  demand to stock requirements using the current style. An order for 200 shippers stays at 200.
- Track actual stock, reservations, allocations and movements in base units (tube, bottle, tablet).
  Use the current style to display their pack and shipper equivalents until dispatch. Keep ordered,
  allocated and outstanding quantities visible on orders and packing lists.
- Every style save writes an append-only revision: who, when, reason, and the full style.
- Dispatch pins the revision, units per pack, packs per shipper, actual shipper and loose counts,
  and base units on each line. Apply later style changes only to the remaining ordered quantities.
- Flag affected undispatched lines and documents as *re-pricing required* when units per pack change,
  or when packs per shipper change for quantities ordered in shippers. Invoice issue, commercial
  clearance and dispatch require Finance to confirm pricing for the current revision and the
  consignment quantities to reconcile.

## Work order

Work in stages. Each stage is one backend PR (branch from `demo`, PR into `desmond-latest`), plus its
desktop PR if it has UI (branch from `development`, PR into `development`). Do not stack PRs.

**Stage A: style history**
- `ProductPackingRevision` entity, configuration and migration, with baseline revision 1 for every
  existing style.
- `CreateProductPacking` writes a revision in the same transaction for every created or changed style,
  and requires a reason on edits.
- A history endpoint with the view keys described in the spec.
- Desktop: a reason field in the packing style editor, and a history panel on the product page.

**Stage B: one resolver**
- `FinishedGoodsUnits.Layout(...)`: the dispatched pin, else the current style, else the legacy FGTN copy.
- Route every DTO, query, print (`FinishedGoodsWorkflow.Print.cs`), recall and correction path
  through it for layout. Keep existing dispatch evidence readable until Stage D backfills the pins.
  Use the current style for open physical stock. Preserve the order's recorded counts while Stage C
  adds explicit quantity-of-entry data.
- Desktop: one resolver in `apps/web/src/shared/packing`. Remove the snapshot-first chains in
  `fg-dispatch/schemas/dispatch-schema.ts`, `fg-dispatch/components/use-priced-lines.ts`,
  `production-orders/schemas/order-schema.ts` and `shared/packing/fg-quantity.ts`.
- Packing list batch matching (`production-orders/components/packing-list-dialog.tsx`) compares by
  packing style id, never by a per-shipper number.

**Stage C: preserve ordered quantities**
- Persist the entered quantities and units on quotations and orders. Carry them through conversion
  from an accepted quotation. Recover legacy quantities from recorded evidence and send ambiguous
  lines for review. Some existing shipper counts were calculated from pack totals.
- Use `PackConversion` to turn the outstanding ordered quantities into pack and base-unit requirements.
  Keep actual reservations in base units. Surface shortages or excess and reconcile through the
  existing allocation workflow before the consignment progresses.
- Read remaining demand from the entered counts and recorded fulfilment in the same units, including
  partial dispatches across different revisions. Stage D adds the dispatch pins for new writes.

**Stage D: dispatch pin and re-pricing**
- Write the dispatch pin in the dispatch transaction. Backfill from recorded dispatch and packing
  evidence, marked `legacy`, and report ambiguous lines.
- Set `RepricingRequiredAt` and `RepricingRevisionId` on affected undispatched order lines, packing list
  lines and proforma lines when the style change meets the criteria above. Surface the flag on invoices.
- Gates: invoice issue, commercial clearance and dispatch check the flag.
- A Finance action, under its own key, confirms pricing for the flagged revision. Use the existing
  document correction and reissue workflow for previously issued documents.
- Desktop: a "Re-pricing required" badge, the blocked actions with an explanation, and a warning in the
  style editor listing the open orders an edit will affect.

## Rules you must keep

- Preserve stock balances, existing reservations and entered order quantities during a style edit.
- Never edit an applied migration. Keep `dotnet ef migrations has-pending-model-changes` clean.
- Never `git add -A` in the backend main checkout; work in a worktree.
- Re-check permissions immediately before every write (`CurrentPermissionSet.Load` and
  `usePermissionAction(...).check()`).
- Desktop: strict TypeScript, no `any`/`unknown`, quantities through `shared/units/quantity.ts`, page
  files at most 200 lines.

## Done means

- The tests in the spec pass. In the Blopen example, the full order and full packing list show
  200 shippers. The requirement changes from 72,000 to 80,000 tubes when a shipper changes from
  360 to 400 tubes. FGTN counts reflect actual stock throughout.
- Run `docs/diagnostics/diagnose_packing_consistency.sql` on the testing database before and after
  migration and attach the output to the PR. Explain unresolved legacy differences. Historical
  snapshot differences can remain after live calculations are corrected.
- Each PR lists its keys, the endpoints that use them, the roles granted by migration, and the matching
  desktop PR.
- `docs/finished-goods-live-packing.md` has its status changed to implemented, with the PR links.
