# FIN-PLAN-01 — Working defaults and first demonstration release

Date: 2026-12-23. Source baseline: `desmond-latest` at `f4e6a00e`. Status: proposal. It releases no code, approves no accounting policy and does not retire Tally. [FIN-D001](FIN-D001-protected-fg-costing.md) is unchanged.

> This is milestone 1 of the [complete finance module](FIN-PLAN-02-complete-module.md), not the whole module.

## 1. Purpose

The research has many open questions. Waiting for every answer would stop progress. This plan does three things:

1. gives each open question a **working default**, so design can continue;
2. defines a **first release to show the customer**, using made-up data;
3. lists **what to ask at the demonstration**, and when each answer is really needed.

A working default is an assumption, not a decision. It may be used in design and in a demonstration on synthetic data. It may **not** be used for official books, tax returns or cutover. Gates X01–X06 and A01–A04 stay open for those.

## 2. Planning scale and currency

Two points come from the product owner (2026-12-23).

**Scale.** The first customer is a large manufacturer, among the biggest in its market. The earlier "mid-size" wording in FIN-R01 is replaced. This means:

- strict separation of duties, with no small-firm exception for approving one's own payment;
- several warehouses, departments and cost centres from day one, and an entity on every financial row;
- SAP, Oracle and Dynamics 365 are realistic rivals, not only mid-size products;
- speed must be tested at the customer's real volume. Those counts are not known yet (question Q12).

**Currency.** The business deals in **US dollars**. The working ledger currency is USD. GHS and other currencies are treated as foreign.

| Item | Currency |
|---|---|
| Ledger, stock value, batch cost, management reports | USD |
| Supplier and customer documents | As written on the document; USD expected as the norm |
| Local charges, wages, statutory payments | Recorded in GHS, valued in USD at the dated rate |
| Tax and pension returns | Assumed GHS, from the original GHS amounts and not from a converted-back figure |

Consequences:

- A USD supplier balance creates no exchange difference in a USD ledger. **GHS** cash, payables, receivables and tax balances do.
- Each rate stores both currencies, its direction, source, type and date.
- **Do not rely on the existing base-currency flag.** `SetBaseCurrency` only moves the flag. It does not convert the stored `RateToBase` values, so earlier rates would be read against the wrong currency after a change. The ledger needs its own currency and its own rate pairs.
- IAS 21 determines functional currency from the facts of the business, such as the currency that drives prices and costs. The accountant must confirm USD, and which currency the filed statements use.
- Ghana rules on USD records and USD sales to residents are in [FIN-PLAN-02 section 5](FIN-PLAN-02-complete-module.md). The customer's approvals must be seen before a shadow run.

## 3. What ORYX already has

Read from source at the baseline. "Missing" means not found in the inspected code.

| Workstream | Already there | Missing for finance |
|---|---|---|
| R04 Purchase to pay | Orders, shipment invoices, billing sheets, GRN, payments with approval, supplier bank details | Payee per charge, QA-accepted quantity as a payment condition, controlled bank-detail change |
| R05 Order to cash | Quotations, agreements, orders, packing lists, invoices, waybills, delivery evidence, credit notes, customer credit view | One open item for every invoice, credit hold at dispatch, advances and refunds |
| R06 Inventory and landed cost | `LandedCost` with lines, charges, dated rates and top-ups in USD; `MaterialBatch` status; stock movement events | Value per movement, value by stock state, link to a ledger |
| R07 Batch cost | Recorded consumption by production batch; transfer notes linked to the batch record; step start and finish times; work centres | Labour, machine and overhead rates; normal capacity; WIP value; full batch cost |
| R08 Bank and currency | Currencies, dated exchange rates, payment register, cashflow reports | Company bank accounts, statements, matching, revaluation. `PaymentMethod` has no mobile-money value |
| R09 Tax | Payroll tax bands and returns | VAT, NHIL, GETFund, withholding and E-VAT on purchases and sales |
| R10 Payroll and assets | Approved payroll runs and payslips with tax and pension amounts; equipment list | Payroll posting; asset cost, life and depreciation; budgets |
| R11 Close and reports | Approvals, activity logs, recorded-state report history | Chart of accounts, journals, periods, trial balance, statements |
| R12 Tally | Opening-stock drafts with approval, usable as a pattern | Tally import, mapping, reconciliation and archive |
| Quality events | Rejection dates, material disposal, returns and exceptions, recall with contacts, recoveries and unrecoverable yield | A money value and a proposed entry for each |

**Main point.** ORYX is strong on facts and empty on accounting. The first release should read those facts and add the ledger beside them, without changing how people work today.

One document needs care: `docs/payment-register.md` says recorder self-review is not allowed. The code allows a named recorder to approve ([RV01-C03](FIN-REVIEW-01-corrections.md)).

## 4. Working defaults

"Needed by": **D** before the demonstration, **S** before a shadow run on real data, **C** before cutover.

| ID | Question | Working default | Why | Who confirms | Needed by |
|---|---|---|---|---|---|
| WD01 | Ledger currency | USD; invoice and tax currency are separate settings | Owner: the business deals in USD | Accountant, plus the approvals in FIN-PLAN-02 section 5 | S |
| WD02 | Reporting framework | Full IFRS; keep data that also supports IFRS for SMEs | The fuller data set can produce the smaller one | Accountant | S |
| WD03 | Legal entities | One entity and one book; entity stored on every row | Cheap now, costly later | Customer | S |
| WD04 | Financial year | Calendar year, twelve monthly periods, configurable | Common starting point | Customer | S |
| WD05 | Chart of accounts | A pharmaceutical starter chart, later mapped from Tally | Gives a visible trial balance at once | Accountant | S |
| WD06 | Stock cost formula | Weighted average per item for accounts; batch tracing always; policy versioned by item class | IAS 2 limits specific identification for interchangeable goods | Accountant | S |
| WD07 | Batch profit | Actual traced batch cost, as a management figure reconciled to the accounts | Shows the pharmaceutical advantage without deciding WD06 | Finance manager | D |
| WD08 | Revenue date | Signed delivery | ORYX holds delivery evidence; safer than invoice date | Accountant | S |
| WD09 | Labour and overhead | Rate per work centre from approved monthly cost and normal capacity | Step times exist but no rates exist | Production and accountant | S |
| WD10 | Goods in quarantine | Stock at cost, shown as its own line | Blocked is not the same as worthless | Accountant | S |
| WD11 | Rejected goods | Supplier at fault: claim. Own batch: loss | Follows the evidence in ORYX | QA and accountant | S |
| WD12 | Approving own payment | Never allowed for payments | Large firm; best practice in Annex B. Changes the earlier "Own work" decision for payments | Owner | D |
| WD13 | Payment with no workflow | Held, not approved automatically | A missing setup must not release money | Owner | D |
| WD14 | Credit limit | Warn at order, hold at dispatch, named release | Closes the gap seen in rival products | Sales and finance | S |
| WD15 | Local medicine sales | No VAT on the line; category "exempt, to be confirmed" | Act 1151, First Schedule para 12 | Tax adviser | S |
| WD16 | Exports | Zero-rated only with proof attached | Act 1151 s.36 | Tax adviser | S |
| WD17 | Invoice layout | No change | FIN-D001 | Tax adviser and owner | C |
| WD18 | E-VAT | Store the submission state; no live connection | GRA approval is per taxpayer system | GRA and tax adviser | C |
| WD19 | VAT withholding | Supported, switched off until appointment is known | Applies to appointed agents only | Customer | S |
| WD20 | Exchange rate | Bank of Ghana interbank rate, entered and approved; a missing rate stops the entry | Act 915 s.21(2) names it for tax | Accountant | S |
| WD21 | Bank | File in, file out; no direct connection | Works with any bank | Customer | S |
| WD22 | Late cost after close | Current open period, linked to the original | Closed figures never change | Accountant | S |
| WD23 | Payroll entry | One summary journal per approved run; no names in finance | Protects pay data | HR and finance | S |
| WD24 | Fixed assets | Straight line by class; out of the demonstration | Needs the register from the customer | Accountant | C |
| WD25 | Tally history | Opening balances and open bills only; old vouchers kept as a read-only archive | Less risk than replaying history | Accountant | C |

Rules for defaults:

- Each is a dated setting or a rule version, never a value hidden in code.
- Each screen that depends on one shows "Working assumption" until it is confirmed.
- When an answer differs, a new rule version is added and the shadow entries are produced again. Shadow entries are never official, so nothing official is rewritten.

## 5. The first release to show

**Name:** Finance preview. **Data:** synthetic company only. **Label on every screen and export:** "Preview, not official books".

### 5.1 The story

One imported material, one batch and one customer, followed from purchase to profit in about 15 minutes.

| Scene | What the customer sees | Why it beats what they have |
|---|---|---|
| 1. Goods arrive | 1,000 kg received into quarantine and visible in the accounts | Finance sees stock on the day it arrives |
| 2. QA decides | 900 kg accepted, 100 kg rejected. USD 9,000 can be paid; USD 1,000 is held as a claim | Money follows the QA decision |
| 3. Batch made | Material, labour and overhead form the batch cost: USD 0.70 a pack | Full batch cost, beside the protected materials-only report |
| 4. Sale | 6,000 packs delivered; revenue and cost appear together | Correct profit on the delivery date |
| 5. Month closed | The checks turn green, then the month locks | Nobody can change it quietly |
| 6. Late freight bill | USD 180 arrives after the close and splits across material, finished stock, sold packs and rejected packs | The hardest costing problem, shown on one page |
| 7. Trace | From the customer invoice to batch, material lot, supplier invoice and journal | Answers an auditor in a few clicks |
| 8. Recall | One batch: customers, packs and USD 9,000 of sales exposed | Money effect on day one |
| 9. Statements | Trial balance, profit and loss, balance sheet, batch profit | The basics an accountant looks for first |

### 5.2 The worked example

USD ledger. Tax is left out to keep the story clear. Figures are invented.

| # | Event | Debit | Credit |
|---|---|---|---|
| 0 | Opening | Bank 20,000 | Equity 20,000 |
| 1 | 1,000 kg received at USD 10 | Quarantine stock 10,000 | Goods received not invoiced 10,000 |
| 2 | Supplier invoice | Goods received not invoiced 10,000 | Supplier 10,000 |
| 3 | QA accepts 900 kg, rejects 100 kg | Raw stock 9,000; supplier claim 1,000 | Quarantine stock 10,000 |
| 4 | Clearing charge GHS 10,800 at 12.00 | Raw stock 900 | Clearing agent 900 |
| 5 | Wages GHS 9,600 at 12.00, paid; overhead 600 | Labour pool 800; overhead pool 600 | Bank 800; other creditors 600 |
| 6 | Batch uses 450 kg at 11.00, labour 800, overhead 550 | WIP 6,300 | Raw stock 4,950; labour pool 800; overhead pool 550 |
| 7 | 9,000 packs completed at 0.70 | Finished stock 6,300 | WIP 6,300 |
| 8 | QA rejects 500 packs | Quality loss 350 | Finished stock 350 |
| 9 | 6,000 packs delivered at 1.50 | Customer 9,000; cost of sales 4,200 | Revenue 9,000; finished stock 4,200 |
| 10 | Overhead not absorbed | Unabsorbed overhead 50 | Overhead pool 50 |
| | **Month 1 closed: profit 4,400** | | |
| 11 | Late freight 180 on the 900 kg | Raw stock 90; finished stock 25; cost of sales 60; quality loss 5 | Other creditors 180 |
| 12 | Supplier paid for accepted goods | Supplier 9,000 | Bank 9,000 |
| 13 | Supplier credit for rejected goods | Supplier 1,000 | Supplier claim 1,000 |
| 14 | Clearing agent paid GHS 10,800 at 12.50 | Clearing agent 900 | Bank 864; exchange gain 36 |
| 15 | Customer pays part | Bank 5,000 | Customer 5,000 |

**Expected closing balances**

| Account | USD | Check |
|---|---:|---|
| Bank | 14,336 | |
| Customer | 4,000 | 9,000 − 5,000 |
| Raw stock | 5,040 | 450 kg × 11.20 |
| Finished stock | 1,775 | 2,500 packs × 0.71 |
| Other creditors | (780) | 600 + 180 |
| Equity | (20,000) | |
| Profit to date | (4,371) | 4,400 − 65 late cost + 36 exchange gain |
| **Total** | **0** | |

Batch profit after the late bill: sales 9,000 − cost 4,260 = **4,740**, or 52.7% of sales. The quality loss of 355 and unabsorbed overhead of 50 are shown separately.

These figures were calculated independently of ORYX: every entry balances and the totals agree. They are the first acceptance test. The software must reproduce them exactly.

### 5.3 Not in the preview

Live E-VAT, direct bank connections, fixed assets, budgets, consolidation, rebates, real customer data, Tally import and any official posting. Say so openly at the demonstration.

## 6. Build order, if implementation is released

> The detailed and current order is in [FIN-PLAN-03](FIN-PLAN-03-foundation-build-plan.md). The table below is the earlier outline.

Each slice works on its own and can be shown. Backend first, then the desktop screen, with permissions and allow/deny tests in both.

| Slice | Contents | Finished when |
|---|---|---|
| P1 Ledger core | Entity, accounts, periods, journals, reversal, currency pairs, trial balance; preview label | The worked example, entered as journals, gives the table above. No edit or delete by any route |
| P2 Posting from facts | Receipt, QA decision, landed cost, consumption, transfer note, delivery, payment | The same example created through normal ORYX screens gives the same table. A repeated event posts once |
| P3 Open items | One customer or supplier item per legal document; part payment; claim; ageing | Ageing equals the control account on any date |
| P4 Stock and batch value | Value by stock state, WIP, batch cost, late-cost split | Stock value equals the ledger; scene 6 matches |
| P5 Close and statements | Check list, lock, profit and loss, balance sheet | A posting into a closed month is refused in a race test |
| P6 Pharmaceutical views | Trace, recall value, batch profit | Scenes 7 and 8 run without a spreadsheet |

Rules for every slice:

- The preview reads operational facts and writes only its own tables.
- FIN-D001 outputs are compared before and after. Any difference stops the slice.
- A separate permission key for each task: view, prepare, approve, reverse, close, reopen and export.
- It is off by default. It is enabled only on a demonstration database until the owner decides otherwise.

**Before the demonstration, also decide** whether to repair the current gaps that a finance user would notice: customer invoices missing from ageing (RV01-C02), charges shown under the wrong supplier (RV01-C04) and own-payment approval (RV01-C03).

## 7. What to ask at the demonstration

Show the scene first, then ask.

| ID | After scene | Question | Confirms |
|---|---|---|---|
| Q01 | 1 | Are the official books kept in USD or GHS today, and in which currency are statements filed? | WD01 |
| Q02 | 1 | One company or several? When does the year end? | WD03, WD04 |
| Q03 | 2 | When QA rejects goods already paid for, what happens with the supplier? | WD11 |
| Q04 | 3 | How are labour, power and machine cost shared today? | WD09 |
| Q05 | 3 | Which stock cost method does the auditor accept? | WD06 |
| Q06 | 4 | When is a sale counted: invoice, dispatch or signed delivery? | WD08 |
| Q07 | 4 | Who may release an order above the credit limit? | WD14 |
| Q08 | 5 | How long does month end take, and what delays it? | Baseline |
| Q09 | 6 | How late do freight and duty bills arrive? | WD22 |
| Q10 | 8 | What do contracts say about expired and recalled goods? | Recall and return policy |
| Q11 | 9 | May we have a sample Tally export, the version and the edition? | WD05, WD25 |
| Q12 | 9 | How many invoices, receipts, payments and stock movements per month? | Speed targets |
| Q13 | 9 | Is the company a VAT withholding agent, and is it on E-VAT? What share is exported? | WD15–WD19 |
| Q14 | 9 | Who will sign the accounting policies? | X03 |

## 8. Research status and next work

| Workstream | Position |
|---|---|
| R06 and R07 | Annex A plus section 3 are enough to design P1–P4. Still to study: movements that bypass normal events, unit conversion, and old stock without cost |
| R08 | Annex B is enough for the preview. Bank formats wait for the customer |
| R09 | Annex E is enough for defaults. Rates and exemptions wait for the adviser |
| R10 | Payroll facts exist. Payroll products, assets and budgets still need study |
| R11 | Annex D is enough for P5 |
| R12 | Starts when a Tally export arrives |

This replaces neither the detailed workstreams nor their independent acceptance.

## 9. Limits

Selected source was read; nothing was run and no database was opened. Defaults are proposals. The worked example proves arithmetic, not accounting policy. The planning facts in section 2 come from the owner and still need the accountant's confirmation where stated.
