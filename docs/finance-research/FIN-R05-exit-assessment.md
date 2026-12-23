# FIN-R05 — Bounded research exit assessment and independent acceptance handoff

Date: 2026-12-23. Baseline: `desmond-latest` at `d1495e44bfddf05e8b42b3d475d3db139d53c348`.

## 1. Disposition

**Bounded source-research package: documented for all 12 current tranches. Formal FIN-R05 closure: OPEN. Independent Finance/QA acceptance: OPEN. Implementation and Tally cutover: HELD.**

This assessment consolidates the source-qualified tranche sequence Q01–Q12. It is not a claim that every financially significant writer, deployed client version, external customer document, statutory policy or Tally record has been verified. Each tranche explicitly records inspected source paths/blob hashes, findings, limitations, external evidence required, proposed controls and unexecuted scenarios.

## 2. Repository delivery verification

| Item | Verified disposition |
|---|---|
| Target branch | `desmond-latest` |
| Final baseline | `d1495e44bfddf05e8b42b3d475d3db139d53c348` |
| Research tranche PRs | 12 merged; all targeted `desmond-latest` |
| Open PRs at assessment | 0 |
| Files per tranche | README, main narrative, source-pinned Q document, gaps/decisions and oracle register updated |
| Aggregate register | 72 documented gaps; 148 proposed scenarios |
| Application/schema/migration changes | None in these research PRs |
| Production data/deployment | None |
| Tests executed by research | None; scenarios remain proposed and unexecuted |
| GitHub checks on documentation PRs | 0 check runs and no commit statuses reported; repository ruleset disabled. This is not a passing CI result. |

### Merged tranche history

| Tranche | Research area | PR | Merge commit |
|---|---|---:|---|
| Q01 | Commercial invoice populations and receivables | #2253 | `72ea6f10591477432f393bc23941d7aaf425c1c3` |
| Q02 | Dispatch, POD and invoice-report boundary | #2254 | `4b0e0dbf8fde8a6ce19eefea6408baca245e03f9` |
| Q03 | Customer receipts and bank-settlement boundary | #2255 | `d9d877b33579923465a2f7d833127d1e90596a83` |
| Q04 | Sales-return credit-note lifecycle | #2256 | `45c6b6258a135cae7b5819bfb17bc456cff3dbc0` |
| Q05 | Customer terms, due dates and credit limits | #2257 | `b05fe3be83c092ef160ec1994ca18d696d84c4f1` |
| Q06 | Invoice recost, supersession and void | #2258 | `bbb3f47b8e14d99ebb22de205cedc407c3ad27be` |
| Q07 | Customer account statement and AR reconciliation | #2260 | `9cca299a98f0369171408b8a2e4ae8d931b2cef4` |
| Q08 | CRM quotation, department CPO and price lineage | #2261 | `73e5ac36501c81265548ce42c5cd4055162b3409` |
| Q09 | Customer pricing agreement and Price List Master governance | #2262 | `7de399d7f960d1a9602559d88d53bd843737f11d` |
| Q10 | Manual price overrides, discounts and order-edit integrity | #2263 | `962f452fffd853b284e25ac91797483174a84d9c` |
| Q11 | Customer advances, unapplied receipts and refunds | #2264 | `e1615e67cbd9824995b2b501b6c60f9d80f94487` |
| Q12 | Tally handoff and ledger boundary | #2265 | `d1495e44bfddf05e8b42b3d475d3db139d53c348` |

All twelve PRs were documentation-only. The merged files were re-fetched from `desmond-latest` and matched the accepted PR-head blob hashes.

## 3. Cross-tranche conclusions

1. **Invoice/AR population divergence:** customer invoice reporting includes current CommercialTransaction invoices and legacy Invoice records; selected AR aging and customer credit calculations use the legacy Invoice population.
2. **Dispatch is not automatically revenue recognition:** waybill, per-line POD, packing-list completion and customer control/acceptance are distinct evidence.
3. **Receipt approval is not bank settlement:** current Payment records are payable-linked and do not independently prove bank clearance, receipt allocation or cash settlement.
4. **Credit notes are operational:** approved sales-return notes do not themselves post AR credits, tax adjustments, stock receipts or refunds in the inspected path.
5. **Historical cutoff remains defective/unqualified:** the AR `asOf` date affects aging buckets/FX but does not filter the invoice/payment source population; FIN-R02 F01 remains open.
6. **Customer statement is not established:** invoice, payment, AR aging and credit reports use different source populations and do not provide one canonical reconciled customer account ledger.
7. **Quotation semantics differ:** current CRM quotations are quantity/delivery requests; the earlier priced quotation API remains exposed on the shared entity with different approval/amendment behavior.
8. **Pricing governance differs:** customer agreements override the consolidated Price List Master but are mutable and have no independent approval/revision workflow; the master is controlled and versioned.
9. **Order edits can bypass commercial controls:** generic ProductionOrder PUT is separately authorized and does not use the controlled quotation amendment safeguards.
10. **Customer advances/refunds are not represented in the bounded source:** positive payments require an existing payable; no customer advance, unapplied receipt, refund or chargeback lifecycle was found.
11. **No demonstrated GL/Tally interface:** operational documents/reports are not journal postings; no Tally connector or voucher export was identified in the bounded application-code search.

These are source-qualified observations and bounded absence findings. They do not establish deployed runtime behavior, customer contract terms, legal recognition policy or Tally balances.

## 4. Open acceptance and external evidence

### 4.1 Customer and operational evidence required

- Signed customer quotation/contract, customer PO, PFI, legal invoice and amendments for representative transactions.
- Waybill, loading, per-line POD, shortages, rejected deliveries and customer acceptance evidence.
- Customer pricing agreements, Price List Master revisions, manual price overrides and discount approvals.
- Receipt/remittance advice, bank statement lines, returned cheques, chargebacks, refunds and customer deposits.
- Sales-return/re-work credit notes, physical return evidence, customer statements and Tally customer ledger.
- Actual deployed backend/desktop versions, relevant tenant configuration and authorized source-data exports.

### 4.2 Finance/legal policy decisions required

- Revenue/control transfer and invoice/recognition date.
- Customer payment terms, due-date basis, credit-limit enforcement stage and FX policy.
- Receipt identity, allocation, advances, unapplied credit, overpayment, refund and chargeback treatment.
- Credit-note AR/tax/refund effect and post-approval cancellation/reversal.
- Canonical quotation route, price-lock point, agreement approval, manual override authority and discount thresholds.
- Customer statement semantics and reconciliation tolerances.
- Chart/account mapping, legal entity/book, tax, period, bank and Tally migration/cutover policy.

No proposed control or oracle in FIN-R05 substitutes for these signed decisions.

## 5. Inherited gates and protected scope

- **FIN-D001 remains binding:** do not redesign or replace the existing finished-goods packing list, operational commercial costing, price resolution, PFI/invoice documents, stock allocation, partial receipts, batch substitutions, dispatch or management cost outputs. Any statutory valuation bridge is separate.
- **FIN-R02 remains open:** preserve F01 historical cutoff; F07 no-demonstrated-GL; G20 Tally export/opening-balance reconciliation; source-writer, test-execution and deployed-state residuals. X01/X02 source-writer/alternate-path completeness remains required.
- **FIN-R03 remains proposed, not accepted:** X01–X06 and A01–A04 remain open, including source capture, policy, independent golden oracles, Tally export, architecture/runtime qualification and cutover.
- **FIN-R04 remains independently gated:** its purchase-to-pay acceptance and release qualifications are not closed by FIN-R05.
- Tally remains the financial system of record. No native GL implementation, journal posting, dual posting, migration or retirement is authorized.

## 6. Required next action

Submit this bounded exit package and the 72-gap/148-scenario registers for independent Entrance Finance, QA and architecture review. Reviewers must disposition each critical/high gap, approve applicable policies, identify external evidence owners and select the acceptance scenarios to execute in an approved sanitized environment.

Only after those dispositions should Master Control issue a separate implementation-release decision. Research completion is not implementation authorization.
