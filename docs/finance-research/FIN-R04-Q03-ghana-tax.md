# FIN-R04-Q03 — Ghana statutory procurement and supplier-tax evidence

> **Correction (2026-12-23):** the 5.5% and 8% residuals in section 3 are probably the same 7-point withholding applied to an earlier and the current VAT rate. Adviser confirmation is still required. See [RV01-C07](FIN-REVIEW-01-corrections.md).

Date checked: 2026-12-23. Jurisdictional evidence: Ghana. Status: primary-source research; accountant/tax-specialist applicability approval required. This document does not give a tax opinion and must not be used to hardcode a tax rate without effective-date and taxpayer qualification.

## 1. Source hierarchy and date control

Use the enacted Act and current GRA administrative guideline first, then GRA topic pages and formal notices. Preserve the exact publication/effective date and document version with each tax rule. GRA web pages can lag behind amended law/guidance; where sources conflict, configure no automatic assumption and raise a tax-owner gate.

## 2. VAT and levies — Act 1151 (effective 1 January 2026)

GRA's VAT Administrative Guidelines for Act 1151 are dated 31 December 2025 (Guideline GRA/AG/25/002). They state:
- VAT 15% of taxable value.
- NHIL 2.5% and GETFund Levy 2.5% apply to the same taxable value.
- Combined effective burden on a standard-rated taxable base is 20%, subject to exemptions, reliefs and specific rules.
- COVID-19 Health Recovery Levy is removed under the 2026 reforms.
- VAT registration threshold for goods is described in GRA notices/guidelines as GH¢750,000, with separate treatment for services and specified cases; do not extrapolate the goods threshold to every supplier or service.
- VAT-registered taxpayers using their own approved computer-generated invoicing systems must configure prevailing VAT rates by the effective date.
- GRA's Electronic VAT (E-VAT) is the electronic VAT receipt/invoicing system, not a separate tax. A registered supplier may use GRA-provided invoicing or an approved integrated system.

P2P data/control implications:
- Store VAT, NHIL and GETFund as distinct tax components, with same taxable base, rate, amount, tax category, recoverability, tax period and source invoice evidence. Do not represent them as one opaque 20% VAT tax code if separate tax return reporting/input credit is needed.
- Tax calculation needs tax-inclusive/exclusive mode, tax point/date, supplier registration status and number, goods/service classification, supply/import location, exemption/relief reference, applicable rate version and line-level base.
- Capture supplier's E-VAT invoice/receipt number, QR/signature/verification identifier where applicable and retain the original rendered/electronic evidence. A purchase-order invoice object or proforma does not itself prove a valid supplier tax invoice.
- Input tax recognition/recovery is not automatic: retain evidence and link to taxable business use, exempt/mixed use apportionment and any statutory restriction. The accountant must determine recoverability by expense/item class and activity.

## 3. VAT withholding

GRA's Act 1151 administrative guideline states that an appointed VAT withholding agent withholds 7% of taxable value on local taxable supplies by a taxable person/supplier at payment; the residual 8% of taxable value and levies is paid to supplier, and a withholding VAT credit certificate is issued.

Important source conflict:
- The same current GRA VAT Withholding web page contains legacy explanatory text referring to a 5.5% residual payment and older Act 870 wording, while the Act 1151 guideline dated 31 December 2025 describes the 7% withholding and 8% residual under the new arrangement.
- Do not hardcode either residual percentage until GRA/tax adviser confirms the current implementation and the payer's appointment status. The 7% rule applies to appointed withholding agents, not every buyer by default.
- Model gross supplier invoice, taxable base, VAT/levies, withholding amount, amount paid to supplier, certificate number/date and remittance obligation separately. Withholding is a settlement/tax-credit event, not a discount or reduction of the supplier's gross expense/asset cost by default.

## 4. Income-tax withholding on procurement payments

GRA's current public WHT topic page lists the following domestic supply categories:
- Goods exceeding GH¢2,000 per annum: 3%.
- Works exceeding GH¢2,000 per annum: 5%.
- Services supplied by an entity exceeding GH¢2,000 per annum: 7.5%; general services by an individual: 7.5%.
- For non-resident persons, the page lists goods, works or services at 20%, with separate categories for specified payments.
- The page says a resident company/other non-individual withholds on gross payments under a contract for supply of goods, works or services to another resident person; non-resident contract notice is required within 30 days; withholding statement/payment generally due within 15 days after month-end; a withholding certificate is issued to the payee.

These published categories are not sufficient to decide a specific Entrance transaction. Rates and exemptions can depend on tax residency, legal form, nature of contract, exemption certificate, treaty, permanent establishment, threshold aggregation, payment character and law effective on the payment date. Obtain a tax specialist's written mapping before activation.

P2P control implications:
- Maintain supplier tax residency, legal form, TIN, VAT number, exemption certificate, treaty/PE declarations, withholding category, effective dates and validation status as controlled data.
- Derive withholding from transaction/contract type and statutory threshold aggregation, not supplier name alone.
- Create a tax-withheld payable to GRA and supplier net settlement separately; track remittance, withholding certificate and supplier tax-credit evidence.
- Do not net WHT against supplier gross invoice or reduce landed cost/expense without an approved accounting policy.
- For non-resident contracts, retain date contract executed, 30-day notification due date, submission proof and responsible tax owner where the rule applies.

## 5. Import VAT, customs valuation and ICUMS

GRA's import VAT guidance states:
- Import VAT applies to imports unless specifically exempt or relieved; HS Code / ECOWAS Common External Tariff classification informs the applicable customs treatment.
- Import VAT is due when customs duty and other import duties/taxes become due.
- The VAT base is customs value plus import duties and other chargeable taxes.
- VAT-registered importers may claim import VAT as input tax subject to eligibility; where exempt supplies exist, only the portion attributable to taxable supplies may be reclaimable.
- GRA Act 1151 administrative guideline describes a 20% upfront payment on customs value for certain unregistered importers required to register for VAT where taxable goods import value exceeds GH¢750,000. It is in addition to applicable customs duties, import VAT and levies; recovery is subject to VAT registration, filing and application within six months under the guideline. Exempt/relief and waiver conditions apply.

P2P data/control implications:
- Keep customs value, HS code, origin, customs entry/BOE, import declaration, exchange conversion, import duty, import VAT, NHIL, GETFund, other levies, upfront payment, waiver/recovery and clearance evidence as separate line items.
- Store customs/ICUMS assessment and payment receipts against shipment, PO schedule, importer legal entity and actual clearing agent. Do not estimate import tax from supplier invoice alone.
- Classify refundable/recoverable upfront payment and recoverable input VAT separately from nonrecoverable duty/tax and landed cost. No automatic capitalization or expense classification without approved accounting policy.
- Reconcile customs assessed amounts, cash paid, clearing agent disbursements, supplier invoices and later refunds/credits without double counting.
- HS code classification, exemptions, customs value adjustments and tariff rates require specialist validation; do not hardcode product family assumptions for pharmaceuticals or packaging materials.

## 6. Company accounting records

The Ghana Business Regulatory Reforms portal's summary of Companies Act 2019 (Act 992), section 127, states that companies must keep proper accounting records covering receipts and expenditure, purchases/sales of property, goods and services, assets and liabilities; records must give a true and fair view; electronic recording is permitted; and financial statements are prepared under IFRS adopted by ICAG or another approved/adopted standard.

Design implications:
- Preserve source documents and a traceable link from purchase demand to supplier invoice, receipt/acceptance, AP, payment, tax withholding and bank evidence.
- Retain revisions, approval evidence, attachments, timestamps, actors and reconciliation results so an auditor can reproduce why a payable/cost was recognized and settled.
- The actual reporting framework (full IFRS vs IFRS for SMEs or other adopted standard) must be confirmed by ICAG/finance owner and the company's statutory circumstances; do not infer it solely from a general portal summary.

## 7. Statutory source register

| Source | Relevant evidence | Limit |
|---|---|---|
| GRA VAT Administrative Guidelines for Act 1151, GRA/AG/25/002, 31 Dec 2025 | VAT/levies same base; VAT withholding; import upfront payment; imported services | Administrative guideline; applicability and later amendments must be checked |
| GRA VAT topic page / 2026 reform notice | 15% VAT + 2.5% NHIL + 2.5% GETFund; effective 1 Jan 2026; E-VAT | Topic page may contain legacy content |
| GRA WHT topic page | Published resident/non-resident categories, thresholds, filing and certificate statements | Check current Act, amendments, exemption and treaty before using a rate |
| GRA VAT on Imports and Exports | HS Code, import tax point and customs-value base | Actual tariff and exemption depend on exact classification |
| Ghana BRR portal summary, Companies Act 2019 s127 | Proper accounting records and IFRS adopted by ICAG | Verify against enacted Act and company's applicable framework |

## 8. Mandatory tax configuration gates

No rate can be activated until each rule has: official Act/LI/notice citation; GRA publication and effective date; transaction type; supplier/buyer registration and appointment status; exemption/relief/treaty conditions; taxable base and rounding; tax point; filing/payment deadline; withholding certificate evidence; accountable tax owner; test fixture and independent signoff.

For now, use a versioned tax determination table with manual-review fallback. Do not treat the 2026 web content as immutable configuration.
