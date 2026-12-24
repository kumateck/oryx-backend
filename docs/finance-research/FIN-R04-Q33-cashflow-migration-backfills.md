# FIN-R04-Q33 — Cashflow migration backfills, approval routing and direct mutation classification

Date: 2026-12-23. Baseline: `cc8c33e6ad05d53293816a5aa2858d67ef7492fd` (Q32 GRN lineage correction merged). Status: bounded source qualification; production migration execution and data reconciliation not performed.

## Scope and method

Q33 qualifies the one-time cashflow migration's legacy data backfills, the production migration runbook, generic payment approval-stage reassignment and remaining set-based/SQL mutation paths that could bypass the Payment register. It distinguishes historical migration updates, approval routing changes and the previously registered legacy item-charge paid flag from actual Payment state or bank settlement. This is a bounded indexed search and source inspection, not an exhaustive audit of every migration, raw SQL script, external integration or deployed database.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `INFRASTRUCTURE/Migrations/20260902065334_AddCashflowPayments.cs` | `346fdceb361bdfcb31c12a290ef4ceb911f75429` | TermsOfPayments.DueDays parser; ShipmentInvoice currency inference; PO/ShipmentInvoice/BillingSheet due-date backfills |
| `docs/cashflow-production-migration.md` | `1bb816e4eeaedbd7bf6745014ad0e63afa42bff4` | Expand-only rollout, clone validation and rollback restrictions |
| `APP/Repository/ApprovalRepository.cs` | `1df9bfbb74811e10839fba482bfd90c6210b629e` | RepeatableRead workflow update and PendingApprovalAssignees call |
| `APP/Services/Approvals/PendingApprovalAssignees.cs` | `0a83c2e31c19d20dfb5470ef55a7fd359d4ab630` | Reassigns only pending approval stages, including PaymentApproval |
| `APP/Repository/ItemRepository.cs` | `cf10bb0af29fb3b9fa211dfdaba70ef5708d4cd2` | Legacy ItemBillingSheetCharge.Paid set-based update; Q14 remains controlling |
| `APP/Repository/PaymentRepository.cs` | `220ea3efa8b63ffae8ab70ed39b916adbc95907e` | Payment record/review state transitions |
| `tests/APP.Tests/Repository/PaymentApprovalTests.cs` | `3fb506b9ba0840f026a73c7b033c2e92c807f8f7` | Payment approval/auto-approval tests; no workflow-reassignment test in inspected file |

## Source-qualified findings

### 1. DueDays backfill is intentionally narrow

The migration populates TermsOfPayments.DueDays only when it is null. It recognizes normalized names 'due on receipt', 'due upon receipt' and 'cash on delivery' as zero days, and a `net N` pattern as N days. Other labels remain null. The source does not establish the correct mapping for every legacy term label; unknowns must remain exceptions rather than be guessed.

### 2. ShipmentInvoice currency backfill only accepts unambiguous line currency

The migration fills ShipmentInvoices.CurrencyId only when every associated ShipmentInvoiceItem has a non-null CurrencyId and exactly one distinct currency exists. It only updates invoices whose CurrencyId is null. Mixed-currency or incomplete item sets remain unresolved; the migration does not guess a currency.

### 3. Due-date backfills use different source dates and all-lines agreement

- PurchaseOrderInvoice.DueDate is filled from PurchaseOrder.CreatedAt plus the linked TermsOfPayment.DueDays, only when the invoice DueDate is null.
- ShipmentInvoice.DueDate is filled from ShipmentInvoice.CreatedAt plus inferred DueDays only when every linked invoice item resolves to a non-null due-days value and all values are identical.
- BillingSheet.DueDate is filled from BillingSheet.ExpectedArrivalDate plus the same all-lines/agreed DueDays inference, only when its DueDate is null.

These are historical data backfills, not live payment events. The BillingSheet base date differs from the ShipmentInvoice and PurchaseOrderInvoice base dates; Finance must confirm that these due-date semantics reproduce the customer's intended AP aging before migration approval.

### 4. Production runbook is expand-only but validation is incomplete for all backfilled payable fields

The runbook requires a restorable backup, production clone, idempotent SQL, before/after entity counts, review of data-quality warnings, one base currency, historical exchange rates and application startup migrations disabled. It explicitly forbids destructive Down after cashflow data exists.

Its read-only validation queries count unknown TermsOfPayments.DueDays and unknown legacy Invoices.DueDate. They do not separately count unresolved PurchaseOrderInvoice, ShipmentInvoice and BillingSheet DueDate, nor ShipmentInvoice.CurrencyId rows left null by the conservative inference. Add those checks before production cutover; the current runbook does not demonstrate that all backfilled AP due-date/currency exceptions are reconciled.

### 5. Approval workflow reassignment is not a payment state or settlement writer

ApprovalRepository updates workflow configuration under a RepeatableRead transaction and calls PendingApprovalAssignees.Update. That helper includes PaymentApproval but selects documents with Pending approval stages and changes only unsigned stage assignees. Its comments and logic preserve signed stages and decided documents; it does not change Payment.Amount, Payment.Status, Payment.Approved or bank settlement. This should not be mistaken for a payment approval/rejection event.

### 6. Remaining direct mutation classification

The bounded ExecuteUpdateAsync/ExecuteDeleteAsync search found no direct set-based update/delete against Payments, ShipmentInvoices, PurchaseOrderInvoices or BillingSheets. The known ItemBillingSheetCharges.Paid set-based writer in ItemRepository remains the previously documented legacy path from Q14; it is not a Payment row and does not prove bank settlement. The bounded raw SQL searches found the one-time migration backfills above, not a runtime raw SQL Payment state writer. This does not prove absence from unindexed files, external jobs, scripts or production SQL.

## Proposed acceptance scenarios — not executed

- **R04-O231 — Unknown payment terms:** only recognized legacy term patterns are mapped; unknown terms remain null and appear in a migration exception report for Finance mapping.
- **R04-O232 — Shipment invoice currency inference:** only a complete single-currency line set fills a null invoice currency; mixed/missing currencies remain unresolved and visible.
- **R04-O233 — Payable due-date backfill:** preserve existing due dates; fill PO, shipment and billing-sheet dates only under their documented source-date/all-lines agreement rules.
- **R04-O234 — Migration exception reconciliation:** read-only pre/post migration reports include unresolved DueDays, PurchaseOrderInvoice.DueDate, ShipmentInvoice.DueDate, BillingSheet.DueDate and ShipmentInvoice.CurrencyId, with zero silent assumptions.
- **R04-O235 — Payment workflow reassignment:** changing workflow approvers changes only pending PaymentApproval assignees; signed stages and Payment.Status/Approved remain unchanged.
- **R04-O236 — Legacy item charge paid flag:** an ItemBillingSheetCharge.Paid update remains a legacy operational flag and cannot be counted as a Payment, supplier settlement or bank-cleared amount.

## Gates

- **Q33-G01:** Finance supplies a complete legacy TermsOfPayment label-to-DueDays mapping and signs unknown labels as unresolved/excluded.
- **Q33-G02:** Verify all ShipmentInvoice line currencies are complete and homogeneous before currency backfill; unresolved rows need explicit migration disposition.
- **Q33-G03:** Finance approves the three due-date source-date rules and their historical AP aging effects.
- **Q33-G04:** Extend the read-only migration validation report to all backfilled payable due-date and currency columns; reconcile exceptions against Tally.
- **Q33-G05:** Verify workflow reassignment preserves signed PaymentApproval stages and never changes Payment.Status/Approved; retain maker-checker separation.
- **Q33-G06:** Reconcile the legacy ItemBillingSheetCharge.Paid path with actual payment/bank evidence; Q14's outstanding gate remains open.

## Disposition

Q33 confirms the conservative null-only migration backfills, identifies missing read-only validation coverage for three payable due-date columns and ShipmentInvoice currency, and distinguishes approval-stage reassignment from payment state. It also confirms the known ItemBillingSheetCharge paid flag remains Q14's previously registered alternate writer. No migration was run, no production data or Tally values were inspected, no tests executed, and no application code/schema/production data/posting changed. FIN-D001, FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04 and FIN-R04 X01–X06 remain open. Tally remains the financial system of record pending signed FIN-R12 cutover.
