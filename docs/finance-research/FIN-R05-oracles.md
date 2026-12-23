# FIN-R05 — Proposed Order-to-Cash acceptance and reconciliation oracles

Date: 2026-12-23. Status: proposed specifications only. **No tests executed; no accounting policy approved.** All test data must be synthetic or sanitized.

## Oracle rules
- Every case records customer/legal entity, source type and ID, legal invoice identity, source revision, currency, original amount, due-date basis, effective/recorded dates, event identity, evidence and correlation.
- Test source completeness, identity, lifecycle and reconciliation before asserting journals. Journal expectations are conditional on approved Finance policy.
- Keep invoice issue, commercial approval, customer PO, dispatch, delivery/control transfer, revenue, AR recognition, receipt, bank settlement and allocation as distinct events.
- Preserve FIN-D001 customer-facing outputs and compare before/after with identical fixtures.
- No binary floating-point arithmetic; allocation must reconcile exactly under an approved currency precision and deterministic remainder policy.

## Initial proposed scenarios

| ID | Scenario | Required result |
|---|---|---|
| R05-O01 | CommercialTransaction invoice generated after PFI | Invoice code/date/actor and approval are retained; determine legal invoice identity; no silent duplicate legacy Invoice row |
| R05-O02 | CommercialTransaction invoice approved but customer PO not yet reconciled | Approval state does not imply order fulfillment, delivery, settlement or revenue recognition |
| R05-O03 | Customer PO reconciled and transaction approved, but no dispatch | Order approval alone does not imply delivery/control transfer or cash |
| R05-O04 | Legacy ProformaInvoice → Invoice route | Legacy invoice, frozen amount rows, terms/due date and CustomerInvoice payment lineage reconcile once |
| R05-O05 | Both invoice pathways refer to the same sale/packing list | Canonical identity detects alias/duplicate; one legal receivable only |
| R05-O06 | Commercial invoice exists but legacy AR aging and credit-limit query omit it | Completeness exception raised; no false zero exposure or silent acceptance |
| R05-O07 | Partial payment against either invoice population | Correct original currency open balance; payment approval distinct from bank settlement and allocation |
| R05-O08 | One customer has invoices in multiple currencies | Open items remain in document currency; preferred/reporting currency conversion uses approved dated rates and exact reconciliation |
| R05-O09 | Approved sales-return credit note for partially paid batch | Credit quantity/value is bounded by sold less previously credited quantity; link to original invoice/open item and do not exceed eligible remaining exposure |
| R05-O10 | Re-work return of dispatched batch | Re-work credit value remains zero under existing operational rule; physical return/rework trace remains separate from AR credit |
| R05-O11 | Credit note approved, cancelled or rejected | Only eligible approved and non-cancelled credit entitlement affects proposed open-item allocation; preserve original numbered evidence and reversal history |
| R05-O12 | Customer cash refund after an approved credit note | Credit entitlement and actual bank refund are separate; refund requires bank evidence and reconciles once |
| R05-O13 | Commercial transaction recost/revision after PFI/invoice generated | Preserve superseded invoice snapshot; require approved correction/reissue policy; no mutation of posted/open original identity |
| R05-O14 | Dispatch partial across multiple batches and dates | Reconcile delivered quantities to packing list, transfer notes, waybill/POD and remaining order; no duplicate revenue slice |
| R05-O15 | Invoice issued before/after delivery under differing customer terms | Apply contract-specific recognition policy; do not infer transfer of control from invoice timestamp alone |
| R05-O16 | Customer statement versus AR aging versus Tally control total | Reconcile by customer, legal invoice/open-item ID, currency, due date, payment and credit allocations; unexplained difference blocks acceptance |

## Acceptance boundary

Passing these scenarios would establish only the tested source identity and reconciliation behavior. It would not approve IFRS framework, Ghana tax, revenue recognition, credit-note legal treatment, FX policy, chart accounts, period rules, production deployment or Tally cutover. Independent Finance/legal review and inherited FIN-R02/R03 gates remain mandatory.
