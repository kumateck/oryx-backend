# FIN-PLAN-03 — Build plan for the foundation and preview

Date: 2026-12-23. Covers milestone M1 of [FIN-PLAN-02](FIN-PLAN-02-complete-module.md). Source read at `745d4047`. Status: plan only. It releases no code. It replaces the build order in section 6 of [FIN-PLAN-01](FIN-PLAN-01-first-release.md); the story, the figures and the working defaults there stay the same.

## 1. Short answer

- Build in **nine slices**. Each one works alone, can be shown, and has a clear finish test.
- The ledger and the company setup come first. Everything else stands on them.
- A **practice company with sample data** comes early, so the customer can see something before ORYX's daily work is connected.
- Existing screens, prices, packing lists and cost reports do not change ([FIN-D001](FIN-D001-protected-fg-costing.md)).
- The module is off until it is switched on for one database.

## 2. What is in and out

| In M1 | Not in M1 |
|---|---|
| Company setup, country and industry packs, practice company (F01) | Official books, tax returns, Tally move |
| Accounts, journals, periods, currencies, trial balance (F02) | Budgets, group reports, currency revaluation at month end |
| Supplier bills, claims, open items (basic F03) | Payment runs, supplier statements, rebates |
| Customer items, part payment, ageing (F05) | Credit hold at dispatch, collection work |
| Stock value and batch cost for the story (F07) | Costing of water, joint products and full rework |
| Close, statements, controls (F17, F18, F19) | Report builder, live tax filing, bank files |

## 3. What the code tells us

These facts change how the work must be done.

| ID | Fact | Evidence | Effect on the plan |
|---|---|---|---|
| K01 | Daily records hold no company. The company filter is commented out | `ApplicationDbContext.cs`, about line 1055 | A practice company must **never** read real daily records. It uses sample events only |
| K02 | Goods receipt saves twice with no transaction in the method or in the API action that calls it. If the second save fails, a receipt exists whose batches were not moved to quarantine | `WarehouseRepository.cs`, from line 1228; `WarehouseController.cs`, line 946 | Join both saves before finance listens to them |
| K03 | QA approves a whole batch, not part of it | `MaterialRepository.ApproveMaterialBatch` | The story's 900 kg and 100 kg are received as two batches |
| K04 | An approved payment is not proof that the bank paid | `Payment.cs`, `PaymentRepository.ReviewPayment` | Finance confirms "paid" as a separate step until bank matching exists |
| K05 | One charge links to a payment, but the payment type is wide: billing sheet, supplier invoice, order invoice, customer invoice | `PayableType` | One open item for each legal document, whatever the source |
| K06 | Material use is recorded when a step's name begins with set words | `ProductionScheduleRepository.cs`, about line 712 | Take the use event itself, not the step name. A renamed step must show as an exception |
| K07 | The delivery time is saved in one shared workflow | `FinishedGoodsWorkflow.cs`, line 182 | One clear point for revenue and cost of sales |
| K08 | A saved queue with retry already exists for messages | `NotificationDeliveryWorker.cs` | Reuse the pattern, not the table |
| K09 | Some records already refuse changes inside the database | `20261128181500_AddProductPackingRevisions.cs` | Use the same method for posted entries |
| K10 | Company name, address and logo are fixed in code | `CompanyProfile.cs` | Finance reads its own company record. Existing prints stay the same in M1 |
| K11 | Exchange rates hold one number against a movable base currency | `ExchangeRate.cs` | Finance keeps its own rate pairs |
| K12 | Finance pages for payments and cash flow exist at `/finance` | Desktop `finance` module | Add a separate `finance-ledger` module; do not grow the old one |

## 4. Design in brief

### 4.1 Four parts

1. **Company:** settings, packs, currencies, periods, people's access.
2. **Ledger:** the only place that writes a posted entry.
3. **Events:** facts from daily work, saved for finance and handled later.
4. **Views:** trial balance, statements, ageing, batch profit, trace.

All live in the same ORYX application and database. No new server product is needed.

### 4.2 Main records

| Record | Holds | Protection |
|---|---|---|
| Company | Legal name, tax numbers, logo, ledger, invoice and tax currency, kind: practice or official | Kind and ledger currency lock after the first official entry |
| Pack version | Country or industry, version, source, reviewer | Never edited; a new version is added |
| Account, account role | Number, name, type, statement group; role such as "raw stock" | Used accounts can be closed, not deleted |
| Dimension value | Department, cost centre, product, batch, warehouse, project | Dated; history kept |
| Period | Dates, open, closing, closed | Posting and closing use the same lock |
| Rate | From, to, rate, type, source, date, approver | A correction is a new row |
| Entry and lines | Company, period, date, reason, source, amounts in both currencies, reversal link | No change or delete after posting, enforced in the database |
| Finance event | Source record, action, version, snapshot, state | One per source action |
| Posting rule | Event type, account roles, dates, version | A used version is never edited |
| Open item, allocation | Party, document, due date, amount left; payment link | Undo is a new row |
| Value layer | Item, batch, stock state, quantity, value, cost part | Total equals the ledger account |
| Close task | Check, person, result, evidence | Signed; history kept |

Every record carries the company. Amounts use exact decimals with the precision already used for commercial lines, 29 digits with 10 decimals, and are rounded to the currency only at named steps.

### 4.3 How a fact becomes an entry

1. Daily work is saved. In the **same save**, a small finance event is stored.
2. A worker reads the event, finds the rule and prepares the entry.
3. If something is missing, the event waits with a plain reason, such as "No rate for GHS on 4 March".
4. The entry, open items, stock value and "done" mark are saved together, or not at all.
5. A nightly check compares daily records with events and lists anything missed.

**A finance setup problem must never stop a store, QA or production user.** Step 1 stores facts only. It does not look up accounts or rates.

### 4.4 Double posting

Two locks, both in the database:

- the same source action cannot make two events;
- the same business effect cannot be posted twice in one book, even when two screens describe it.

## 5. Where the facts come from

| Scene in FIN-PLAN-01 | Source point | Work needed |
|---|---|---|
| 1. Goods arrive | `WarehouseRepository.CreateGrn` | Make one save (K02), then add the event |
| 2. QA decides | Batch approval; rejection is written in at least three places: `ApprovalRepository`, `OosInvestigationRepository`, `QcOosBatchDisposition` | Event for each; confirm that no other route changes the batch status |
| 3. Material used | `MaterialBatchEvents` | Event on use and on return |
| 3. Labour and overhead | No source today | Finance enters an approved monthly amount and hours |
| 3. Packs received | `ApproveTransferNote`, `AdjustTransferNoteReceipt`, `ReturnTransferNote` | Event for each, including corrections |
| 4. Delivery | `FinishedGoodsWorkflow`, delivery step | Event with batch, quantity and invoice link |
| 6. Late freight | `LandedCostService.Post`, `PostTopUp`, `Cancel` | Event for each; the cost report itself is untouched |
| Payments | `PaymentRepository.ReviewPayment` | Event "approved"; separate finance step "paid" (K04) |
| Customer invoice, credit note | Commercial transactions; `CreditNoteService` | Event on issue, approval and cancel |

This list covers the story. Before each event is switched on, search for every other code path that writes the same fact, and add it or list it as an exception. This is gate X01 for that event only.

## 6. Slices

Size compares slices with each other: S small, M medium, L large. It is not a time estimate.

| # | Slice | Contents | Finished when | Needs | Size |
|---|---|---|---|---|---|
| 1 | Ledger core | Company, accounts, roles, periods, rates, entries, reversal, trial balance | Example 1 entered by hand gives the exact closing balances. Change and delete are refused by screen, API and database | — | L |
| 2 | Packs and setup steps | Ghana pack, pharmaceutical pack, trading pack, setup steps, readiness check | Two companies are created with no code change | 1 | M |
| 3 | Events and practice company | Saved events, posting rules, worker, waiting list, sample events, reset, "Preview" label on screens and exports | A new practice company shows example 1 by itself, using amounts given in the sample. The same event sent many times posts once. Reset leaves other companies untouched | 1, 2 | L |
| 4 | Statements | Profit and loss, balance sheet, drill down to entry and source | Statements equal the trial balance on any date | 1 | M |
| 5 | Open items | Bills, customer items, claims, part payments, ageing | Ageing equals the control account on any date | 1 | M |
| 6 | Stock and batch value | Value by stock state, work in progress, batch cost, late cost split | ORYX itself calculates the amounts that the slice 3 sample was given. Stock value equals the ledger; late freight splits 90, 25, 60 and 5 | 1, 5 | L |
| 7 | Connect daily work | Events of section 5 from real screens, nightly check | The story made through normal ORYX screens gives the same balances. FIN-D001 outputs are the same before and after | 1, 3, 5, 6 | L |
| 8 | Month close | Checks, sign-off, lock, controlled reopen | A post and a close at the same moment never leave an entry in a closed month | 4, 5, 6 | M |
| 9 | Trace, recall, rehearsal | One-page trace, recall value, batch profit, demonstration script | The nine scenes run from start to end with no spreadsheet | 3 to 8 | M |

**Order:** 1 → 2 → 3 and 4 → 5 → 6 → 8 → 7 → 9. Slices 3 and 4 can run at the same time.

**Early showing.** After slices 1 to 4, a practice company shows accounts, entries and statements. This is enough for a first talk with the customer. Slice 7 is late on purpose: it is the only slice that touches daily work.

Each slice is delivered as one backend and one desktop pull request, both with permissions and tests.

## 7. Setup and practice company

- **Start choices:** country, industry, practice or official. "Official" is visible but blocked in M1.
- **Packs** are data files with version, source and review state. The Ghana pack says "not reviewed" until an adviser signs it.
- **Sample data** is events, not finished entries. They pass through the same rules as real work, so the practice company also tests the engine.
- **Practice data stays apart:** it has its own company, a label on each page, and no link to real customers or suppliers.
- **Copy to official** takes settings, accounts and roles. It takes no transactions, and arrives with M5.

## 8. Screens

| Page | Main use |
|---|---|
| `/finance-ledger` | Status: open month, waiting events, checks |
| `/finance-ledger/setup` | Setup steps and readiness |
| `/finance-ledger/accounts` | Accounts and roles |
| `/finance-ledger/entries`, `/entries/:id` | Entries, reversal, source |
| `/finance-ledger/waiting` | Facts that could not post, with the reason |
| `/finance-ledger/open-items` | Suppliers, customers, claims, ageing |
| `/finance-ledger/stock-value` | Value by state and batch |
| `/finance-ledger/statements` | Trial balance, profit and loss, balance sheet |
| `/finance-ledger/close` | Month checks and lock |
| `/finance-ledger/trace/:id` | From invoice to material, or from batch to customers |

Rules: page files stay under 200 lines; existing data table, forms, skeletons and action menus are used; no sideways page scroll at 1366×768 and 1280×720; words an accountant and a storekeeper both understand.

## 9. Permission keys

New keys, one for each task. None is given to an existing role by the migration, because these are new sensitive tasks. An administrator assigns them.

| Area | Keys |
|---|---|
| Company | `CanViewFinanceCompanies`, `CanCreateFinanceCompany`, `CanEditFinanceCompanySettings`, `CanApproveFinanceCompanyStart`, `CanResetFinancePracticeCompany`, `CanAssignFinanceCompanyAccess` |
| Accounts | `CanViewFinanceAccounts`, `CanCreateFinanceAccount`, `CanEditFinanceAccount`, `CanCloseFinanceAccount`, `CanEditFinanceAccountRoles` |
| Rates and rules | `CanViewFinanceRates`, `CanCreateFinanceRate`, `CanApproveFinanceRate`, `CanViewFinancePostingRules`, `CanCreateFinancePostingRule`, `CanApproveFinancePostingRule` |
| Entries | `CanViewFinanceEntries`, `CanCreateFinanceEntry`, `CanApproveFinanceEntry`, `CanReverseFinanceEntry`, `CanExportFinanceEntries` |
| Waiting facts | `CanViewFinanceWaitingEvents`, `CanRetryFinanceWaitingEvent`, `CanDismissFinanceWaitingEvent` |
| Open items | `CanViewFinancePayableItems`, `CanViewFinanceReceivableItems`, `CanAllocateFinancePayment`, `CanReverseFinanceAllocation`, `CanConfirmFinancePaymentPaid` |
| Stock value | `CanViewFinanceStockValue`, `CanViewFinanceBatchProfit`, `CanCreateFinanceProductionRate`, `CanApproveFinanceProductionRate` |
| Statements | `CanViewFinanceStatements`, `CanExportFinanceStatements` |
| Close | `CanViewFinanceClose`, `CanSignFinanceCloseTask`, `CanCloseFinancePeriod`, `CanReopenFinancePeriod` |
| Trace | `CanViewFinanceTrace`, `CanViewFinanceRecallValue` |

A key alone is not enough. The person must also have access to that company. The person who creates an entry, rate or rule cannot approve it. Dismissing a waiting fact needs a reason and stays visible at month close.

## 10. Tests that decide "done"

**Example 1: pharmaceutical company, USD.** The table in [FIN-PLAN-01](FIN-PLAN-01-first-release.md) section 5.2. Closing bank 14,336; stock 6,815; profit 4,371; total 0.

**Example 2: trading company, GHS, no production.** Proves that setup needs no code.

| # | Event | Debit | Credit |
|---|---|---|---|
| 0 | Opening | Bank 50,000 | Equity 50,000 |
| 1 | 100 units bought at USD 10, rate 12.00 | Goods 12,000 | Supplier 12,000 |
| 2 | 60 units sold at 200 | Customer 12,000; cost of sales 7,200 | Revenue 12,000; goods 7,200 |
| 3 | Supplier paid USD 1,000, rate 12.50 | Supplier 12,000; exchange loss 500 | Bank 12,500 |
| 4 | Customer pays | Bank 12,000 | Customer 12,000 |

Closing: bank 49,500; goods 4,800; equity 50,000; profit **4,300**.

| ID | Test | Pass |
|---|---|---|
| FB01 | Example 1 by hand, by sample events and by daily screens | Same closing balances three times |
| FB02 | Example 2 | Exact figures; no code change |
| FB03 | Entry with debit 100 and credit 99.99 | Refused by the database too |
| FB04 | Update or delete a posted line with direct SQL | Refused |
| FB05 | Same event sent 20 times at once | One entry |
| FB06 | Post and close at the same moment, repeated | No entry in a closed month |
| FB07 | Worker stops in the middle | No half entry; continues after restart |
| FB08 | Rate missing | Fact waits with a reason; the store user is not stopped |
| FB09 | User of company A asks for an entry of company B by its number | Not found |
| FB10 | Creator approves own entry | Refused |
| FB11 | User without each key | Page, action and API refused; nothing written |
| FB12 | Practice company in a database with real records | No real record appears |
| FB13 | FIN-D001 cases FG-P01 to FG-P10 before and after slice 7 | Same results and documents |
| FB14 | Module switched off | No finance event stored; daily work the same |
| FB15 | Event written, then daily save fails | Neither is kept |
| FB16 | A batch status changed by a route without an event | Nightly check lists it |
| FB17 | Volume test at the customer's real counts, once known (Q12) | Limits agreed before the shadow run |

Database rules are tested on real PostgreSQL. Tests use invented data only.

## 11. Switching on and going back

1. Each slice has its own forward database change. No applied migration is edited.
2. The module setting is off by default, on both server and desktop.
3. First use: a demonstration database. Next: a copy of real data, in shadow, only after gate "S" answers in FIN-PLAN-01.
4. **Going back:** switch the setting off. Daily work continues. Finance tables stay for review; they are not deleted.
5. Slice 7 is switched on one event type at a time.

## 12. Decisions needed

| ID | Question | Recommendation | Needed before |
|---|---|---|---|
| Z01 | May the foundation be built? | Release slices 1 to 4 first, then review | Slice 1 |
| Z02 | Confirm that nobody approves their own payment (WD12), and a payment with no approval steps waits (WD13) | Yes to both. This changes how payments work today, so it needs its own release | Slice 7 |
| Z03 | Repair the three known gaps: missing invoices in ageing, charge under the wrong supplier, own approval | Separate small changes, before the demonstration | Slice 9 |
| Z04 | Who checks the figures as an independent person? | An accountant who did not write the plan | Slice 1 finish |
| Z05 | Does the first customer accept seeing a preview marked "not official"? | Yes, and say what is missing | Demonstration |

## 13. Main risks

| Risk | Answer |
|---|---|
| A route that writes daily facts is missed | Search per event, nightly check, visible list |
| Finance slows daily work | Only one small row is added; measure before and after |
| Sample data is taken for real | Separate company, label on every page and export |
| Accountant rejects a default | New rule version; preview entries are produced again |
| The module grows too large to finish | Slices close on their test. New ideas go to the milestone they belong to |

## 14. Limits

Source was read, not run. The list in section 5 comes from targeted searches and is not a full list of writers. Table and key names are proposals. No accountant has reviewed the plan. The customer's volumes are unknown.
