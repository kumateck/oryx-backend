# Finance ledger

The first part of the finance module ([plan](finance-research/FIN-PLAN-03-foundation-build-plan.md), slice 1): companies, accounts, exchange rates,
entries, reversals and the trial balance. It is a **preview, not official books**. It reads nothing from daily work and changes nothing there; packing
lists, prices, invoices and cost reports are untouched.

## Switching it on

The module is off by default. Set `FinanceLedger__Enabled=true` (or `FinanceLedger:Enabled` in configuration) and restart the API. While it is off,
every address under `/api/v1/finance-ledger` answers 404 with `FinanceLedger.Off`. Switching it off again keeps the records.

## Companies

- A company has a legal name, a ledger currency, twelve monthly periods and a list of people. Kind and ledger currency never change.
- Only **practice** companies can be created. Official books come with a later part.
- A permission key says what a person may do; the people list says in which company. Someone outside a company gets "not found".
- Daily ORYX records do not name a company, so a practice company never shows real ones.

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
- A debt settled at another rate is entered in the ledger currency at the amount it was first recorded, with the difference on an exchange account.

## What the database enforces

`FinanceLedgerSchema` adds triggers, so these hold for any code or direct SQL: decided entries, lines and rates never change; nothing is deleted; an
entry is posted only when it balances, its period is open, its accounts and rates belong to its company and another person approved it; a reversal is
the exact opposite. Posting takes a shared lock on the period row that closing will update, so nothing slips into a month being closed. A refusal has
SQLSTATE `FL001`; the service returns it as a conflict. A database owner can still disable triggers, so production access must stay limited.

## Permissions

All under Finance in the role editor. The migration grants them to **no role**; an administrator assigns them.

| Submodule | Keys |
| --- | --- |
| Ledger Companies | `CanViewFinanceCompanies`, `CanCreateFinanceCompany`, `CanAssignFinanceCompanyAccess` |
| Ledger Accounts | `CanViewFinanceAccounts`, `CanCreateFinanceAccount`, `CanEditFinanceAccount`, `CanCloseFinanceAccount`, `CanEditFinanceAccountRoles` |
| Ledger Exchange Rates | `CanViewFinanceRates`, `CanCreateFinanceRate`, `CanApproveFinanceRate`, `CanRejectFinanceRate` |
| Ledger Entries | `CanViewFinanceEntries`, `CanCreateFinanceEntry`, `CanApproveFinanceEntry`, `CanRejectFinanceEntry`, `CanReverseFinanceEntry` |
| Ledger Statements | `CanViewFinanceStatements` |

## Tests

`tests/APP.Tests/FinanceLedger`. The two worked examples of the plan must give their exact closing balances. The PostgreSQL tests make and drop their own
database; set `ORYX_FINANCE_LEDGER_TEST_CONNECTION` to a local server and a role that may create databases.

## Not covered yet

Setup steps and country packs, sample data, statements beyond the trial balance, open items, stock value, posting from daily work, closing a month,
reopening an account, and a history of account names (the activity log records each rename).
