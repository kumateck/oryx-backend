# FIN-R16 — Payroll entries, data in and out, supplier rebates

Date: 2026-12-23. Covers F14, F20 and the rebate part of F03 in [FIN-PLAN-02](FIN-PLAN-02-complete-module.md). Source read at `110ef133`. Research only; nothing was built or run. A payroll adviser and the accountant confirm rates, dates and treatments.

## 1. Short answer

- **Payroll:** ORYX already calculates pay, tax and pensions with good controls. Nothing goes to finance yet. ORYX should create one balanced entry for each approved run, by department, with no names.
- **Data:** ORYX has two good import patterns to copy: the opening stock draft and the attendance upload. Older imports work differently. Finance needs one standard for all.
- **Rebates:** a supplier rebate is not income. It lowers the cost of the stock bought, so it must follow the batches into sales.

## 2. Payroll entries (F14)

### 2.1 What ORYX has

| ID | Fact | Evidence | Effect |
|---|---|---|---|
| J01 | A payslip holds pay, employee and employer pension, tax, other deductions and net pay | `Payslip.cs` | Enough for the entry |
| J02 | A payslip holds no department | `Payslip.cs` | If someone moves, an old month could change. Save the department on the payslip |
| J03 | A run holds no currency; amounts round to the pesewa | `PayrollRun.cs`; `docs/payroll.md` | Pay is in cedis; USD books need a rate |
| J04 | A run cannot be approved automatically, and needs a workflow | `docs/hr-approvals-and-dates.md` | A safe point to create the entry |
| J05 | An approved run can still be cancelled until it is marked "Processed" | `PayrollRepository.Runs.cs` | Finance must reverse, never delete |
| J06 | "Processed" is a status set by a person. It is not proof of payment | Same file | Payment must be matched with the bank |
| J07 | Loan repayment and advance are deduction types; no loan account with a balance was found | `PayrollDeduction.cs` | A loan could be deducted too often or too little |
| J08 | Not covered today: finance entry, employer Tier 3, leave owed | `docs/payroll.md` | Section 2.4 |

### 2.2 Leading products

| Product | Strong point | Caution | ORYX answer |
|---|---|---|---|
| ERPNext | One payroll entry makes the slips, the cost entry and the bank entry ([source][1]) | The guide shows one cost centre chosen for the entry | Split by saved department |
| Odoo | Draft entry is checked, then posted, before payment ([source][2]) | Warns that edits should be checked with accounting | Keep the check; block edits to calculated figures |

### 2.3 Rules

1. An approved run creates **one draft entry**. Finance checks and posts it. The same run can never post twice.
2. Finance sees totals by department and pay type. A department with very few people is joined with another in reports, so one person's pay cannot be guessed.
3. Pay cost goes to: production labour, production overhead, quality, stores, sales, administration, or projects.
4. Production labour enters a clearing account. Batches take labour by approved hours ([FIN-R07](FIN-R07-batch-costing.md)). What is left is explained: idle time, rate or overtime.
5. Each debt has its own account: net pay, income tax, first-tier pension, second-tier pension, third-tier pension, union, loans.
6. Cancelling an approved run creates a reversing entry. A posted and paid run is corrected in the next run.
7. The payment list equals net pay on the posted entry. Changed bank details need a separate check before payment.
8. The bank statement closes the net pay debt. Failed payments stay open by reference, not by name.

**Due dates (Ghana):** income tax return and payment by the 15th of the next month ([GRA][3]; [PwC][4]). First-tier pension within 14 days after month end ([SSNIT][5]). SSNIT gives 5.5% from the worker and 13% from the employer; 13.5% goes to SSNIT and 5% to the second tier. The second-tier due date was not confirmed.

### 2.4 Month-end and loans

- **Leave owed:** staff who can carry leave forward create a debt as they work ([IAS 19][6], paragraph 13). ORYX has the leave record; finance needs only the total by department.
- **Bonus:** recorded when there is a real obligation and a good estimate (paragraph 19).
- **Pension contributions** to a fund with a fixed rate are an expense and a debt when the work is done (paragraph 51).
- **End-of-service pay** promised by contract may need a specialist calculation. Ask first.
- **Staff loan:** amount, date, repayments, balance, approval, and what happens when the person leaves. Payroll takes the lower of the instalment and the balance.

### 2.5 Example R — one month

GHS. Basic 80,000; allowances 15,000; overtime 5,000. Income tax of 14,000 is a given figure.

| Account | Debit | Credit |
|---|---:|---:|
| Production labour (60%) | 66,240 | |
| Quality (20%) | 22,080 | |
| Administration (20%) | 22,080 | |
| Net pay owed | | 79,100 |
| Income tax owed | | 14,000 |
| First-tier pension: 13.5% × 80,000 | | 10,800 |
| Second-tier pension: 5% × 80,000 | | 4,000 |
| Staff loans | | 2,000 |
| Union | | 500 |
| **Total** | **110,400** | **110,400** |

Cost = 100,000 gross + 10,400 employer pension. In USD books at 12.5, cost is **8,832.00**. If net pay is paid when the rate is 13, the bank pays USD 6,084.62 against a debt of 6,328.00. The **243.38** is an exchange gain, not lower pay.

## 3. Data in and out (F20)

### 3.1 What ORYX has

| ID | Fact | Evidence |
|---|---|---|
| D01 | Opening stock: a saved draft, checks, correction, recheck, separate approval right, all posted together | `docs/opening-balance-drafts.md` |
| D02 | The same person may correct and approve that draft | Same file |
| D03 | Attendance: good rows saved, bad rows returned with a reason; the same file twice changes nothing | `docs/attendance-import-and-reports.md` |
| D04 | At least ten other upload actions exist, each with its own code | `API/Controllers` search |
| D07 | The product import skips rows with no code or an existing code, and leaves an unknown category or unit empty, without telling the user. The staff import saves an unknown staff type as Casual | `ProductRepository.cs`, `EmployeeRepository.cs` import methods |
| D05 | A repeat-protection key exists for formulas; none was found for finance actions | `FormulaExecutionFactory.cs` |
| D06 | Spreadsheet and messaging tools, API version and rate limits are already in place | `API/Program.cs`; project files |

### 3.2 Leading products

| Product | Strong point | Caution | ORYX answer |
|---|---|---|---|
| Dynamics 365 | Holding area before the real tables, packages of many files, history ([source][7]); scheduled exchange with a queue and confirmation ([source][8]) | Import can continue with only the good rows. Useful for lists, dangerous for accounts (judgement) | Two modes, chosen by type of data |
| Odoo | "Test" before import; stable outside ID for updates ([source][9]) | The person must remember to test (judgement) | The test cannot be skipped |

### 3.3 One standard for every import

1. **Template** with sample rows, plain column names, allowed values and version.
2. **Upload** makes a draft only. The original file, its fingerprint, sender and time are kept.
3. **Check** all rows. Each error gives row, column, value, reason and how to fix it. A file of errors can be downloaded, corrected and loaded again.
4. **Match** outside codes to ORYX codes. A saved match can be used next time. ORYX may suggest a match but never accepts it alone.
5. **Preview:** new, changed, unchanged, refused; plus totals of rows, quantity, debit and credit.
6. **Approve** by another person for balances, bank details, prices and tax.
7. **Post:**
   - *Accounts, balances, stock value:* all or nothing.
   - *Lists such as customers:* good rows may go in; bad rows stay in the draft and are counted.
8. **Repeat:** the same file or outside number does not post twice. A changed file with the same number is stopped for review.
9. **Undo** an accounting import by a linked reversal. Never delete.
10. **Safety:** size limit, file type check, no macros run, and text starting like a formula is made harmless on export.

### 3.4 Standard for connections

- Documented and versioned. Old versions have an end date.
- Each outside system has its own account, limited rights per company, and a secret that can be changed.
- Every "create" call carries a unique key. A repeat with the same key returns the first answer. This is a known pattern ([Stripe][10]).
- Errors use one shape: code, plain message, field ([RFC 9457][11]).
- Outgoing messages wait in a queue, are tried again, and show as waiting, sent, accepted or refused.
- A daily count and total is compared on both sides.
- Connections: bank files, electronic invoices, exchange rates, Tally, reporting tools.

### 3.5 The customer's data belongs to the customer

Export everything at any time: accounts, entries, open bills, stock by batch, assets, attachments and history, in common formats with a description. An auditor gets a read-only package. Each export is recorded. Pay and bank data need their own rights.

### 3.6 Tally

Bring in: accounts, customers, suppliers, open bills one by one, stock by batch, assets, bank items not yet cleared, and balances. Old entries stay in a searchable read-only archive. Total by total must match, or the difference is named and signed. See [Annex E](FIN-R01-E-tax-market-migration.md) for Tally's export options.

## 4. Supplier rebates (F03)

### 4.1 What ORYX has

Supplier price agreements hold price, unit, currency, dates and approval. They hold **no** target, quantity steps or rebate. No supplier rebate record was found.

### 4.2 Rule

- Rebates and discounts on goods reduce the purchase cost ([IAS 2][12], paragraph 11).
- A payment that truly refunds selling costs is not taken off stock cost (IFRIC discussion of November 2004, shown in the same document).
- Before a yearly target is reached, the accountant decides if the rebate is probable enough to record. The decision and its proof are saved.

### 4.3 Leading product

Dynamics 365 handles rebate agreements, qualifying orders, claims and expected amounts ([source][13]). In this review, no page was read that shows a late rebate split between stock and sold batches. ORYX can do this because it already follows late import costs by batch.

### 4.4 Rules for ORYX

1. **Agreement:** supplier, items, period, target by quantity or value, steps, on purchases or paid bills, currency, how it is paid.
2. **Progress:** bought, accepted by QA, returned, and how much is needed to reach the next step. This never pressures a user to buy: expiry and need are shown beside it.
3. **Expected amount** recorded only after approval.
4. **Claim → credit note → received.** A difference needs a reason.
5. **Split** the final amount by where the goods are now: material, open batches, finished stock, sold, wasted.
6. Rejected or returned goods do not count.
7. **Free goods** as a rebate keep their batch, expiry and QA steps; the cost is shared over all goods received.
8. The approved price and FIN-D001 schedules do not change. The rebate is a separate line.

### 4.5 Example S

10,000 kg bought at USD 5 = 50,000. The target is reached: rebate 4% = 2,000.

| Where the material is now | Kilograms | Share of rebate |
|---|---:|---:|
| Material store | 2,000 | 400 |
| Finished stock not sold | 1,000 | 200 |
| Sold | 7,000 | 1,400 |
| **Total** | **10,000** | **2,000** |

Real cost is 4.80 per kg. Recording all 2,000 as income would raise profit by 600 too early.

## 5. Tests

| ID | Test | Pass |
|---|---|---|
| PY1 | Example R | 110,400 on both sides |
| PY2 | Net pay paid at 13 | Exchange gain 243.38 |
| PY3 | Run approved, posted, then cancelled | Reversing entry; both kept |
| PY4 | Same run sent to finance twice | One entry |
| PY5 | Person moves department after the run | Old month unchanged |
| PY6 | Finance user opens the entry | Totals only; no name or single pay |
| PY7 | Loan balance 300, instalment 500 | 300 taken; loan closed |
| PY8 | Payment list differs from net pay | Payment stopped |
| DI1 | Balance file of 1,000 rows with 3 errors | Nothing posted; 3 rows explained |
| DI2 | Customer file of 1,000 rows with 3 errors | 997 in; 3 kept in draft; count shown |
| DI3 | Same file loaded twice | No second entry |
| DI4 | Same number, different amount | Stopped for review |
| DI5 | Connection drops after sending | Repeat gives the first answer |
| DI6 | Import by a user of company A for company B | Refused |
| DI7 | Exported text begins with "=" | Opens as text |
| DI8 | Full export loaded into an empty practice company | Balances match |
| RB1 | Example S | 400 + 200 + 1,400 = 2,000 |
| RB2 | Material rejected by QA | Not counted to the target |
| RB3 | Target missed after an amount was recorded | Reversed by the same batch path |
| RB4 | Protected cost schedule before and after | Identical |

## 6. Permission tasks

Separate keys: view payroll entry; post it; reverse it; map pay types to accounts; view staff loans; approve a loan; upload each finance import type; correct; approve; post; undo; manage connections; export finance data; export bank data; manage rebate agreements; approve them; approve an expected rebate; record a claim.

## 7. Changes needed in ORYX first

These are proposals, not released work:

1. Department, cost type and company saved on each payslip.
2. Staff loan record with balance.
3. One shared import service, starting from the opening stock pattern, with approval by a different person for finance data.
4. Repeat protection on finance actions.
5. Rebate terms linked to supplier agreements.
6. Older imports report every skipped row and unknown value (D07).

Items 1 and 2 touch the HR programme and must follow its plan.

## 8. Questions

| ID | Ask | Of |
|---|---|---|
| Y01 | Is anyone paid in USD or another currency? | HR |
| Y02 | Which departments are direct production labour? | Production, Finance |
| Y03 | Is there end-of-service pay or another long-term promise? | HR |
| Y04 | How many staff loans are open, and on what terms? | HR |
| Y05 | What is the due date for second-tier pension? | Payroll adviser |
| Y06 | Which Tally version and which data must move? | Customer |
| Y07 | Which banks accept payment files, and in what format? | Customer |
| Y08 | Which suppliers give rebates, targets or free goods? | Purchasing |

## 9. Limits

No product was tested. Payroll examples do not check the income tax bands. ORYX import code was searched, not fully reviewed. SAP, Oracle and Business Central were not read for these three topics. All amounts are invented.

[1]: https://docs.frappe.io/hr/payroll-entry
[2]: https://www.odoo.com/documentation/19.0/applications/hr/payroll/payslips.html
[3]: https://gra.gov.gh/domestic-tax/tax-types/paye/
[4]: https://taxsummaries.pwc.com/ghana/individual/tax-administration
[5]: https://www.ssnit.org.gh/faq/
[6]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias19.html
[7]: https://learn.microsoft.com/en-us/dynamics365/fin-ops-core/dev-itpro/data-entities/data-entities-data-packages
[8]: https://learn.microsoft.com/en-us/dynamics365/fin-ops-core/dev-itpro/data-entities/recurring-integrations
[9]: https://www.odoo.com/documentation/19.0/applications/essentials/export_import_data.html
[10]: https://docs.stripe.com/api/idempotent_requests
[11]: https://www.rfc-editor.org/rfc/rfc9457.html
[12]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias2.html
[13]: https://learn.microsoft.com/en-us/dynamics365/supply-chain/procurement/vendor-rebates
