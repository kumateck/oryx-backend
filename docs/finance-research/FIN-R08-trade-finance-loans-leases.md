# FIN-R08 (part) — Trade finance, loans and leases

Date: 2026-12-23. Covers F09 and F10 of [FIN-PLAN-02](FIN-PLAN-02-complete-module.md). Bank matching and payments are in [Annex B](FIN-R01-B-payables-treasury.md). Research only; nothing here approves an accounting policy.

## 1. Short answer

- **A letter of credit pays on documents, not on goods.** The bank may pay before QA has tested anything. So "pay only for accepted goods" cannot protect these purchases. ORYX must turn a QA rejection into a **supplier claim** straight away.
- None of the products reviewed was found to join the letter of credit, shipment, QA result, landed cost and claim in one place. ORYX already holds most of those facts.
- The margin paid to the bank is a deposit, not a cost.
- When the bank pays the supplier and the company repays the bank later, the debt may be **borrowing**, not a trade payable. The accountant must decide this, and the system must show it separately.
- Bank of Ghana advance-payment rules add deadlines that ORYX should track for the user.

## 2. Ghana rules found

Advance payment for imports, [Bank of Ghana notice 2024/42][1], from 1 July 2024:

| Rule | ORYX effect |
|---|---|
| Maximum USD 200,000 per transaction, per importer | Check before the payment request is approved |
| Needs a customer instruction, a valid Import Declaration Form and a pro forma or commercial invoice | Required document list |
| Importer undertakes to submit clearing documents within 90 days of payment, or 180 days for capital goods with long manufacture (extendable with approval) | A deadline with an owner and reminders |

The notice says it replaces earlier ones. No later amendment was found, but the customer's bank must confirm. The limit is a dated rule, not a fixed number in code.

No Bank of Ghana rule specific to letters of credit was found. Ask the bank.

## 3. What the products do

| Product | Best idea | Limit found |
|---|---|---|
| Dynamics 365 Finance | Letter of credit starts from the purchase order; facility limit and balance; amendment when the order price changes ([steps][2]); bank charges can be allocated to order lines ([steps][3]) | The opened pages do not mention quality results. User must re-fetch and amend by hand after a price change |
| SAP S/4HANA | A Trade Finance module for letters of credit and guarantees (partner article, [source][4]) | SAP's own page did not load, so details are unverified |
| ERPNext | Guarantee record with margin, charges and validity dates ([fields][5]) | The guarantee's own code makes no accounting entry ([code][6]) |
| Business Central | Search results listed a paid partner app | Page refused access; not verified |
| Odoo | Loans with schedule, interest and split of short and long term ([page][7]) | No letter-of-credit page found |
| Dynamics 365 leasing | Full IFRS 16 life: start, monthly entries, change, impairment, end ([page][8]) | Described as an advanced capability; too heavy for a few simple leases (judgement) |

## 4. Letter of credit design

### 4.1 Record

One record per letter of credit: bank, facility, number, type (sight or deferred), currency, amount, tolerance, latest shipment date, expiry, documents needed, margin, charges, linked orders and shipments, amendments and status.

**States:** Draft → Approved → Applied → Issued → Amended → Documents received → Accepted or Refused → Paid → Closed. Expired and Cancelled are also end states. Every state keeps its date, person and evidence.

### 4.2 Rules

1. Total drawings cannot exceed the credit amount plus any stated tolerance.
2. Facility use = open letters of credit + unpaid acceptances + bank-financed amounts. The page warns before the limit is reached.
3. A change to price, quantity or date on a linked order shows "Amendment needed". The old terms stay valid until the bank confirms.
4. Alerts run before latest shipment date, expiry, document reply date and repayment date.
5. When documents arrive, the user compares them with the credit. Differences are listed. The bank's reply time is short; confirm the exact number of banking days with the bank.
6. Accepting documents with differences needs a named approver, because it gives up a protection.
7. A payment under a letter of credit is never treated as proof that goods passed QA.
8. If QA later rejects goods, ORYX proposes a claim for the rejected quantity and its share of import cost. Finance decides how much can be recovered.
9. Bank charges are split into those linked to one import and general facility fees. The first may join landed cost, subject to the accountant. The second is an expense.
10. Closing returns unused margin and releases the facility.

### 4.3 Same design, other payment methods

| Method | Main risk | ORYX check |
|---|---|---|
| Letter of credit | Paid on documents before QA | Claim on rejection; expiry alerts |
| Import collection | Goods held until payment | Port charges running while documents wait |
| Advance payment | Paid, goods never arrive | Limit, 90/180-day deadline, advance shown as an asset |
| Open account | Late payment to supplier | Due date and matching |

ORYX already records arrival, free time and the date demurrage starts. Joining those dates to the document date shows the daily cost of a late payment.

## 5. Worked examples

USD, tax left out. Checked by script; each balances.

**A. Paid at sight.** Credit 50,000; margin 20%; bank charge 500; goods shipped 48,000.

| Step | Debit | Credit |
|---|---|---|
| Margin paid | Margin deposit 10,000 | Bank 10,000 |
| Charge | Import cost 500 | Bank 500 |
| Control of goods passes | Goods in transit 48,000 | Supplier 48,000 |
| Bank pays supplier | Supplier 48,000 | Margin deposit 10,000; bank 38,000 |
| Charge joins goods | Goods in transit 500 | Import cost 500 |
| Goods arrive | Quarantine stock 48,500 | Goods in transit 48,500 |

**B. Bank pays, company repays in 90 days** at 9% a year on a 360-day year. Interest is 1,080. The company repays 49,080: margin 10,000 and bank 39,080. Between those dates the balance is shown as bank finance, unless the accountant decides otherwise.

**C. QA rejects 10% after payment in A.** Goods worth 4,800 and import cost of 50 leave quarantine stock. Of this, 4,800 is a supplier claim if the contract supports it. The 50 is claimed only if the supplier agreed to pay such costs; otherwise it is a quality loss.

When control passes depends on the contract and delivery terms, not on the letter of credit.

## 6. Accounting points for the accountant

- **Trade payable or borrowing?** A BDO article on supplier finance lists signs of borrowing, such as a much longer repayment period or security given to the bank ([source][9]).
- **Extra disclosure.** IAS 7 paragraphs 44F–44H require disclosure of supplier finance arrangements. Paragraph 44G excludes letters of credit used only as guarantees ([IAS 7][10]). A bank-financed credit with later repayment may fall inside.
- **Margin deposit.** Whether it counts as cash depends on its terms. Default: show it on its own line, outside free cash.
- **Open letters of credit** not yet drawn are commitments. They appear in the commitments report and cash forecast, not as a payable.

## 7. Loans

**Record:** lender, facility, currency, amount, dates, fixed or variable rate, fees, security, repayment schedule and promises made to the bank.

1. The schedule is imported from the bank or calculated. The bank's statement decides the amount paid.
2. Interest is accrued each month, even when payment is quarterly.
3. Amounts due within 12 months are shown separately, subject to the accountant's rules on bank conditions.
4. A rate change creates a new schedule from its date. Old months stay.
5. Loans in another currency are revalued at each close. In a USD ledger this applies to **GHS** loans.
6. Bank promises, such as minimum ratios, have a formula, test date and owner. The system calculates and warns before the test date.
7. Interest on building a large asset may join its cost while work continues ([IAS 23][11]).
8. Ghana limits the deduction of some financial costs ([Act 896, section 16][12]). Interest and other finance costs therefore need separate labels.
9. Loans from related companies carry a related-party mark (F16).

## 8. Leases

- Under [IFRS 16][13] most leases put an asset and a debt on the balance sheet. A company may choose to expense leases of 12 months or less, and leases of low-value items. A lease with a purchase option is not a short lease.
- **Example D.** Three yearly payments of 10,000 in arrears at 10%:

| Year | Opening debt | Interest | Payment | Closing debt |
|---|---:|---:|---:|---:|
| 1 | 24,868.52 | 2,486.85 | 10,000.00 | 17,355.37 |
| 2 | 17,355.37 | 1,735.54 | 10,000.00 | 9,090.91 |
| 3 | 9,090.91 | 909.09 | 10,000.00 | 0.00 |

Yearly depreciation is 8,289.51. The last year takes the one-cent rounding.

- A GHS rent in a USD ledger creates exchange differences on the debt, but the asset stays at its first USD value.
- Start small: a lease list, a yes/no test for each contract, the schedule, monthly entries, change and end. The first version needs no large leasing product.

## 9. Tests

| ID | Test | Pass |
|---|---|---|
| TF1 | Example A through normal screens | Balances match |
| TF2 | Drawing above the credit plus tolerance | Refused |
| TF3 | Order price changed after issue | "Amendment needed" shown; old terms stay |
| TF4 | QA rejects 10% after bank payment | Claim proposed once; payment history unchanged |
| TF5 | Advance above the dated limit | Stopped, with the rule shown |
| TF6 | Advance reaches day 90 without clearing papers | Owner alerted beforehand; item overdue on the day |
| TF7 | Same bank advice imported twice | One entry |
| TF8 | Expired unused credit | Margin and facility released after bank evidence |
| TF9 | Example B, with month end on day 30 | 360 interest accrued |
| TF10 | Loan rate changes mid-term | Closed months unchanged |
| TF11 | Example D | Table matched to the cent |
| TF12 | User without the approve key accepts document differences | Refused, nothing changes |

## 10. Permission tasks

Separate keys for each task: view, prepare, approve and amend a letter of credit; accept document differences; manage bank facilities; view, prepare and approve loans; view, prepare and approve leases. Key names are fixed when building starts.

## 11. Questions

| ID | Ask | Of |
|---|---|---|
| T01 | Which payment methods are used, and what share of imports uses each? | Customer |
| T02 | What margin, charges and facility limits does each bank set? | Customer |
| T03 | Does the bank finance imports after paying the supplier? For how long? | Customer |
| T04 | Do contracts let the company claim rejected goods and import cost after payment? | Customer |
| T05 | Is any newer advance-payment or letter-of-credit rule in force? | Bank |
| T06 | Trade payable or borrowing for bank-financed imports? | Accountant |
| T07 | May we see one closed letter-of-credit file, with private details removed? | Customer |
| T08 | List of loans, leases, rates and bank conditions | Customer |

## 12. Limits

Public pages, source code and standards were read. No product or bank portal was tested. SAP and BDO points are secondary. The bank document rules (UCP 600) were not opened because they are sold by their publisher; the bank must confirm them.

[1]: https://www.bog.gov.gh/wp-content/uploads/2024/06/AMENDMENTS-TO-THE-RULES-ON-ADVANCE-PAYMENTS-FOR-IMPORTS-OF-GOODS-AND-SERVICES.pdf
[2]: https://learn.microsoft.com/en-us/dynamics365/finance/cash-bank-management/tasks/import-letter-credit
[3]: https://learn.microsoft.com/en-us/dynamics365/finance/localizations/apac/apac-sau-allocate-bank-document-charges-shipment
[4]: https://www.consilio-gmbh.de/en/trendblog/letters-of-credit-in-international-trade-how-sap-s-4hana-trade-finance-supports-companies
[5]: https://github.com/frappe/erpnext/blob/develop/erpnext/accounts/doctype/bank_guarantee/bank_guarantee.json
[6]: https://github.com/frappe/erpnext/blob/develop/erpnext/accounts/doctype/bank_guarantee/bank_guarantee.py
[7]: https://www.odoo.com/documentation/19.0/applications/finance/accounting/bank/loans.html
[8]: https://learn.microsoft.com/en-us/dynamics365/finance/asset-leasing/asset-leasing-quick-start
[9]: https://www.bdo.com.au/en-au/content/accounting-news/accounting-news-april-2021/reverse-factoring-supply-chains
[10]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias7.html
[11]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias23.html
[12]: https://www.brr.gov.gh/acc/registry/docs/TAX%20896-INCOME%20TAX%20ACT,%202015%20(ACT%20896)%20AS%20AMENDED%20BY%20ACTS%20902,%20907,%20915,%20924,%20941,%20956,%20967%20AND%20973.pdf
[13]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifrs16.html
