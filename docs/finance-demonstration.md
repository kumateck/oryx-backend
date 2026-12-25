# Finance preview: demonstration script

Nine scenes from [the first release](finance-research/FIN-PLAN-01-first-release.md), about 15 minutes. One material, one batch and one customer, from purchase to profit.
All names and figures are invented. Say at the start: this is a preview, not official books.

## Which scenes are ready

| Scene | State |
| --- | --- |
| 1 to 4, 6 to 9 | **Rehearsed** on the real screens and API, on a new practice company with the sample story. No spreadsheet. Every figure below was read from the pages |
| 5. Month closed | **Not rehearsed.** Month close is a separate part. Leave the scene out until it is delivered |
| 1, 2 and 4 from the daily screens | **Not rehearsed.** The connection to daily work is a separate part. Until then the sample story stands in for the store, quality and dispatch screens |

## Before the customer arrives

1. Use a demonstration database, never the customer's. Start the API with `FinanceLedger__Enabled=true`.
2. The presenter needs the view keys of the finance ledger, `CanCreateFinanceCompany`, `CanLoadFinanceSampleData` and `CanResetFinancePracticeCompany`.
3. **Ledger companies**, New practice company: a name, Ghana, Pharmaceutical manufacturer, US dollar, a financial year that starts in January of this year or the last.
4. **Company setup**, Practice, Add the sample story: choose Ghanaian Cedi as the other currency. Wait until **Waiting facts** says that nothing is waiting.
5. Open **Financial statements**, trial balance, at 28 February. Bank must be 14,336.00. If not, start over.

To start over: Company setup, Practice, Reset company, then add the sample story again.

## The scenes

Dates below are in the year of the company.

### 1. Goods arrive
- Open **Stock value** at 5 January.
- In quarantine: 10,000.00 in two batches, 900 kg and 100 kg.
- Say: the goods are in the accounts on the day they arrive, before any bill.
- Ask Q01 and Q02.

### 2. Quality decides
- Same page, 9 January. Materials 9,000.00, quarantine 0.00.
- Open **Open items**, Claims on suppliers, at 9 January: Example Chemicals Ltd, 1,000.00. Then Suppliers: 10,000.00 owed, of which 1,000.00 is claimed.
- Say: the money follows the quality decision.
- Ask Q03.

### 3. The batch is made
- **Stock value** at 23 January. Finished goods 6,300.00.
- Open batch TB-2601. Material, labour and overhead are listed with what each cost.
- Say: on 23 January a pack cost 0.70. The page shows 0.71 today, because a freight bill came later. That is scene 6.
- Ask Q04 and Q05.

### 4. The sale
- **Financial statements**, profit and loss, 1 January to 27 January: revenue 9,000.00, cost of goods sold 4,200.00.
- Say: revenue and cost appear on the same day, in one entry.
- Ask Q06 and Q07.

### 5. The month is closed
- **Not rehearsed. Skip it until month close is delivered.**
- What it must show: the checks turn green, the month locks, profit for January is 4,400.00, and an entry dated in January is refused.
- Ask Q08.

### 6. The late freight bill
- **Trace goods**, Batches, RM-2601-A. In Entries choose the late cost of 5 February, 180.00.
- The entry shows the split: materials 90.00, finished goods 25.00, sold 60.00, rejected 5.00.
- Say: nobody worked this out by hand. January keeps its figures; the cost is in February.
- The real order, a bill after the month is locked, needs scene 5 and is not rehearsed.
- Ask Q09.

### 7. Trace
- **Trace goods**, Customer invoices, SAMPLE-11.
- On one page: 6,000 packs for 9,000.00, actual cost 4,260.00, 4,000.00 still owed; batch TB-2601; 450 kg of RM-2601-A at 5,040.00; the supplier's invoice of 10,000.00 with 9,000.00
  for these goods; and every entry.
- Open the supplier's entry, then go back.
- Say: an auditor's question, answered on one page.

### 8. Recall
- **Recall value**, RM-2601-A, at 28 February.
- In stock 6,815.00, in production 0.00, sold 9,000.00, still owed 4,000.00, one customer: Example Pharmacy Group.
- Say: this is the most a recall can reach. The page changes nothing.
- Then TB-2601: in stock 1,775.00, with the same sales.
- Ask Q10.

### 9. Statements and profit
- **Batch profit**, 1 January to 28 February: sales 9,000.00, cost 4,260.00, profit 4,740.00, 52.7% of sales. Rejected 355.00 and unabsorbed overhead 50.00 stand beside it.
- **Financial statements**: trial balance, profit and loss with profit 4,371.00, balance sheet.
- Open one figure down to its entry.
- Ask Q11 to Q14.

## Say openly what is missing

Live E-VAT, direct bank connections, real customer data, Tally import and official posting. No accountant has checked the accounts, the rules or the places in the statements.

## Checked by tests

`FinanceTraceTests` loads the same story and compares every figure of scenes 7, 8 and the batch profit with the ledger. `FinanceStockTests` holds the figures of scenes 1 to 4 and 6.
