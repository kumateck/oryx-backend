# FIN-R03 — Architecture decisions and research exit gates
Status: bounded design research prepared for review, not accepted or released. No code or deployment changes. R02 residuals carried rather than waived. 
## Decision register
| ID | Proposed decision / alternatives rejected or deferred | Why / dependencies |
|---|---|---|
| F03-D01 | Native financial module within ORYX, not permanent Tally gateway or external ERP dependency | B01–B03, existing stack; finance-specific boundary and versioned rules; external procurement/licensing not assessed. |
| F03-D02 | Explicit committed writer adapters + transactional intent, not controller-only listener or blanket SaveChanges hook | R02 alternate writers, split saves, aliases and repair; exact source adapter proof X01/X02. |
| F03-D03 | Atomic ledger/subledger posting with asynchronous delivery of durable intents, not speculative posting or distributed dual writes | B06/B07; crash, retry, lease, ordering and reconciliation oracles O21–O24; benchmark not proof of runtime. |
| F03-D04 | Immutable journal and signed reversal, no destructive corrections | B04; legal document corrections separate; R11 period policy. |
| F03-D05 | Separate functional and document currencies, frozen rate snapshot; no global base flag rewrite | B10/R08; functional currency, rate, precision and materiality finance owner. |
| F03-D06 | Explicit entity/book scope, multidimensional chart | B01/B03; establish legal entities, fiscal years, chart and account rules; no assumption of tenancy based on existing filter. |
| F03-D07 | Canonical economic recognition slots separate from event identity | R02 overlapping sources; R04–R07 exact identity and partial slices, migration mapping; no dedupe by amount or document code alone. |
| F03-D08 | Separate statutory valuation from protected FG management output | Binding FIN-D001, B05/B08; R06/R07 accounting cost formula and bridge; no change to protected reports. |
| F03-D09 | Source status/custody distinct from recognition/payment/settlement | B02/B09; contracts, legal ownership, bank evidence and approved treatment. |
| F03-D10 | Controlled close and reporting with explicit unresolved exceptions | B03; no closed-period mutation; reconciliations, close signoff and audit replay proof. |
| F03-D11 | Shadow mode and signed migration before authoritative finance switch | R12; retain Tally as financial authority until required gates pass. |
| F03-D12 | Finance-specific maker/checker, privilege scope and evidence | Existing operational approval is not financial authority; RBAC/delegation, audit and separation require qualification. |

Do not treat the prior 33 FIN-R02 accounting decision subjects as closed by these 12 proposals. Mapping: R04 purchase/ownership/liability/advances/charges/claims; R05 contracts/revenue/returns/credit/settlement; R06–R07 cost formulas, landed cost, impairment and conversion; R08 bank, FX and functional currency; R09 tax and statutory reporting; R10 payroll/assets/expense; R11 reporting/close/budgets/authorization; R12 opening balances and authority switch. Use exact FIN-R02 gap/decision IDs and evidence in each future workstream; these are research groupings only.

## Close and operational control requirements
Draft close plan per entity/book/period: (1) cutoff and source-capture completeness (including direct writer anti-joins, late arrivals and exceptions); (2) reconcile AP and AR, alias duplicates, advances, credits and GRNI; (3) inventory quantity and statutory value, WIP/FG/COGS, top-ups and protected management bridge; (4) bank statements, cash in transit, settlements/FX, unapplied balances; (5) payroll, fixed assets, tax, accruals, depreciation, impairment and budgets as applicable; (6) trial balance, major account and financial statement reconciliations; (7) independent reviewer and authorized period transition. Each task has owner, dependency, scope/cutoff, expected total, actual total, difference, supporting source/ledger references and resolution. Hard blockers: unexplained material or unknown differences, unbalanced journals, missing economic events, unresolved policy exceptions affecting signoff, duplicate effects and unauthorized changes. No unrestricted force-close; a specifically approved documented materiality policy may govern exceptions, not bypass integrity. Reopening requires separate approval, reason, period locks and versioned restatement/reissued report.

## Research and release gates
| Gate | Required evidence and responsible role (proposed, not assigned person) | State |
|---|---|---|
| X01 | Complete all committed writer variants and raw SQL/import/repair paths with source-to-intent atomicity and exact identity; engineering/domain owner | Open, not solved by generic adapter recommendation |
| X02 | DTO/desktop/generated contracts and permission/role/revision behavior incl. all alternatives; engineering/domain owner | Open |
| X03 | Signed applicable accounting framework, chart, legal entity, functional currency, fiscal policy and all R02 recognition/valuation/tax subjects; accountant/controller and applicable specialist | Open; not a standards compliance claim |
| X04 | Independent signed real-world anonymized or synthetic source-to-journal golden oracles, historical as-of, FIN-D001 comparisons and exception tests; QA + finance | Open; illustrative O01–O30 not executed |
| X05 | Complete authorized Tally export, reconciliation and signed opening balance/cutover strategy; client finance and migration owner | Open; no access/cutover authorized |
| X06 | Independent review and owner acceptance of evidence coverage, policies and implementation scope; project and finance owners | Open |
| A01 | Architecture acceptance of F03-D01–D12, transaction/capture design and sensitivity review | Open; draft proposal |
| A02 | DB/runtime qualification: actual PostgreSQL version, constraints/migrations, security, performance/load, recovery/restore, close concurrency, outbox leakage/retry | Open; design only |
| A03 | All event branches have explicitly signed mapping or non-post policy, event identity, date/rate/dimension, approval, reversal, balance/quantity test, exception route and operations regression | Open; 119-ID routing is not semantic proof |
| A04 | Backward-compatible rollout and protected FIN-D001 approval, independent reconciliation/signed Tally authority switch | Open, no implementation or migration release |

### Downstream implementation navigation (research only)
- FIN-R04–R05: legal document and recognition identities, control accounts and open items, three-way matching (including partial deliveries, direct receipts and supplier charges), credit/return and settlement oracles; require real client contracts and accounting policies.
- FIN-R06–R07: value-layer and production traceability from receipt to consumption, WIP, saleable/held FG and COGS; quantity and value differences, conversion cost eligibility, period top-up policy, protected fixture comparison.
- FIN-R08: bank integration evidence, allocation/reconciliation, FX rate policy, maker/checker, bank account security; no payment initiation unless separately scoped.
- FIN-R09–R10: current Ghana tax/reporting authorities, payroll, fixed assets, services, accruals and commitments; no rates hardcoded from illustrative examples.
- FIN-R11: accounting role matrix, close workbench, manual journals, financial statements, audit and replay, reconciliations and independent acceptance.
- FIN-R12: approved Tally export, opening balances by control account and open item, inventory valuation layers, trial balance and evidence lineage; shadow comparison, cutover decision and rollback; retain Tally until signed.

## Exit assessment
Delivered: primary-source benchmark and options, native boundary with ledger contracts, individual 119-ID proposed routing, 30 illustrative conditional oracles, decision/gate register. Verified: benchmark pages and selected source paths at named application pins; exact merged R02 documents retrieved; structural mapping count; not runtime behavior or approved accounts. Retain source evidence trace and distinction between observation, inference and accounting policy. 
Research can continue to FIN-R04 purchase-to-pay under these constraints as research only following owner direction. Formal architecture acceptance, exhaustive discovery closure and implementation release are separate; none is claimed. No implementation task dispatched, no financial system authority changed.
