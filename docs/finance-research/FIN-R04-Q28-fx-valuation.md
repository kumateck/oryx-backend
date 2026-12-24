# FIN-R04-Q28 — Foreign-exchange rate provenance and report valuation completeness

Date: 2026-12-23. Baseline: `755b5e2c01067b04a8621c164a2204e4e9c9b315` (Q27 payment rejection/retry/reversal present). Status: bounded source qualification; rate policy, authority and report acceptance remain open.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/PaymentRepository.Reports.cs` | `0e596230c07bfae3629c4b40ceea8acb8d813c14` | AP/AR aging and cashflow FX conversion; missing-rate behavior |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP/AR source totals and approved Payment aggregation |
| `APP/Repository/SupplierRelationshipRepository.Spend.cs` | `3107ce7710dc43d156fa06ca91d97248ff296bda` | Supplier spend conversion at PaymentDate and missing-rate totals |
| `APP/Repository/PaymentRepository.Configuration.cs` | `e8b4ba71439c1225479780c3b965467b60fd6c5b` | Base-currency switch and exchange-rate creation/resolution |
| `APP/Repository/PaymentRepository.Register.cs` | `bb798de2b042cd8ac007852537a3bc982a2fe985` | As-of currency configuration and latest effective rate selection |
| `DOMAIN/Entities/Currencies/Currency.cs` | `60f7c3e16be132bed3399f68a86a5a2f50057590` | Current IsBaseCurrency flag |
| `DOMAIN/Entities/Currencies/ExchangeRate.cs` | `43c773c84c0ec00c3e7aabf184a5be83385563ab` | RateToBase and EffectiveDate only |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Rate creation and base-currency endpoints use CanRecordPayment |
| `tests/APP.Tests/Repository/PaymentRepositoryTests.cs` | `d9d8f2b8015336a5b8950805645beea26b694333` | AP aging uses latest effective rate as of report date |
| `tests/APP.Tests/Repository/PaymentRegisterTests.cs` | `19db193033c8bf422ae9066505d80502803de2f0` | Latest effective rate, missing rate and missing base currency definitions |
| `INFRASTRUCTURE/Migrations/20260902065334_AddCashflowPayments.cs` | `346fdceb361bdfcb31c12a290ef4ceb911f75429` | ExchangeRate schema and unique currency/effective-date index |

## Source-qualified findings

### Rate record and authority

The inspected ExchangeRate model stores CurrencyId, RateToBase and EffectiveDate, with inherited CreatedAt/CreatedBy audit fields. The request contains only currency, rate and effective date. No explicit source/provider, source document, quote direction metadata, rate purpose/type (spot, closing, average, transaction), approval state, evidence attachment, correction/supersession link or rate-lock reference is present in the inspected contract. The migration enforces uniqueness for a currency/effective-date pair.

AddExchangeRate rejects non-positive rates, unknown currencies, non-one rates for the current base currency, and duplicate currency/effective-date entries. It records CreatedById but no independent approval. SetBaseCurrency changes the current IsBaseCurrency flag on Currency rows; the inspected model has no effective-dated base-currency history. The rate creation and base-currency endpoints both use CanRecordPayment, rather than a separately named rate-maintenance permission. This is a source-level permission observation; actual role grants and tenant configuration were not accessed.

### Different report valuation dates

AP/AR aging and cashflow resolve the latest rate effective on or before the report's asOf date. The AP aging test definition explicitly expects the latest effective rate as of the report date. Supplier spend instead resolves the latest rate effective on or before each Payment.PaymentDate. These are different valuation bases: an as-of closing view versus payment-date conversion. They may both be legitimate for different reporting purposes, but they must not be presented as interchangeable accounting valuation or statutory FX journals without an approved policy.

### Missing-rate behavior can understate base totals

- AP/AR aging: when ResolveRate fails, BuildAging adds a warning but sets the line rate to zero, keeps the line with OutstandingBase=0 and includes it in report totals. The original outstanding is retained on the line, but the base total silently excludes it unless the user treats the warning as blocking.
- Cashflow summary: when ResolveRate fails, the line is skipped from the converted direction totals and only a warning is returned.
- Supplier spend: missing payment-date rate adds a warning and stores null BaseAmount; monthly TotalBase and report TotalBase sum null as zero. Original-currency amounts remain grouped and visible, but the base-currency total is incomplete.
- Currency configuration exposes a null RateToBase when no rate exists; it does not fabricate a rate. Existing PaymentRegisterTests define this and missing-base behavior.

The source therefore has three different missing-rate outcomes, each with warnings but no common explicit incomplete/blocked report status. A consumer can read a numeric base total without recognizing that it excludes unresolved amounts. The actual frequency and materiality of missing-rate cases are unknown.

### Limits

This is bounded source inspection of the named APIs, models, report builders, migration and test definitions. It does not establish which rates Entrance uses in Tally, the bank, customs/ICUMS or supplier contracts; the deployed base currency; production rates; rate corrections; or whether manual treasury controls supplement the application. No production data was accessed and no tests were executed.

## Proposed acceptance scenarios — not executed

- R04-O198: a foreign-currency AP/AR aging line has no rate as of report date; preserve original outstanding and expose an explicit incomplete/error state so zero conversion cannot be mistaken for zero liability.
- R04-O199: a supplier spend payment has no rate as of PaymentDate; preserve the original-currency amount and make the base total visibly incomplete/non-signoff-ready rather than silently summing null as zero.
- R04-O200: AP/AR aging, cashflow and supplier spend use different documented valuation dates (report asOf versus PaymentDate); each report labels the basis and does not imply that report conversion is a transaction-date journal.
- R04-O201: a rate is entered, corrected or superseded; require source/provider, quote direction, purpose, evidence, preparer/approver and immutable correction lineage before it can be used for financial reporting.
- R04-O202: reporting base currency changes; preserve effective-dated base-currency history and reproducible historical reports rather than reinterpreting prior periods under the current flag.
- R04-O203: user can record payments but should not maintain exchange rates/base currency without separate authority; enforce and audit least-privilege rate administration and independent approval.

## Gates

- Q28-G01: accountant/treasury approves functional currency, quote convention, permitted rate types and distinct transaction-date, payment-date, closing and average-rate purposes.
- Q28-G02: define authoritative rate sources for GHS and foreign currencies, evidence retention, timing, precision, rounding, stale-rate limits and correction/supersession process.
- Q28-G03: define report completeness behavior for missing rates; original amounts must remain visible and base totals must be marked incomplete or blocked from signoff.
- Q28-G04: reconcile AP/AR/cashflow as-of valuation and supplier spend payment-date valuation to approved accounting policy; define realized/unrealized FX and revaluation entries separately.
- Q28-G05: define effective-dated base-currency change control and reproducibility of historical reports.
- Q28-G06: Security/Finance defines separate rate/base-currency permissions, maker-checker and role grants; obtain sanitized Tally, bank and rate-source samples.

FIN-D001 unchanged. FIN-R02 X01–X06, FIN-R03 X01–X06/A01–A04 and FIN-R04 X01–X06 remain open. R04-G15 is expanded, not closed. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
