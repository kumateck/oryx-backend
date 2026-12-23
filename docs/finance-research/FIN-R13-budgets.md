# FIN-R13 — Budgets, commitments and forecast

Date: 2026-12-23. Covers F13 of [FIN-PLAN-02](FIN-PLAN-02-complete-module.md). Source read at `de5a12ad`. Research only; nothing was built or run. Asset projects are in [FIN-R10](FIN-R10-expenses-assets-projects.md); cash forecast is in F08.

## 1. Short answer

- ORYX has **no money budget** today. The only budget field found is a "Budgeted / Not budgeted" mark on staff requests, chosen by the person asking.
- The best products count money at three steps: **requested, ordered, spent**. ORYX should do the same and check before the order, not when the bill arrives.
- Most budget tools check department expenses. A drug maker's largest spending is **materials bought into stock**, which is not an expense when bought. ORYX needs a separate purchase budget for it.
- A fixed yearly budget misleads when production changes. ORYX should also show what the cost **should have been for the batches really made**.
- Start with warnings. Turn on blocking only after the figures are trusted.

## 2. What ORYX has today

| ID | Fact | Evidence | Effect on budgets |
|---|---|---|---|
| G01 | No budget, budget version or cost centre table found | Search of `DOMAIN` and `APP` | Build new |
| G02 | Staff request has a budget mark but no link to money or approved posts | `StaffRequistion.cs` lines 12 and 52 | The mark is a claim, not a check |
| G03 | Departments have a parent, type and division | `Department.cs` | Good base for budget owners |
| G04 | Material purchase request has a department but **no price** | `Requisition.cs` | A value must be estimated |
| G05 | Store purchase request has **no department and no price** | `InventoryPurchaseRequisition.cs` | Cannot be charged to a budget today |
| G06 | Purchase order has price, currency and an optional department | `PurchaseOrder.cs` | Department cannot be relied on |
| G07 | One order can serve several requests and departments; each source line keeps its request | `ProcurementRepository.cs` line 3599; `SourceRequisitionItem` | Split commitment by line, not by order |
| G08 | Cancelling an order sets a status. The method itself does not check for linked invoices or receipts | `CancelPurchaseOrder` in `ProcurementRepository.cs` | Release only what is still open |
| G09 | Approval steps name a user or role. No amount limit found | `Approval.cs` | Over-budget approval needs a new rule |
| G10 | Some documents can be approved automatically | `AutomaticApprovalProcessor.cs` | Automatic approval must never approve an over-budget request |
| G11 | Production schedules hold product, batch size, quantity and dates; a monthly material forecast exists | `ProductionSchedule.cs`; `ProductionMaterialForecastDto.cs` | Strong base for a budget built from planned batches |
| G12 | Service memo holds agreed service and material cost | `ServiceMemo.cs` line 33 | Can become a commitment |

## 3. What the leading products do

| Product | Strong point | Gap or caution | ORYX answer |
|---|---|---|---|
| Dynamics 365 | Counts requests and orders; three over-budget choices, including a tolerance limit ([budget control][1]). Planning moves through stages, with several scenarios such as last year and department request ([planning][2]) | A completed budget entry cannot be reopened; a new one is made ([overview][3]). This is good control | Same control, fewer setup screens (judgement) |
| SAP S/4HANA | Checks by account group and cost centre, with tolerance | Cost centre budget is **annual only** in the training page ([source][4]). In a project case, purchases booked to a balance-sheet account were **not checked, by design** ([note 3743627][5]) | Month, year-to-date and year checks. Separate purchase budget for stock |
| SAP public cloud | Requests and orders can be commitments | Needs a setup item that is off by default ([note 3505874][6]). In one project case, orders over budget were not stopped until actual posting ([note 3739141][7]) | On the same path for every request; a page shows if any check is off |
| Oracle Fusion | A request is held as a commitment, then becomes an obligation when ordered. Track, warn or stop levels (search summary; full page not readable) | Funds are held at submission or approval, depending on setup | Hold at submission so two people cannot use the same money |
| Business Central | Many versions; budget by up to four extra dimensions; Excel out and in ([source][8]) | No spending block described on that page | Easy Excel round trip plus the check |
| Odoo | Shows committed and achieved; an over-budget order line turns red ([source][9]) | Colour only on the page read; no stop described | Warning asks for a reason and goes to an approver |
| ERPNext | Stop, warn or ignore for each document type, monthly and yearly (search summary; page refused) | Different settings per document can leave holes (judgement) | One rule set, tested for every document |

## 4. Kinds of budget

| Budget | Measured in | Built from |
|---|---|---|
| Sales | Quantity and price by product, customer and country | Sales team |
| Production | Batches by product and month | Sales budget plus stock target |
| **Material purchase** | Quantity and money by material | Planned batches × bill of materials, less stock and open orders |
| Department expense | Money by account and month | Department heads |
| People | Posts and yearly cost by department | HR; no person's pay shown |
| Assets and projects | Money by project | F12 |
| Cash | Expected in and out | The budgets above plus payment terms |

They are linked. A change in planned batches shows its effect on material, stock and cash before anyone approves it.

**A new company** can start with only the department expense budget: copy last year from an Excel file, add a percentage, send for approval. The rest is optional.

## 5. Design rules

1. **Versions.** Draft, submitted, approved, replaced. An approved budget is never edited. A change is a new, approved entry with a reason.
2. **Three figures stay separate:** original budget, current budget, latest forecast. A forecast never gives permission to spend.
3. **Available = current budget − spent − ordered − requested.**
4. **Money is held when a request is submitted.** Two requests at the same moment cannot use the same balance.
5. **Moving on.** Request becomes order, order becomes received or billed. At each step the old hold is released and the new one made in the same transaction. Nothing is counted twice.
6. **Release.** Reject, cancel, close short or expire releases only the open part.
7. **Split.** A shared order is charged by its request lines.
8. **No department, no price or no budget line** means "cannot check", shown clearly. It is never treated as within budget.
9. **Estimate.** Last approved price, then quotation, then an entered figure with reason. The source is shown.
10. **Checking period.** Year to date by default. A company may choose month, quarter or full year.
11. **Result.** Within budget; warning with reason; needs extra approval; stopped. Set by account group and level, from a date.
12. **The requester cannot approve their own over-budget request.** Automatic approval never covers it.
13. **Urgent safety purchases** have a fast approval path with a named senior person and a later review. A budget check must not silently delay a quality, safety or recall need.
14. **Moving budget** between lines needs approval from both owners. Pay, safety and project money can be locked.
15. **Year end.** Open orders are listed. The owner chooses to close them or carry them forward, with matching budget, by approval.
16. **Bills are never rejected only for budget.** The debt exists; the bill is recorded and the overrun is reported.

Commitments are management records. They do not enter the general ledger by default.

## 6. Example K — department budget

Quality control consumables. USD. Year 120,000; January to June 60,000.

| Step | Spent | Ordered | Requested | Available to June |
|---|---:|---:|---:|---:|
| Start | 41,000 | 12,000 | 3,000 | 4,000 |
| The 3,000 request becomes a 3,200 order | 41,000 | 15,200 | 0 | 3,800 |
| 5,000 of the old order arrives | 46,000 | 10,200 | 0 | 3,800 |
| Its bill is 5,150 | 46,150 | 10,200 | 0 | 3,650 |

From the start position, a new request for 6,500 is **2,500 over** the half-year budget, though the full year still has 64,000 free. The user sees both figures and is asked: reduce, wait, move budget or ask for approval.

## 7. Example L — budget adjusted for real production

Plan: 100 batches, each using 100 kg at 50. Material budget 500,000. Real: 90 batches, 9,180 kg at 52 = 477,360.

| View | Amount | Message |
|---|---:|---|
| Fixed budget | 500,000 | Looks 22,640 **under** |
| Budget for 90 batches | 450,000 | Really 27,360 **over** |
| Price: 9,180 kg × 2 | 18,360 | Purchasing |
| Extra use: 180 kg × 50 | 9,000 | Production and yield |

18,360 + 9,000 = 27,360. The fixed view hides the problem. This uses normal material and yield figures from [FIN-R07](FIN-R07-batch-costing.md).

The 477,360 is material **used**. Purchases into stock are tracked in the purchase budget, so the same money is not counted in both.

## 8. Currency

- Each budget has one currency, USD for the first customer's working example.
- The approved budget keeps its own exchange rate. It is not changed when rates move.
- Orders in other currencies are held at the rate of the day and reviewed at month end.
- Reports split the difference into price, quantity and exchange rate, so a buyer is not blamed for the market.

## 9. Forecast

- Each month: spent so far + open commitments due + expected rest of year.
- Do not add an open order again if it is already in the expected figure.
- Every forecast is saved, so forecast accuracy can be measured.
- ORYX may suggest a figure from history and planned batches. A person approves it, and the suggestion shows its basis.

## 10. Where ORYX can lead

1. **Budget built from planned batches**, using the approved bill of materials and real yield.
2. **One click from an overrun to its cause:** the batch, deviation, supplier price or exchange rate.
3. **Effect shown before approval:** "This change of plan needs 40,000 more material and lowers cash in March."
4. **No hidden gaps.** A page lists every request that could not be checked and why.

These are design aims, not tested claims about every competitor.

## 11. Tests

| ID | Test | Pass |
|---|---|---|
| BU1 | Example K, every step | Available 4,000; 3,800; 3,800; 3,650 |
| BU2 | New request for 6,500 | Shows 2,500 over to June |
| BU3 | Two users request 3,000 each at once with 4,000 free | Only one passes without a warning |
| BU4 | Order with lines from two departments | Each budget holds only its lines |
| BU5 | Order part received, then cancelled | Only the open part is released |
| BU6 | Store request without department | "Cannot check", not "within budget" |
| BU7 | Example L | 18,360 + 9,000 = 27,360 |
| BU8 | Material bought but not used | In purchase budget, not in expense |
| BU9 | Approved budget changed | Original kept; new entry with reason and approver |
| BU10 | Automatic approval on an over-budget request | Refused; goes to a person |
| BU11 | Bill above order | Recorded; overrun reported |
| BU12 | Euro order, rate moves | Exchange part shown separately |
| BU13 | Year end with an open order | Listed; carried only with approval |
| BU14 | Department head opens another department | No access |
| BU15 | New company loads an Excel budget with three bad rows | Rows named with reasons; nothing half-loaded |

## 12. Permission tasks

Separate keys: view own department budget; view all budgets; prepare; submit; approve; move budget; approve a move; approve over budget; set check rules; load from Excel; prepare forecast; carry forward at year end. Budget viewers see people cost as a department total only.

## 13. Changes needed in ORYX first

These are proposals, not released work:

1. Department and estimated value on every purchase request, including store requests.
2. A commitment record linked to each request and order line.
3. Expense account or budget group on items and services.
4. An over-budget step in approvals.
5. One place that handles order change and cancellation for budgets.

## 14. Questions

Q20 in FIN-PLAN-02 stays. Further questions:

| ID | Ask | Of |
|---|---|---|
| U01 | Who prepares and approves budgets, and for which year? | Customer |
| U02 | May we see last year's budget file, with private data removed? | Customer |
| U03 | Is the budget by department, product, country or all? | Customer |
| U04 | Is material bought to a yearly plan or as needed? | Purchasing |
| U05 | What overrun may a manager accept alone? | Customer |
| U06 | Which purchases must never wait for budget approval? | QA and production |
| U07 | Is unused budget lost or carried forward? | Customer |
| U08 | Which exchange rate is used for the budget? | Finance |

## 15. Limits

Vendor points come from public pages; no product was tested. SAP points describe the exact cases in those notes, not every SAP edition. Oracle and ERPNext points come from search summaries. "Not found" in ORYX means a source search found nothing. All amounts are invented.

[1]: https://learn.microsoft.com/en-us/dynamics365/finance/budgeting/budget-control-overview-configuration
[2]: https://learn.microsoft.com/en-us/dynamics365/finance/budgeting/budget-planning-overview-configuration
[3]: https://learn.microsoft.com/en-us/dynamics365/finance/budgeting/basic-budgeting-overview-configuration
[4]: https://learning.sap.com/courses/cost-center-and-internal-order-accounting-in-sap-s-4hana/setting-up-budget-availability-control-on-cost-centers
[5]: https://userapps.support.sap.com/sap/support/knowledge/en/3743627
[6]: https://userapps.support.sap.com/sap/support/knowledge/en/3505874
[7]: https://userapps.support.sap.com/sap/support/knowledge/en/3739141
[8]: https://learn.microsoft.com/en-us/dynamics365/business-central/finance-how-create-budgets
[9]: https://www.odoo.com/documentation/19.0/applications/finance/accounting/reporting/budget.html
