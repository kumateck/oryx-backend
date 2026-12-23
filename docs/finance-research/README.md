# ORYX financial management research programme
Date: 2026-12-23. Owner: ORYX finance research. Scope: Entrance Pharmaceuticals first, adaptable to other manufacturers.

## Standing instructions
- All finance research PRs target backend `desmond-latest` (founder directive 2026-12-23, supersedes demo). Originate new research branches from the verified target head for clean documentation-only diffs. No application, database, deployment or production data changes in research PRs.
- The existing operational applications remain authoritative for operational facts. Tally remains the financial system of record until signed reconciliation and cutover.
- Native double-entry finance is the proposed direction, not approved implementation. Separate source evidence, design proposals, accountant-approved policies and executed acceptance.
- Preserve legacy documents, permissions, revision history, batch traceability, UOMs, and workflow behavior. Research must not silently redefine a business transition.
- The coding agent must read the applicable findings, event catalogue, gaps and decisions before implementation. Never implement an illustrative posting as an approved accounting rule.
- **FIN-D001 is binding:** preserve the existing FG packing-list, commercial costing and customer-confirmed management cost outputs. Separate statutory accounting valuation; no silent workflow or calculation replacement. Read [protected FG and costing requirements](FIN-D001-protected-fg-costing.md) before all workstream designs.

## Programme register
| ID | Scope | Disposition |
|---|---|---|
| FIN-R01 | Global benchmarking and target architecture | Initial directional research, summarized below; vendor claims require primary-source validation before selection |
| FIN-R02 | Repository financial discovery | Consolidated discovery delivered for review; 119-ID disposition; formal closure and implementation held on X01–X06 |
| FIN-R03 | Ledger and accounting architecture | Bounded design research prepared for review; 119-ID crosswalk, conditional oracles; acceptance and implementation held |
| FIN-R04 | Purchase-to-pay | Bounded source and statutory research with Q01–Q35 qualification documents; independent acceptance and release gates remain open |
| FIN-R05 | Order-to-cash | **Research in progress:** Q01 establishes the commercial-transaction invoice versus legacy Invoice receivable boundary and the separate credit-note lifecycle; acceptance and implementation remain held |
| FIN-R06 | Inventory and landed cost | Pending |
| FIN-R07 | Manufacturing and batch costing | Pending |
| FIN-R08 | Treasury, bank, FX | Pending |
| FIN-R09 | Ghana tax/statutory localization | Pending |
| FIN-R10 | Payroll, assets, expenses, budgets | Pending |
| FIN-R11 | Close, reporting, audit and controls | Pending |
| FIN-R12 | Tally migration and retirement | Pending |

## FIN-R01 initial benchmark decision record (directional)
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
- [Q02 source-to-open-item and alternate-writer qualification](FIN-R04-Q02-source-qualification.md)
- [Q03 Ghana statutory procurement and supplier-tax evidence](FIN-R04-Q03-ghana-tax.md)
- [Q04 source-derived acceptance oracle expansion](FIN-R04-Q04-oracles.md)
- [Q05 supplier credits, advances and payment-register boundary](FIN-R04-Q05-supplier-credits-advances.md)
- [Q06 Purchase-to-Pay event and implementation crosswalk](FIN-R04-Q06-event-crosswalk.md)
- [Q07 alternate writers, database constraints and settlement evidence](FIN-R04-Q07-writer-qualification.md)
- [Q08 historical AP/AR cutoff and Payment writer inventory](FIN-R04-Q08-historical-cutoff.md)
- [Q09 legacy ShipmentInvoice PaidAt writer mismatch](FIN-R04-Q09-legacy-paid-writer.md)
- [Q10 store-item Vendor P2P boundary](FIN-R04-Q10-store-vendor-p2p.md)
- [Q11 store memo and ItemGRN source qualification](FIN-R04-Q11-store-memo-grn.md)
- [Q12 service-provider memo paid flag](FIN-R04-Q12-service-memo.md)
- [Q13 service proforma-to-memo value lineage](FIN-R04-Q13-service-value-lineage.md)
- [Q14 legacy payment writers](FIN-R04-Q14-legacy-payment-writers.md)
- [Q15 ShipmentInvoice PaidAt divergence](FIN-R04-Q15-shipment-paid-divergence.md)
- [Q16 payable mutation after payment](FIN-R04-Q16-paid-payable-mutation.md)
- [Q17 supplier beneficiary controls](FIN-R04-Q17-supplier-beneficiary-controls.md)
- [Q18 supplier-return boundary](FIN-R04-Q18-supplier-return-boundary.md)
- [Q19 receipt-to-invoice matching](FIN-R04-Q19-receipt-invoice-match.md)
- [Q20 supplier statement and AP control](FIN-R04-Q20-supplier-statement-reconciliation.md)
- [Q21 bank settlement evidence](FIN-R04-Q21-bank-settlement-evidence.md)
- [Q22 BillingSheet charge allocation](FIN-R04-Q22-charge-allocation.md)
- [Q23 StoreReceipt approval and auto-posting](FIN-R04-Q23-store-receipt-auto-approval.md)
- [Q24 supplier tax and withholding settlement](FIN-R04-Q24-tax-withholding-settlement.md)
- [Q25 Payment auto-approval and maker-checker](FIN-R04-Q25-payment-auto-approval.md)
- [Q26 partially linked PO lifecycle](FIN-R04-Q26-po-partial-link-lifecycle.md)
- [Q27 payment rejection, retry, reversal and payable integrity](FIN-R04-Q27-payment-rejection-reversal.md)
- [Q28 FX valuation and report completeness](FIN-R04-Q28-fx-valuation.md)
- [Q29 supplier invoice identity and duplicate payable prevention](FIN-R04-Q29-supplier-invoice-identity.md)
- [Q30 payment allocation integrity, concurrency and persistence failures](FIN-R04-Q30-payment-allocation-integrity.md)
- [Q31 supplier credits, advances, returns and refunds](FIN-R04-Q31-supplier-credits-advances.md)
- [Q32 GRN atomicity, invoice lineage and receipt quantity](FIN-R04-Q32-grn-atomicity.md)
- [Q33 cashflow migration backfills, approval routing and direct mutation classification](FIN-R04-Q33-cashflow-migration-backfills.md)
- [Q34 PO invoice valuation, line matching and due-date basis](FIN-R04-Q34-po-invoice-valuation.md)
- [Q35 BillingSheet charge payee attribution and AP integrity](FIN-R04-Q35-billingsheet-charge-payee.md)

## FIN-R04 deliverables — Purchase-to-Pay
- [Comprehensive P2P research](FIN-R04-purchase-to-pay.md)
- [Pinned evidence register](FIN-R04-evidence.md)
- [Gaps and proposed decisions](FIN-R04-gaps-and-decisions.md)
- [Synthetic acceptance oracles](FIN-R04-oracles.md)

FIN-R04 remains a bounded research tranche, not accepted accounting policy or implementation authorization. Its canonical proposed oracle register contains 248 unique scenarios, R04-O01–O248; tests remain unexecuted. FIN-D001 is unchanged. X01–X06 and all relevant R02/R03 gates remain open. Tally remains authoritative pending signed FIN-R12 cutover.

## FIN-R05 — Order-to-Cash
- [Q01 — Commercial transaction invoices, receivables and credit-note boundary](FIN-R05-Q01-commercial-invoice-receivables.md)
- [Initial workstream scope and research method](FIN-R05-order-to-cash.md)
- [Gaps and decision register](FIN-R05-gaps-and-decisions.md)
- [Synthetic acceptance and reconciliation oracles](FIN-R05-oracles.md)

Q01 is a source-qualified first tranche only. It identifies an apparent split between CommercialTransaction invoice codes and the legacy Invoice/Payment/AR population, and confirms that customer credit notes are not integrated into the current outstanding-balance calculation. This is a repository-path finding, not proof of deployed balances, legal revenue recognition, or customer-specific accounting policy. FIN-R05 remains in progress; no policy, implementation, release or Tally cutover is authorized.

## Handoff rule
Each future requirement must reference a stable event ID and source evidence, recognition policy, accounting date, currency, dimensions, valuation layers, authorization, idempotency, reversals, reconciliation and independent expected journal tests. Research completion does not release implementation or retire Tally.

## Corrections
- [FIN-REVIEW-01 corrections](FIN-REVIEW-01-corrections.md) — read with FIN-R02 to FIN-R04. Where applicable, this takes precedence over earlier findings.
