# Product profitability

`GET /api/v1/report/product-profitability/{companyId}` says what each product of a finance company earned in 1, 3, 6 or 12 whole months, beside
the months just before or the same months a year earlier. `companies` lists the companies a person can choose. Both need
`CanViewProductProfitabilityReport`; the figures also need membership of the company, and the finance ledger must be switched on. No role gets
the key by itself.

It uses the calculation of the batch profit page (`FinanceBatchProfit`), so both always show the same sales, cost, profit and losses.
There is no migration.

## What is counted

- **Sales** are what posted deliveries charged. When an invoice does not say what each batch was sold for, the amount is shared by quantity, or by cost
  between different products, and a warning says how many invoices that was.
- **Actual cost** is what the very batches sold really cost, with bills that came later. Books that use an average cost can show another cost of sales;
  the comparison with the ledger uses the cost in the books.
- **Profit** is sales less actual cost. Selling, office and finance costs, and overhead that no batch took, belong to no product and are not taken off.
- **Margin** is profit ÷ sales. Without sales it is empty.
- **Lost** is the cost of goods refused or lost. It stands beside the profit and is not taken off.
- Credit notes, invoices without batches and entries by hand name no product. They are not in the products. `checks` shows how much that is for each ledger
  account, and a warning says so. A product with many credit notes therefore looks better than it was.
- A reversed delivery takes its sales, cost and customer away on the day of the reversal.

## Why the profit changed

For a product sold in both periods, where *now* and *before* are amounts for one unit:

| Part | How it is worked out |
| --- | --- |
| Price | (price now − price before) × units now |
| Cost | (cost before − cost now) × units now |
| Units sold | The rest: (units now − units before) × profit of a unit before |

A product sold in only one of the periods has its whole change under *not sold before* or *no longer sold*. The parts always add up to the change.

## What the cost is made of

Goods sold have the make-up their whole batch had on the day it was last delivered in the period: materials or goods bought (less supplier rebates),
labour, overhead, and bills that came later. What was charged or given back after the delivery is always shown as *later*. A batch
whose records do not say what it is made of stands under *not known*.

## Customers

Each delivery belongs to the customer its entry charged. A bill that comes after a delivery is in the cost of the product
(`costOutsideDeliveries`), but in no customer's cost.

## Before it can be used

The figures are only as complete as the ledger. Daily work must be connected (`docs/finance-ledger.md`, "Daily work"), material batches need their
landed cost, and hours of labour and work centres have to be entered for each batch; without them the cost holds materials only and
the profit looks too high.

## Tests

`tests/APP.Tests/Kpis/ProductProfitabilityTests.cs`: a change in profit worked out by hand, new, stopped and losing products, late bills, reversals, and
the agreement with the batch profit page. They also run on PostgreSQL when `ORYX_FINANCE_LEDGER_TEST_CONNECTION` is set.
