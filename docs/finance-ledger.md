# Finance ledger

The finance module so far ([plan](finance-research/FIN-PLAN-03-foundation-build-plan.md), slices 1 to 6, 8, 9 and 11): companies and their setup and settings, accounts, exchange rates, entries, reversals,
the trial balance, the profit and loss, the balance sheet, open items, the value of stock and the cost of each batch, tax, payments, receipts and the bank, staff expenses, petty cash, service bills and projects,
assets and leases, payroll entries, the month and year close, the trace from invoice to supplier, recall value and batch profit, cost centres and budgets, and facts that ORYX posts by itself. It is a **preview, not official books**. It hears about [daily work](#daily-work) only when a
person connects it, and it changes nothing there: packing lists, prices, invoices and cost reports are untouched.

## Switching it on

The module is off by default. Set `FinanceLedger__Enabled=true` (or `FinanceLedger:Enabled` in configuration) and restart the API. While it is off,
every address under `/api/v1/finance-ledger` answers 404 with `FinanceLedger.Off`. Switching it off again keeps the records.

## Companies

- A company has a legal name, a ledger currency, twelve monthly periods and a list of people. Kind and ledger currency never change.
- Only **practice** companies can be created. Official books come with a later part.
- A permission key says what a person may do; the people list says in which company. Someone outside a company gets "not found".
- Legal name, address, tax number, invoice and tax currencies, and how long a rate stays usable can change in the settings.
- Daily ORYX records do not name a company. A company shows them only for the areas of daily work a person connected to it, and an area feeds one company.

## Setup packs

A pack is a data file in `APP/Services/FinanceLedger/Packs`. A new company can start from one country pack and one industry pack, so it needs no code
and no account made by hand. Version 1 has Ghana, Pharmaceutical manufacturer and Trading company.

- A pack holds accounts, what each is used for, notes, sources and the adviser who reviewed it. **Nobody has reviewed version 1**, and the readiness
  check says so. From version 3 the Ghana pack also holds tax codes, returns and the income tax calendar (see Tax).
- Applying a pack to an existing company **adds** accounts. An account number or use the company already has is skipped, with the reason. The
  person sees the list first; if the settings or the pack changed since, nothing is applied.
- It also gives a place in the statements to an account with the same number and type that has none. A place someone chose stays. The newest
  packs (Ghana 3, Pharmaceutical manufacturer 4, Trading company 4) place all their accounts; older versions place none.
- An account of the company with the number and type of a tax account and no use gets that tax use. No other use is ever given to an existing account.
- It also gives the **next version of a rule** that came from an earlier version of the same pack and that the pack changed since. A rule the company
  prepared itself, or one with a version waiting for approval, stays. The person sees which rules get a new version first.
- An account the company has without a use gets the use the pack gives it, when the number and type are the same and the use holds no open items or stock.
- Version 7 of both industry packs brings the accounts, uses and rules for payments and the bank, staff expenses, assets and leases, and payroll. Some give an account of the company its first use; the readiness check names the uses that still have no account.
- Version 8 of both industry packs brings the accounts, uses and rules for dealings with group companies. A company without a group never uses them.
- A released pack file never changes. To correct one, add the next version (`ghana-v4.json`) and pin its hash in `FinancePackTests`. Companies keep the
  version they used and are told that a newer one exists.
- A new country or industry is a new file. Account numbers and uses must not clash with the other kind of pack; a test checks every pair.

## Facts, rules and automatic entries

A **fact** (`FinanceEvents`) says what happened in daily work: the kind, the date, the source document and its amounts. A **posting rule** says which
accounts one kind of fact debits and credits, from a date. A background worker turns each fact into a posted entry.

- Finance work calls `FinanceEvents.Record` inside its own transaction, so the fact and the work are saved or lost together. Recording checks no account,
  rate or rule. The daily work of other departments does not call it: ORYX keeps what they did and reads it afterwards, see [Daily work](#daily-work).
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

## Daily work

What the stores, quality control, production and sales save every day reaches the books by itself. Nobody enters it twice, and no screen of those departments changes.

**Safety first.** Finance must never stop daily work:

- Off by default twice: the module must be on, and a person connects each area to a company from a day that is not in the past. Nothing earlier is read.
- `ApplicationDbContext.SaveChanges` looks at what is being saved and keeps a small note of it (`FinanceDailyFacts`) in the same transaction. It reads no price, account or
  rate. If finance cannot keep its note, the save goes on without it: the look-up of the connections runs behind a savepoint, and a save that fails with the notes in it is tried again without
  them. The number of saved rows a caller gets never counts them. Work that is undone takes its note with it.
- A background reader (`FinanceDailyReader`) turns each note into the facts of the ledger seconds later. What is missing makes the note wait with the reason; what ORYX cannot decide asks for a person.
- The finished-goods costing, landed cost, packing lists, prices and invoices are only read (FIN-D001). `FinanceDailyTests` runs the same work with the module on, off, and on without a connection, and compares all it leaves behind.

| Area | What is read | What the books get |
|---|---|---|
| Materials | Goods received note, decision of quality control, corrected quantity | Goods in quarantine at the price of the supplier's invoice, then usable or rejected; stock lost or found |
| Supplier invoices | Invoice of a shipment | What is owed to the supplier. A changed invoice asks for a person |
| Landed costs | Posted landed cost, top-up, cancellation | The cost of freight, duty and clearing on the batches it belongs to; a top-up follows the goods into batches, stock and sales |
| Production | Material used by a batch | Work in progress |
| Finished goods | Transfer note received, counted or given back, packs destroyed | The finished batch at its cost, and what is lost |
| Sales | Proof of delivery, waybill of a deal, credit note | The sale and its cost, only for packs that arrived. Packs that did not arrive ask for a person |
| Payments | Approved payment | Nothing, until a person confirms that the money moved |

**Payments.** An approved payment is not yet money that moved. It waits on the page until a person other than the one who recorded it confirms the day, and the bank account once the company has one.
It is posted at once and settles its document. A payment is refused when a payment run already holds the document, or when it is already settled, so the same money is never posted twice. The key is the same as for payment runs, `CanConfirmFinancePaymentPaid`.

**Hours of a batch.** ORYX has no record of labour and work centre hours per batch. A person enters them against an approved production rate and another person approves them, which charges the batch. The setting `approval.batch-hours` can allow one person.

**Nightly check.** Some work goes around the save: a repair in the database, `WaterStockMaintenanceService`, or `MaterialRepository.ResolveInconsistencies`. Each night, from the hour in the setting `daily.check-hour`, ORYX compares the records of every connected
area with its notes and lists what is missing, what waits longer than `daily.wait-hours`, what needs a person, where a batch holds another quantity, and which batches stay open longer than `daily.open-batch-days`. A person can bring a missing record in; if its month is closed it is posted today.
At most 500 records of a kind are listed. The same check can be started by hand, and the close of a month shows it as "Daily records are in the books".

**Settling.** A person can have a record read again, close it with a reason when it needs no entry, or write off goods that did not reach the customer.

Not read, so a person enters them: general store items, opening stock imports, materials used for research, white placebo, the older "paid" mark on supplier invoices, and an invoice that is issued before the goods arrive. The bill of a supplier is entered before its batches exist,
so it does not name them. A receipt that was entered on account and not matched with an invoice cannot be recognised as the same money. The check does not compare issued or cancelled invoices and later changes of a supplier's invoice.

`FinanceDailySchema` adds: what daily work said never changes; a connection keeps its area and day, and only one is live for an area; hours need a second person; a result of the check never changes; nothing is deleted.

## Practice company: sample and reset

`Samples/` holds one invented story for each industry pack, as facts and rates, not finished entries. `POST companies/{id}/sample` saves them in an empty
practice company and the worker posts them. The pharmaceutical story is example 1 of the plan and must end in its exact balances.

`POST companies/{id}/reset` removes every entry, match, batch, rate and fact of one practice company, and the names those facts brought, reopens its months and starts its
numbers again. Its budgets and held money go too. Accounts, cost centres, rules, settings, people and names added by hand stay. The database allows these deletions only for a practice company, only for the one named in that transaction.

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
| Expenses (36) | | There are no types of expense, one has an account that is closed or has a use of its own, or petty cash has no account for differences |
| Advances to staff (37) | | An advance is past the day the person should have accounted for it |
| Months of depreciation and of lease interest | | A month that is over has something to charge and is not posted |
| Payroll setup | A pay item or department goes to a use without an account, or to a closed account | No pay items or departments yet |
| Payroll debts | | A debt is past its day, or a posted ORYX run was cancelled |
| Budget | | No budget is approved for this year. A budget is optional |
| Interest of loans | | A running loan has no interest in the books up to the last month end. Shown once there is a loan |
| Repayments and papers | | Something for a bank is past its day. Shown once there is a loan, credit or guarantee |
| Supplier rebates (only with an approved agreement) | Rebates have no accounts or posting rules | A claim is not credited in time |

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

## Supplier rebates

What a supplier gives back when enough is bought. It **lowers the cost of the goods; it is not income** (IAS 2, paragraph 11). `FinanceRebates` keeps the agreement, the recorded
rebate, the claim, the credit and the difference. Purchasing screens, landed cost and prices do not change.

- **Agreement:** supplier, first and last day, items (or everything it delivers), currency, and up to 10 steps by quantity or by value. A step gives a percentage or an amount for each unit,
  for all purchases or only for those above the step. With growth, a step is a percentage above earlier purchases. The days to claim and to be credited are terms of the agreement.
  Another person approves it. Its terms never change; it can end early, once, with a reason.
- **What counts** is read from posted entries, never from orders: goods received from the supplier in the period and **accepted by quality control**. The day of the receipt decides, also when quality
  control decides later. Rejected goods, and receipts that were reversed, do not count. A receipt without batches does not count.
- **Never twice:** two approved agreements of one supplier may not share an item on the same day. The database asks the same. A batch that came in two deliveries is shared by quantity.
- **Recording** (`accruals`): one person prepares the rebate up to a day, another approves it, and it is posted at once. It is worked out for each batch and follows the goods to where they are now, in the same way as a
  late cost with a negative amount. Goods still in quarantine keep their full price, because they may go back at it. A month later only the change is posted.
- **Before a step is reached**, a person may count on it by entering what the whole period will reach, with a reason. The purchases so far then take their share. If the target is missed, the next
  recording takes the rebate back from the same goods. A rebate that is counted on cannot be claimed.
- With an average cost, a rebate can be more than the value that is left in stock. What does not fit lowers the cost of sales. An amount for each unit never makes a cheap or free batch cost less than nothing; dearer batches of
  the agreement then carry more of it. A rebate as high as the goods cost is refused.
- **Claim:** what is earned and recorded moves to an account of claims, as an open item with a due day. **Credit:** the supplier's credit note settles the claim and lowers what the supplier is owed. The same number is
  accepted once.
- **Difference:** when the supplier gives less or more, a person says why and another approves. The amount goes to the goods that brought the rebate.
- **Late** lists rebates not claimed in time and claims not credited in time. **Proof** compares agreements and claims with their two accounts on any day.
- An agreement in another currency keeps its amounts in that currency. Changes in rates between recording, claim and credit are exchange differences. Open claims are revalued at the end of a month as receivables.
- A mistake is reversed through its entry. The rebate then counts as not recorded, the claim as not made, or the credit as not given.
- **Month close** has a task for it: a change that waits blocks the month, and a rebate that is earned and not recorded needs a signature.
- Facts `SupplierRebateRecorded`, `SupplierRebateClaimed`, `SupplierRebateCredited` and `SupplierRebateReduced`; uses `SupplierRebates` and `SupplierRebateClaims`. Pharmaceutical manufacturer 8 and Trading company 8
  bring the accounts and rules. A company from an older pack applies the newer one.
- **Not covered:** free goods as a rebate (they are a receipt with their own batch), a rebate paid into the bank, tax on the credit note, counting purchases by the date or payment of the bill.

## Closing a month

`close` lists the years and months, `close/{period}` shows one month with its tasks. Months close in order, and only the last closed one can open again.

- Each task is **ready**, **to sign** or **blocked**. To sign needs a person who writes down what proves it, such as a statement number. Blocked must be put right
  first; nobody can sign it away. A signature with the result "problem" also stops the close.
- A signature keeps a mark of the figures the person saw. When they change, it stops counting and the task is signed again.
- **Whoever signed a task cannot close that month.** The closing keeps every task as it stood, who signed it and the last entry number.
- **Opening again** takes two people: one asks with a reason, another approves. Every task is then signed anew. The person who asked may only withdraw the request.
- A fact dated in a closed month waits. The closed month shows how many do; open the month again, or set the fact aside.
- A practice company may close a month before it is over, with a signature. Official books may not.
- Closing takes the company's lock and then the month's row, which every post and match also takes. Nothing slips into a month that is closing.

### Adding a check

Write a class that implements `IFinanceCloseCheck` and register it once with `services.AddScoped<IFinanceCloseCheck, MyCheck>()`. The page, the signatures, the lock
and the record of the closing need no further code. Return `Ready`, `ToSign` or `Blocked` with one or two sentences a bookkeeper can act on. A check only reads, looks at
everything up to the last day of the month, and starts no transaction. For `ToSign` give a mark (`seen`) that changes when the figures behind it change. Never
change a `Key`, because signatures keep it. The ledger's own checks use `Order` 10 to 200.

### Revaluation

Open items and money in other currencies are worked out at the newest approved rate for the last day of the month (`close/{period}/revaluation`). The difference is posted by
the rule for `BalancesRevalued` on accounts of its own (uses `ReceivablesRevaluation`, `PayablesRevaluation`, `MoneyRevaluation` against `UnrealisedExchange`) and
**taken back on the next day**, so documents keep their amount and ageing still equals its account. Done again, it posts only what changed. The last month of a
year needs the next year to be open. An area whose accounts hold money, such as more banks or loans, registers an `IFinanceMoneyAccounts` that names them.

### Year end

`years/{year}` opens the next twelve months. When every month of a year is closed, `years/{year}/transfer` prepares the entry that moves its profit to the account used for
`RetainedEarnings`. It is dated on the first day of the new year and another person approves it, so the old year's trial balance keeps its income and cost, and the profit and
loss leaves the entry out. The first month of the new year cannot close before it. If the old year is opened and changed, prepare it again: only the
difference moves. It cannot be reversed. Pack version 6 sets that use on 3100; a company from an older pack sets it on the accounts page.

## Settings of a company
`settings` returns what a company decides for itself, described by the server: group, name, explanation, the values it takes, the value in use and the usual one. The page draws itself from that.

- **Second person** (`approval.<document>`), on by default: ledger entries, exchange rates, posting rules, labour and overhead rates, closing a month and opening one again. Off means the person who prepared the
  document may approve it. Approving stays its own step with its own key, and the record shows both names. The value that counted **when the document was made** decides, so a waiting document keeps its rule.
- **Bank payments, bank accounts of the company and bank details of suppliers have no switch.** They always need two people.
- **Month close** (`close.<check>`): the month cannot close, a person may sign it with a reason, or not checked. A check that returns `AlwaysRight` is not offered: the month is over, earlier months, the moved profit and entries that wait.
- **Own close tasks** come after the checks. Each may name the person who signs it. Stopping one leaves closed months as they were.
- **Changing** one asks for a reason and another person. That rule has no switch. The person who asked may only withdraw. One change of a setting waits at a time.

`FinanceSettingChanges` only grows: old value, new value, who asked, who decided and when. The value in use is the last approved one, else the default in code.

### Adding a setting
Implement `IFinanceSettingSource` and register it with `services.AddScoped<IFinanceSettingSource, MySettings>()`. Read it with `FinanceSettings.Value(db, companyId, key, standard, moment)`. For the second person of a
document, add its key to `FinanceSecondPerson`, ask `FinanceSecondPerson.Refused` in the service, use `finance_ledger_second_person(company, key, moment)` in the database rule, and send `OwnMayApprove` with the document. A key never changes.

## Tax

**Preview, not checked by a tax adviser.** ORYX sends nothing to a tax office and moves no money: a person files, pays, and records it here.

### Codes and rates

- A **tax code** says what a tax is for, how it is treated, which return it belongs to and the taxes and levies inside it, each with its rate. No rate is written in code: codes come from
  the country pack or from a person, with the law and the day it was read. A new country needs a new pack file and no code.
- Every code waits until another person approves it, also in a practice company. A decided code never changes; a new rate is the next version, from its day. A day always uses the version of that day.
- A part can be worked out on top of earlier parts (VAT on value and duty), can be never claimable, and can have no rate when only an assessment says the amount (import duty).
- VAT withholding is switched on by approving `WHT-VAT`. Leave it waiting for a company the tax office did not appoint.

### How to ask for the tax on a line

This is the only way. Other parts of ORYX never work out or post tax.

1. To show it, call `FinanceTaxes.Quote(company, { Code, Base, CurrencyId, Date, PartyId, Assessed }, person)`, or `POST tax/quote`. It returns each tax, what can be claimed, what is a cost and the total. It saves nothing.
2. To post it, put a `FinanceEventTax` in the fact's `Taxes`: code, value before tax, currency, and when known the invoice number (`Evidence`). Give the other amounts of the fact **without** the tax.
   Posting adds the tax lines and puts the other side on the supplier, customer, creditor, claim, tax office or bank line of the rule, in that order. Document and tax become one open item.

| Case | What to send |
|---|---|
| Bill or sale with tax | The code on the bill or sale. `Reason` says why a sale is exempt or zero-rated |
| Credit note or return | The same code with `Credit = true` |
| Payment with tax kept back | The money that left the bank as `paid`, the bills in `Settles`, and the `WHT-…` code on the value before VAT. The bill is settled with both. Do not send a `settled` amount: that one is taken as the whole already |
| Cost that already includes tax that cannot be claimed | `CostInValue = true`: the tax is noted and not posted again |
| Import | A `TaxCharged` fact, or the import code with the assessed amounts in `Assessed` |

A code that is missing, waiting or ended makes the fact wait with the reason, like a missing exchange rate.

### Reports, proofs and certificates

- Each tax is one row on one posted entry line (`FinanceTaxLine`), so a report and the account are the same figures. The report shows each tax account beside the ledger on any day, and separates lines entered by hand without a code.
- Amounts are kept in the document, ledger and tax currency. An amount already in the tax currency goes on the return as it is.
- Purchase tax counts in a return only with an invoice number, and a customer's withholding only with its certificate. The number can be added once, later. Tax kept back from a supplier gets a certificate number from ORYX.
- Withholding starts when what was paid to a name in the calendar year passes the yearly amount of the code; only the payment that passes it and later ones are withheld from. A certificate of exemption frees a name until its last day.

### Returns

- A return takes every posted tax line up to the last day of its month that no return took yet. Shared purchase tax is claimed by taxable sales ÷ all sales, with the limits of the country. A claim whose time ended becomes a cost.
- One person prepares it, another approves it. Approval posts the entry that empties the tax accounts at the ledger amounts they were posted at, puts what is due on one account in the tax currency, and sends the rest to exchange differences.
- An approved return **locks its month**: no tax of that return can be posted, approved or reversed in it. Late tax is dated in an open month. A return never changes; the next one corrects it, and carries a credit forward.
- Payments are recorded for a return, for import taxes, for an income tax instalment and for income tax. They cannot be more than what is due.

### Income tax

- The calculation starts from the profit in the books. Accounts labelled "left out" are taken off, and a person adds adjustments, losses, income at another rate with its proof, and differences between book and tax values.
- It gives income tax, levies on profit, deferred tax, what was paid in advance, certificates with and without proof, and why the charge is not the general rate. Deferred tax uses the newest approved rate. A deferred tax asset needs a written reason.
- An estimate posts nothing and feeds the instalments of the calendar. A final one posts on approval; a later one posts only the difference. An account without a label stops the approval, and an entry posted afterwards marks the calculation out of date.

### Defaults to confirm with an adviser

Tax that cannot be claimed is an expense unless the fact says it is inside the value. The claim limit counts from the day of the document. Income tax is worked out in the ledger currency and turned into the tax currency at the rate of the last day.

## Payments and the bank

ORYX **prepares payment files and keeps records. It never connects to a bank.** A person takes the file to the bank, and tells ORYX what the bank did.

- **Bank accounts** (`bank-accounts`): one ledger account each, a currency, and two limits: the most in one payment and the most in one day. Another person approves an
  account and every later change of its limits. Its name, number and currency never change; close it and add another one instead.
- **Bank details of a supplier** (`bank-details`): one person enters them with the evidence, another approves them after calling somebody the company already knows, and writes
  down whom and when. The page warns when the number differs from the one used until now or belongs to somebody else. Approved details can be paid after some days
  (3 by default, a payment setting of the company). New details replace the old ones only when they are approved.
- Account numbers are masked everywhere. Seeing a whole number needs a permission of its own. The activity log and the error log store **no request or response body** for addresses with a part
  that starts with `bank-`. Every address that carries a whole number has such a part.
- **Payment run** (`payment-runs`): one person picks bills, or parts of bills, and another approves. ORYX makes one payment for each supplier, currency and account. What a payment takes
  is reserved until the bank paid or refused it: no other payment and no match by hand can take it too. Limits, holds and bank details are looked at when the run is prepared, approved and sent.
- **Hold** (`payment-holds`): stops payment of one bill or of everything to a supplier, with a reason, until somebody releases it.
- **Bank file** (`payment-runs/{id}/bank-file`): CSV or ISO 20022, as the bank account is set up (see below). A run has one file. Taking it again gives the same bytes, and ORYX keeps its SHA-256. `check` compares
  a file with it, so a changed account number is found before the upload. Cheques go out without a file and each needs its number.
- **Nothing is in the ledger until the bank paid.** Confirming posts the fact `SupplierPaid`, `CreditorPaid` or `CustomerPaid` on the day the bank took it, and matches the bills. A payment in another currency
  needs the amount that really left the bank. It is refused when that is far from the approved rate (20% by default, a payment setting), because a slip would become a large exchange difference.
- **Failed:** the bank never paid. Nothing is posted and the bills can be paid again. **Returned:** the bank paid and the money came back. ORYX takes the matches back, posts the opposite and the
  bills are open again. Only a whole payment can be returned. The entry of a payment or receipt cannot be reversed by hand, because the payment would still say "paid".
- **Money received** (`receipts`) names the customer and, when known, the invoices. The same reference, day and amount is refused twice. **Money between own accounts** (`bank-transfers`) goes through the
  account for money on its way, so both accounts are right on the days between.

### What a company chooses

Every change is a new version: one person asks, another approves, and the version in use counts until then. The newest approved version counts, older ones stay to read.

- **Payment settings** (`payment-settings`), one set for each company:

| Setting | Default | What it does |
|---|---|---|
| Waiting days of new bank details | 3 (0 to 60) | Days between the approval of a supplier's details and the first payment to them. A change also counts for details approved before. |
| Receipts need a second person | No | A receipt waits (`waiting-receipts`) and is posted when another person approves it. |
| Transfers need a second person | No | The same for money between own accounts (`waiting-bank-transfers`). |
| The approver of a run may confirm it | Yes | When off, the person who approved a payment run cannot record that the bank paid its payments. |
| Days new bank details are pointed out | 30 (0 to 365) | A payment run shows for so long that the supplier's details are new. |
| Difference from the approved rate | 20% (1 to 100) | What the bank moved for a payment or a transfer in another currency is refused when it is further from the approved rate. |
| Days a match may be before and after | 120 (0 to 365) and 7 (0 to 60) | How far from a line of the bank an entry or a payment run is still suggested. A person decides. |
| Weeks of the cash position | 13 (1 to 52) | How far the forecast looks ahead. What is due later stands in one sum. |
| Days between agreements with the bank | 45 (1 to 366) | The setup page warns when a bank account was not agreed for longer. |

- **Waiting receipts and transfers:** recording answers with `waits`. Nothing is in the ledger before the approval. Then everything is checked again, because an invoice may be paid or a month closed by then; what no longer fits stays waiting
  until it is rejected with a reason. The entry names the person who recorded it. What already waits still needs its approval after the setting is turned off. Recording a return takes one person and its own key.
- **Payment file set-up** (`bank-accounts/{id}/file-setups`), for each bank account:
  - **CSV:** which columns, in what order and with what headings; the separator (comma, semicolon, tab or upright line); the form of dates (`yyyy-MM-dd`, `yyyyMMdd`, `dd/MM/yyyy`, `dd-MM-yyyy`, `dd.MM.yyyy`, `MM/dd/yyyy`); headings on the first line or not.
    The account number and the amount must be there. Without a currency column, a run with another currency than the account's gets no file.
  - **ISO 20022:** `pain.001.001.03` or `pain.001.001.09`.
  - Without a set-up the person who makes the file chooses between the standard CSV file and `pain.001.001.03`. With one, the set-up decides. Amounts always have a point and two decimals, and text that starts like a formula always gets a quote mark in front.
  - A run remembers the set-up its file was made with, so its file and its hash stay the same after the set-up changes.
- **Always two people:** payment runs, bank accounts and their limits, bank details of suppliers, and every change of a setting or a payment file. The agreement with the bank takes two people as well.

### Statements and agreeing with the bank

- **Statements** (`bank-accounts/{id}/statements`): CSV, MT940 or CAMT.053. ORYX shows what it read before anything is saved. A file is refused as a whole when its balances do not add up, a date can be read in two ways,
  an amount is unclear, it is for another account, or days are missing since the last one. Lines that an earlier file already had are left out. The first file starts with a line for its opening balance.
- **Matching** (`lines`, `matches`): ORYX suggests ledger lines and payments with the same amount near the day, and says why. It is certain only with one candidate that also has the reference or the name. Nothing is matched
  without a person. A matched line of the bank can confirm a payment. A charge or interest is posted from its line. A line can be explained without an entry, with a reason.
- **Agreement on any day** (`report`): the ledger balance, less what the bank does not have yet, plus what the books do not have yet, equals the statement. It is worked out from the dated lines, so an earlier day keeps its answer.
  One person prepares it and another approves. It then locks the statement lines and matches up to that day; only the newest can be opened again. A later entry in the agreed time shows as a change.
- **Cash position** (`cash-position`): each account in the ledger and at the bank, payments under way, and the weeks ahead (13 by default, a payment setting) with what is due in and out by currency. Late items stand in the first week. Loans, wages and tax are not in it.

## Staff expenses, petty cash, service bills, prepaid costs and projects

One record, `FinanceExpenseDocuments`, serves every kind. One person prepares it, another approves it, and approval saves a fact. The approver may not be who made it, whose
money it is, or who keeps the box. ORYX works out the amounts under the company's lock (`FinanceExpensePosting`), so a document never changes a balance twice.

| Kind | Fact | What the entry does |
| --- | --- | --- |
| Claim | `StaffClaimApproved` | The cost, against what is owed to the person or the advance they used |
| Advance, when it is paid | `StaffAdvancePaid` | From the bank or a box to an advance |
| Money given back | `StaffAdvanceReturned` | The other way; the exchange difference is a gain or loss |
| Petty cash voucher, top-up, banking, count | `PettyCashSpent`, `PettyCashMoved`, `PettyCashCounted` | Cash leaves a box at the average rate it came in at |
| Service bill | `ServiceBilled` | The cost or a prepaid cost, against the supplier, as an open item |
| Month or end of a prepaid cost | `PrepaidCostUsed` | From paid ahead to the cost |
| End of a project | `ProjectFinished` | From the asset being built to its final account |

- **Accounts:** a rule line on the use `NamedAccount` takes the account from the amount itself (`FinanceEventAmount.AccountId`). A document can name only an open account without open items,
  stock, a register or a use of its own; the pools for labour and overhead are allowed. The account of each line is fixed at approval.
- **Everything a company may decide differently is its own setting** (`expense-settings`), with a usual value until it sets its own: receipt needed from (0), oldest cost (90 days), longest trip (366 days),
  most for one advance (no limit), days to account for an advance (30) and the longest anybody can be given (366), days between reminders (7), latest due day of a bill (730 days), longest spreading (120 months), the account for cash
  differences, the exchange rate of costs paid from an advance (that of the advance, or that of the day of the claim, which books the difference as a gain or loss), the smallest asset a project may make (`AssetFrom`, no smallest amount),
  and the limits of each type of expense and each cash box. An empty limit is no limit.
- **Changing these rules** needs a second person. A change is a whole new row that counts from a day on and is never edited, so `expense-settings/history` shows who asked, who decided, when, and the values before and after. Only the first
  rules of a company may start in the past; a later change that waited past its day counts from the day it is approved. One change waits at a time. A document is measured by the rules of the day it was sent, or of its own date for its longest times.
- **Types of expense** carry the account and whether training-like costs are never part of an asset. The limits that count today are read with them.
- **Warnings** for the approver: a receipt, receipt number, or day and amount used before by anybody; no receipt; limits; old costs; overlapping allowances; an open or late advance; the agreed
  price of a service memo; the budget of a project. Approving in spite of one needs `CanApproveFinanceExpenseException` and a reason. The approver names the warnings they saw, so a new one
  stops the approval. A warning never accuses anybody.
- **Claims** are the only kind with a draft. The approver chooses the day in the books, from the last cost to today. What an advance covers is taken at the rate the company chose; the rest is owed.
- **Paying a claim** is not done here. A payment records `StaffClaimPaid` (103) with the amount `paid`, the party `employee:{id}` and `Settles` = `expense:{claim id}`.
- **Travel allowance:** one person enters an amount for a day in a place, for everybody or for one staff level, another approves it. The amount for the level of the traveller that counts on the first day is used, else the one for everybody, for whole or half days.
- **Who may not approve** is decided in one place, `FinanceExpenseApproval`, by the name of the document: whoever prepared it, gets its money or keeps its cash.
- **Petty cash:** a box has one keeper, one currency and a fixed amount. A top-up never brings it above that. On no day may the books show less than nothing in it. A count says what
  the box should hold; when it agrees nobody needs to decide, otherwise a second person approves the difference with a reason. Only an empty box can close.
- **Service bills:** a supplier's number is accepted once. A line can be spread over 2 to 120 months.
- **Prepaid costs:** `FinanceExpenseWorker` looks every hour and saves one fact for each month that ended, dated on its last day, or on the bill when that came later. The parts add up
  to the last cent. The rest can be made an expense at any time. Taking back a month stops the plan, because the cost is being corrected; what is left can still be ended. Taking back the
  end starts the months again, unless one of them was taken back before.
- **Projects** show what they cost from posted entries only. Costs are an expense until a second person approves that they are an asset from a day; what was an expense before stays one. A
  type that is never part of an asset, such as training, stays an expense. A project finishes only when all its documents are in the books.
- **Reversing** the entry marks the document as reversed, and it then counts nowhere. Whatever was built on it must be reversed first.
- A project already running when the books start says what was spent before (`SpentBefore`). It counts against the budget and is not booked again. A usual type for validation and
  qualification is an expense like the others, and becomes part of an asset only by the same approved decision.
- **Travel allowances** say whether they are taxed as pay (`IsTaxed`). The claim shows it and warns nobody; payroll taxes them, not this part.
- **Proof:** `expense-balances` shows claims, advances, petty cash and prepaid costs beside their accounts on any day. What was entered by hand is counted by itself. `FinanceExpenseMoves`
  is the register behind petty cash, prepaid costs and projects; an account keeps its register (`FinanceAccount.Register`) when it loses its use.
- **Receipts** are private. The first bytes decide the type (PDF, JPG, PNG, WebP or HEIC, up to 10 MB). Only `expense-receipts/{id}` opens them: for who added it, whose claim it is, or who may
  see all documents of that kind. The general file addresses refuse their bucket, `financereceipts`. Only who added a file can put it on a document.
- A late advance sends `StaffAdvanceDue` to the person, or without an account to those who look after advances, once in each reminder period.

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

## Payroll entries

The books hold approved payrolls as **totals**. The ledger calculates no pay: HR payroll or an outside payroll does. No table, fact, answer or entry of
the ledger holds a name, a staff number or the pay of one person.

- **Two ways in.** An approved run of ORYX payroll (`payroll/oryx-runs`), which ORYX adds up itself, or an Excel sheet of totals (`payroll/sheets`) with the columns
  Department, Pay item, People and Amount. Any other column or tab is refused, an error in any row saves nothing, and errors name the row without repeating
  what it says. The file is read and forgotten. The net pay typed from the payroll report must equal that of the sheet.
- **One person brings a payroll in, another approves it.** The approval saves one fact (`PayrollApproved`) in the same transaction, and the worker posts it, dated the last
  day of the period. For an ORYX run the approval compares the run again by pay item; if it changed, it must be brought in anew. Someone who only moved
  to another department since then changes nothing.
- **Never twice.** One live payroll per run, reference and set of totals, and one regular payroll per staff group and period. ORYX has one payroll, so a run goes into the
  books of one company only. An extra payroll is off-cycle; a correction names the approved payroll it corrects and holds only the differences, below zero too.
  To take one back, reverse its entry; the right one can then be brought in.
- **Small groups are joined.** A cost or a pay item that stands for fewer people than the *smallest group* (5 at first, from 3 to 100) is joined with another before anything is saved. A payroll for
  fewer people than that is refused. Pay and employer costs of a department are one amount. What is owed to one body must stay exact, because it is paid exactly, so it is shown only as
  a total without a number of people. Changing the number needs a reason and a second person, counts from the approval, and every change stays on record.
- **Setup** (`payroll/setup`). A *pay item* is pay, a deduction or an employer cost; the last two name the debt they make, who is owed and the day it is due. *The usual items* add
  the codes ORYX runs use. They and their due days are working defaults for the payroll adviser to check. A *department* shares its cost over accounts, up to 100 percent; a part that goes to the labour account can
  name a work centre. A run with a department that is not set up is refused and names it.
- **Debts.** Net pay, income tax of staff, social security, the second and third pension tier, other deductions and loans to staff are open items (`payroll/debts`), each body a name
  of its own, equal to their accounts on every day. A payment (`PayrollDebtPaid`) names the payroll it settles and is matched when it is posted; one that comes to another amount than it says waits.
  A loan repayment lowers what staff owe. If more was taken back than the books show as lent, the payroll says so.
- **Leave and end of service** (`payroll/provisions`) are entered as the whole amount owed on a day. ORYX posts the change since the last one, in order of date. The same day again corrects it.
- **Labour cost** (`payroll/labour-cost`) puts what payrolls cost in each work centre beside what batches took at the approved production rates. It changes no rate and no batch.
  The labour account keeps the difference until it becomes an expense, so labour is recorded here **or** by a labour cost fact, never both for the same wages.

## Cost centres

A cost centre is a part of a company that income and costs are counted for, usually a department. It is **optional**: a line without one posts as before.

- It has a code that never changes, a name, at most one ORYX department and a manager, who may see its budget. A department has one cost centre in a company.
- An entry line and an amount of a fact can name one (`CostCentreId`). It goes on every line made from that amount except on accounts of customers and suppliers, whose balances belong to the whole company.
- An account can ask for one (`NeedsCostCentre`). Then an entry made by hand must name it; a fact without one still posts, so daily work never stops.
- A closed cost centre takes nothing new. A fact that names it waits, and goes through when it is opened again. It cannot close while an entry waiting for approval uses it.
- A reversal keeps the cost centres of the entry it reverses. `FinanceCostCentres.OfDepartment` finds the one of a department for facts that only know the department.
- **Who names it now:** each cost of an expense claim, petty cash voucher or service bill can, and otherwise takes the one of the person's department when it is posted; a month of a prepaid cost follows its bill. A payroll cost
  takes the one of its department; a joined group names none, because it is more than one. A bank charge or interest can name one. Other areas leave it empty.

## Budgets

A budget plans the income and cost accounts of one financial year, month by month, in the ledger currency, for the whole company or by cost centre.

- **Versions.** A year has one original. A revision or a move makes the next version, with a reason. An approved version never changes, so the original, every change and who approved it stay. If another version is approved while one is
  prepared, the late one cannot be sent: it would undo that change without anyone seeing it.
- **Where the lines come from.** Empty, last year (its first months as posted, the rest from its budget) with a percentage, another version, or a file. A total is spread evenly or as last year ran, and the months add up to it to the last cent.
- **File.** The screen reads the sheet and sends its rows as words (`POST budgets/{id}/import`). One bad row loads nothing, and every bad row is named. An export carries the notice, the company, the person and the time.
- **Moves** (`budget-transfers`) take from one cost line and give to another in the same months. The total stays. The line must have the amount when it is approved, not only when it was asked for.
- **Forecasts** stand beside the budget: posted months and the budget for the rest, changed by a person. A forecast never allows spending.
- **Comparison** (`budget-comparison`): original, budget, posted, held and difference for some months, and the budget and forecast of the year. Above zero is better than planned. The posted figures are the posted lines of the ledger and nothing else.
  The entry that moves the profit of a year is left out, because it is neither income nor cost of the next one; `movements?withoutYearTransfer=true` shows the same lines. Managers have an address of their own (`budget-comparison/own`) that
  answers only for the cost centres they manage.

### The check before money is spent

`FinanceBudgetControl` answers for a request or an order: within budget, warning, stopped, or **cannot check** with the reason (no cost account, no price, no rate, no line in the budget). "Cannot check" is never shown as within budget and is listed. **No daily screen calls it yet.**

- `Check` only answers. `Hold` checks and holds the money in one go, under the lock of the company, so two people cannot use the same money. Inside a transaction of the caller it is saved or lost with it. `Release` gives money back, or only what is open.
- Free = budget - posted - ordered - requested. When a request becomes an order, `Replaces` gives the old hold back in the same step. `StepKey` names the action; sent twice it counts once.
- A warning needs a reason before it holds. A stop needs a reason and another person with `CanApproveFinanceOverBudget`; an automatic approval can never be that person.
- What is held is a management record. It is not in the ledger. Bills are never refused for a budget.
- A line for the cost centre counts first. A budget line for the whole company counts only when no cost centre has a line for that account.

### What a company chooses

- **Over budget** (`budget-rules`), from a day, for the company or for one account: do nothing, warn or stop; the months compared (year to date, the month, the quarter, the whole year); and how many percent over is accepted. Every change has a
  reason and another person approves it. Without a rule ORYX warns, on the year to date, from the first cent. Earlier rules stay and keep counting for earlier days.
- The second person for budgets, moves, forecasts and these rules (`approval.budget`, `approval.budget-transfer`, `approval.forecast`, `approval.budget-rule`), and how many years ahead a budget can be made (`budget.years-ahead`, 5), are in the settings of the company.

## Credit, collections and customer losses

What each customer may owe, what happens when goods leave, how debts are followed up and what is given up. Nothing here changes orders, packing lists, prices, invoices or credit notes,
and **ORYX never sends anything to a customer**: it prepares, a person sends.

- **Limits** (`credit/limits`). An amount with a currency and a first day, asked for by one person and approved by another. A later limit takes over on its day; earlier ones stay. No amount means
  no limit. What a customer owes (`credit/customers`) is its open items, and by the credit rule also goods delivered and not invoiced and approved orders not delivered yet, in the currency of the limit.
- **The credit rule** (`credit/rule`) is dated and needs two people: what counts, how many days late puts a customer on hold, whether a customer without a limit is on hold, whether disputed amounts count,
  and what a hold does to a delivery: **nothing** (the default), **warn** or **stop**. Only one company can check deliveries, because daily records name no company.
- **Dispatch** asks `IDeliveryCredit` once, before its own transaction. The answer is empty, so goods leave as always, when finance is off, no rule is in use, the customer is not on hold or is
  released, or when finance fails, answers too late (5 seconds) or cannot work the amount out. A stop names no amount. Each warning, stop, released delivery and one that could not be worked out is kept (`credit/checks`).
  Two deliveries at the same moment can both pass, because dispatch waits for no lock of finance.
- **Release** (`credit/releases`). Lets goods leave for a customer on hold until a day, for a reason, and up to an amount if one is given. A second person approves it unless the company setting `approval.credit-release` says otherwise. It can be ended early.
- **Collections** (`collections`). The list by age is made from the open items, with the last reminder, the next one due, the promise and the day to follow up. Reminder levels (`collections/reminder-levels`)
  hold a number of days and a text with `{customer}`, `{company}`, `{date}`, `{invoices}` and `{total}`; a reminder keeps the text it was made with. Levels go one after another, with the days between them. A person prepares a reminder, sends it
  outside ORYX and records how. A promise to pay is **kept**, **partly kept** or **broken** by the receipts posted after it; there is one open promise for each customer and currency.
- **Statements** (`collections/customers/{party}/statement`): opening + charged - paid = closing for each currency, with the closing balance by age. Taking one out for print or Excel has its own key and is logged.
- **Disputes** (`disputes`) name an invoice, an amount, a reason and who looks after it, and end with an outcome. They post nothing. The credit rule says whether the amount is left out of reminders and holds.
- **Expected losses** (`credit-losses`). Approved rates for each age (`credit-losses/rates`) times what is open at a month end, or a person's own assessment of one customer. Another person approves; the figures are worked out again at that moment and a
  difference refuses. The fact `ExpectedLossSet` states the whole amount needed, and only the change is posted; without a change nothing is. The task `expected-losses` of the month close needs a signature while customers owe money and no approved, posted amount fits it.
- **Write-offs** (`write-offs`) take an open invoice, or a part of it, off the books against what was set aside, with two people. If the customer pays after all (`write-off-recoveries`), it owes that part again and the income is
  shown on its own account, so the payment is recorded and matched as always. Output tax is not changed by a write-off; ask the tax adviser when it can be claimed back.

Working defaults to confirm: 30 days late, delivered goods and approved orders count, disputed amounts count for a hold and are left out of reminders, reminders after 7, 30 and 60 days. There are no default loss rates.

## Trace, recall value and batch profit

Three pages that read what is already posted. They save nothing and keep no figures of their own.

**Trace** (`trace`, `trace/{id}`) starts from a customer invoice, a batch or any entry with goods. From an invoice it goes back to its batches, the materials in them, the
supplier's documents and every entry between. From a batch it goes back in the same way, and forward to the batches it was used in and the customers.

- The supplier's invoice is found because its fact **names the batches** (`Stock.Lots` on `SupplierInvoiced`: key, quantity and, when known, amount). This changes no
  posting. An invoice without batches posts as before, but a trace cannot show it and says so.
- An invoice for several batches gives each its own sales when its fact states an amount for each batch. Otherwise ORYX shares the amount, by quantity for one item and by cost for
  different items, and marks it **shared**.
- The cost of a sale is the actual cost, with bills that came later. A reversed sale counts no goods.

**Recall value** (`recall-value`, `recall-value/{batchId}`, on a day) takes one batch and every batch it was used in, whole. *In stock* and *in production* are values in the
books; *sold* is what customers were charged for these goods; *still owed* is the whole open amount of the invoices that have them. It starts no recall and changes no stock.

**Batch profit** (`batch-profit`, `batch-profit/rows`, by batch or by product) is sales less the actual cost of the goods sold between two days. Goods rejected or lost stand
beside it and are not taken off. A late bill lowers the profit in the days it is dated, not when the goods were sold. The page proves itself: for revenue, cost of
sales, quality loss and unabsorbed overhead, what batches carry and what stands **without a batch** equals the ledger account.

The [demonstration script](finance-demonstration.md) shows these pages on the sample story.

## Group companies

A group is a parent and the companies it controls. Each keeps its own books. The group has its own accounts, rates and entries, and never changes the books of a company. A company alone never sees any of this.

**Who sees what.** Belonging to a group shows combined figures and opens no company. Belonging to a company shows that company and nothing of the group. Everything a person asks for goes through one place (`FinanceGroupReports.ForReader`): companies the person may not open become one column with their sum, their accounts, names and ids are left out, and adjustments that concern them are added up by kind. Published versions are filtered the same way, by what the reader may open today.

### Dealings between companies

- Kinds: goods, services, a loan, interest, a cost paid for the other, a dividend to the parent, a payment, and a set-off.
- One company prepares a dealing and another of its people approves it. The other company then accepts it, or disputes it with a reason. Only when it is accepted ORYX posts it, in both books in one transaction with one reference (`IC-0001`), or in neither.
- The accounts *Owed by group companies* and *Owed to group companies* move only with a dealing. Entries by hand, reversals by hand and rules for other facts are refused, by the service and by the database, so the two sides always agree.
- Goods: the seller prepares the sale from its own batches and says how the price was set. The buyer gets its own batch with the same number, in the place its rule for bought goods names; in the pharmaceutical pack that is quarantine. The key of that batch is `group:{id of the seller's batch}`.
- The store of the buyer receives a batch of its own. On the page *Goods from the group* a person links it to the batch that was bought. From then on the decision of quality control, use in production, counts and landed cost of the received batch move the seller's batch, so the goods leave quarantine and the group can follow its profit in them. The receipt and the supplier's invoice of linked goods post nothing, because the dealing already recorded the goods and the debt.
  - A link needs the same material, a unit that can be converted, and no more than was bought. When the number differs, or the seller knows the goods as a product, the person says why they are the same.
  - What waited is read again after linking. What is already in the books must be reversed first, and what is then read again counts from the day of that reversal, because until then the books show the batch as it was. In the same way nothing counts before the day of the dealing, also when the store had the goods earlier. A wrong link is undone with a reason in the same way and stays in the history; `FinanceGroupGoodsSchema` keeps it.
  - Goods from the group that quality control rejects ask for a person: there is no supplier to claim from, so the companies cancel the dealing or agree on a sale back.
- A recall and the trace of the seller name the group company the goods went to; its own books, for people who may open them, lead on to the final customers under the same batch number. The profit of a batch counts what it was sold for inside the group.
- A payment or a set-off names the accepted dealings it settles, in the same currency, and never more than is open. One on its way keeps its part. Each part leaves at the amount it was recorded at, and the last one takes all that is left.
- A cost paid for another company goes to a cost account the one that owes chooses. It stays a cost of the group, because an outside company was paid.
- To cancel, one company asks and another person of the other company agrees. Both entries are reversed at once. A dealing that was settled, or whose goods moved on, cannot be cancelled before that is undone.
- The month close waits until no dealing dated in the month needs an answer (`group-dealings`). Balances in another currency are revalued with all other money.

### Shares

A share has a date and counts from the start of that day. One person enters it, another approves it, and it never changes, so earlier reports stay the same. ORYX combines companies the group controls: more than 50%. A share of 0 is a sale. ORYX can post the purchase or sale in the books of the parent; a smaller share must be posted by ORYX, because the group replaces the result the parent recorded.

### Combined statements

Inside, debits are above zero. The figures of each company add up to zero and so do the lines of each adjustment, so every figure is the sum of the companies plus the listed adjustments, and the balance sheet balances by itself.

| Step | How |
|---|---|
| Accounts | Each account is matched to a group account of the same type. A used account without a match stops the figures and is named. |
| Another currency | Balances at the rate of the last day. Income, costs and movements in equity at the average of their month. What the group bought at the rate of that day. The rest is the translation reserve (IAS 21). |
| Purchase | The equity on the day of purchase and the cost of the shares go. What is left is goodwill, at the outside owners' part of the net assets, or a gain when the price was lower. Goodwill follows the currency of the company bought. |
| More or fewer shares | While control stays, the difference between the price and the part of the net assets is equity, not profit. |
| Sale | The group gives up its part of the net assets and the goodwill. The result the parent recorded is corrected, and the translation reserve of the company goes to profit. |
| Outside owners | Their part of the net assets, of the profit, and of the profit left in stock of a seller they own a part of. |
| Balances | What two companies owe each other goes, with the revaluation of the month close when it was posted that day. What the rates leave is an exchange result of the group (IAS 21.45). |
| Dealings | Sales, services, interest and dividends inside the group go. |
| Profit left in stock | The seller's price less the cost in its books, for the part of each batch that is still in the group. ORYX follows the batch through quality control, into batches made from it, and to a third company. Late cost of the seller follows it too. It returns to the result when the goods leave the group, and a loss is counted at the group's cost. |
| Group entries | An entry in the group's own book, such as a fair value. One person prepares it, another approves it. When it names a company, the outside owners of that company take their part. |

**What stands in the way** is listed. An account without a match, a missing group rate and very high inflation (IAS 29) stop the figures. A dealing not accepted by both, balances that differ, shares in the books that differ from the recorded purchases, a currency nobody judged for inflation, and books that end earlier stop publishing. Entries and facts that wait are only mentioned.

One person saves a version and another publishes it. If the figures changed in between, publishing is refused and a new version is needed. A version never changes.

A practice group can be removed. Its companies can be reset only after that.

Not covered: associates and joint ventures, taking a sold company back, deferred tax on the profit left in stock, books of an official group, and a company outside ORYX that sends its figures in a file.

## Loans and trade credit

A **funding** (`FinanceFundings`) is one promise with one bank: a loan, a trade loan that pays a credit, a letter of credit, a collection of papers
or a guarantee. A **facility** is the limit it may take room from. Terms (amount, end, rate, repayment dates) are versions with a first day; the
version that counted on a day stays readable. For letters of credit and guarantees a new version counts only from the day the bank confirmed it.

Only money and promises that are owed make entries. An approved loan, a letter of credit that was issued and a guarantee are **not** in the accounts.

| Step | Fact | What it does |
| --- | --- | --- |
| Loan drawn | `LoanDrawn` | Bank or supplier against the loan; the fee the bank kept is a cost or is spread over the loan |
| Interest and fee of the days up to a date | `LoanInterestAccrued` | One entry for each month; the days are recorded on the step |
| Repaid | `LoanRepaid` | Principal, interest and charges against the bank |
| Due within a year | `LoanSplitByDueDate` | Moves between the two loan accounts at the month end |
| Fee of a bank | `BankFeeCharged` | A cost, a fee to spread, or a cost of the import |
| Deposit paid or returned | `MarginMoved` | Own money the bank holds |
| Papers accepted | `ImportBillAccepted` | The supplier's bill becomes a bill owed to the bank; papers paid at once skip this |
| Papers paid | `ImportBillPaid` | From the bank account, the deposit, a trade loan, or all three |
| Guarantee called | `GuaranteeCalled` | What the company must claim back |

- **Money needs a second person, always.** What the bank took (repayment, fee, deposit, papers, a called guarantee) is a `FinanceFundingPayment` that
  another person approves; approving checks everything again and posts it. A drawing, a returned deposit and interest post at once: nothing leaves the company.
- **One advice counts once.** The same bank reference is refused for the same kind of step on the same loan. The same request gives the same record.
- **Interest** is worked out for each day at the rate and the principal of that day, on 360, 365 or the real days of the year. The first day counts and
  the day of repayment does not. The step keeps its first and last day, and neither the service nor the database lets a day be in the books twice.
  The bank's advice decides what is paid; the difference is a cost of the day, and one above the company's limit must be confirmed.
- **Other currencies.** Each loan and credit keeps its own value in the ledger currency. Repaying takes that value out and the difference goes to exchange
  gains and losses. Month close values what is left through `IFinanceMoneyAccounts`; there is no second revaluation here.
- **Undoing** is the ordinary reversal of the entry, newest first for each loan. It gives back the balance, the papers and the interest days.
- **Purchase orders** linked to a letter of credit are compared with the terms (total, currency, supplier, delivery date). ORYX lists what changed and
  asks for an amendment; it changes neither the order nor the credit.
- **Promises to banks** (`FinanceCovenants`) are worked out from the posted entries on their test date, by kind of account. The bank's own definition
  may differ, so a person confirms each test and says why a missed one is acceptable.
- **Agreement.** `funding-proof` compares, for each account and any day, what the loans and credits add up to with the ledger. Entries made by hand are shown apart.
- **Month close** gets three checks: no payment waits for approval (order 62), interest is booked to the last day (64), and the register agrees (105).
- `FinanceFundingSettings` holds per company, with a second person: days ahead for the list of what is due (30), and how far the bank's interest (10%)
  and rate (5%) may differ before a person must confirm.

## What the database enforces

- An approved tax code, return, payment and income tax calculation never change, and another person must approve them. A tax line equals its entry line, and only its proof can be added, once. A month whose return is approved takes no more tax of that return.

`FinanceLedgerSchema` adds triggers, so these hold for any code or direct SQL: decided entries, lines and rates never change; nothing is deleted; an
entry is posted only when it balances, its period is open, its accounts and rates belong to its company and another person approved it; a reversal is
the exact opposite; what a fact says and a decided rule never change; an automatic entry needs a waiting fact and an approved rule of its own company
and kind. `FinanceOpenItemSchema` adds: a match takes the same from both sides, joins posted items of one name on one account in an open month, never takes
more than an item holds on any day, never changes, and is undone only by its exact opposite. `FinanceStockSchema` adds: stock moves and batches never change, belong to a posted entry of the same company, add up to its stock lines, never take more than a batch holds on any day, and are given back exactly by a reversal; a production rate needs a second person; the cost method is fixed once goods moved. `FinanceCloseSchema` adds: a month closes only with the record of its closing, in order, by a person who signed none of its tasks, with no entry waiting and none missed; it opens again only with a request another person approved; signatures and closings never change; the entry that moves the profit is dated on the first day of a year, touches no asset or liability and is never reversed. `FinanceBankSchema` adds: bank accounts and bank details keep their numbers, and need a second person; limits hold for every approved payment; payments never take more of a bill than is open; a payment moves only along its steps and is paid only with its posted fact; the entry of a payment, receipt or transfer is not reversed by hand; statement lines never change, add up to their balances and follow each other; a match has the same amount on both sides and uses no line twice; an agreement needs a second person and locks what it covers. `FinancePaymentSetupSchema` adds: payment settings and file set-ups never change and need a second person; while a company asks for a second person, a receipt or transfer is posted only with its approved request, and an approved request only with its posting; the approver of a run does not confirm it when the company says so; the file of a run is made once, by an approved set-up of its own bank account. `FinanceExpenseSchema` adds: a document waits for a second person, and after it was sent only the decision, the payment of an advance and a reversal change it; its lines, receipts, moves and approved allowances never change; moves belong to a posted entry and a record of the same company, and add up to its lines for petty cash and prepaid costs; a box never holds less than nothing on any day and no more of a prepaid cost is used than was paid; a reversal gives everything back. `FinanceAssetSchema` adds: moves and terms of assets and leases never change and add up to the lines of their entry on the six accounts behind the register; an entry about an asset or a lease needs them; no asset is worth less than nothing on any day; a request needs a second person and never changes once decided; a month has one live run; a reversal gives back exactly what was changed; those accounts keep their use. `FinancePayrollSchema` adds: a payroll, an amount for leave or end of service and a change of the smallest group need a second person, never change once decided and are never deleted; an approved one has its fact; a payroll run is live in one company at most. The one exception to "nothing is deleted" is the reset of a practice company. Posting takes a shared lock on the period row that closing will update, so nothing slips into a month being closed. A refusal has
SQLSTATE `FL001`; the service returns it as a conflict. A database owner can still disable triggers, so production access must stay limited.
`FinanceSettingSchema` adds: changes of settings are never edited or removed, a decided one is final, and nobody approves their own. The rules that compare two people ask `finance_ledger_second_person` first.
`FinanceCostCentreSchema` adds: a cost centre keeps its code, belongs to the company of the entry, and a reversal keeps it. `FinanceBudgetSchema` adds: a decided budget and its lines never change, its approver did not prepare it, held money is only added to, and a
`FinanceFundingSchema` adds: funding steps and moves never change and belong to a posted entry that carries their amounts; what is owed never goes below zero on any day;
an interest day is booked once; terms, limits, payments and settings never change after the decision and need a second person.
`FinanceRebateSchema` adds: the terms of a rebate agreement never change, another person approves it and each change of a rebate, approved agreements of one supplier never cover the same item on the same day, and claims and credits never change.
budget rule is decided once by another person.
`FinanceCreditSchema` adds: limits, rules, rates, releases, expected losses, write-offs and recoveries never change once decided and are never deleted, two people decide them (a release by the company setting), a sent or cancelled reminder and a settled dispute stay as they are, and only one company may check deliveries on a day.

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
| Ledger Daily Work | `CanViewFinanceDailyWork`, `CanSwitchFinanceDailyWork`, `CanRunFinanceDailyCheck`, `CanRecordMissingFinanceFact`, `CanSettleFinanceDailyFact`; confirming a payment uses `CanConfirmFinancePaymentPaid` |
| Ledger Batch Hours | `CanViewFinanceBatchHours`, `CanCreateFinanceBatchHours`, `CanApproveFinanceBatchHours`, `CanRejectFinanceBatchHours` |
| Ledger Trace | `CanViewFinanceTrace`, `CanViewFinanceRecallValue`, `CanViewFinanceBatchProfit` |
| Ledger Production Rates | `CanViewFinanceProductionRates`, `CanCreateFinanceProductionRate`, `CanApproveFinanceProductionRate`, `CanRejectFinanceProductionRate` |
| Ledger Settings | `CanViewFinanceSettings`, `CanChangeFinanceSettings`, `CanApproveFinanceSettings`, `CanRejectFinanceSettings` |
| Ledger Supplier Rebates | `CanViewFinanceRebates`, `CanCreateFinanceRebateAgreement`, `CanApproveFinanceRebateAgreement`, `CanRejectFinanceRebateAgreement`, `CanEndFinanceRebateAgreement`, `CanCreateFinanceRebateAccrual`, `CanApproveFinanceRebateAccrual`, `CanRejectFinanceRebateAccrual`, `CanCreateFinanceRebateClaim`, `CanCreateFinanceRebateCredit`, `CanCreateFinanceRebateDifference`, `CanApproveFinanceRebateDifference`, `CanRejectFinanceRebateDifference` |
| Ledger Month Close | `CanViewFinanceClose`, `CanSignFinanceCloseTask`, `CanPostFinanceRevaluation`, `CanCloseFinancePeriod`, `CanRequestFinancePeriodReopening`, `CanApproveFinancePeriodReopening`, `CanRejectFinancePeriodReopening`, `CanOpenFinanceYear`, `CanPrepareFinanceYearTransfer` |
| Ledger Bank Accounts | `CanViewFinanceBankAccounts`, `CanCreateFinanceBankAccount`, `CanEditFinanceBankAccountLimits`, `CanApproveFinanceBankAccount`, `CanRejectFinanceBankAccount`, `CanCloseFinanceBankAccount`, `CanViewFinanceBankNumbers` |
| Ledger Supplier Bank Details | `CanViewFinancePartyBankDetails`, `CanCreateFinancePartyBankDetail`, `CanApproveFinancePartyBankDetail`, `CanRejectFinancePartyBankDetail`, `CanEndFinancePartyBankDetail` |
| Ledger Payments | `CanViewFinancePaymentRuns`, `CanCreateFinancePaymentRun`, `CanApproveFinancePaymentRun`, `CanRejectFinancePaymentRun`, `CanExportFinancePaymentFile`, `CanSendFinancePayment`, `CanConfirmFinancePaymentPaid`, `CanRecordFinancePaymentFailure`, `CanRecordFinancePaymentReturn`, `CanViewFinancePaymentHolds`, `CanHoldFinancePayment`, `CanReleaseFinancePaymentHold` |
| Ledger Receipts | `CanViewFinanceReceipts`, `CanRecordFinanceReceipt`, `CanRecordFinanceReceiptReturn`, `CanViewWaitingFinanceReceipts`, `CanApproveFinanceReceipt`, `CanRejectFinanceReceipt` |
| Ledger Bank Reconciliation | `CanViewFinanceBankReconciliation`, `CanImportFinanceBankStatement`, `CanMatchFinanceBankLine`, `CanUndoFinanceBankMatch`, `CanPostFinanceBankCharge`, `CanExplainFinanceBankLine`, `CanPrepareFinanceBankReconciliation`, `CanApproveFinanceBankReconciliation`, `CanRejectFinanceBankReconciliation`, `CanReopenFinanceBankReconciliation` |
| Ledger Bank Transfers | `CanViewFinanceBankTransfers`, `CanRecordFinanceBankTransfer`, `CanViewWaitingFinanceBankTransfers`, `CanApproveFinanceBankTransfer`, `CanRejectFinanceBankTransfer` |
| Ledger Payment Settings | `CanViewFinancePaymentSettings`, `CanEditFinancePaymentSettings`, `CanApproveFinancePaymentSettings`, `CanRejectFinancePaymentSettings` |
| Ledger Payment Files | `CanViewFinancePaymentFileSetups`, `CanEditFinancePaymentFileSetup`, `CanApproveFinancePaymentFileSetup`, `CanRejectFinancePaymentFileSetup` |
| Ledger Cash Position | `CanViewFinanceCashPosition` |
| Ledger Expense Claims | `CanViewOwnFinanceExpenses`, `CanViewFinanceExpenseClaims`, `CanCreateFinanceExpenseClaim`, `CanEditFinanceExpenseClaim`, `CanSubmitFinanceExpenseClaim`, `CanEnterFinanceExpensesForOthers`, `CanWithdrawFinanceExpenseDocument`, `CanApproveFinanceExpenseClaim`, `CanRejectFinanceExpenseClaim`, `CanApproveFinanceExpenseException`, `CanUploadFinanceExpenseReceipt`, `CanViewFinanceExpenseReceipt` |
| Ledger Staff Advances | `CanViewFinanceStaffAdvances`, `CanCreateFinanceStaffAdvance`, `CanApproveFinanceStaffAdvance`, `CanRejectFinanceStaffAdvance`, `CanPayFinanceStaffAdvance`, `CanCreateFinanceAdvanceReturn`, `CanApproveFinanceAdvanceReturn`, `CanRejectFinanceAdvanceReturn` |
| Ledger Petty Cash | `CanViewFinancePettyCash`, `CanCreateFinancePettyCashBox`, `CanEditFinancePettyCashBox`, and create, approve and reject for `FinancePettyCashVoucher`, `FinancePettyCashTransfer` and `FinancePettyCashCount` |
| Ledger Service Bills | `CanViewFinanceServiceBills`, `CanCreateFinanceServiceBill`, `CanApproveFinanceServiceBill`, `CanRejectFinanceServiceBill` |
| Ledger Prepaid Costs | `CanViewFinancePrepaidCosts`, `CanCreateFinancePrepaidEnd`, `CanApproveFinancePrepaidEnd`, `CanRejectFinancePrepaidEnd` |
| Ledger Projects | `CanViewFinanceProjects`, `CanCreateFinanceProject`, `CanEditFinanceProject`, `CanCreateFinanceProjectTreatment`, `CanApproveFinanceProjectTreatment`, `CanRejectFinanceProjectTreatment` |
| Ledger Expense Setup | `CanViewFinanceExpenseSetup`, `CanCreateFinanceExpenseCategory`, `CanEditFinanceExpenseCategory`, `CanEditFinanceExpenseSettings`, `CanApproveFinanceExpenseSettings`, `CanRejectFinanceExpenseSettings`, `CanCreateFinanceTravelAllowance`, `CanApproveFinanceTravelAllowance`, `CanRejectFinanceTravelAllowance`, `CanViewFinanceExpenseBalances` |
| Ledger Assets | `CanViewFinanceAssets`, `CanCreateFinanceAsset`, `CanTakeOnFinanceAsset`, `CanEditFinanceAssetDetails`, `CanAddFinanceAssetCost`, `CanPutFinanceAssetInUse`, `CanChangeFinanceAssetLife`, `CanRevalueFinanceAsset`, `CanImpairFinanceAsset`, `CanRestoreFinanceAssetValue`, `CanDisposeFinanceAsset`, `CanMoveFinanceAsset`, `CanApproveFinanceAssetChange`, `CanRejectFinanceAssetChange` |
| Ledger Asset Classes | `CanViewFinanceAssetClasses`, `CanCreateFinanceAssetClass`, `CanEditFinanceAssetClass`, `CanChangeFinanceAssetClassRules`, `CanApproveFinanceAssetClassRules`, `CanRejectFinanceAssetClassRules` |
| Ledger Asset Reports | `CanViewFinanceAssetReport` |
| Ledger Depreciation | `CanViewFinanceDepreciation`, `CanPrepareFinanceDepreciation`, `CanApproveFinanceDepreciation`, `CanRejectFinanceDepreciation` |
| Ledger Asset Tax Book | `CanViewFinanceAssetTaxBook`, `CanAddFinanceAssetTaxOpening`, `CanRemoveFinanceAssetTaxOpening`, `CanPrepareFinanceAssetTaxYear`, `CanApproveFinanceAssetTaxYear`, `CanRejectFinanceAssetTaxYear` |
| Ledger Asset Counts | `CanViewFinanceAssetCounts`, `CanStartFinanceAssetCount`, `CanCountFinanceAssets`, `CanApproveFinanceAssetCount` |
| Ledger Leases | `CanViewFinanceLeases`, `CanCreateFinanceLease`, `CanApproveFinanceLease`, `CanRejectFinanceLease`, `CanRecordFinanceLeasePayment`, `CanChangeFinanceLease`, `CanEndFinanceLease`, `CanViewFinanceLeaseRules`, `CanChangeFinanceLeaseRules`, `CanApproveFinanceLeaseRules`, `CanRejectFinanceLeaseRules`, `CanApproveFinanceLeaseChange`, `CanRejectFinanceLeaseChange` |
| Ledger Lease Interest | `CanViewFinanceLeaseInterest`, `CanPrepareFinanceLeaseInterest`, `CanApproveFinanceLeaseInterest`, `CanRejectFinanceLeaseInterest` |
| Ledger Lease Reports | `CanViewFinanceLeaseReport` |
| Ledger Cost Centres | `CanViewFinanceCostCentres`, `CanCreateFinanceCostCentre`, `CanEditFinanceCostCentre` |
| Ledger Budgets | `CanViewFinanceBudgets`, `CanViewFinanceOwnBudget`, `CanCreateFinanceBudget`, `CanEditFinanceBudget`, `CanImportFinanceBudget`, `CanExportFinanceBudget`, `CanSubmitFinanceBudget`, `CanApproveFinanceBudget`, `CanRejectFinanceBudget`, and create, approve and reject for `FinanceBudgetTransfer`; create, edit, submit, approve and reject for `FinanceForecast`; edit, approve and reject for `FinanceBudgetRules`; `CanApproveFinanceOverBudget` |
| Ledger Payroll | `CanViewFinancePayroll`, `CanImportFinancePayrollRun`, `CanUploadFinancePayrollSheet`, `CanApproveFinancePayroll`, `CanRejectFinancePayroll`, `CanViewFinancePayrollDebts`, `CanViewFinancePayrollMapping`, `CanEditFinancePayrollMapping`, `CanEditFinancePayrollPrivacy`, `CanApproveFinancePayrollPrivacy`, `CanRejectFinancePayrollPrivacy`, `CanViewFinanceStaffProvisions`, `CanCreateFinanceStaffProvision`, `CanApproveFinanceStaffProvision`, `CanRejectFinanceStaffProvision`, `CanViewFinanceLabourCost` |
| Ledger Groups | `CanViewFinanceGroups`, `CanCreateFinanceGroup`, `CanEditFinanceGroupSettings`, `CanAssignFinanceGroupAccess`, `CanAddFinanceGroupCompany`, `CanDeleteFinancePracticeGroup`, `CanCreateFinanceGroupOwnership`, `CanApproveFinanceGroupOwnership`, `CanRejectFinanceGroupOwnership` |
| Ledger Group Rates | `CanViewFinanceGroupRates`, `CanCreateFinanceGroupRate`, `CanApproveFinanceGroupRate`, `CanRejectFinanceGroupRate`, `CanDecideFinanceGroupInflation` |
| Ledger Group Accounts | `CanViewFinanceGroupAccounts`, `CanCreateFinanceGroupAccount`, `CanEditFinanceGroupAccount`, `CanEditFinanceGroupAccountMatches` |
| Ledger Group Dealings | `CanViewFinanceGroupDealings`, `CanCreateFinanceGroupDealing`, `CanApproveFinanceGroupDealing`, `CanAcceptFinanceGroupDealing`, `CanDisputeFinanceGroupDealing`, `CanWithdrawFinanceGroupDealing`, `CanRequestFinanceGroupDealingCancellation`, `CanAcceptFinanceGroupDealingCancellation`, `CanViewFinanceGroupBalances` |
| Ledger Group Goods | `CanViewFinanceGroupGoods`, `CanLinkFinanceGroupGoods`, `CanUndoFinanceGroupGoodsLink` |
| Ledger Group Entries | `CanViewFinanceGroupEntries`, `CanCreateFinanceGroupEntry`, `CanApproveFinanceGroupEntry`, `CanRejectFinanceGroupEntry` |
| Ledger Group Statements | `CanViewFinanceGroupStatements`, `CanPrepareFinanceGroupReport`, `CanPublishFinanceGroupReport`, `CanRejectFinanceGroupReport`, `CanExportFinanceGroupStatements` |
| Ledger Bank Facilities | `CanViewFinanceFacilities`, `CanCreateFinanceFacility`, `CanEditFinanceFacilityLimit`, `CanApproveFinanceFacilityLimit`, `CanRejectFinanceFacilityLimit`, `CanCloseFinanceFacility` |
| Ledger Loans | `CanViewFinanceLoans`, `CanCreateFinanceLoan`, `CanApproveFinanceLoan`, `CanRejectFinanceLoan`, `CanEditFinanceLoanTerms`, `CanApproveFinanceLoanTerms`, `CanRejectFinanceLoanTerms`, `CanCloseFinanceLoan`, `CanRecordFinanceLoanDrawing`, `CanCreateFinanceLoanRepayment`, `CanPostFinanceLoanInterest` |
| Ledger Trade Credit | `CanViewFinanceTradeCredits`, `CanCreateFinanceTradeCredit`, `CanApproveFinanceTradeCredit`, `CanRejectFinanceTradeCredit`, `CanEditFinanceTradeCreditTerms`, `CanApproveFinanceTradeCreditTerms`, `CanRejectFinanceTradeCreditTerms`, `CanCloseFinanceTradeCredit`, `CanRecordFinanceTradeCreditBankStep`, `CanReceiveFinanceTradeDocuments`, `CanAcceptFinanceTradeDocuments`, `CanAcceptFinanceTradeDocumentDifferences`, `CanRefuseFinanceTradeDocuments`, `CanCreateFinanceTradeDocumentPayment` |
| Ledger Guarantees | `CanViewFinanceGuarantees`, `CanCreateFinanceGuarantee`, `CanApproveFinanceGuarantee`, `CanRejectFinanceGuarantee`, `CanEditFinanceGuaranteeTerms`, `CanApproveFinanceGuaranteeTerms`, `CanRejectFinanceGuaranteeTerms`, `CanCloseFinanceGuarantee`, `CanRecordFinanceGuaranteeBankStep`, `CanCreateFinanceGuaranteeCall` |
| Ledger Funding Payments | `CanCreateFinanceBankFee`, `CanCreateFinanceMarginPayment`, `CanRecordFinanceMarginReturn`, `CanViewFinanceFundingPayments`, `CanApproveFinanceFundingPayment`, `CanRejectFinanceFundingPayment` |
| Ledger Funding Control | `CanViewFinanceFundingDue`, `CanViewFinanceFundingProof`, `CanViewFinanceCovenants`, `CanCreateFinanceCovenant`, `CanConfirmFinanceCovenantTest`, `CanEndFinanceCovenant`, `CanViewFinanceFundingSettings`, `CanEditFinanceFundingSettings`, `CanApproveFinanceFundingSettings`, `CanRejectFinanceFundingSettings` |
| Ledger Credit Limits | `CanViewFinanceCredit`, `CanViewFinanceCreditRule`, `CanEditFinanceCreditRule`, `CanApproveFinanceCreditRule`, `CanRejectFinanceCreditRule`, `CanCreateFinanceCreditLimit`, `CanApproveFinanceCreditLimit`, `CanRejectFinanceCreditLimit`, `CanCreateFinanceCreditRelease`, `CanApproveFinanceCreditRelease`, `CanRejectFinanceCreditRelease`, `CanEndFinanceCreditRelease`, `CanViewFinanceDeliveryCredit` |
| Ledger Collections | `CanViewFinanceCollections`, `CanCreateFinanceCollectionNote`, `CanCreateFinancePromise`, `CanCancelFinancePromise`, `CanEditFinanceReminderLevels`, `CanCreateFinanceReminder`, `CanConfirmFinanceReminder`, `CanCancelFinanceReminder`, `CanViewFinanceCustomerStatement`, `CanExportFinanceCustomerStatement` |
| Ledger Disputes | `CanViewFinanceDisputes`, `CanCreateFinanceDispute`, `CanAssignFinanceDispute`, `CanSettleFinanceDispute` |
| Ledger Customer Losses | `CanViewFinanceExpectedLosses`, `CanEditFinanceLossRates`, `CanApproveFinanceLossRates`, `CanRejectFinanceLossRates`, `CanCreateFinanceExpectedLoss`, `CanApproveFinanceExpectedLoss`, `CanRejectFinanceExpectedLoss`, `CanViewFinanceWriteOffs`, and create, approve and reject for `FinanceWriteOff` and `FinanceWriteOffRecovery` |
| Ledger Posting Rules | `CanViewFinancePostingRules`, `CanCreateFinancePostingRule`, `CanApproveFinancePostingRule`, `CanRejectFinancePostingRule` |
| Ledger Tax Codes | `CanViewFinanceTaxCodes`, `CanCreateFinanceTaxCode`, `CanApproveFinanceTaxCode`, `CanRejectFinanceTaxCode` |
| Ledger Tax Reports | `CanViewFinanceTaxReports`, `CanCreateFinanceTaxDocument`, `CanEditFinanceTaxEvidence`, `CanIssueFinanceTaxCertificate` |
| Ledger Tax Parties | `CanViewFinanceTaxParties`, `CanEditFinanceTaxParty` |
| Ledger Tax Returns | `CanViewFinanceTaxReturns`, `CanCreateFinanceTaxReturn`, `CanApproveFinanceTaxReturn`, `CanRejectFinanceTaxReturn`, `CanRecordFinanceTaxFiling`, `CanCreateFinanceTaxPayment` |
| Ledger Income Tax | `CanViewFinanceIncomeTax`, `CanCreateFinanceIncomeTax`, `CanApproveFinanceIncomeTax`, `CanRejectFinanceIncomeTax`, `CanEditFinanceTaxAccountLabels` |
| Ledger Facts | `CanViewFinanceWaitingEvents`, `CanRetryFinanceWaitingEvent`, `CanDismissFinanceWaitingEvent` |

## Tests

`tests/APP.Tests/FinanceLedger`. The two worked examples of the plan must give their exact closing balances. The PostgreSQL tests make and drop their own
database; set `ORYX_FINANCE_LEDGER_TEST_CONNECTION` to a local server and a role that may create databases.

`FinanceAssetTests` checks after each story that the register and every lease schedule equal the ledger, on each month end. The lease example and the tax
allowance example give their exact amounts. On PostgreSQL ten people prepare, approve and sell at once, and direct SQL is refused.

`FinanceGroupTests` works the examples of the group paper to the cent, sends a person who belongs to none or one of the companies through every way in, and lets random dealings of three companies in two
currencies run for four months, comparing the combined figures with sums taken straight from the entry lines. On PostgreSQL many people accept and settle at once, and direct SQL is refused.

`FinanceDailyTests` has an invented factory do the sample story with the ordinary services of the stores, quality control, production and sales, and expects the same closing balances. On PostgreSQL it also breaks the finance tables on purpose and shows that daily work is saved all the same.

## Not covered yet

Uploading a company's own accounts from a file, a company logo, official companies and their start approval, cash flow and changes in equity,
items of goods received but not invoiced, a produced batch used as material in another batch, stock counts, writing stock down to what it can be sold for, starting a recall and its credit notes, a thirteenth month for audit entries,
- tax: services from abroad, minimum tax after years of losses, public holidays in tax due days, refunds from the tax office, electronic invoicing (`IFinanceTaxInvoiceSender` is the place for it), tax on service bills and allowances;
- payments: returning part of a payment, tax held back from a payment run, payment advice to suppliers, a screen that pays payroll debts and staff claims;
- expenses: reading receipts from a photo, a sample story;
- payroll: the currency of an ORYX payroll run (the person chooses it), a register of loans to each member of staff;
- assets: depreciation by finance account of a department, assets from purchase orders and supplier bills without typing them again, borrowing costs of a project, rent that follows an index (enter the new payments as a change), sale and leaseback, leases to others, and a tax book for a country without a file of tax classes;
- budgets: buying assets, materials bought into stock, a budget in another currency, a budget worked out from planned batches, carrying open orders into the next year, purchase requests and orders calling the check;
- a second person for documents of tax, the bank, expenses, assets and payroll is always needed; the switch in the settings covers the documents listed there, those of budgets, group companies, loans, trade credit and rebates among them;
- loans: bills of exchange sold to a bank, interest capitalised into an asset;
- reopening an account, and a history of account names (the activity log records each rename).
