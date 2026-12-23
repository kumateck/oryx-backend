# FIN-R15 — Company income tax and deferred tax

Date: 2026-12-23. Covers the income tax part of F15 in [FIN-PLAN-02](FIN-PLAN-02-complete-module.md). Purchase, sales and withholding tax are in [Annex E](FIN-R01-E-tax-market-migration.md). Source read at `42c25fa2`. Research only. **This is not tax advice.** A Ghana tax adviser must approve every rate and rule before use.

## 1. Short answer

- ORYX calculates payroll tax only. No company income tax or deferred tax was found.
- ORYX should **prepare** the tax working paper and the entries. A qualified person approves and files. ORYX does not decide the law.
- Tax is not profit × 25%. Rates can differ by **export, factory location and type of income**, so profit must be split with proof.
- One point may be worth a lot to a medicine exporter: the Act lists "locally manufactured goods" among the exports taxed at **8%** instead of 25%. Whether medicines qualify, and how profit is split, is a question for the adviser.
- **The law is about to change.** The review of the Income Tax Act is finished and a new Bill is being drafted. Every rule must be dated data, never code.
- If books are in USD but tax is worked out in cedis, a change in the exchange rate creates **deferred tax on factory assets**. Many spreadsheets miss this (judgement).

## 2. Ghana rules the design must handle

"Act" is Act 896 as read in a consolidated copy on file. That copy is older than some changes, so each row needs a current check.

| Topic | Position found | Source |
|---|---|---|
| General rate | 25% of chargeable income | [PwC, October 2026][1] |
| Export of non-traditional goods | 8%. The Act's list includes locally manufactured goods | Act, First Schedule, paragraph 3; [PwC][1] |
| Factory location | Regional capitals other than Accra and Tema 18.75%; elsewhere outside them 12.5% | Act, same paragraph; [law-school guide][2] |
| Growth and Sustainability Levy | 2.5% of **profit before tax** for companies outside the special groups, 2023–2028; paid each quarter; not deductible | [Levy text][3]; [PwC][1] |
| Five loss years in a row | Taxed on at least 5% of turnover, with exceptions | [PwC][1] |
| Payments in the year | Estimate, then four instalments | Act, sections 121–122; [PwC][4] |
| Return and final payment | Four months after year end | Act, section 124; [PwC][4] |
| Depreciation | Not deductible; capital allowance instead. It must be taken in its year and cannot be delayed | Act, section 14; [PwC][5] |
| Closing stock | Lower of cost and market value | Act, section 11 |
| Repairs to assets | Limited to 5% of the pool's closing value; the excess is added to the pool | Act, section 12 |
| Research and development | May be deducted even if it is of a capital nature | Act, section 13 |
| Finance costs other than interest | Limited; the excess is carried for five years | Act, section 16 |
| Loans from foreign owners | Interest and exchange loss are limited above three parts debt to one part equity, where the test is met | Act, section 33 |
| Bad debt | Needs proof that reasonable steps were taken | [PwC][5] |
| Unrealised exchange loss, or loss on dealings with residents | Not deductible | [PwC][5] |

### 2.1 Differences between sources

| ID | Difference | Action |
|---|---|---|
| N1 | The copy of the Act gives five years to carry losses for priority sectors and **three** for others. PwC and the law-school guide say **five for all** | The newer sources point to a later change. Get the amending Act |
| N2 | Section 25 of the Act follows accounting rules for financial instruments. PwC says unrealised exchange losses are not allowed | Ask which rule covers supplier balances and loans in foreign currency |
| N3 | Location rates may depend on where production happens, not where the office is | Ask how a company with several sites splits profit |

### 2.2 Changes on the way

From KPMG's summary of the 2027 budget ([source][13]). These are plans until they become law.

| Change | Effect on ORYX |
|---|---|
| A new Income Tax Bill will replace or rewrite Act 896; new regulations are planned for 2027 | Two sets of rules must work side by side, chosen by the date of the tax year |
| Faster depreciation over two years for some assets under the 24-Hour Economy Programme | Asset pools need a special class with approval proof |
| One-year delay in import taxes on some machinery and inputs for the same programme | A tax debt with a due date; the cost is recorded at import |

ORYX can load a planned law as a **test version** and show its effect on the year. It cannot be used for a real entry until it is law and approved.

## 3. Accounting rules (IAS 12)

| Rule | Paragraph in [IAS 12][6] |
|---|---|
| Record a deferred tax debt on nearly all taxable differences | 15 |
| Record a deferred tax asset only when future profit is probable | 24, 34 |
| Books in one currency and tax in another create a difference on assets such as machines and stock | 41 |
| Use rates that are law, or nearly law, at the year end | 46, 47 |
| Do not discount deferred tax | 53 |
| Set off only when legal conditions are met | 74 |
| Explain why the tax charge differs from profit × rate | 81(c) |

For a doubtful tax position, [IFRIC 23][7] asks whether the tax office will probably accept it. ORYX keeps the question, amount, evidence and decision.

The levy is based on profit. The accountant decides if it falls under IAS 12. ORYX shows it on its own line either way.

## 4. What leading products do

| Product | What was seen | Lesson |
|---|---|---|
| Oracle | Presents tax provision as part of a planning and close suite ([source][8]) | Link tax to the close |
| SAP | Partner tools add the tax calculation: ONESOURCE connects trial balances and tax entries ([source][9]); Deloitte offers a model for current and deferred tax ([source][10]) | In these examples the tax work sits in an added tool |
| Business Central | Several depreciation books for each asset ([source][11]) | Needed for tax assets; not a tax calculation by itself |
| Odoo | Tax return workflow ([source][12]) | A clear checklist is easy to follow |

No product page opened here showed a ready Ghana income tax calculation. That is a limit of this review, not proof that none exists.

## 5. How ORYX should work

### 5.1 Tax label on accounts

Each account has a tax treatment from a date: allowed, not allowed, partly allowed, only when paid, only when realised, replaced by capital allowance, or needs review. A single entry can be changed with reason and proof. New accounts start as "needs review".

### 5.2 The working paper

1. Start from the **approved** profit for the period. A later change marks the paper as out of date.
2. Add and remove differences. Every line opens to its entries.
3. Take capital allowance from the tax asset pools (F11).
4. Split income: local, export, by factory, other. Store the method and proof.
5. Use old losses in order, by year and type, with the expiry date.
6. Apply the dated rate to each part.
7. Take off instalments and tax withheld by customers. Only certificates **on file** count as proven.
8. Show tax due, the levy, deferred tax and the explanation of the rate.
9. Preparer → reviewer → adviser → approved. Then ORYX proposes the entry.

### 5.3 Export proof

ORYX already holds customers, invoices, packing lists and shipping records. For each export line it can link the invoice, waybill, destination and payment. A sale with missing proof stays at the general rate and is listed with its possible value.

### 5.4 During the year

- Quarterly estimate from actual result plus forecast (F13).
- Warning if the estimate is far from the likely result.
- One calendar: instalments, levy, return and transfer-pricing return.

### 5.5 Differences that matter in pharma

| Item | In the books | Possible tax effect |
|---|---|---|
| Expired or rejected stock | Loss when found | May need proof of destruction before it is allowed |
| Provision for slow stock | Loss now | May be allowed later or on another basis |
| Research and development | Expense or asset | Deduction may come earlier than in the books |
| Factory equipment | Depreciation over its life | Allowance is often faster |
| Expected credit loss | Provision now | Allowed only when bad-debt rules are met |
| Profit inside the group | Removed in the group report | Deferred tax ([FIN-R14](FIN-R14-group-companies.md)) |

## 6. Example O — tax for one year

All at 25%. USD for easy reading. At the start of the year, books and tax values are equal.

| | Amount |
|---|---:|
| Profit before tax | 1,000,000 |
| Add depreciation | 200,000 |
| Less capital allowance | −300,000 |
| Add stock provision not yet allowed | 40,000 |
| Add unrealised exchange loss | 30,000 |
| Add gift that is never allowed | 10,000 |
| **Chargeable income** | **980,000** |
| Income tax at 25% | 245,000 |

**Deferred tax:** (100,000 extra allowance − 40,000 − 30,000) × 25% = **7,500**.

| Why is the charge not 25%? | Amount |
|---|---:|
| 1,000,000 × 25% | 250,000 |
| Gift never allowed: 10,000 × 25% | 2,500 |
| **Income tax charge** (245,000 + 7,500) | **252,500** |
| Levy: 1,000,000 × 2.5% | 25,000 |
| **Total** | **277,500 (27.75%)** |

With instalments of 180,000 and proven certificates of 60,000, income tax still to pay is **5,000**.

## 7. Example P — part of the income is export

If 200,000 of the 980,000 is approved as export income at 8%:

780,000 × 25% + 200,000 × 8% = 195,000 + 16,000 = **211,000**, not 245,000. The difference is 34,000. This shows the size of the question. It is not a claim that the relief applies.

## 8. Example Q — USD books, cedi tax

A machine costs USD 100,000 when the rate is 12. Tax cost is GHS 1,200,000. After one year: book value USD 90,000; tax value after 30% allowance GHS 840,000; closing rate 13.

| | USD |
|---|---:|
| Book value | 90,000.00 |
| Tax value: 840,000 ÷ 13 | 64,615.38 |
| Difference | 25,384.62 |
| **Deferred tax at 25%** | **6,346.15** |
| Of which from faster allowance: (90,000 − 70,000) × 25% | 5,000.00 |
| Of which from the exchange rate only | 1,346.15 |

If the tax office has approved USD records, the last part may not arise. This makes Q15 (the USD approval) important.

## 9. Easy for a new company

- The country pack brings labels, rates, dates and the calendar, each with its legal source and approver.
- A small company sees six steps with plain names, not tax codes.
- First year: enter opening tax values, unused losses and instalments from the last filed return, with the return attached.
- If the country pack does not cover a case, ORYX says "needs adviser". It never guesses.

**Where ORYX can lead:** proof for export income, stock destruction and customer certificates comes from the real operating records, not from papers collected months later.

## 10. Tests

| ID | Test | Pass |
|---|---|---|
| IT1 | Example O | 245,000; 7,500; 25,000; 5,000 to pay |
| IT2 | Example P | 211,000 |
| IT3 | Example Q | 6,346.15 = 5,000.00 + 1,346.15 |
| IT4 | Rate changes in the next year, law passed before year end | Current tax old rate; deferred tax new rate |
| IT5 | Export invoice without shipping proof | General rate; listed |
| IT6 | Loss from year 1, five-year rule, used in year 7 | Refused; expiry shown |
| IT7 | Five loss years, then a sixth | Minimum tax warning; adviser decides |
| IT8 | Entry posted after the paper is approved | Paper marked out of date |
| IT9 | New account without a tax label | Paper cannot be approved |
| IT10 | Customer withheld tax, no certificate | Shown as unproven, not taken off |
| IT11 | Deferred tax asset on a loss with no forecast profit | Needs a written reason; else not recorded |
| IT12 | Levy | Not deducted from chargeable income |
| IT13 | Preparer tries to approve | Refused |
| IT14 | Expired stock destroyed with QA record | Proof linked to the deduction |
| IT15 | Company in another country pack | No Ghana rate used |
| IT16 | New law loaded as a test version | Effect shown; real entry refused |
| IT17 | Old year corrected after the new law starts | Old rules used |

## 11. Permission tasks

Separate keys: view tax papers; prepare; review; approve; set tax labels; change one entry's label; enter opening tax values; record adviser approval; manage rates; approve rates; record filing and payment proof.

## 12. Questions

| ID | Ask | Of |
|---|---|---|
| I01 | Do medicine exports qualify for the 8% rate, and how is their profit calculated? | Tax adviser |
| I02 | Where is each factory, and is a location rate used today? | Customer, adviser |
| I03 | Is there a tax holiday, free-zone status or other approval? | Customer |
| I04 | May we see last year's return and tax calculation, with private data removed? | Customer |
| I05 | Are there unused losses or tax credits? | Customer |
| I06 | Is income tax worked out in cedis or USD? | Adviser |
| I07 | When is expired stock allowed, and what proof is needed? | Adviser |
| I08 | Does the levy follow IAS 12 in the accounts? | Accountant |
| I09 | Which amending Acts since 2017 affect these rows? | Adviser |

## 13. Limits

The Act was read from an older consolidated copy, not the official gazette. PwC and the law-school guide are summaries. The 2027 plans come from one adviser's summary; the new Bill was not seen. International minimum tax and very high inflation rules (IAS 29) are not designed here. No product was tested. All example amounts are invented.

[1]: https://taxsummaries.pwc.com/ghana/corporate/taxes-on-corporate-income
[2]: https://www.taxlawgh.com/ghana-corporate-income-tax
[3]: https://www.taxlawgh.com/ghana-growth-sustainability-levy
[4]: https://taxsummaries.pwc.com/ghana/corporate/tax-administration
[5]: https://taxsummaries.pwc.com/ghana/corporate/deductions
[6]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias12.html
[7]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifric23.html
[8]: https://www.oracle.com/performance-management/tax-reporting/
[9]: https://www.thomsonreuters.com/content/dam/ewp-m/documents/tax/en/pdf/brochures/onesource-tax-provision-brochure.pdf
[10]: https://www.deloitte.com/nl/en/services/tax/services/deloittes-sap-papm-tax-provisioning-accelerator.html
[11]: https://learn.microsoft.com/en-us/dynamics365/business-central/fa-how-setup-depreciation
[12]: https://www.odoo.com/documentation/19.0/applications/finance/accounting/reporting/tax_returns.html
[13]: https://assets.kpmg.com/content/dam/kpmgsites/gh/pdf/2026-2027/KPMG%20UNDP%202027%20Budget%20Highlights.pdf
