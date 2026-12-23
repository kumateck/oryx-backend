# FIN-R04-Q24 — Supplier tax identity, withholding and net settlement

Date: 2026-12-23. Baseline: `fa10e5fd12dcd87cc4372c0f57ac9eccf12a8d41` (Q23 StoreReceipt auto-approval/batch-posting present on desmond-latest). Status: bounded source qualification; statutory policy remains subject to tax-owner approval.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/Procurement/Suppliers/Supplier.cs` | `d14e61e4ed8a2a8d3dc6ff30812cfa50bff05274` | Inspected Supplier entity identity/contact/country/currency/type/status; no visible TIN/VAT/WHT profile fields |
| `DOMAIN/Entities/Procurement/Suppliers/SupplierCommercial.cs` | `504aaf71ca5275934050680bc293fd5da102e58d` | Supplier bank details/pricing agreements; no tax profile or withholding certificate model in inspected file |
| `DOMAIN/Entities/PurchaseOrders/PurchaseOrderInvoice.cs` | `aa39616db29f7ca0075d9235d8656abecd073bbc` | PurchaseOrderInvoice charges contain description, currency and amount; no tax component fields |
| `DOMAIN/Entities/PurchaseOrders/Request/CreatePurchaseOrderInvoiceRequest.cs` | `8eb86384377e542b2f7c2a2311a517ee5d04e2d3` | Invoice charge request contains description, amount and optional currency only |
| `DOMAIN/Entities/PurchaseOrders/BillingSheet.cs` | `c37c1aec4435145c078c080568460f492a993300` | BillingSheetCharge amount/currency and Paid/IsTopUp; no VAT/WHT/retention fields |
| `DOMAIN/Entities/PurchaseOrders/Request/CreateBillingSheetRequest.cs` | `6db7f1089592e8572009b32b537bb9cb5d2afd04` | Billing-sheet charge request amount/currency only |
| `DOMAIN/Entities/Shipments/ShipmentDocument.cs` | `015b3254b73fda526b5a855ce0b20221bdf117ea` | ShipmentInvoice total/line costs and currency; no tax component or certificate identity |
| `DOMAIN/Entities/Shipments/Request/CreateShipmentDocumentRequest.cs` | `64c926f753a29c03481f60a94d475b586372f123` | Shipment invoice line request quantities/prices/total cost; no tax component fields |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment amount/currency/method/reference and payable identity; no gross/net/WHT/levy/retention split |
| `DOMAIN/Entities/Payments/PaymentRequests.cs` | `0b6dfb062acfc97a2bcf08eb1d61aa5c7948fe73` | Payment request has one amount and currency; no withholding or remittance certificate data |
| `docs/finance-research/FIN-R04-Q03-ghana-tax.md` | `33753b8dce7be5aa2bddc852ead0b623f64a4fe8` | Ghana VAT/levies, VAT withholding, income-tax WHT, import tax and tax evidence research |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Payable source totals use gross charge amounts and currency |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Approved payments reduce gross payable totals by currency |

## Source-qualified findings

### Tax profile and tax components
The inspected Supplier entity exposes business identity/contact, country, currency, type/status and approval fields, but no visible TIN, VAT registration number/status, tax residency/legal form, WHT category, appointed withholding-agent status, exemption/treaty evidence or effective-dated tax profile. The inspected supplier commercial file covers bank details and pricing agreements, not a tax profile.

PurchaseOrderInvoice charges, BillingSheet charges and ShipmentInvoice totals/lines store amount and currency (plus description/quantity/price in their respective models). The inspected entity/request contracts do not expose separate VAT, NHIL, GETFund, import VAT, WHT, withholding certificate, retention or tax recoverability components. This is bounded inspection of named contracts, not an exhaustive database-column or external tax-system inventory.

### Payment gross/net settlement
Payment and RecordPaymentRequest store one Amount and CurrencyId with method, PaymentDate, reference, notes and payable identity. The inspected contract has no distinct supplier net remittance, WHT liability, VAT-withheld amount, tax certificate, tax remittance, retention payable or statutory remittance date. Payable balance helpers subtract approved Payment amounts from payable source totals.

If an operator records only net cash transferred where tax was withheld, gross supplier AP may remain outstanding by the withheld portion. If the operator records the gross amount as paid, the model has no separate representation of the tax liability/remittance and certificate evidence. Source contracts do not establish which convention is used in production; sanitized Tally and supplier evidence is required.

### Tax identity separation from payroll
The repository does contain employee tax identity and PAYE logic: `EmployeeCompensation.TinNumber` is an employee compensation field, and `PayTax` calculates employee PAYE using employee `PayTaxStatus` and payroll rules. This is not a supplier tax profile, supplier WHT category, VAT-withholding-agent appointment or supplier tax-certificate/remittance model. The existence of employee TIN/PAYE fields must not be treated as supplier tax coverage or reused as evidence of supplier withholding compliance. Exact supplementary pins: EmployeeCompensation `c464376ddb4474851c8b6b30c04081509d9ca27b`; PayTax `cda6a11e0ec028830bf35c2365a8da5a5419a576`; PayrollRules `b6097ccacb34c4e6d756cc6ae832280f40606fc5`; payroll documentation `e30fae7095c22d047036655781b86e6cdd0a445a`.

## Ghana statutory applicability
Q03 records VAT 15%, NHIL 2.5% and GETFund Levy 2.5% under Act 1151 administrative guidance effective 1 January 2026, subject to classification/exemptions. It also records appointed-agent VAT withholding and income-tax WHT categories, thresholds and certificate/remittance obligations, together with source conflicts and applicability caveats. Whether Entrance is appointed as a withholding agent, supplier residency/legal form, supply category, annual threshold aggregation, exemption and tax point must be established per transaction and effective date. Q24 does not restate or approve statutory rates.

### Tax and statement reconciliation
Supplier statement and bank reconciliation must distinguish gross supplier invoice, tax components, withholding deducted, net amount transferred, tax withheld payable to GRA, tax certificate issued to supplier, tax remittance and retention. Gross AP must not be silently reduced by withholding without the corresponding tax liability and evidence trail. Credit notes/refunds require tax component reversals under tax-owner approved effective-date rules.

## Limitations
No supplier TIN/VAT certificates, tax exemption documents, withholding certificates, tax returns, tax remittance receipts, supplier invoices, Tally extracts or production data were accessed. Q03 statutory source conflicts and tax-owner approval gates remain open. Existing tests were not run. No complete database schema audit for every tax-related legacy field or external tax integration is claimed.

## Proposed acceptance scenarios — not executed

- R04-O174: supplier local/non-resident, entity/individual, VAT registered/unregistered or exempt; require effective-dated tax identity and evidence before deriving transaction tax.
- R04-O175: supplier invoice includes VAT/NHIL/GETFund or exemption; retain separate tax components, taxable base, tax point, recoverability and original tax invoice evidence.
- R04-O176: appointed VAT withholding agent pays local taxable supply; split gross invoice, VAT withholding, residual supplier remittance and withholding certificate/remittance obligation without improperly changing gross AP.
- R04-O177: income-tax WHT applies to goods/works/services or non-resident contract; derive from approved effective-dated category/threshold/residency rules, create tax liability and certificate, preserve gross payable/net cash settlement.
- R04-O178: payment recorded net of WHT; reconcile gross AP, net supplier transfer, tax withheld payable and certificate; do not leave false supplier balance or omit tax liability.
- R04-O179: tax rate, threshold, appointment status or exemption changes mid-period; apply legally effective rule to tax point/payment and retain historical rule version.
- R04-O180: supplier credit note/refund reverses taxed/withheld purchase; calculate tax adjustment and certificate correction under approved tax-owner rules with complete linkage.

## Gates

- Q24-G01: tax owner confirms Entrance's VAT-withholding-agent appointment and effective dates, and resolves Act 1151/GRA guidance conflict with GRA/adviser.
- Q24-G02: define effective-dated supplier tax identity, residency, legal form, TIN/VAT status, WHT category, threshold aggregation, exemptions and treaty evidence.
- Q24-G03: define line-level VAT/NHIL/GETFund/import VAT components, tax point, recoverability, input tax evidence and exemption handling.
- Q24-G04: define gross AP, supplier net remittance, VAT-WHT, income-tax WHT, retention and tax payable/certificate/remittance event model.
- Q24-G05: obtain sanitized local/non-resident supplier invoices, VAT/E-VAT evidence, WHT certificates, tax remittance receipts, Tally postings and bank payment evidence.
- Q24-G06: independent Ghana tax adviser/accountant approves rate tables, thresholds, exemptions, certificates, statutory calendars and regression cases before implementation.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. FIN-R04 X01–X06 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
