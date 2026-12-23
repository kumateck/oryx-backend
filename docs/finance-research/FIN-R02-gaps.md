# FIN-R02 gap and decision register
All implementation held. Severity is proposed migration risk, not confirmed production incident. V = direct code/docs, S = structural evidence; P = proposed capability. Owners are suggested roles, not assigned people. Each gate needs explicit decision, evidence and independent acceptance.
| Gap | Severity / evidence | Why it matters / required disposition | Owner / destination |
|---|---|---|---|
| G01 | Critical S: no demonstrable native GL; context/tree screen | Verify entire mutation/model scope, then design chart, journal, posting rules, period and balanced entries | Architect + controller / R03 |
| G02 | Critical V: PaymentRepository.ReportData query lacks historical cutoff | Test later invoices/payments/void/credits; define immutable as-of and effective-date reporting | Controller / R03, R11 |
| G03 | Critical V: payment auto-approval missing workflow; test semantics differ | Separate record/approve/release/execute/reconcile; fail closed for disbursement, preserve old behavior until controlled transition | Finance + security / R08 |
| G04 | Critical V/S: AP aggregations from separate obligations | Trace PO/proforma/shipment/billing/memo and invoice matching, line dedupe; document no-charge and advance semantics | Procurement + AP / R04 |
| G05 | High V: payment same-currency/no overpayment checks | Support advances, multi-invoice allocations, cross-currency settlements, partials and refunds with approved policy | AP/AR / R04,R05,R08 |
| G06 | Critical V: USD landed-cost reporting not authoritative functional-currency ledger | Define acquisition recognition date, tax eligibility, rates, freight and local charge policy, allocation and journal linkage | Controller / R06 |
| G07 | Critical V: dynamic material schedule and late costs revise usage display | Freeze financial close, allocate late costs via controlled adjustment with full lineage; resolve old missing values | Cost accountant / R06,R07 |
| G08 | Critical V: material-only product costing; manual batch cost reference | Define actual/standard policy, WIP, labour, factory overhead, yields, scrap, QC, batch and pack cost | Cost accountant / R07 |
| G09 | High V/S: quantity ledger, ambiguous codes, stock migration | Define canonical stock valuation identities; trace receipt/transfer/consumption/returns and repairs; reconcile quantities and monetary control accounts | Warehouse + cost / R06,R07 |
| G10 | Critical V: commercial stages distinct from delivery | Approve transfer-of-control recognition date and invoice/defer/unbilled handling | Controller + sales / R05 |
| G11 | Critical V: credit notes/recall settlement not included in current aging selection | Unified open item allocations, refund and replacement linkage; test original invoice, paid/part-paid, multiple returns | AR + QA / R05 |
| G12 | High V: paid flags for service/store memos | Trace actual invoice/payment authorization and cash proof, exclude duplicate AP | AP / R04,R08 |
| G13 | Critical V: payroll docs explicitly no finance posting | Gross-to-net liability journal, cost allocation, bank and statutory remittance reconciliation; verify legacy/current schema | HR + Finance / R10 |
| G14 | High S/P: no verified native fixed asset ledger | Map equipment, projects and maintenance; capitalization, depreciation, impairment, disposal, lease requirements | Asset accountant / R10 |
| G15 | Critical S/P: statutory product tax and invoice integration unqualified | Verify current Ghana laws/GRA guidance and exemption/product classifications, VAT/NHIL/GETFund/WHT/PAYE, Free Zones treatment and approved invoice integration | Tax advisor / R09 |
| G16 | Critical P: FX accounting functional vs reporting and monetary revaluation | Define per-entity currencies, approved rates, original/functional values, realized/unrealized gain/loss; historical base currency change control | Treasury / R08 |
| G17 | Critical P: bank statement/settlement and reconciliation | Controlled imports/bank account identity and matching, rejected/duplicate payments, bank charges, transfers | Treasury / R08 |
| G18 | Critical P: period close, audit and exact as-of trial balance | Fiscal calendars, locks, controlled reopen, immutable journal corrections and reconciliation reports | Controller / R03,R11 |
| G19 | High P: legal entity, cost center and dimension boundaries | Validate legal entity/site, department/division, warehouse and profit centers, access and intercompany needs | Entrance Finance / R03,R10 |
| G20 | Critical P: migration of Tally balances and history | Obtain approved export and reconcile chart, TB, open AP/AR, bank, stock/WIP, assets, taxes, payroll; no balancing plug | Finance + migration / R12 |
| G21 | Critical S: alternate mutation paths / repairs / migration acceptance not exhaustive | Review all relevant API commands, approval handlers, background jobs, direct DB paths, latest model snapshot and tests; map each to event or explicit nonfinancial rationale | Engineering / R02 |
| G22 | Critical S: tests inspected not executed | Run protected baseline + real relational integration and replay tests on approved sanitized environment, independently verify journal oracles | QA/finance / R02,R03+ |
| G23 | High V/S: payroll return layouts unverified, roles differ | Obtain official templates, validate rates and entitlement assumptions; maker/checker policy independent of existing assigned workflow | Payroll adviser / R09,R10 |
| G24 | Critical P: source posting consistency | Prove atomic or transactional outbox design, dedupe by source/event/version and obligation, replay/reversal visibility, prevent tenant leakage | Architect / R03 |
| G25 | High P: quality impairment/recall/rework and supplier claims | Define evidence, recoverable amounts, normal/abnormal costs, expiry, scrap, QC release timing | QA + accountant / R06,R07 |
| G26 | High P: budgeting, treasury forecasting and reporting | Actual vs commitment vs projected balances, period/department/batch profitability, statutory vs management reporting | CFO / R10,R11 |
| G27 | Critical S: deployed state unknown | Compare deployed versions/migrations and tenant configuration; inspect read-only production metadata through authorized exports only | Entrance IT + finance / R02,R12 |
| G28 | High P: accounting framework and policy authority | Confirm applicable IFRS/IFRS for SMEs and local statutory requirements; version presentation rules including relevant future effective dates | Qualified accountant / R11 |

## Decisions awaiting sign-off
D01 entity, fiscal year and functional/reporting currencies; D02 accounting framework; D03 inventory ownership/GRNI, cost formulas and physical FEFO separation; D04 material issue vs consumption recognition; D05 normal/abnormal loss, standard vs actual and overhead basis; D06 landed cost charge eligibility/FX/top-up treatment; D07 customer control transfer and advances; D08 supplier invoice liability and commitment; D09 credit/return/recall settlement; D10 bank and maker/checker; D11 tax/localization and Free Zones; D12 payroll and asset capitalization; D13 historical report cutoff, prior-period correction and close; D14 legacy Tally migration and source-of-truth cutover; D15 event transport/consistency pattern, posting failure recovery and idempotency. Proposed policies must not be silently incorporated as binding.

## Independent acceptance gates
- Q01 semantic coverage: every financially significant writer is mapped to a stable event ID or evidenced non-posting reason, with migration/repair/approval bypass paths included.
- Q02 source verification: inspect remaining relevant entities, schema snapshot, migrations, tests and frontend generated/adapted API contracts for exact event payloads; link immutable source lines and unresolved inconsistencies.
- Q03 finance policy: Entrance controller approves example transactions (including all exceptional scenarios) and account mapping; legal/tax/IFRS adviser confirms applicable requirements.
- Q04 reconciliation oracles: opening balances, subledger and inventory/WIP tie to GL, tax/payroll and bank settlement agree, no duplicate or orphan events, repeatable period reports.
- Q05 migration: sanitized Tally export, dry runs, controlled parallel comparison, discrepancies signed, audit-read-only archive, rollback plan and cutover signoff.
- Q06 release: independent role/SoD test, relational isolation/retry tests, actual source/target reconciliation and permission review. No implementation release by this research PR.

## Successor baseline additions
G29–G33 and D16–D19 are registered in [FIN-R02-Q01](FIN-R02-qualification-01.md#additional-gaps--explicit-decisions). Existing Q01/Q02 remain partially qualified; Q03–Q06 remain open. No prior gap is waived.

## Alternate writer additions
G34–G38 and D20–D22 are registered in [FIN-R02-Q02](FIN-R02-qualification-02.md#added-gaps). Q01/Q02 materially advanced but not passed. All other gates remain open.

## Financial obligation additions
G39–G44 and D23–D28 are registered in [FIN-R02-Q03](FIN-R02-qualification-03.md#3-added-critical-gap-dispositions). Q01/Q02 remain partially qualified; Q03–Q06 open.

## Consolidated discovery additions
G45–G49 and D29–D33 are registered in [FIN-R02 consolidated closure](FIN-R02-closure.md#additional-residual-gaps-and-decisions). R02-X01–X06 named remaining obligations; no gate deemed passed beyond source-pin and initial scope inventory. No implementation release.


## FIN-REVIEW-01 corrections
Corrections C01–C07, missing topics T01–T06 and owner decisions D01–D05 are registered in [FIN-REVIEW-01](FIN-REVIEW-01-corrections.md) under the `RV01-` prefix. Earlier R02 gaps and gates remain open.
