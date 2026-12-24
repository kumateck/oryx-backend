# Finance ledger

The first part of the finance module ([plan](finance-research/FIN-PLAN-03-foundation-build-plan.md), slices 1 to 6): companies, their setup, accounts, exchange rates,
entries, reversals, the trial balance, the profit and loss, the balance sheet, open items of customers and suppliers, the value of stock and the cost of each batch, and facts that ORYX posts by itself. It is a **preview, not official books**. It reads nothing from daily work and changes nothing there; packing
lists, prices, invoices and cost reports are untouched.

## Switching it on

The module is off by default. Set `FinanceLedger__Enabled=true` (or `FinanceLedger:Enabled` in configuration) and restart the API. While it is off,
every address under `/api/v1/finance-ledger` answers 404 with `FinanceLedger.Off`. Switching it off again keeps the records.

## Companies

- A company has a legal name, a ledger currency, twelve monthly periods and a list of people. Kind and ledger currency never change.
- Only **practice** companies can be created. Official books come with a later part.
- A permission key says what a person may do; the people list says in which company. Someone outside a company gets "not found".
- Legal name, address, tax number, invoice and tax currencies, and how long a rate stays usable can change in the settings.
- Daily ORYX records do not name a company, so a practice company never shows real ones.

## Setup packs

A pack is a data file in `APP/Services/FinanceLedger/Packs`. A new company can start from one country pack and one industry pack, so it needs no code
and no account made by hand. Version 1 has Ghana, Pharmaceutical manufacturer and Trading company.

- A pack holds accounts, what each is used for, notes, sources and the adviser who reviewed it. **Nobody has reviewed version 1**, and the readiness
  check says so. The Ghana pack holds tax accounts only: no tax rates, and it calculates no tax.
- Applying a pack to an existing company **adds** accounts. An account number or use the company already has is skipped, with the reason. The
  person sees the list first; if the settings or the pack changed since, nothing is applied.
- It also gives a place in the statements to an account with the same number and type that has none. A place someone chose stays. The newest
  packs (Ghana 2, Pharmaceutical manufacturer 4, Trading company 4) place all their accounts; older versions place none.
- It also gives the **next version of a rule** that came from an earlier version of the same pack and that the pack changed since. A rule the company
  prepared itself, or one with a version waiting for approval, stays. The person sees which rules get a new version first.
- Version 6 of both industry packs gives five older accounts a use for assets and leases (1600, 1650, 1700, 2550, 6400) and adds five accounts. A company from an earlier version gets the new
  accounts and rules when it applies version 6, and an administrator sets the five uses on its own accounts; the readiness check names them.
- A released pack file never changes. To correct one, add the next version (`ghana-v3.json`) and pin its hash in `FinancePackTests`. Companies keep the
  version they used and are told that a newer one exists.
- A new country or industry is a new file. Account numbers and uses must not clash with the other kind of pack; a test checks every pair.

## Facts, rules and automatic entries

A **fact** (`FinanceEvents`) says what happened in daily work: the kind, the date, the source document and its amounts. A **posting rule** says which
accounts one kind of fact debits and credits, from a date. A background worker turns each fact into a posted entry.

- Daily work calls `FinanceEvents.Record` inside its own transaction, so the fact and the work are saved or lost together. Recording checks no account,
  rate or rule, so a finance setup problem never stops daily work. **No daily screen calls it yet**; only the sample story does. While the ledger
  is off, nothing is saved.
- `SourceKey` names the source action and gives one fact, however often it is sent. `EffectKey` names the business effect: when two actions describe the
  same effect, only one is posted. Both are unique indexes.
- The entry, its number and the fact's posted mark are saved together or not at all. Several API servers may run the worker: each fact is posted
  under the company's lock.
- A fact that cannot be posted **waits with the reason**: no approved rate, no account for a use, no rule, a closed month. The others go on. It is tried
  again after 5, 10, 20, 40 and then every 60 minutes, and at once when a rate, a rule, an account or a pack is settled. A person can retry it, or set it
  aside with a reason; it stays on record and can be brought back.
- An automatic entry has no approver: the approved rule stands in for the second person. The entry names the fact and the rule version.
- A decided rule never changes. A correction is the next version, prepared by one person, approved by another, and used for facts dated from its first
  day. What is already posted stays. A rule must balance by its shape, or name the use that takes the difference, such as exchange differences.
- An asset, a lease and a month of depreciation or interest are facts too, but their approval posts them in the same step. If the ledger refuses, the
  approval fails with the reason and nothing is saved.
- The industry packs carry rules from version 2. A company that started from version 1 gets them by applying
  the newer version; a kind of fact it already has a rule for is left alone. In a practice company these rules need no approver. **No accountant has
  checked them.**

## Practice company: sample and reset

`Samples/` holds one invented story for each industry pack, as facts and rates, not finished entries. `POST companies/{id}/sample` saves them in an empty
practice company and the worker posts them. The pharmaceutical story is example 1 of the plan and must end in its exact balances.

`POST companies/{id}/reset` removes every entry, match, batch, rate and fact of one practice company, and the names those facts brought, reopens its months and starts its
numbers again. Accounts, rules, settings, people and names added by hand stay. The database allows these deletions only for a practice company, only for the one named in that transaction.

## Readiness check

`GET companies/{id}/readiness` reads only and stops nothing. Each check is ready, needs attention or missing; a company is ready when nothing is missing.

| Check | Missing when | Attention when |
| --- | --- | --- |
| Details | No address or tax number | |
| Currencies | No invoice or tax currency | |
| Country and industry pack | | None used, not reviewed, or a newer version exists |
| Account uses | A use in the industry pack has no account | No industry pack |
| Open month | | Today is outside the open months |
| People for entries and rates | Nobody can prepare or approve, or one person alone does both | Someone can do both |
| Rates | No usable approved rate for the invoice or tax currency | |
| First entry | | Nothing is posted |
| Posting rules | A rule uses a use that has no account | There are no rules |
| Waiting facts | | A fact cannot be posted yet |
| Places in the statements | | An account has no place yet; the check names up to five |
| Production rates | | The company makes goods, but no labour or overhead rate is approved |
| Months of depreciation and of lease interest | | A month that is over has something to charge and is not posted |

## Entries

1. One person prepares an entry. It must balance in the ledger currency, be dated in an open period and use open accounts of the company.
2. Another person approves it. It is then **posted**, gets the next number and can never change or be deleted. Or it is rejected with a reason.
3. A mistake is corrected by a reversal: the exact opposite, dated on or after the original, approved by another person. An entry has one live reversal.

The client sends a `requestId` with each new entry, so a form sent twice makes one entry.

## Amounts and exchange rates

- A rate says how many units of the quote currency one unit of the base currency is worth, from a date. Another person approves it. It never changes.
- A line keeps its own currency and amount, and the rate it used. Its ledger amount is rounded once, to the ledger's decimals, halves away from zero.
- An entry uses the newest approved rate dated on or before it, at most seven days old (`RateMaxAgeDays`, a working assumption for the accountant to
  confirm). Without one the entry is refused; there is no fallback to 1.
- A debt settled at another rate leaves the account at the rate it was first recorded at, with the difference on an exchange account. For a payment
  that names its documents ORYX works this out; see open items.

## Statements

The trial balance, the profit and loss and the balance sheet read posted entries only. All figures of one statement come from one query, so they are
from the same moment, and they agree with the trial balance on any date. Each can show a comparison column. An account at zero in every column is left out.

- **Profit and loss** (`statements/profit-and-loss`), from one day to another: income above zero, cost below, in the groups of IFRS 18. Its result lines
  are gross profit, operating profit, profit before financing and income tax, profit before income tax, and profit for the period.
- **Balance sheet** (`statements/balance-sheet`), on a day. Total assets always equal total equity and liabilities. No closing entry is needed: the profit
  of the financial year up to the day, and profit of earlier years that nobody moved to retained earnings, are rows of their own under equity. A day
  after the last financial period belongs to the last financial year.
- **Lines behind an account** (`accounts/{id}/movements`): every posted line by date, entry number and line order, with the balance after it, and the fact
  behind the entry when ORYX wrote it. From there a person opens the entry.
- **Export** (`statements/export`) gives one statement or the trial balance with the company, the notice "Preview, not official books", the time and the
  person. It needs its own key.

Every account has a **place** (`FinanceStatementGroup`) that must fit its type:

| Type | Places |
| --- | --- |
| Asset | Non-current assets, current assets |
| Liability | Non-current liabilities, current liabilities |
| Equity | Equity, given by itself |
| Income | Revenue, other operating income, investing, financing, income tax |
| Expense | Cost of sales, operating expenses, investing, financing, income tax |

The place is chosen when an account is made or edited (`CanEditFinanceAccount`), or comes from a pack. An account without one is still counted: the
statements show it under "Not placed yet", for a profit and loss inside operating profit. The place of a closed account can still change; its name cannot.
**No accountant has checked the places in the packs.**

## Open items: who owes what

An **open item is a posted entry line**, not a copy of one. Accounts used for customers, suppliers, other creditors and claims on suppliers hold such
items (`FinanceAccount.Control`). Each line there carries a customer or supplier, the document number and, for a bill or an invoice, a due date. Because
ageing reads the same lines as the trial balance, it equals the account on any date. The page shows that proof for every account.

- **Match:** sets payments and credits against documents of one name on one account. What it takes from the debits equals what it takes from the credits,
  so the account never changes. A match has a date and never changes. **Undo** adds the opposite match from a later day, so what an earlier day showed stays.
- A match is dated on or after its items and their last match, and in an open month. So the ageing of a closed month is fixed.
- **Part payment:** amounts are in the currency of the document. A part takes its share of the ledger amount; the last part takes the rest, to the last cent.
- **Payment facts** name the documents they are for (`Settles`, by source key), with an amount or without. ORYX takes each at the ledger amount it was recorded
  at and posts the difference in rates. What the documents do not take, or a payment that names none, stays on the account as **not matched yet**. A payment
  that names a document not posted yet, one of somebody else, or more than was paid, waits with the reason.
- **Rates that differ in a match by hand:** the person sees the exchange gain or loss first and confirms it. ORYX then posts it by the approved rule for
  `SettlementDifference`, and takes it back when the match is undone. Companies that started from an older industry pack get this rule by applying version 4.
- **Reversal:** an entry with matched items cannot be reversed before the matches are undone. A posted reversal closes the items of the entry it reverses.
- **Entries by hand** must name the customer or supplier on such an account. A fact without a name still posts and shows under "Not named", as do lines
  from before this part.
- An account that holds items keeps them in the ageing after it loses its use or closes, and cannot get the use of another kind.

**Ageing** (`receivables/ageing`, `payables/ageing`, with `claims=true` for claims on suppliers) counts days after the due date: not due, 1 to 30, 31 to 60, 61 to
90 and over 90. Money and credits not matched yet have their own column and are never taken off the oldest bill silently. `receivables` and `payables` list the
items as they stood on a day; `matchWith` keeps only what one item can be matched with: the other side of the same name and account.

**Customers and suppliers** (`parties`): a fact brings its own name, found again by its key, so nobody must set it up first. A person can add one for entries by
hand, and change a name or the payment days. One name can be both a customer and a supplier; the two are never set off against each other.

## Stock value and batch cost

A fact about goods carries `Stock`: the batches, quantities and hours, not their cost. When ORYX posts it, it **works out the amounts itself**, and saves what
happened to each batch as stock moves (`FinanceStockMoves`) with the entry. A batch (`FinanceLots`) is a received lot or a production batch.

- **Places** are the uses of the stock accounts: quarantine, materials, in production and finished. The value of the batches in a place equals its accounts on any
  day; `stock-value` shows that proof. Entries by hand, and facts that give their own amounts, show as value **without a batch**.
- **Cost method**, a company setting: the average of all batches of an item (the default), or the cost of each batch itself. Goods in quarantine and in production
  always keep their own cost. It cannot change once goods have moved. Either way each batch also keeps its **actual cost**, for the batch cost page.
- **Production:** a batch takes the cost of the material it uses, and labour and overhead by hours. An hour costs the approved monthly cost of the work centre divided by
  its **normal** hours, so a quiet month does not make batches dearer. What no batch took is an expense (`OverheadNotShared`). When batches took more than was
  spent, the excess goes back to the batches of that month.
- **Output in parts** is valued by the expected output until the last part. That one brings every unit of the batch to the same cost, also those already sold.
- **A cost that arrives late** (freight, duty) is shared by quantity over where the goods are now: quarantine, materials, batches in production, finished, sold or lost.
  Goods that went back on a claim carry none of it. A batch that used the material passes its part on in the same way.
- Shares are rounded so that they add up to the last cent, and the last goods to leave a place take all that is left of its value.
- **A fact that does not fit waits with the reason:** more goods than there are, no cost, another unit than the item has, no approved rate, a finished batch, or a date before
  a change that is already posted.
- **Reversal** gives every batch back exactly what the entry changed. It is refused while one of its batches changed again in a later entry; reverse that one first.
- **Production rates** (`production-rates`): one person enters a rate from a day, another approves it. An approved rate never changes; a new one starts from a later day.

## Assets

An asset (`FinanceAssets`) holds no amounts. Its cost, depreciation and revaluation reserve are the sum of its **moves** (`FinanceAssetMoves`), which are saved with
the ledger entry they belong to. So the register equals the accounts on every day; `asset-proof` shows it account by account. Entries made by hand on those accounts
are shown apart, as **outside the register**.

- **Every change is asked for by one person and approved by another**, and the approval posts the entry in the same step. When it cannot be posted, such as in a closed month,
  the approval is refused with the reason and nothing changes. The person who asked may take a request back by rejecting it.
- **What can be asked:** buy, take on, add a cost, put in use, change the life, revalue, write down, take a write-down back, sell or scrap (all or a part), move. Each has its own key.
- **Rules of a class** (`FinanceAssetRules`) are the company's own: method, life, yearly rate, what is left at the end, factory overhead or not, the class in the tax book, and whether depreciation
  starts in the month an asset is ready or in the next one. A set of rules counts from a day on, once another person approved it. It is never edited, and the history shows the old and the new rules.
  A class without approved rules cannot be used. What exists already keeps its own terms, and past months do not change.
- **The smallest amount of an asset** is one setting of the company, read through `IFinanceAssetAmount`. The area that keeps it registers its answer; until then there is no limit. A cheaper
  purchase is refused as an asset. A part, a later cost and an asset that is taken on are not checked.
- **Cost** takes the price, delivery, installation, testing and professional fees. Training, opening a site and general overhead are an expense, on gains and losses on assets until the
  accountant names another account.
- **Parts** with a life of their own are assets under the main one. They share its cost, and leave with it.
- **Take on** brings in an asset from before ORYX: cost and what is already depreciated, against owners' capital. The life entered is what is left. Taken on during a month, it is
  charged from the next month.
- **A cost that is already in the ledger**, such as the end of a project or an opening entry by hand, is taken over by naming that entry. The assets must take all of it, on its day.
- **Being built:** without a day it was ready, an asset stays on the cost account and is not depreciated. It shows apart in the movement report.
- **Depreciation** (`depreciation`) is one run a month for the company, dated on the last day, in order. The amount is what must be charged in total up to that month less what is
  charged already, so nothing drifts by rounding and a missed month is caught up. Methods: equal parts, a yearly rate of what is left, units made, or none. An asset marked as
  factory is charged to overhead, which batches take. The database refuses a second live run of a month.
- **A change of value or life** needs all earlier months posted. New terms start with the first month not charged; the old ones stay on record.
- **Revaluation:** a rise goes to the reserve after it made up for an earlier loss; a fall takes the reserve first. A write-down does the same, and taking it back stops at what the
  asset would have been worth without it. The reserve goes to owners' capital when the asset leaves.
- **Reversal** gives the asset back exactly what the entry changed, with its old life. It is refused while something happened to the asset since.
- **Equipment** records of ORYX can be linked. Finance reads them and never changes them.
- **Counts** (`asset-counts`): someone who did not count approves. An asset found elsewhere moves in the register. A missing one stays in the books until its removal is asked for.

**Tax book** (`asset-tax-book`): the same assets by the classes of the tax law, in the tax currency. The rules are a file per country (`AssetTax/ghana-v1.json`) that no adviser has checked yet.
It posts nothing. An approved year never changes; what arrives later goes into the next year.

## Leases

A lease (`FinanceLeases`) is entered with its payments and a yearly rate. Its debt is what the payments are worth on the first day, and the right to use the thing becomes an asset
`ROU-…` in the register, depreciated in equal parts over the term. Its movements (`FinanceLeaseMoves`) explain the lease liability account.

- **Exempt leases:** short ones without an option to buy, or things of low value. The company sets both limits (`lease-rules`), from a day on and with a second person: how many months are short
  (twelve at the start, which is also the most the accounting rules allow; zero means none) and the most a thing costs when new (no limit at the start; with one, each such lease states that cost). Nothing is posted at the start; each payment is rent on the day it is paid.
- **The debt is never rounded on the way.** Each month (`lease-interest`) ORYX works out what is owed at the end of the last day from the contract and from what was really paid, and posts
  the difference. A payment that is late, early or partial therefore corrects itself in the next month. A payment on the last day of a month of the lease counts as made at its end.
- **Another currency:** interest and debt go at the rate of the last day of the month, and the rest is an exchange difference. The asset keeps its first value.
- **A changed contract** (`terms`) starts on the first day of a month, when everything before is posted: new payments, rate or last day. A part given back takes its share of the asset
  and the debt, and the difference is a gain or a loss. The rest of the change goes to the asset.
- **An early end** (`end`) takes out the asset and the debt, with what was paid for it.
- **A lease from before ORYX** is entered from the day it is taken on, with the payments still to come.
- **Disclosure** (`lease-disclosure`): depreciation, interest, rent of exempt leases, cash paid, the debt due within a year and later, and the payments to come by year. The later part is
  the debt after twelve months. An older report never changes.

## What the database enforces

`FinanceLedgerSchema` adds triggers, so these hold for any code or direct SQL: decided entries, lines and rates never change; nothing is deleted; an
entry is posted only when it balances, its period is open, its accounts and rates belong to its company and another person approved it; a reversal is
the exact opposite; what a fact says and a decided rule never change; an automatic entry needs a waiting fact and an approved rule of its own company
and kind. `FinanceOpenItemSchema` adds: a match takes the same from both sides, joins posted items of one name on one account in an open month, never takes
more than an item holds on any day, never changes, and is undone only by its exact opposite. `FinanceStockSchema` adds: stock moves and batches never change, belong to a posted entry of the same company, add up to its stock lines, never take more than a batch holds on any day, and are given back exactly by a reversal; a production rate needs a second person; the cost method is fixed once goods moved. `FinanceAssetSchema` adds: moves and terms of assets and leases never change and add up to the lines of their entry on the six accounts behind the register; an entry about an asset or a lease needs them; no asset is worth less than nothing on any day; a request needs a second person and never changes once decided; a month has one live run; a reversal gives back exactly what was changed; those accounts keep their use. The one exception to "nothing is deleted" is the reset of a practice company. Posting takes a shared lock on the period row that closing will update, so nothing slips into a month being closed. A refusal has
SQLSTATE `FL001`; the service returns it as a conflict. A database owner can still disable triggers, so production access must stay limited.

## Permissions

All under Finance in the role editor. The migrations grant them to **no role**; an administrator assigns them.

| Submodule | Keys |
| --- | --- |
| Ledger Companies | `CanViewFinanceCompanies`, `CanCreateFinanceCompany`, `CanEditFinanceCompanySettings`, `CanAssignFinanceCompanyAccess`, `CanLoadFinanceSampleData`, `CanResetFinancePracticeCompany` |
| Ledger Accounts | `CanViewFinanceAccounts`, `CanCreateFinanceAccount`, `CanEditFinanceAccount`, `CanCloseFinanceAccount`, `CanEditFinanceAccountRoles` |
| Ledger Exchange Rates | `CanViewFinanceRates`, `CanCreateFinanceRate`, `CanApproveFinanceRate`, `CanRejectFinanceRate` |
| Ledger Entries | `CanViewFinanceEntries`, `CanCreateFinanceEntry`, `CanApproveFinanceEntry`, `CanRejectFinanceEntry`, `CanReverseFinanceEntry` |
| Ledger Statements | `CanViewFinanceStatements`, `CanExportFinanceStatements` |
| Ledger Open Items | `CanViewFinancePayableItems`, `CanViewFinanceReceivableItems`, `CanAllocateFinancePayment`, `CanReverseFinanceAllocation` |
| Ledger Customers and Suppliers | `CanViewFinanceParties`, `CanCreateFinanceParty`, `CanEditFinanceParty` |
| Ledger Stock Value | `CanViewFinanceStockValue` |
| Ledger Production Rates | `CanViewFinanceProductionRates`, `CanCreateFinanceProductionRate`, `CanApproveFinanceProductionRate`, `CanRejectFinanceProductionRate` |
| Ledger Assets | `CanViewFinanceAssets`, `CanCreateFinanceAsset`, `CanTakeOnFinanceAsset`, `CanEditFinanceAssetDetails`, `CanAddFinanceAssetCost`, `CanPutFinanceAssetInUse`, `CanChangeFinanceAssetLife`, `CanRevalueFinanceAsset`, `CanImpairFinanceAsset`, `CanRestoreFinanceAssetValue`, `CanDisposeFinanceAsset`, `CanMoveFinanceAsset`, `CanApproveFinanceAssetChange`, `CanRejectFinanceAssetChange` |
| Ledger Asset Classes | `CanViewFinanceAssetClasses`, `CanCreateFinanceAssetClass`, `CanEditFinanceAssetClass`, `CanChangeFinanceAssetClassRules`, `CanApproveFinanceAssetClassRules`, `CanRejectFinanceAssetClassRules` |
| Ledger Asset Reports | `CanViewFinanceAssetReport` |
| Ledger Depreciation | `CanViewFinanceDepreciation`, `CanPrepareFinanceDepreciation`, `CanApproveFinanceDepreciation`, `CanRejectFinanceDepreciation` |
| Ledger Asset Tax Book | `CanViewFinanceAssetTaxBook`, `CanAddFinanceAssetTaxOpening`, `CanRemoveFinanceAssetTaxOpening`, `CanPrepareFinanceAssetTaxYear`, `CanApproveFinanceAssetTaxYear`, `CanRejectFinanceAssetTaxYear` |
| Ledger Asset Counts | `CanViewFinanceAssetCounts`, `CanStartFinanceAssetCount`, `CanCountFinanceAssets`, `CanApproveFinanceAssetCount` |
| Ledger Leases | `CanViewFinanceLeases`, `CanCreateFinanceLease`, `CanApproveFinanceLease`, `CanRejectFinanceLease`, `CanRecordFinanceLeasePayment`, `CanChangeFinanceLease`, `CanEndFinanceLease`, `CanViewFinanceLeaseRules`, `CanChangeFinanceLeaseRules`, `CanApproveFinanceLeaseRules`, `CanRejectFinanceLeaseRules`, `CanApproveFinanceLeaseChange`, `CanRejectFinanceLeaseChange` |
| Ledger Lease Interest | `CanViewFinanceLeaseInterest`, `CanPrepareFinanceLeaseInterest`, `CanApproveFinanceLeaseInterest`, `CanRejectFinanceLeaseInterest` |
| Ledger Lease Reports | `CanViewFinanceLeaseReport` |
| Ledger Posting Rules | `CanViewFinancePostingRules`, `CanCreateFinancePostingRule`, `CanApproveFinancePostingRule`, `CanRejectFinancePostingRule` |
| Ledger Facts | `CanViewFinanceWaitingEvents`, `CanRetryFinanceWaitingEvent`, `CanDismissFinanceWaitingEvent` |

## Tests

`tests/APP.Tests/FinanceLedger`. The two worked examples of the plan must give their exact closing balances. The PostgreSQL tests make and drop their own
database; set `ORYX_FINANCE_LEDGER_TEST_CONNECTION` to a local server and a role that may create databases.

`FinanceAssetTests` checks after each story that the register and every lease schedule equal the ledger, on each month end. The lease example and the tax
allowance example give their exact amounts. On PostgreSQL ten people prepare, approve and sell at once, and direct SQL is refused.

## Not covered yet

Uploading a company's own accounts from a file, a company logo, official companies and their start approval, tax rates, cash flow and changes in equity, the part of loans due within a year, statements to customers, reminders, credit limits,
payment runs, revaluing open items at month end, items of goods received but not invoiced, a separate step that confirms the bank paid (with the daily
payments), a produced batch used as material in another batch, stock counts, writing stock down to what it can be sold for, posting from daily work, closing a month,
reopening an account, a history of account names (the activity log records each rename), depreciation by finance account of a department, assets from purchase
orders and supplier bills without typing them again, borrowing costs of a project, a lease with rent that follows an index (enter the new payments as a change), sale
and leaseback, leases to others, deferred tax, and a tax book for a country without a file of tax classes.
