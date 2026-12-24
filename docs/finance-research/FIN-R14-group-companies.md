# FIN-R14 — Group and related companies

Date: 2026-12-23. Covers the group part of F16 in [FIN-PLAN-02](FIN-PLAN-02-complete-module.md). Source read at `bbeeb324`. Research only; nothing was built or run. The accountant and tax adviser confirm all rules before use.

## 1. Short answer

- ORYX works as **one company** today. The company name comes from a header sent by the app, the filter that would separate companies is switched off in the code, and no record holds a company.
- Finance must store the legal company on every row from the first day, even while there is only one.
- Three ideas must not be mixed: a **company** (own books and tax number), a **branch or site** (part of a company) and a **department**.
- When one group company sells to another, ORYX should create both sides from one approved document.
- The hard part in pharma is **profit on stock still inside the group**. ORYX can follow it by batch, because the batch is already known.
- Mark related parties from day one. In Ghana, tax reporting on them starts well before a group needs group accounts.

## 2. What ORYX has today

| ID | Fact | Evidence | Effect |
|---|---|---|---|
| H01 | Company name is read from the `App-Name` request header, with a fixed default | `TenantProvider.cs` | A header can be changed by the sender. It must never decide which books a user may see |
| H02 | The company filter is commented out | `ApplicationDbContext.cs`, about line 1055 | No separation between companies in one database |
| H03 | The common base record has no company field | `BaseEntity.cs` | Every finance table needs its own |
| H04 | An `Organization` record holds only name and description; no use was found in the application code searched | `Organization.cs` | Not a legal company record |
| H05 | Site has only name and description | `Site.cs` | No link to a company |
| H06 | "Division" means beta-lactam or not | `Product.cs` line 131 | Must not be used as a company or branch |
| H07 | Customer and supplier have no "related party" mark and no link to each other | `Customer.cs`, `Supplier.cs` | A group company cannot be recognised |
| H08 | Several document numbers are unique across the whole database | For example `ApplicationDbContext.CommercialTransactions.cs` lines 19–22 | Two companies could not both use invoice 0001 |

**Consequence.** Until H01–H03 are solved, a second company needs its own separate installation. Its figures can then come in by import for group reports.

## 3. What the leading products do

| Product | Strong point | Gap or caution | ORYX answer |
|---|---|---|---|
| Dynamics 365 | Pairs of companies with due-to and due-from accounts ([setup][1]); group figures by online, import or report ([overview][2]); elimination rules with a proposal ([rules][3]) | Several methods to choose from. Elimination happens in a separate company | One default method; the advanced ones stay hidden |
| Business Central | A partner's document is created from one entry; balancing lines for both companies ([source][4]) | Consolidation page not readable in this review | One approved document, two sets of entries |
| Odoo | Buying and selling between companies in one database ([source][5]); separate consolidation journals ([source][6]) | New products and contacts are shared by default | Sharing is a clear choice for each type of record |
| NetSuite | Makes elimination entries at period close ([overview][7]) and can restate stock and cost of sales for marked-up transfers | For marked-up transfers its clearing account does **not** return to zero ([source][8]) | Clearing must reach zero or show the exact batch and document |

SAP group reporting was not readable in this review and is not judged.

## 4. The rules

| Topic | Rule | Source |
|---|---|---|
| Who prepares group accounts | A parent, with some exceptions, such as a subsidiary whose own parent publishes suitable group accounts | [IFRS 10][9], paragraph 4 |
| Ghana company law | Section 131 of Act 992 requires consolidated statements for a company with subsidiaries | [Practice guide][10]; the Act itself could not be opened |
| How to combine | Add like items; remove dealings inside the group in full, **including profit still in stock and assets** | [IFRS 10][9], B86 |
| Same date | Same reporting date unless impracticable | [IFRS 10][9], B92 |
| Change of currency | Assets and debts at the closing rate; income and costs at the rate on the day (an average is a common shortcut); the difference goes to equity | [IAS 21][11], paragraph 39 |
| Loans inside the group | The balances cancel, but an exchange gain or loss can remain | [IAS 21][11], paragraph 45 |
| Associates and joint ventures | Not added line by line. Profit on dealings counts only for the outside share | [IAS 28][12], paragraph 28 |
| Related-party note | Names, dealings, balances, terms, guarantees, doubtful debts; management pay as a total | [IAS 24][13], paragraphs 13, 17, 18 |

### 4.1 Ghana transfer pricing

L.I. 2412 ([published text][14]) says:

- a **return within four months** after the end of the period;
- papers written at the time: a master file and a local file;
- an exemption from those papers for arrangements up to the cedi value of **USD 200,000**. The tax office may add linked dealings together where it sees avoidance;
- a country-by-country report within twelve months for the groups it covers. An EY summary gives the level as GHS 2.9 billion of group income ([EY][15]).

The exemption is read here as covering the papers, not the return. The adviser confirms this and any change since 2020.

**A related party for tax and for the accounts is not always the same.** ORYX stores two marks, each with a start date, reason and proof.

## 5. Design rules

### 5.1 Companies

1. A company has a legal name, tax number, country, book currency, tax currency, year end, chart and approval of its setup.
2. Each finance row stores its company. The server takes it from the user's rights, never from a header or a value typed by the user.
3. A user is given rights **per company**. Seeing one company gives no view of another.
4. Document numbers are unique within a company.
5. Each record type is marked shared or private. Products and account structure may be shared. Bank details, prices, pay and customer credit are private by default.
6. A site or branch belongs to one company from a date.

### 5.2 Dealings between companies

1. The two companies are linked to a customer record on one side and a supplier record on the other.
2. One approved document creates a **draft** on the other side. The other company accepts, disputes or explains. It never posts silently.
3. Both sides carry one shared reference, batch numbers, currency and price basis.
4. Each company's entry balances on its own.
5. The price rule is stored: cost, cost plus a margin, or market price; with approval and dates.
6. A company still needs its own QA receipt and release. Being in the same group skips no quality step.
7. Payments on behalf of another company create a balance at once. Setting off balances needs a signed agreement.

### 5.3 Matching

- Daily, not at month end: balance by pair of companies, document and currency.
- A difference shows its likely reason: goods on the way, not accepted, price, exchange rate, missing.
- The group close stops at a set difference. A small difference needs a named approver; it is never hidden in one general account.

### 5.4 Group report

1. Keep each company's books unchanged. Group entries sit in a separate group book.
2. Match accounts to group accounts. A new account without a match stops the report and is listed.
3. Align accounting rules and dates. Differences are separate, labelled entries.
4. Change currency, then remove inside dealings, then show the outside owners' share.
5. Each figure opens to company, account, entry and document.
6. Ownership has dates, so buying or selling a share does not change old reports.
7. Each published version is saved. A later change creates a new version.

## 6. Example M — profit still in stock

A maker sells 1,000 packs to its group distributor at 8. The cost was 6. The distributor sells 700 packs outside at 10 and still holds 300. USD.

| | Maker | Distributor | Remove | Group |
|---|---:|---:|---:|---:|
| Sales | 8,000 | 7,000 | −8,000 | 7,000 |
| Cost of sales | −6,000 | −5,600 | +7,400 | −4,200 |
| **Profit** | **2,000** | **1,400** | **−600** | **2,800** |
| Stock at year end | 0 | 2,400 | −600 | 1,800 |

Check: 700 packs × (10 − 6) = 2,800. The 600 is 300 packs × 2.

- When the 300 packs are sold, the 600 profit returns to the group result.
- If they expire, the group loss is 1,800, not 2,400.
- The removed profit may create a deferred tax entry (IAS 12). This is left to F15.

**The pharma lead.** ORYX can know which *batch* is still inside the group, its real cost, expiry and QA status. It does not need an average margin.

## 7. Example N — a subsidiary with another currency

The subsidiary keeps cedi books; the group reports in USD.

| | GHS | Rate (GHS per USD) | USD |
|---|---:|---:|---:|
| Net assets at start | 120,000 | 12.0 | 10,000.00 |
| Profit | 25,000 | 12.5 average | 2,000.00 |
| Exchange difference | | | **−846.15** |
| Net assets at end | 145,000 | 13.0 | 11,153.85 |

The difference goes to equity, not to profit. With 20% outside owners, 169.23 of it is theirs.

If the accountant finds that a currency has very high inflation under IAS 29, this method changes. ORYX keeps a yearly yes/no decision for each currency.

## 8. Easy for a new company

- One company: the user never sees group options.
- "Add a company" copies the approved setup of the first one, then asks only for name, tax number, country, currency and year end.
- A company outside ORYX sends a trial balance by file, with the same checks.
- Closing or selling a company locks it for new entries and keeps it readable.

## 9. Tests

| ID | Test | Pass |
|---|---|---|
| GC1 | User of company A changes the header or an ID to reach company B | Refused; nothing revealed |
| GC2 | Both companies use invoice 0001 | Both allowed |
| GC3 | Example M | Group profit 2,800; stock 1,800 |
| GC4 | The 300 packs are sold next month at 10 | Group profit 1,200; none counted twice |
| GC5 | The 300 packs expire instead | Group loss 1,800 |
| GC6 | Example N | −846.15 in equity; 169.23 for outside owners |
| GC7 | Loan between companies in USD, one with cedi books | Balances cancel; exchange result remains |
| GC8 | One side posted, the other has not accepted | Listed as open; group close stops |
| GC9 | Recall of a batch sold inside the group | Both companies and final customers found |
| GC10 | Goods delivered from a group company | Need normal QA receipt |
| GC11 | Ownership changes from 80% to 60% in June | Earlier reports unchanged |
| GC12 | New local account without a group match | Report stops and names it |
| GC13 | Supplier becomes related in May | Dealings from May are in the tax list |
| GC14 | Related dealings pass USD 200,000 | Warning before the limit; the adviser decides |
| GC15 | Second company added using only setup screens | No code change |

## 10. Permission tasks

Separate keys: create a company; change its setup; give rights per company; mark related parties; approve a price rule; create an inter-company document; accept one; view matching; approve a difference; prepare group entries; approve them; publish the group report; view the transfer-pricing list.

## 11. Order of work

1. **With the first release:** company on every finance row, server-side rights, numbers per company, related-party marks.
2. **With daily finance:** list of related dealings and the four-month reminder.
3. **When a second company joins:** linked documents and matching.
4. **M6:** currency change, removal of inside dealings, outside owners, group report.

Putting two companies in the same *operations* database is a larger job, because stock, production and QA records have no company field. It needs its own study.

## 12. Questions

Q21 in FIN-PLAN-02 stays. Further questions:

| ID | Ask | Of |
|---|---|---|
| X01 | Names, share owned and country of related companies and owners? | Customer |
| X02 | Do they buy, sell, lend, share staff or pay bills for each other? | Customer |
| X03 | Is any related company also a distributor of the products? | Customer |
| X04 | How are prices between them set, and is there an agreement? | Customer |
| X05 | Who prepares the transfer-pricing return today? | Tax adviser |
| X06 | Are group accounts prepared now, and in which tool? | Accountant |
| X07 | Do all companies have the same year end and currency? | Accountant |

## 13. Limits

Vendor points come from public pages; no product was tested. Act 992 was not read directly. L.I. 2412 was read on a law-school website, not in the official gazette. Buying a business, goodwill and loss of control (IFRS 3 and IFRS 10) are left to the accountant and are not designed here. "Not found" means a source search found nothing. All amounts are invented.

[1]: https://learn.microsoft.com/en-us/dynamics365/finance/general-ledger/intercompany-accounting-setup
[2]: https://learn.microsoft.com/en-us/dynamics365/finance/budgeting/consolidation-elimination-overview
[3]: https://learn.microsoft.com/en-us/dynamics365/finance/general-ledger/elimination-rules
[4]: https://learn.microsoft.com/en-us/dynamics365/business-central/intercompany-manage
[5]: https://www.odoo.com/documentation/19.0/applications/general/companies/multi_company.html
[6]: https://www.odoo.com/documentation/19.0/applications/finance/accounting/get_started/consolidation.html
[7]: https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/section_N1486393.html
[8]: https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/section_N1492766.html
[9]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifrs10.html
[10]: https://chambers.com/practice-guides/guides/corporate-governance-2026/ghana/law-and-practice
[11]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias21.html
[12]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias28.html
[13]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias24.html
[14]: https://www.taxlawgh.com/ghana-transfer-pricing-regulations-li-2412
[15]: https://taxnews.ey.com/news/2020-2643-ghana-publishes-transfer-pricing-regulations-2020
