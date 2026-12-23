# FIN-R05 — Order-to-Cash research

Date: 2026-12-23. Status: **workstream opened; Q01 is a bounded source-qualification tranche, not accepted accounting policy or implementation authorization.**

## 1. Baseline and authority

Repository: `kumateck/oryx-backend`; target branch: `desmond-latest`. Q01 research branch was created from verified target commit `b0b0d2d4ea12216a0adca6190d6a60133bb8029b`. At baseline, no open repository PRs were returned. The branch is documentation-only.

Carry forward without waiver:
- FIN-D001 protected finished-goods packing-list, commercial costing, price resolution, PFI/invoice/credit outputs, stock allocation, partial receipts, batch substitutions and dispatch workflow.
- FIN-R02 discovery and all its unresolved X01–X06 closure/acceptance gates.
- FIN-R03 architecture proposals, 119-event routing, posting oracles and all acceptance/release gates.
- FIN-R04 bounded P2P research Q01–Q35 and 248 proposed, unexecuted oracles; no independent acceptance or implementation release.
- Tally remains financial system of record until FIN-R12 evidence, reconciliation and signed cutover.

## 2. Scope

Order-to-Cash covers customer commercial terms and order acceptance; PFI and invoice lifecycle; dispatch, delivery and transfer of control; revenue and receivable recognition; cash receipts and allocation; credit notes, returns, refunds and rework; customer credit limits; AR aging, statements and reconciliation; disputes, write-offs and bad debt; and customer master, terms, tax and currency dependencies.

This workstream must distinguish:
1. customer-facing commercial price and invoice output;
2. operational shipment/dispatch/delivery and batch custody;
3. accounting revenue recognition and contract asset/liability;
4. AR legal open items and due dates;
5. cash receipt, bank settlement and application;
6. return/credit entitlement and actual refund/offset.

No one status or document should silently stand in for another.

## 3. Q01 focus

Q01 qualifies the repository's customer-invoice populations and the credit-note boundary. The central question is whether the current CommercialTransaction invoice pathway and the older Invoice/ProformaInvoice pathway converge into one receivable population or remain separate. The inspection also checks whether customer credit notes reduce the current AR/credit exposure.

See [Q01 source qualification](FIN-R05-Q01-commercial-invoice-receivables.md), [gaps](FIN-R05-gaps-and-decisions.md) and [proposed oracles](FIN-R05-oracles.md).

## 4. Research method and source limits

Each tranche records the target commit, source path, blob SHA, observed behavior, source lineage, limitation and proposed acceptance cases. Reuse FIN-R02–R04 findings rather than repeating completed work. Search all source writers, report queries, entity relationships, migrations, tests and desktop/API callers relevant to the next question.

The current repository inspection is not an exhaustive audit of all invoice generation, dispatch, delivery, tax, payment, return, migration or reporting paths. No production database, tenant configuration, customer contract, bank statement, Tally export, signed accounting policy or deployed runtime was inspected in Q01. Absence from the selected methods is not proof of absence from every alternate writer.

## 5. Non-negotiable controls

- Preserve FIN-D001 outputs and all original customer-facing documents and revision history.
- Do not create a second receivable by shadow-copying a commercial invoice into the legacy Invoice table without a canonical source identity and duplicate prevention.
- Invoice issuance, legal entitlement, transfer of control, revenue recognition, due date, receipt, settlement and allocation remain distinct events.
- A credit note, sales return, rework, customer refund, replacement and stock receipt are not interchangeable.
- Keep commercial selling price separate from manufacturing cost and statutory inventory valuation.
- Proposed accounting treatments remain blocked pending Finance approval, legal/tax evidence and FIN-R03 rule/period/entity gates.
- No application/schema/migration/production data changes in research PRs.

## 6. Workstream exit requirements

FIN-R05 cannot be considered complete until:
1. every invoice and credit-note writer is mapped to a canonical economic open-item identity;
2. invoice/contract/dispatch/delivery evidence and revenue-control recognition policy are approved;
3. payment receipts, allocations, refunds, chargebacks and write-offs reconcile to bank evidence;
4. customer credit limits and AR aging include every eligible open item and credit/settlement state with historical as-of behavior;
5. currencies, due dates, tax and legal entity rules are qualified;
6. protected FG workflows and customer outputs pass regression equivalence;
7. synthetic scenarios and sanitized customer/Tally examples are independently accepted;
8. inherited R02/R03/R04 gates and external Finance/legal evidence are explicitly dispositioned.

No research completion alone authorizes implementation, changes Tally authority, or closes inherited gates.
