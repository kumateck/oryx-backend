# FIN-PLAN-02 — The complete finance module

Date: 2026-12-23. Status: research design, not permission to build. The [first demonstration release](FIN-PLAN-01-first-release.md) is **milestone 1 of this module**, not the target. [FIN-D001](FIN-D001-protected-fg-costing.md) is unchanged.

## 1. Goal

A complete finance module that:

1. covers every finance process a manufacturer needs, with nothing silently left out;
2. is strongest for pharmaceuticals;
3. can be set up by a **new company** without changing code;
4. can improve step by step after each customer's feedback.

## 2. How completeness is checked

A list written from memory will miss things. This plan is checked against two published lists:

- **APQC Process Classification Framework**, "Manage Financial Resources": ten process groups ([PDF][1], an older edition; newer editions may be renumbered).
- **Microsoft business process catalogue**: Record to report ([areas][2]), Source to pay ([overview][3]) and Acquire to dispose ([overview][4]).

Research depth in the tables below:

- **Ready**: enough is known to design it.
- **Part**: the main points are known; named questions remain.
- **To study**: not researched well enough. Do not design it yet.

### 2.1 Coverage against the APQC groups

| APQC group (older numbering) | ORYX area | Depth |
|---|---|---|
| 8.1 Planning and management accounting | F13 Budgets, F07 Costing, F18 Reports | Ready |
| 8.2 Revenue accounting: credit, invoicing, receivables, collections, deductions | F05 Receivables, F06 Credit and collections | Ready |
| 8.3 General accounting and reporting: policies, ledger, asset accounting, reporting | F02 Ledger, F11 Assets, F17 Close, F18 Reports | Ready |
| 8.4 Capital projects | F12 Capital projects | Ready |
| 8.5 Payroll | F14 Payroll accounting | Ready |
| 8.6 Payables and expense claims | F03 Payables, F04 Expenses and petty cash | Ready |
| 8.7 Treasury: policy, cash, in-house accounts, debt and investment, risk | F08 Bank, F09 Trade finance, F10 Loans and leases | Ready; currency hedging not studied |
| 8.8 Internal controls | F19 Controls and audit | Ready |
| 8.9 Taxes: planning and processing | F15 Tax | Ready |
| 8.10 International funds and consolidation | F16 Currency, group and related companies | Ready |

The Microsoft lists add three points the APQC groups do not name: supplier rebates (F03), asset maintenance cost (F11) and planning the purchase of assets (F12). Neither list has company setup as its own finance group, so F01 and F20 are added here.

## 3. The twenty areas

| ID | Area | What complete means | In ORYX today | Depth |
|---|---|---|---|---|
| F01 | Company setup | Section 4 | Company name, address and logo are fixed in code | Ready |
| F02 | Ledger | Accounts, dimensions, journals, recurring and reversing entries, accruals, prepayments, allocations, periods, opening balances | None | Ready |
| F03 | Payables | Bills with or without an order, matching on accepted quantity, payee per charge, debit notes, advances, rebates, statement matching, payment runs | Orders, invoices, billing sheets, payments | Ready |
| F04 | Expenses and petty cash | Claims, staff advances, floats, receipts, limits | None | Ready |
| F05 | Receivables | Invoice, debit and credit notes, receipts, advances, refunds, withholding certificates, statements | Invoices, credit notes, payments | Ready |
| F06 | Credit and collections | Limits, hold and release, reminders, promises, disputes, expected credit loss | Limit shown, not enforced | Ready |
| F07 | Inventory and batch costing | Value by stock state, landed cost, late cost, WIP, labour, overhead, by-products, rework, normal and abnormal loss, write-down | Landed cost, material-only schedules | Ready |
| F08 | Bank and cash | Accounts, statements, matching, cheques, mobile money, transfers, cash forecast | Payment register | Ready |
| F09 | Trade finance | Letters of credit, import collections, margin deposits, bank charges, facility limits, guarantees | None | Ready |
| F10 | Loans and leases | Schedules, interest, covenants, lease assets and liabilities, borrowing cost in assets | None | Ready |
| F11 | Fixed assets | Register, several depreciation books, transfer, revaluation, impairment, disposal, count, link to equipment | Equipment list without cost | Ready |
| F12 | Capital projects | Request, budget, cost collection, move to asset when ready | None | Ready |
| F13 | Budgets | Versions, approval, commitment check, forecast, comparison | None | Ready |
| F14 | Payroll accounting | Entry per run by cost centre, payables for tax and pension, staff loans | Payroll runs | Ready |
| F15 | Tax | Rules by date, purchase and sales tax, withholding both ways, returns, evidence, income tax and deferred tax support | Payroll tax only | Ready |
| F16 | Currency, group and related companies | Dated rates, revaluation, transactions between companies, elimination, consolidation, transfer-pricing records | Rates | Ready |
| F17 | Close | Task list from real pending work, reconciliations, soft and hard lock, year end | None | Ready |
| F18 | Reports | Statutory statements, management packs, drill-down, saved copies, scheduled reports | Finance and cost reports | Ready |
| F19 | Controls and audit | Separation of duties, one permission per task, change log, auditor access, retention | Approvals, activity logs | Ready |
| F20 | Data in and out | Import with row errors, export, documented interface, Tally move and archive | Module-specific imports | Ready |

**Result:** all 20 areas are ready to design. F14, F20 and supplier rebates are covered in [FIN-R16](FIN-R16-payroll-import-rebates.md). F07 is covered in [FIN-R07](FIN-R07-batch-costing.md) and F13 in [FIN-R13](FIN-R13-budgets.md). The group part of F16 is covered in [FIN-R14](FIN-R14-group-companies.md); buying a business is left to the accountant. Income tax in F15 is covered in [FIN-R15](FIN-R15-income-tax.md). F09 and F10 are covered in [FIN-R08](FIN-R08-trade-finance-loans-leases.md); F04, F11 and F12 in [FIN-R10](FIN-R10-expenses-assets-projects.md). "Ready" still leaves named questions for the customer, bank and accountant.

## 4. Easy for a new company

### 4.1 What is wrong today

Checked in source on `desmond-latest`:

- The company name, address, phone, email and website are constants in `CompanyProfile.cs`, repeated in the desktop print header. A new company needs a code change.
- `TenantProvider` returns a fixed company name when the header is missing, and the filter that would separate companies is commented out. **Two companies must not share one database today.**
- `Organization` stores only a name and description. No finance record links to it.

### 4.2 What the leaders do

| Product | Good idea | Weakness |
|---|---|---|
| Business Central | New company offered with sample data, with setup data only, or blank ([source][5]) | Needs the highest permission set to create one |
| Odoo | Country package loads accounts, taxes and statements ([source][6]) | The package cannot be replaced after the first entry |
| Oracle | One rapid setup for ledger, calendar and entities | Accounts, calendar and currency cannot change after setup ([source][7]) |
| Dynamics 365 Finance | Setup can be copied from one legal entity to another ([source][8]) | Broad tool, aimed at administrators (judgement) |
| ERPNext | One setting holds company currency | Currency is locked once transactions exist ([source code][9]) |

Locking the currency after entries exist is correct accounting protection. The real weakness is that the user often finds out too late. **ORYX answer:** let a company practise freely, show clearly which choices become permanent, and check them before the first official entry.

### 4.3 Setup in layers

Nothing about one customer belongs in code. Each layer adds to the one before it.

| Layer | Contains | Example |
|---|---|---|
| 1. Core | Ledger rules that never vary | Balanced entries, no editing of posted entries |
| 2. Country pack | Taxes, returns, rates, statutory names, holidays, source and date of each rule | Ghana |
| 3. Industry pack | Accounts, cost elements, quality events and reports | Pharmaceutical manufacturer; general manufacturer; trading company |
| 4. Company settings | Name, logo, currencies, year end, approvals, numbering | The customer's own |

Rules:

- Packs are versioned. An update shows what would change and never overwrites the company's own choices.
- A pack records its source and who reviewed it. An unreviewed pack says so.
- Posting rules use **account roles** such as "raw stock", never account numbers. A company can therefore use its own chart.
- Every area can be switched on or off, with a check for areas that depend on it.
- **Finance must also work without the other ORYX modules.** A trading company can enter bills, invoices and stock values directly. If a module is on, its facts are used and the manual route for those facts is closed, so nothing is entered twice.

### 4.4 Setup steps for the user

1. Choose country, industry and "practice company" or "official company".
2. Enter legal name, address, tax numbers and logo. All printed documents use them.
3. Choose ledger, invoice and tax currencies (section 5).
4. Choose the year end and first period.
5. Accept the suggested accounts, or upload the company's own and match them to roles.
6. Add banks, tax status and numbering.
7. Assign people to roles. The system shows any conflict of duties.
8. Upload customers, suppliers, items and assets from Excel. Wrong rows are listed with the reason; good rows are kept in draft.
9. Enter opening balances: trial balance, open bills, stock by batch, assets. The totals must agree before approval.
10. Run the readiness check. It lists what is missing and which choices will become permanent.
11. A named person approves the start.

Users can stop and return at any step. A practice company can be copied into an official one **without** its transactions.

### 4.5 One company, several companies

| Case | Recommendation |
|---|---|
| Different customers | Separate installation and database, as customer servers work today. Strongest separation |
| Companies in one group | One installation with several legal entities; each person is allowed per entity; group reports |
| Branches and departments | Dimensions, not entities |

The entity must be on every finance row from the first version. Adding it later is expensive. Showing several entities to users can wait.

### 4.6 Proof that setup is easy

Proposed targets, not measured yet:

- A practice company with sample data is usable in under 10 minutes.
- An accountant with no training reaches a correct opening trial balance in one working day, using prepared Excel files.
- A second company in the same country and industry needs **no code change**.
- Five accountants who have not seen ORYX try it, and each blocked step is recorded and fixed.

## 5. Currency: three separate settings

The first customer deals in USD. Research shows one "currency" setting is not enough.

| Setting | Question it answers | Working default for the first customer |
|---|---|---|
| Ledger currency | In which currency are the books kept? | USD |
| Document currency | In which currency is this invoice or bill? | By customer and supplier; see the check below |
| Tax currency | In which currency are tax amounts reported? | GHS |

**Confirmed at source:**

- **Tax.** The cedi is the official currency of Ghana's tax laws. Amounts convert at the Bank of Ghana interbank rate on the relevant date. The Commissioner-General may, on written application, have a person keep records and submit accounts in a foreign currency (Act 915, section 21, [text][10]).
- **Local sales in USD.** A Bank of Ghana notice of 27 August 2025 says no resident may price, invoice, receive or pay in foreign currency for goods and services in Ghana unless licensed or authorised. It names domestic contracts. Foreign-currency invoices may go to non-residents and foreign nationals, with proceeds paid into a foreign exchange account ([notice][11]).

**What this means:**

1. Ask the customer for two documents: the tax authority's approval for USD records, and any Bank of Ghana authorisation for USD sales in Ghana. They may already hold both. This is a question, not a finding that anything is wrong.
2. ORYX stores each authorisation with its number, scope and expiry date.
3. A USD document for a local customer with no valid authorisation gives a warning in the preview. Whether it should block is the customer's decision with their adviser.
4. A USD price list can stay internal while the local invoice is in GHS at a dated, stored rate. Invoice layout still follows FIN-D001.

This changes WD01 and WD20 in FIN-PLAN-01: the USD ledger default stays, but the legal papers must be seen before a shadow run on real data.

## 6. New findings for areas not covered before

| Area | Finding | Design effect |
|---|---|---|
| F09 | Dynamics 365 handles import letters of credit, import collections, bank margin and facilities ([source][12]) | Margin is a deposit, not an expense. Bank charges on an import can form part of landed cost, subject to the accountant. Shipment papers already in ORYX can be linked |
| F11 | Business Central supports several depreciation books per asset, for accounts and for tax ([source][13]) | At least two books: accounts and Ghana tax |
| F11 | Ghana replaces accounting depreciation with capital allowance: classes 1–3 reducing balance in pools, classes 4–5 straight line ([GRA][14]) | Tax book works by pool. Rates need the current Act |
| F13 | Dynamics 365 can warn or stop when spending passes budget, by user group ([source][15]) | Check at purchase request, not after the bill arrives. Start with a warning |
| F15 | Unrealised exchange losses, and exchange losses on dealings with residents, are not deductible (PwC summary, [source][16]) | Exchange differences need two labels: realised or not, resident or not |
| F16 | Related-party dealings need an annual return within four months of year end; records are exempt up to USD 200,000 (EY summary of 2020 rules, [source][17]; regulation text in [FIN-R14](FIN-R14-group-companies.md)) | Mark related companies from day one. Confirm current rules |
| F18 | IFRS 18 applies to years starting on or after 1 January 2027 ([IFRS][18]) | A full-IFRS company needs the new profit-and-loss groups from its first year in ORYX. Every account carries that group |

## 7. What makes it number one for pharmaceuticals

These stay the lead ideas from [FIN-R01](FIN-R01-benchmark.md) and are part of the industry pack:

- payment follows the QA decision;
- late import cost follows the batch into sales;
- each reject, expiry, return and recall proposes its money effect;
- a recall shows value and customers at once;
- one trace from customer invoice to material lot and supplier bill.

## 8. Order of work

"Complete" is the design target. Delivery is in milestones, because each needs the one before.

| Milestone | Areas | Result |
|---|---|---|
| M0 Finish research | Done on 2026-12-23 for design. Customer, accountant and adviser answers stay open | Every area Ready |
| M1 Foundation and preview | F01, F02, basic F03, F05, F07, F17, F18, F19 | Setup wizard, practice company, demonstration story |
| M2 Daily finance | Full F03, F05, F06, F08, F16 currency, F15 purchase and sales tax | A month of normal work, in shadow beside Tally |
| M3 Full cost and assets | Full F07, F11, F14, F04 | Full batch profit |
| M4 Planning and funding | F13, F09, F10, F12 | Budgets, letters of credit, loans |
| M5 Move from Tally | F20, full F17 | Parallel run, approval, archive |
| M6 Group and new countries | Rest of F16, second country pack | Second company with no code change |

Structure that cannot be added cheaply later goes into M1 even when unused: entity on every row, dimensions, account roles, dated rules, three currencies, statement groups and stable event identity.

The detailed plan for M1 is [FIN-PLAN-03](FIN-PLAN-03-foundation-build-plan.md).

**Setup is tested from M1 with two companies:** the pharmaceutical example in USD and a made-up trading company in GHS with no production. If the second needs code, the design has failed.

## 9. Changes after feedback

- A changed setting takes effect from a date. Old entries keep the rule they were made with.
- Each customer request is sorted first: company setting, industry pack, country pack or core. Only the last three change the product.
- No customer gets a private copy of the code.
- Requests, decisions and reasons are recorded beside this plan.

## 10. Next research, in order

Done on 2026-12-23: F09 and F10 ([FIN-R08](FIN-R08-trade-finance-loans-leases.md)); F04, F11 and F12 ([FIN-R10](FIN-R10-expenses-assets-projects.md)); F07 ([FIN-R07](FIN-R07-batch-costing.md)); F13 ([FIN-R13](FIN-R13-budgets.md)); group part of F16 ([FIN-R14](FIN-R14-group-companies.md)); income tax in F15 ([FIN-R15](FIN-R15-income-tax.md)); F14, F20 and supplier rebates in F03 ([FIN-R16](FIN-R16-payroll-import-rebates.md)).

No area is left to study before design. Still open: customer, accountant and adviser answers; currency hedging; vendor demonstrations; and the limits named in each paper.

Any new topic gets the FIN-R01 treatment: best product, its flaw, the ORYX answer, tests and customer questions.

## 11. Extra customer questions

| ID | Question | Area |
|---|---|---|
| Q15 | May we see the tax authority's approval for USD records? | F16 |
| Q16 | Are local customers invoiced in USD or GHS? If USD, under which authorisation? | F05 |
| Q17 | Do you import by letter of credit, collection or transfer? With which banks? | F09 |
| Q18 | Which loans, leases and guarantees exist? | F10 |
| Q19 | Is there a fixed-asset list with cost and dates? | F11 |
| Q20 | Are budgets set, and should overspending warn or stop? | F13 |
| Q21 | Are there related companies, here or abroad? | F16 |
| Q22 | How are staff advances and petty cash handled? | F04 |

## 12. Limits

Vendor points come from public pages and one source file; no product was tested. Tax points marked as PwC or EY are summaries, not the law itself. The legal effect of the notice and Act on this customer needs an adviser. Depth ratings are judgement. Nothing was built or run.

## Sources

Opened 2026-12-23.

[1]: https://www.apqc.org/sites/default/files/K04087_8.0_Manage_Financial_Resources.pdf
[2]: https://learn.microsoft.com/en-us/dynamics365/guidance/business-processes/record-to-report-areas
[3]: https://learn.microsoft.com/en-us/dynamics365/guidance/business-processes/source-to-pay-overview
[4]: https://learn.microsoft.com/en-us/dynamics365/guidance/business-processes/acquire-to-dispose-overview
[5]: https://learn.microsoft.com/en-us/dynamics365/business-central/about-new-company
[6]: https://www.odoo.com/documentation/19.0/applications/finance/fiscal_localizations.html
[7]: https://docs.oracle.com/en/cloud/saas/student-management/faism/create-your-enterprise-structure.html
[8]: https://learn.microsoft.com/en-us/dynamics365/fin-ops-core/dev-itpro/data-entities/copy-configuration
[9]: https://github.com/frappe/erpnext/blob/develop/erpnext/setup/doctype/company/company.py
[10]: https://gra.gov.gh/wp-content/uploads/2023/01/Revenue-Administration-Act-2016-.pdf
[11]: https://www.bog.gov.gh/wp-content/uploads/2025/08/NOTICE-NO.-BG-GOV-SEC-2025-26-NOTICE-ON-UNAUTHORISED-FOREIGN-EXCHANGE-TRANSACTIONS.pdf
[12]: https://learn.microsoft.com/en-us/dynamics365/finance/cash-bank-management/letters-of-credit-import-collections
[13]: https://learn.microsoft.com/en-us/dynamics365/business-central/fa-how-setup-depreciation
[14]: https://gra.gov.gh/domestic-tax/capital-allowance/
[15]: https://learn.microsoft.com/en-us/dynamics365/finance/budgeting/budget-control-overview-configuration
[16]: https://taxsummaries.pwc.com/ghana/corporate/deductions
[17]: https://taxnews.ey.com/news/2020-2643-ghana-publishes-transfer-pricing-regulations-2020
[18]: https://www.ifrs.org/issued-standards/list-of-standards/ifrs-18-presentation-and-disclosure-in-financial-statements/

The numbered links above are used in the text.
