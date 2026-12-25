# KPI reports

Three reports under `GET /api/v1/report/kpi-reports`, all with the same shape (`KpiReportDto`):

| Report | Address | Key |
| --- | --- | --- |
| Financial KPIs | `financial/{companyId}` | `CanViewFinancialKpiReport`, and membership of the finance company |
| EHS KPIs | `ehs` | `CanViewEhsKpiReport` |
| Global KPI report | `global` | `CanViewGlobalKpiReport` |

`choices` lists the companies and sites a person can choose; any one of the three keys opens it. The Global report shows its finance and
safety parts only to people who also hold the keys of those reports. No role gets these keys by itself: an administrator assigns them.

## Rules for every KPI

- A period is 1, 3, 6 or 12 whole months, beside the months just before or the same months a year earlier.
- Each KPI carries the figures it was worked out from, its formula and the standard or practice it follows.
- A figure that cannot be worked out is empty and says why. It is never shown as 0% or 100%.
- There are no targets and no traffic lights, because the company has not agreed any.
- What was left out is said as a warning or a note. What the standards ask for but ORYX does not record is listed under "Not recorded yet".
- The definitions follow the standards named, but nobody has certified the reports against them. The exact wording of GRI, SCOR and ISO 30414
  was not checked against the published texts, which are sold or need a sign-in. Have an accountant and the EHS manager confirm the definitions
  before a figure goes to an authority, a bank or an auditor.

## Financial KPIs

They read posted entries only, through the same groups as the profit and loss and the balance sheet, so they agree with those statements.
Averages are (opening + closing) ÷ 2. Figures "per year" are scaled by 365 ÷ days. Accounts without a place in the statements and months that
are not closed are warned about.

**Profitability**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Revenue | Revenue of the period | IFRS 18 profit and loss categories |
| Revenue growth | (Revenue − earlier revenue) ÷ earlier revenue | Standard financial ratio |
| Gross profit margin | Gross profit ÷ revenue | Standard financial ratio |
| Operating profit margin | Operating profit ÷ revenue | IFRS 18 profit and loss categories |
| EBITDA margin | (Operating profit + depreciation and amortisation) ÷ revenue | Standard financial ratio |
| Net profit margin | Profit for the period ÷ revenue | Standard financial ratio |
| Operating cost ratio | Operating expenses ÷ revenue | Standard financial ratio |
| Quality losses | Quality losses ÷ cost of sales | Cost of poor quality (part of it) |
| Return on assets, per year | Profit × 365 ÷ days ÷ average assets | Standard financial ratio |
| Return on equity, per year | Profit × 365 ÷ days ÷ average equity | Standard financial ratio |

**Liquidity**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Current ratio | Current assets ÷ current liabilities | Standard financial ratio |
| Quick ratio | (Current assets − stock − prepaid costs) ÷ current liabilities | Standard financial ratio |
| Cash ratio | Cash and bank ÷ current liabilities | Standard financial ratio |
| Working capital | Current assets − current liabilities | Standard financial ratio |

**Working capital and efficiency**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Days sales outstanding | Average owed by customers ÷ revenue × days | Standard financial ratio |
| Days inventory outstanding | Average stock ÷ cost of sales × days | Standard financial ratio |
| Days payables outstanding | Average owed to suppliers ÷ cost of sales × days | Standard financial ratio |
| Cash conversion cycle | Days sales + days inventory − days payables | Standard financial ratio |
| Asset turnover, per year | Revenue × 365 ÷ days ÷ average assets | Standard financial ratio |
| Overdue from customers | Overdue invoices ÷ open invoices, on the last day | Standard financial ratio |
| Overdue to suppliers | Overdue bills ÷ open bills, on the last day | Standard financial ratio |

**Debt and solvency**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Debt to equity | Debt ÷ equity | Standard financial ratio |
| Net debt to EBITDA, per year | (Debt − cash and bank) ÷ (EBITDA × 365 ÷ days) | Standard financial ratio |
| Interest cover | Operating profit ÷ finance costs | Standard financial ratio |

Not recorded yet:

- **Operating cash flow and free cash flow** (IAS 7): A cash flow statement. The ledger has none yet.

## EHS KPIs

They are totals without names. An injury counts when the incident is work related and the person is an employee or a contractor who works
under the company's control. Visitors, cancelled reports and incidents outside work do not count. Injuries wait outside the rates, with a
warning, while nobody decided whether the incident was work related or how bad it was. So does an incident that says somebody was hurt
without an injury recorded for anybody.

A death counts as recordable and as lost time, not in the DART rate, and adds no days. Days lost are the calendar days recorded for the injuries
that happened in the period, without the day it happened; they stay with that period.

Rates divide by the **hours worked** (`ehs/hours`), recorded for each month, site and group of workers. There is no rate while a month is
missing for a site that has hours, or an injury that counts, in the period: it would be too high. Attendance can help to fill the hours in, but
it does not say at which site somebody worked, so it is never used by itself.

Rates are for 1,000,000 hours, as the ILO gives them. The EHS rule `InjuryRateHours` changes that to 200,000 hours, as OSHA gives them.
Rates with different bases cannot be compared.

**Injuries**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Hours worked | Hours of employees and contractors | GRI 403-9 |
| Fatalities | People who died from a work-related injury | GRI 403-9 |
| Lost-time injuries | Deaths and injuries with at least one day away from work | ILO, statistics of occupational injuries |
| Recordable injuries | Deaths, lost time, restricted work and medical treatment beyond first aid | GRI 403-9; OSHA 29 CFR 1904 |
| First-aid injuries | Injuries that needed first aid only. They are not recordable | OSHA 29 CFR 1904 |
| Days lost | Calendar days away from work, for the injuries of this period | ILO, statistics of occupational injuries |
| Recordable injury rate (TRIR), per 1,000,000 hours | Recordable injuries × 1,000,000 ÷ hours worked | GRI 403-9; OSHA 29 CFR 1904 |
| Lost-time injury frequency rate (LTIFR), per 1,000,000 hours | Lost-time injuries × 1,000,000 ÷ hours worked | ILO, statistics of occupational injuries |
| Days away or restricted rate (DART), per 1,000,000 hours | Injuries with days away or restricted work × 1,000,000 ÷ hours worked | OSHA 29 CFR 1904 |
| Severity rate, per 1,000,000 hours | Days lost × 1,000,000 ÷ hours worked | ILO, statistics of occupational injuries |
| Fatality rate, per 1,000,000 hours | Fatalities × 1,000,000 ÷ hours worked | GRI 403-9 |
| Days since the last lost-time injury | Days from the last lost-time injury to the last day of the period | Common practice |

**Prevention and follow-up**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Incidents reported | Incidents that happened in the period | ISO 45001, 9.1 |
| Observations reported | Observations made in the period | ISO 45001, 9.1 |
| Observation rate, per 1,000,000 hours | Observations × 1,000,000 ÷ hours worked | Leading indicator, common practice |
| Days to close an incident | Median days from report to closing, for incidents closed in the period | ISO 45001, 9.1 |
| Actions done on time | Actions done by their due date ÷ actions due in the period | ISO 45001, 9.1 |
| Actions overdue | Actions past their due date and not done on the last day | ISO 45001, 9.1 |
| Inspections on time | Inspections submitted by their due date ÷ inspections due in the period | ISO 45001, 9.1 |
| EHS audits on time | Audits submitted by their last planned day ÷ audits due in the period | ISO 45001, 9.2 |

**Compliance**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Regulations met | Regulations fully met at their last check ÷ regulations checked | ISO 45001 and ISO 14001, 9.1.2 |
| Licences valid | Licences valid ÷ licences needed, on the last day | ISO 45001 and ISO 14001, 9.1.2 |
| Safety certificates valid | Valid certificates ÷ certificates held, on the last day | ISO 45001, 7.2 |

Not recorded yet:

- **Work-related illness** (GRI 403-10): A record of illnesses, apart from injuries.
- **Injuries with lasting effects** (GRI 403-9): Whether somebody fully recovered within six months.
- **Energy, water, emissions and waste** (GRI 302, 303, 305 and 306; ISO 14001): Meter readings, fuel used and waste taken away, by site and month.
- **Permits to work** (ISO 45001, 8.1): Permits for hot work, heights and confined spaces.

## Global KPI report

The headline figures of the two reports above, and these of its own:

**Quality**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Lot acceptance rate | Batches accepted ÷ batches accepted or rejected, of those issued in the period | FDA quality metrics |
| Out-of-specification investigations | Investigations opened in the period | FDA quality metrics |
| Invalidated out-of-specification rate | Out-of-specification results invalidated ÷ results decided in the period | FDA quality metrics |
| Corrective actions on time | Audit actions closed by their due date ÷ actions due in the period | ICH Q10, 3.2 |
| Product recalls | Recalls opened in the period | EU GMP chapter 8 |

**Production**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Schedule adherence | Batches finished by the planned end ÷ batches finished in the period | Production planning, common practice |
| Batch yield | Median of packed ÷ expected quantity, batch by batch | GMP yield reconciliation |
| Batches packed | Batches with a final packing recorded in the period | ISO 22400-2, production quantity |

**Supply and delivery**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Customer orders on time | Approved orders delivered by the promised day ÷ orders promised for the period | SCOR, reliability |
| Supplier deliveries on time | Deliveries that arrived by the expected day ÷ deliveries in the period | SCOR, reliability |
| Supplier batches rejected | Material batches rejected ÷ batches approved or rejected, of those received in the period | SCOR, reliability |

**People**

| KPI | How it is worked out | Follows |
| --- | --- | --- |
| Headcount | People employed on the last day | ISO 30414; GRI 2-7 |
| Staff turnover | People who left ÷ average headcount | ISO 30414; GRI 401-1 |
| New hire rate | People who joined ÷ average headcount | GRI 401-1 |
| Share of women | Women ÷ headcount, on the last day | ISO 30414; GRI 405-1 |
| Absence rate | Planned shifts missed without approved leave ÷ planned shifts | ISO 30414 |

- A batch counts as accepted or rejected by its status, which follows its test requests. It is not a release by a qualified person.
- The FDA documents describe the denominators of lot acceptance and of invalidated results in more than one way. Here they are the lots and the
  results decided.
- Absence reads attendance punch by punch, so it is given for periods of up to three months.

Not recorded yet:

- **Product quality complaint rate** (FDA quality metrics): A register of customer complaints.
- **Overall equipment effectiveness (OEE)** (ISO 22400-2): Running time, stops and output for each machine.
- **Equipment failures and repair time** (ISO 22400-2; EN 15341): Maintenance work orders and breakdowns.
- **Orders in full and without errors** (SCOR, perfect order): Delivery discrepancies for each order line.
- **Stock accuracy** (Common practice): Planned stock counts with the counted quantity.

## Sources

- OSHA rates: <https://www.osha.gov/sites/default/files/CPL_2-0_131fig2-8.pdf>, <https://injuryfacts.nsc.org/definitions/trir-total-recordable-incident-rate/>, <https://injuryfacts.nsc.org/definitions/dart-days-away-restricted-or-transferred-cases/>
- ILO frequency and severity: <https://www.ilo.org/media/289311/download>, <https://www.ilo.org/resource/resolution-concerning-statistics-occupational-injuries-resulting>
- FDA quality metrics: <https://fda.gov/media/101522/download>, <https://www.gmp-compliance.org/gmp-news/fdas-new-quality-metrics-program-to-plan-gmp-inspections>
- ISO 22400-2: <https://www.iso.org/standard/54497.html>. ISO 30414: <https://www.iso.org/standard/30414>

## Tests

`tests/APP.Tests/Kpis`. The finance and EHS queries also run on PostgreSQL when `ORYX_FINANCE_LEDGER_TEST_CONNECTION` and
`ORYX_EHS_TEST_CONNECTION` are set.
