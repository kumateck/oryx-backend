# FIN-R10 (part) — Staff expenses, assets and capital projects

Date: 2026-12-23. Covers F04, F11 and F12 of [FIN-PLAN-02](FIN-PLAN-02-complete-module.md). Payroll entries (F14) and budgets (F13) are not covered here. Research only.

## 1. Short answer

- **Staff money** needs one balance per person: advances, claims and repayments together. ORYX payroll can deduct a loan or salary advance today, but it stores no loan balance.
- **An asset is more than a cost.** For a medicine factory it is also a machine with a qualification record. ORYX can lead by joining the two.
- **Ghana tax uses its own asset book.** Factory machinery, computers and buildings follow different classes and rates from the accounts.
- **Validation cost** needs a clear rule: testing that a machine works can be part of its cost; staff training is not.

## 2. What ORYX has

| Need | Today |
|---|---|
| Staff loan or advance | A payroll deduction with type, amount and dates. No amount lent and no balance found |
| Expense claim, petty cash | Not found |
| Equipment | Name, number, department, location, model, serial number, capacity. No cost |
| Repairs | Job requests linked to equipment; outside work through job orders with quotations |
| Capital project | Not found |

## 3. Staff expenses and petty cash

### 3.1 What the products do

| Product | Best idea | Limit found |
|---|---|---|
| Odoo | Upload, drop or email a receipt; approve; pay, or add to payslip ([log][1], [approve][2]) | No duplicate check described on the two pages read |
| Oracle | Finds duplicates in the same and earlier reports of that employee; auditors see them ([release note][3]) | The note describes the same employee, not two employees using one receipt |
| Dynamics 365 | Policies, per-diem rules by place and time, cash advances ([planning page][4]) | Many decisions before first use |
| Business Central | Staff balance works like a supplier balance; repay in foreign currency ([page][5]) | A bookkeeping method, not a claims process |

### 3.2 ORYX design

1. One staff balance shows advances given, claims approved, money returned and payroll deductions.
2. A new advance warns if an earlier one is overdue. Limits depend on role and purpose.
3. A claim line has date, type, amount, currency, cost centre, receipt and tax data.
4. Duplicate check across **all** staff, on supplier, date, amount, receipt number and file fingerprint. It asks a person to check; it does not accuse.
5. No one approves their own claim. A manager's claim goes higher.
6. Missing receipts need a reason and a separate limit.
7. Unspent advances are returned in cash or deducted through payroll after approval. Payroll sends back the amount actually deducted, so the balance is right.
8. A petty cash box has a fixed amount and one keeper. Cash plus receipts must always equal it. Surprise counts are recorded, and top-up equals approved receipts.
9. Claims can be made on a phone and read offline, but are not shown as "submitted" until the server accepts them.
10. Tax treatment of allowances is decided with the payroll adviser. Read the HR programme's own rules before any payroll work.

**Example E.** USD ledger. An advance of GHS 6,000 at 12.00 is 500. The person spends 5,400 and returns 600 when the rate is 12.50. Result: travel 450; cash back 48; exchange loss 2; balance zero. Spending uses the advance rate here as a working default, to be confirmed.

## 4. Fixed assets

### 4.1 What the products do

| Product | Best idea | Limit found |
|---|---|---|
| Business Central | Several depreciation books per asset; maintenance and insurance records ([books][6], [maintenance][7]) | Partner or manual step needed for qualification records (judgement) |
| Odoo | Asset models fill in defaults; depreciation planned ahead ([page][8]) | The page says a posted asset entry can be reset to draft and changed |
| SAP | Investment order collects cost in an "asset under construction" ([older page][9]) | Setup is complex (judgement) |
| ERPNext | Requires a ready-for-use date for normal assets ([code][10]) | Not tested |

### 4.2 Ghana tax book

Read in the text of the Income Tax Act as amended up to Act 973 ([copy][11]). Later changes must be checked.

| Class | Main items | Rate | Method |
|---|---|---|---|
| 1 | Computers and data equipment | 40% | Reducing balance, shared pool |
| 2 | Vehicles; **plant and machinery used in manufacturing** | 30% | Reducing balance, shared pool |
| 3 | Office furniture and equipment; anything not in another class | 20% | Reducing balance, shared pool |
| 4 | Buildings and permanent structures | 10% | Straight line, own pool |
| 5 | Intangible assets | 1 ÷ useful life | Straight line, own pool |

The copy's table prints classes 3 and 4 close together. The split above agrees with the tax authority's [own page][12] and a [tax guide][13].

Details that software often misses:

- The cost of a non-commercial road vehicle counts only up to **GHS 75,000**.
- Sale proceeds reduce the pool. Any excess over the pool is income.
- A pool left below GHS 500 is fully allowed that year.
- Classes 1–3 work by pool, not by asset. A profit on one machine in the accounts is not the tax result.
- This book is in **GHS**, from the original cost and date, even when the ledger is USD.

**Example F.** Class 2 pool opens at GHS 200,000. A machine costing GHS 1,140,000 is added and GHS 40,000 is received for an old one. Basis 1,300,000; allowance 390,000; closing 910,000.

### 4.3 ORYX design

1. One asset record linked to its equipment record. Finance owns cost and life; engineering and QA own condition and qualification.
2. At least two books: accounts and Ghana tax. More can be added.
3. Major parts with different lives are separate components.
4. Depreciation starts when the asset is **available for use**, not when paid or first used ([IAS 16][14]).
5. Lives are reviewed yearly. A change affects the future only.
6. Factory asset depreciation goes to overhead and batch cost; office depreciation does not.
7. Transfer, revaluation, impairment, disposal and loss each have their own approval and evidence.
8. A physical count by scan compares place and condition. Missing items are investigated before write-off.
9. Large spare parts may be assets; ordinary ones are stock. IAS 16 makes this distinction.
10. Posted depreciation is never edited. A correction is a new entry.
11. A change of site, status or owner shows on both the finance and equipment pages.

**The pharmaceutical lead.** The asset page shows cost, qualification status, repair cost, downtime and batches made. It can answer: "This machine cost X, was out of use Y days, and its failures affected these batches." Finance can never make a machine available for production; only the QA process can.

## 5. Capital projects

### 5.1 Flow

Request → business reason → budget → approval → orders → cost collected → tested → ready for use → turned into assets → review.

### 5.2 Rules

1. Every request states purpose, expected cost, date and expected benefit.
2. Orders and commitments count against the approved amount. A likely overrun needs approval **before** the order.
3. Costs wait in "assets being built" with no depreciation.
4. A project may become several assets. The unassigned amount must reach zero before closing.
5. Costs allowed by IAS 16 include delivery, installation, professional fees and testing that the asset works. Training, opening a new facility and general overhead are not allowed.
6. The ready date needs engineering evidence and, for production equipment, QA evidence. The accountant decides which qualification stage meets "available for use".
7. Stopped projects are reviewed for loss.
8. Old open items are listed at every month end, with owner and reason.
9. After a set time, actual cost and benefit are compared with the request.

**Example G.** Machine 80,000, delivery 5,000, installation 6,000, function tests 4,000, training 2,000 (USD). Asset cost is **95,000**; training 2,000 is an expense. Over ten years with no remaining value, that is 791.67 a month and 7,125.00 for nine months.

## 6. Tests

| ID | Test | Pass |
|---|---|---|
| EA1 | Example E | Staff balance zero |
| EA2 | Two people submit the same receipt | Second one held for checking |
| EA3 | Person approves own claim | Refused on the server |
| EA4 | Payroll deducts less than planned | Only the actual amount reduces the balance |
| EA5 | Cash count differs from the fixed amount | Difference recorded, not hidden |
| EA6 | Example G | 95,000 asset; 2,000 expense |
| EA7 | Asset paid in March, ready in June | Depreciation starts in June |
| EA8 | Example F | 390,000 allowance |
| EA9 | Car costing GHS 200,000 | 75,000 enters the tax pool |
| EA10 | Machine sold above the whole pool | Excess shown as income |
| EA11 | Order takes project above budget | Stopped before the order |
| EA12 | Finance marks unqualified equipment ready for production | Not possible |
| EA13 | Useful life changed | Closed periods unchanged |
| EA14 | User without the key disposes of an asset | Refused, nothing changes |

## 7. Permission tasks

Separate keys for each task: create, approve and pay claims; give advances; keep and count petty cash; view, create, transfer, revalue and dispose of assets; run and approve depreciation; request, approve and close projects; manage tax books.

## 8. Questions

| ID | Ask | Of |
|---|---|---|
| E01 | How are advances, travel and petty cash handled? What are the limits? | Customer |
| E02 | Asset list with cost, date, currency, place and accumulated depreciation | Customer |
| E03 | Which lives and rates are used in the accounts? | Accountant |
| E04 | Latest tax pool calculation, by class | Tax adviser |
| E05 | At which qualification stage is a machine "available for use"? | Accountant and QA |
| E06 | Are validation costs added to asset cost today? | Accountant |
| E07 | Which projects are open, and what has been spent? | Customer |
| E08 | Above which amount is an item an asset? | Accountant |

## 9. Limits

Public pages, code, standards and a copy of the Act were read. No product was tested. Rates come from a version amended up to Act 973, checked against two current pages; a tax adviser must confirm. ORYX findings come from source, not from a running system.

[1]: https://www.odoo.com/documentation/19.0/applications/finance/expenses/log_expenses.html
[2]: https://www.odoo.com/documentation/19.0/applications/finance/expenses/approve_expenses.html
[3]: https://docs.oracle.com/en/cloud/saas/readiness/erp/24a/fins24a/24A-fin-wn-f31057.htm
[4]: https://learn.microsoft.com/en-us/dynamics365/project-operations/prod-exp/plan-expense-management
[5]: https://learn.microsoft.com/en-us/dynamics365/business-central/finance-how-record-reimburse-employee-expenses
[6]: https://learn.microsoft.com/en-us/dynamics365/business-central/fa-how-setup-depreciation
[7]: https://learn.microsoft.com/en-us/dynamics365/business-central/fa-how-maintain
[8]: https://www.odoo.com/documentation/19.0/applications/finance/accounting/vendor_bills/assets.html
[9]: https://help.sap.com/saphelp_470/helpdata/en/f8/4169686cb011d2a5a70060087a7a74/content.htm
[10]: https://github.com/frappe/erpnext/blob/develop/erpnext/assets/doctype/asset/asset.py
[11]: https://www.brr.gov.gh/acc/registry/docs/TAX%20896-INCOME%20TAX%20ACT,%202015%20(ACT%20896)%20AS%20AMENDED%20BY%20ACTS%20902,%20907,%20915,%20924,%20941,%20956,%20967%20AND%20973.pdf
[12]: https://gra.gov.gh/domestic-tax/capital-allowance/
[13]: https://www.taxlawgh.com/ghana-capital-allowance
[14]: https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias16.html
