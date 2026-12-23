# ORYX financial management research programme
Date: 2026-12-23. Owner: ORYX finance research. Scope: Entrance Pharmaceuticals first, adaptable to other manufacturers.

## Standing instructions
- All finance research PRs target backend `desmond-latest` (founder directive 2026-12-23, supersedes demo). Originate new research branches from the verified target head for clean documentation-only diffs. No application, database, deployment or production data changes in research PRs.
- The existing operational applications remain authoritative for operational facts. Tally remains the financial system of record until signed reconciliation and cutover.
- Native double-entry finance is the proposed direction, not approved implementation. Separate source evidence, design proposals, accountant-approved policies and executed acceptance.
- Preserve legacy documents, permissions, revision history, batch traceability, UOMs, and workflow behavior. Research must not silently redefine a business transition.
- The coding agent must read the applicable findings, event catalogue, gaps and decisions before implementation. Never implement an illustrative posting as an approved accounting rule.

- **FIN-D001 is binding:** preserve the existing FG packing-list, commercial costing and customer-confirmed management cost outputs. Separate statutory accounting valuation; no silent workflow or calculation replacement. Read [protected FG and costing requirements](FIN-D001-protected-fg-costing.md) before all workstream designs.

- **Build plan for the first part:** [FIN-PLAN-03](FIN-PLAN-03-foundation-build-plan.md) (plan only; no code released).

## Programme register
| ID | Scope | Disposition |
|---|---|---|
| FIN-R01 | Global benchmarking and target architecture | [Benchmark](FIN-R01-benchmark.md) and annexes A–E prepared for review: best approach, documented flaw, ORYX response and proof test per area; vendor demonstrations, tax and accounting decisions remain open |
| FIN-R02 | Repository financial discovery | Consolidated discovery delivered for review; 119-ID disposition; formal closure and implementation held on X01–X06 |
| FIN-R03 | Ledger and accounting architecture | Bounded design research prepared for review; 119-ID crosswalk, conditional oracles; acceptance and implementation held |
| FIN-R04 | Purchase-to-pay | Bounded source and statutory research with Q01–Q35 qualification documents; independent acceptance and release gates remain open |
| FIN-R05 | Order-to-cash | **Research in progress:** Q01–Q12 qualify invoice/receivables, dispatch/POD, receipts, credit notes, credit terms, invoice correction/void, account reconciliation, CRM quotation/order lineage, pricing governance, discount/order-edit controls, customer advances/refunds and Tally/ledger handoff; independent acceptance and implementation remain held |
| FIN-R06 | Inventory and landed cost | Product comparison and tests in Annex A. Late rebates: [FIN-R16](FIN-R16-payroll-import-rebates.md). Working defaults and existing-source map in [FIN-PLAN-01](FIN-PLAN-01-first-release.md) |
| FIN-R07 | Manufacturing and batch costing | Open costing points researched: [FIN-R07](FIN-R07-batch-costing.md). Product comparison in Annex A. Defaults in [FIN-PLAN-01](FIN-PLAN-01-first-release.md) |
| FIN-R08 | Treasury, bank, FX | Trade finance, loans and leases researched: [FIN-R08](FIN-R08-trade-finance-loans-leases.md). Bank and currency in Annex B. Group and related companies: [FIN-R14](FIN-R14-group-companies.md). Defaults in [FIN-PLAN-01](FIN-PLAN-01-first-release.md) |
| FIN-R09 | Ghana tax/statutory localization | Income tax and deferred tax: [FIN-R15](FIN-R15-income-tax.md). VAT and withholding in Annex E. Working defaults and existing-source map in [FIN-PLAN-01](FIN-PLAN-01-first-release.md) |
| FIN-R10 | Payroll, assets, expenses, budgets | Expenses, assets and projects researched: [FIN-R10](FIN-R10-expenses-assets-projects.md). Budgets researched: [FIN-R13](FIN-R13-budgets.md). Payroll entries: [FIN-R16](FIN-R16-payroll-import-rebates.md). Defaults in [FIN-PLAN-01](FIN-PLAN-01-first-release.md) |
| FIN-R11 | Close, reporting, audit and controls | Product comparison and tests in Annex D. Working defaults and existing-source map in [FIN-PLAN-01](FIN-PLAN-01-first-release.md) |
| FIN-R12 | Tally migration and retirement | Import standard: [FIN-R16](FIN-R16-payroll-import-rebates.md). Tally move in Annex E. Working defaults and existing-source map in [FIN-PLAN-01](FIN-PLAN-01-first-release.md) |

## FIN-R05 bounded research exit assessment
- [Bounded source-research exit assessment and independent acceptance handoff](FIN-R05-exit-assessment.md)
- Twelve source-qualified tranches Q01–Q12 are documented; 72 gaps and 148 proposed scenarios are registered. Independent Finance/QA acceptance remains open; no implementation or Tally cutover is authorized.

## FIN-PLAN-02 — Complete finance module
- [Twenty areas checked against published process lists, new-company setup, currency rules, milestones and remaining research](FIN-PLAN-02-complete-module.md). Research design only.

## FIN-PLAN-01 — Working defaults and first demonstration release
- [Working defaults, existing-source map, worked USD example, build order and customer questions](FIN-PLAN-01-first-release.md). Proposal only: usable for design and synthetic demonstrations, not for official books.

## FIN-R01 deliverables — Benchmark
- [Benchmark: best of each product, flaws, ORYX response and order of work](FIN-R01-benchmark.md) — start here.
- [Annex A — inventory value, landed cost and batch cost](FIN-R01-A-inventory-costing.md)
- [Annex B — purchase-to-pay, bank and foreign currency](FIN-R01-B-payables-treasury.md)
- [Annex C — receivables, revenue, returns and rebates](FIN-R01-C-receivables-revenue.md)
- [Annex D — ledger, close, controls and reporting](FIN-R01-D-ledger-close-controls.md)
- [Annex E — Ghana tax, rival products, Tally migration and GxP boundary](FIN-R01-E-tax-market-migration.md)

These replace the vendor evidence behind the earlier directional comparison below. They approve no policy, product or implementation.

### FIN-R01 initial benchmark decision record (directional)
The prior comparison considered SAP S/4HANA (material ledger and actual costing), Oracle Fusion (subledger accounting), Dynamics 365 (dimensions/reconciliation), Infor and Sage X3 (manufacturing), IFS (assets/maintenance), NetSuite (consolidation), Odoo (accountant experience), ERPNext (perpetual inventory), TallyPrime (migration baseline). This is a capability inspiration set, not a measured ranking or a license review. No competitor UI or code should be copied. Retain source-native integration instead of a permanent Tally dependency. Obtain current official product documentation, licensing and fit evidence in the corresponding workstreams. IFRS/IFRS for SMEs applicability, Ghana localization and tax rates must be checked by the finance owner against current primary sources; do not hardcode tax rates from this document.

## FIN-R02 deliverables
- [Discovery and closure assessment](FIN-R02-discovery.md)
- [Financial event catalogue](FIN-R02-events.md)
- [Gap and decision register](FIN-R02-gaps.md)
- [Pinned evidence index and remaining inspection scope](FIN-R02-evidence.md)

- [Successor baseline qualification and closure assessment](FIN-R02-qualification-01.md)

- [Alternate writers, schema and desktop contracts](FIN-R02-qualification-02.md)

- [Financial obligations, operational writers and consolidated exit](FIN-R02-qualification-03.md)

- [Consolidated discovery closure and R03 research inputs](FIN-R02-closure.md)
- [Individual event disposition register (119 IDs)](FIN-R02-event-disposition.md)

## FIN-R03 deliverables
- [Architecture and primary benchmark evidence](FIN-R03-architecture.md)
- [Conceptual ledger and accounting control contract](FIN-R03-ledger-contract.md)
- [119 individual candidate event routing crosswalk](FIN-R03-event-routing.md)
- [30 conditional illustrative posting and failure oracles](FIN-R03-posting-oracles.md)
- [Proposed decisions and release gates](FIN-R03-decision-gates.md)

## FIN-R04 qualification addenda

- [Q02 source-to-open-item and alternate-writer qualification](FIN-R04-Q02-source-qualification.md) — repository-pinned requisition, sourcing, PO invoice, shipment invoice, billing-sheet, receipt, payment and AP aging paths.
- [Q03 Ghana statutory procurement and supplier-tax evidence](FIN-R04-Q03-ghana-tax.md) — GRA VAT Act 1151 guidance, WHT, import VAT, ICUMS and Companies Act accounting-record implications; conflicting-source gate retained.
- [Q04 source-derived acceptance oracle expansion](FIN-R04-Q04-oracles.md) — detailed canonical scenarios R04-O041–O191.
- [Q05 supplier credits, advances and payment-register boundary](FIN-R04-Q05-supplier-credits-advances.md) — distinguishes customer return credits from supplier AP credits and documents advances/payment-register gaps.
- [Q06 Purchase-to-Pay event and implementation crosswalk](FIN-R04-Q06-event-crosswalk.md) — maps R02 E001–E017 and R03 route boundaries to FIN-R04 findings and inherited gates.
- [Q07 alternate writers, database constraints and settlement evidence](FIN-R04-Q07-writer-qualification.md) — memo receipts, payment-reference identity, supplier bank CRUD and bank-settlement linkage.
- [Q08 historical AP/AR cutoff and Payment writer inventory](FIN-R04-Q08-historical-cutoff.md) — revalidates FIN-R02 F01 and historical reporting cutoffs.
- [Q09 legacy ShipmentInvoice PaidAt writer mismatch](FIN-R04-Q09-legacy-paid-writer.md) — separates direct paid flags from Payment subledger and bank evidence.
- [Q10 store-item Vendor P2P boundary](FIN-R04-Q10-store-vendor-p2p.md) — separate Vendor/ItemShipmentInvoice/ItemBillingSheet workflow.
- [Q11 store memo and ItemGRN source qualification](FIN-R04-Q11-store-memo-grn.md) — paid flags, receipt creation, invoice references and AP evidence.
- [Q12 service-provider memo paid flag](FIN-R04-Q12-service-memo.md) — service memo Paid flag, settlement evidence and state contract.
- [Q13 service proforma-to-memo value lineage](FIN-R04-Q13-service-value-lineage.md) — provider proforma approval, memo values and execution acceptance.
- [Q14 legacy payment writers](FIN-R04-Q14-legacy-payment-writers.md) — shared Payment rows versus item-shipment, store-memo and service-memo paid markers.
- [Q15 ShipmentInvoice PaidAt divergence](FIN-R04-Q15-shipment-paid-divergence.md) — direct-paid endpoints versus Payment balances and AP reports.
- [Q16 payable mutation after payment](FIN-R04-Q16-paid-payable-mutation.md) — invoice/billing-sheet mutation and soft-delete after Payment exists.
- [Q17 supplier beneficiary controls](FIN-R04-Q17-supplier-beneficiary-controls.md) — bank-detail master controls, change approval and Payment-to-beneficiary lineage.
- [Q18 supplier-return boundary](FIN-R04-Q18-supplier-return-boundary.md) — supplier returns/credits versus internal production and store returns.
- [Q19 receipt-to-invoice matching](FIN-R04-Q19-receipt-invoice-match.md) — distribution, checklist, batch and invoice matching.
- [Q20 supplier statement and AP control](FIN-R04-Q20-supplier-statement-reconciliation.md) — supplier statement, AP balance and payment evidence reconciliation.
- [Q21 bank settlement evidence](FIN-R04-Q21-bank-settlement-evidence.md) — approved payments versus cleared bank settlement and reconciliation.
- [Q22 BillingSheet charge allocation](FIN-R04-Q22-charge-allocation.md) — per-charge payments, partial settlement and shared bank-reference behavior.
- [Q23 StoreReceipt approval and auto-posting](FIN-R04-Q23-store-receipt-auto-approval.md) — receiving approval and stock-posting boundaries.
- [Q24 supplier tax and withholding settlement](FIN-R04-Q24-tax-withholding-settlement.md) — supplier withholding, tax treatment and settlement evidence.
- [Q25 Payment auto-approval and maker-checker](FIN-R04-Q25-payment-auto-approval.md) — missing workflow configuration, self-approval and authorization controls.
- [Q26 partially linked PO lifecycle](FIN-R04-Q26-po-partial-link-lifecycle.md) — PO, invoice and shipment partial-link lifecycle.
- [Q27 payment rejection, retry, reversal and payable integrity](FIN-R04-Q27-payment-rejection-reversal.md) — payment state transitions and reversal evidence.
- [Q28 FX valuation and report completeness](FIN-R04-Q28-fx-valuation.md) — transaction/reporting rates and missing-rate exceptions.
- [Q29 supplier invoice identity and duplicate payable prevention](FIN-R04-Q29-supplier-invoice-identity.md) — document-code uniqueness and cross-document payable identity.
- [Q30 payment allocation integrity, concurrency and persistence failures](FIN-R04-Q30-payment-allocation-integrity.md) — overpayment checks, Serializable transactions and exception handling.
- [Q31 supplier credits, advances, returns and refunds](FIN-R04-Q31-supplier-credits-advances.md) — customer credit notes versus supplier AP credit/advance/refund events.
- [Q32 GRN atomicity, invoice lineage and receipt quantity](FIN-R04-Q32-grn-atomicity.md) — GRN atomicity, distribution lineage, batch replay and quantity reconciliation.
- [Q33 cashflow migration backfills, approval routing and direct mutation classification](FIN-R04-Q33-cashflow-migration-backfills.md) — historical currency/due-date backfills and mutation boundaries.
- [Q34 PO invoice valuation, line matching and due-date basis](FIN-R04-Q34-po-invoice-valuation.md) — PO item linkage, charge valuation, currency and due-date semantics.
- [Q35 BillingSheet charge payee attribution and AP integrity](FIN-R04-Q35-billingsheet-charge-payee.md) — charge-level payee identity and AP reporting under the actual legal party.

## Handoff rule
Each future requirement must reference a stable event ID and source evidence, recognition policy, accounting date, currency, dimensions, valuation layers, authorization, idempotency, reversals, reconciliation and independent expected journal tests. Research completion does not release implementation or retire Tally.


## FIN-R04 deliverables — Purchase-to-Pay
- [Comprehensive P2P research](FIN-R04-purchase-to-pay.md) — bounded lifecycle research from demand and sourcing through receipt, invoice, AP, payment, settlement and reconciliation; proposed accounting treatment separated from approved policy.
- [Pinned evidence register](FIN-R04-evidence.md) — FIN-R02/R03 baseline and selected ORYX source pins, observed behavior and remaining source qualification.
- [Gaps and proposed decisions](FIN-R04-gaps-and-decisions.md) — recorded research gaps, decision subjects and tranche-specific gates; no silent closure of inherited gates.
- [Synthetic acceptance oracles](FIN-R04-oracles.md) — 248 conditional scenarios and reconciliation equations; tests not executed.

FIN-R04 remains a bounded research tranche, not accepted accounting policy or implementation authorization. Q02–Q05 add source qualification, statutory evidence and 36 further proposed oracles (76 total); Q07 adds eight proposed writer/settlement cases (84 total); Q08 adds five historical-cutoff cases (89 total); Q09 adds five legacy-paid-writer cases (94 total); Q10 adds five store-vendor P2P cases (99 total); Q11 adds five memo/ItemGRN cases (104 total); Q12 adds five service-provider memo cases (109 total); Q13 adds five service proforma/value-lineage cases (114 total); Q14 adds eight legacy payment-writer cases (122 total); Q15 adds five shipment PaidAt divergence cases (127 total); Q16 adds five paid-payable mutation cases (132 total); Q17 adds five supplier-beneficiary control cases (137 total); Q18 adds five supplier-return boundary cases (142 total); Q19 adds five receipt/invoice matching cases (147 total); Q20 adds seven supplier statement/AP control cases (154 total); Q21 adds seven payment settlement/evidence cases (161 total); Q22 adds seven billing-sheet allocation cases (168 total); Q23 adds five StoreReceipt auto-approval/batch-posting cases (173 total); Q24 adds seven supplier tax/withholding cases (180 total); Q25 adds five Payment auto-approval/control cases (185 total); Q26 adds six partially linked PO lifecycle cases (191 total); Q27 adds six payment rejection/retry/reversal and payable-integrity cases (197 total); Q28 adds six FX valuation/completeness cases (203 total); Q29 adds six supplier-invoice identity and duplicate-payable cases (209 total); Q30 adds six payment allocation/concurrency/persistence cases (215 total); Q31 adds six supplier credit/advance/refund isolation cases (221 total); Q32 adds nine GRN atomicity, invoice-lineage and receipt-quantity cases (230 total); Q33 adds six migration/approval/mutation classification cases (236 total); Q34 adds six PO invoice valuation/matching cases (242 total); Q35 adds six BillingSheet charge payee/AP integrity cases (248 total). Tests remain unexecuted. FIN-D001 is unchanged. X01–X06 and all relevant R02/R03 gates remain open. Tally remains authoritative pending signed FIN-R12 cutover.

## Corrections
- [FIN-REVIEW-01 corrections](FIN-REVIEW-01-corrections.md) — read with FIN-R02 to FIN-R04. Corrects the raw-material receipt route (Q19) and payment self-approval (Q25), extends receivables, payee, tax and report-history findings, and lists missing topics, owner decisions and proposed order of work. It takes precedence where documents differ.


### FIN-R04 oracle register map

The 248 proposed scenario IDs are held in two canonical registers:
- `R04-O01–O040` and `R04-O192–O248`: [FIN-R04-oracles.md](FIN-R04-oracles.md).
- `R04-O041–O191`: [FIN-R04-Q04-oracles.md](FIN-R04-Q04-oracles.md).

Together they form one contiguous, unique range O01–O248. Local copies inside Q qualification documents are explanatory copies, not additional scenarios. All remain unexecuted and unaccepted pending the named gates.


## FIN-R05 — Order-to-Cash
- [Q01 — Commercial transaction invoices, receivables and credit-note boundary](FIN-R05-Q01-commercial-invoice-receivables.md)
- [Q02 — Dispatch, proof of delivery and invoice-report lineage](FIN-R05-Q02-dispatch-pod-revenue-boundary.md)
- [Q03 — Customer receipts, payment application and bank settlement](FIN-R05-Q03-customer-receipt-settlement.md)
- [Q04 — Sales-return credit-note lifecycle and original-sale lineage](FIN-R05-Q04-credit-note-lifecycle.md)
- [Q05 — Customer terms, invoice due dates and credit-limit enforcement](FIN-R05-Q05-customer-credit-terms.md)
- [Q06 — Customer invoice recost, supersession, cancellation and legacy void](FIN-R05-Q06-invoice-revision-void.md)
- [Q07 — Customer account statement, AR completeness and reconciliation](FIN-R05-Q07-customer-account-reconciliation.md)
- [Q08 — CRM quotation submission, department orders and commercial price lineage](FIN-R05-Q08-crm-quotation-order-price-lineage.md)
- [Q09 — Customer pricing agreements and Price List Master governance](FIN-R05-Q09-pricing-agreement-governance.md)
- [Q10 — Manual price overrides, discounts and production-order edit integrity](FIN-R05-Q10-discount-price-override-controls.md)
- [Q11 — Customer advances, unapplied receipts, refunds and chargebacks](FIN-R05-Q11-customer-advances-refunds.md)
- [Q12 — Tally handoff, ledger boundary and customer subledger reconciliation](FIN-R05-Q12-tally-ledger-handoff.md)
- [Initial workstream scope and research method](FIN-R05-order-to-cash.md)
- [Gaps and decision register](FIN-R05-gaps-and-decisions.md)
- [Synthetic acceptance and reconciliation oracles](FIN-R05-oracles.md)

Q01–Q12 are source-qualified research tranches only. The customer-invoice register includes both invoice populations, while selected AR/credit paths use legacy Invoice records. Dispatch/POD, receipts, credit notes, terms, invoice correction/void, account reconciliation, CRM quotation/order, pricing, discount/order-edit, customer advance/refund and Tally/ledger handoff gaps are documented. Historical AR cutoff, canonical open-item identity, customer advances, unapplied credit, refunds, statement semantics, canonical quotation route, agreement approval/history, price-lock policy, independent ledger acceptance and Tally reconciliation remain unresolved. No policy, implementation, release or Tally cutover is authorized.
