# FIN-R04-Q35 — BillingSheet charge payee attribution and AP integrity

Date: 2026-12-23. Baseline: `610cd1c0467e4aac73520b3bdca7e671a70e0246` (Q34 PO invoice valuation research merged). Status: bounded source qualification; supplier/other-party charge allocation and external acceptance remain open.

## Scope and method

Q35 qualifies whether import/clearing/freight/duty and other BillingSheet charges can be attributed to the legal party actually owed, and whether AP reporting/payment lineage preserve that party. It verifies the BillingSheet/BillingSheetCharge/Charge/Payment models, charge-payment writer, AP line builder and relevant tests. This advances R04-G13 and FIN-REVIEW-01 RV01-C04. It does not assume every charge is owed to a different party; it establishes that the inspected model cannot represent a different payee per charge.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/PurchaseOrders/BillingSheet.cs` | `c37c1aec4435145c078c080568460f492a993300` | BillingSheet.SupplierId and BillingSheetCharge fields |
| `DOMAIN/Entities/Charges/Charge.cs` | `400d75c6f2eeac6aab10c1fd24737c310101e6b2` | Charge catalog contains Name and Description only |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | GetApLines attributes every charge to BillingSheet.SupplierId |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | BillingSheet payable totals by charge currency |
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | AddChargesToBillingSheet and MarkBillingSheetChargeAsPaid |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment has BillingSheetChargeId but no payee identity/snapshot |
| `tests/APP.Tests/Repository/BillingSheetChargePaymentTests.cs` | `e172d90031e7d293e7bb6b5b3faa76090d2c77a7` | Per-charge payment, approval and shared-reference behavior |
| `tests/APP.Tests/Repository/BillingSheetPricingTests.cs` | `9e2c6e8ae3566e03b6fecb4c519e1c44f5e7868e` | Charge retrieval/pricing/currency behavior; no multi-payee AP assertion |
| `docs/FIN-REVIEW-01-corrections.md` | `fd0aeb050d883a5bb55c3b6b4d60a4cfc2196d01` | RV01-C04 correction: import charges age under billing-sheet supplier |
| `docs/finance-research/FIN-D001-protected-fg-costing.md` | `2450f3a12c9eaa9540c8f2d6dda77b122610760b` | Protected finished-goods costing and landed-cost behavior |

## Source-qualified findings

### 1. The charge model has no payee field

BillingSheet has one optional SupplierId and one ShipmentInvoice link. Each BillingSheetCharge stores ChargeId, BillingSheetId, Paid, CurrencyId, Amount, audit fields, AddedAt, IsTopUp and Payment collection. It has no SupplierId, PayeeId, PayeeType, beneficiary reference, tax authority identity or per-charge legal-party relationship.

The Charge catalog contains only Name and Description. It can classify a charge label such as freight or clearing, but it cannot identify the legal party owed. Therefore a BillingSheet with freight, port, clearing, inspection or statutory charges payable to different parties cannot represent those payees independently in the inspected entity model.

### 2. AP aging attributes every charge to the BillingSheet supplier

PaymentRepository.ReportData.GetApLines loads BillingSheet.Supplier and all charges. For every charge with a currency it calls AddRaw using the same sheet.SupplierId and sheet.Supplier.Name. If the BillingSheet has no supplier, the report excludes the entire sheet and emits a warning. Consequently, all charges on one BillingSheet appear under the supplier attached to the parent sheet, even if a charge is owed to a carrier, clearing agent, port authority, regulator or another party.

LoadPaymentSums groups approved payments by PayableType, PayableId and CurrencyId. Collapse groups AP raw lines by payable, document, party and currency. Because each charge is assigned the same party, the current report cannot split a BillingSheet's payable total across different legal payees. This matches FIN-REVIEW-01 RV01-C04.

### 3. Charge payment is per charge, but payee lineage is not

MarkBillingSheetChargeAsPaid accepts charge IDs, references, date and method; it requires all selected charges to belong to one BillingSheet, checks currency/amount and creates Payment rows with PayableType.BillingSheet, PayableId=BillingSheet.Id and BillingSheetChargeId=charge.Id. Payment stores amount, currency, date, method, reference, recorder, payable type/id and optional BillingSheetChargeId, but no payee identity or immutable beneficiary snapshot.

This means payment idempotency and charge identity exist, while the legal party owed remains inherited from the parent BillingSheet. The existing test explicitly allows one bank reference across multiple distinct charges. Q22's shared-reference behavior remains protected and must not be broken by adding payee-level controls.

### 4. Cost allocation and payee are different dimensions

FIN-D001 protects Entrance's existing landed-cost allocation and finished-goods costing results. A charge's cost allocation to materials/batches does not establish who is legally owed the charge. The design must keep at least two separate relationships: (a) payable/payee identity for AP, beneficiary verification and supplier statement matching; (b) cost allocation to inventory, landed cost, tax, expense or other eligible objects. One charge may be allocated across several cost objects without changing its single legal payee; multiple payees must not be collapsed merely because the charges are allocated to the same consignment.

No current source evidence authorizes changing FIN-D001's allocation basis or protected finished-goods results.

### 5. Test and verification limits

BillingSheetChargePaymentTests verifies a charge creates a Payment, remains unpaid while approval is pending, rejects payment for a pending BillingSheet, rejects a batch containing a missing charge, and allows one bank reference across several charges. The tests use an in-memory context and do not exercise AP line grouping by multiple payees, supplier statements for non-supplier payees, beneficiary snapshots or bank settlement. BillingSheetPricingTests verifies charge retrieval/pricing/currency but has no multi-payee AP assertion. No tests were executed in Q35.

## Proposed acceptance scenarios — not executed

- **R04-O243 — Multi-payee BillingSheet:** one BillingSheet contains charges payable to its goods supplier, freight forwarder and clearing agent; AP aging and supplier statements show each charge under its actual legal payee.
- **R04-O244 — Missing/ambiguous charge payee:** a charge without a verified payee is visible as an exception and cannot be represented as settled under BillingSheet.SupplierId by default.
- **R04-O245 — Charge-level payment payee snapshot:** each charge payment preserves the approved payee/beneficiary identity effective at payment authorization; later supplier/payee master changes do not rewrite historical settlement attribution.
- **R04-O246 — Shared bank reference preservation:** one bank reference across distinct charges remains allowed where Q22 permits it, while each charge's own payee, currency, amount and settlement allocation remain separately traceable.
- **R04-O247 — Statutory and ancillary payee classification:** duty, tax, port levy, freight, insurance and clearing charges distinguish supplier, carrier, agent and statutory authority payees, with separate recoverability/tax/account treatment.
- **R04-O248 — Payee versus cost allocation:** allocate one charge to multiple eligible materials/batches/cost objects without duplicating AP, and preserve FIN-D001's protected landed-cost/finished-goods costing outputs.

## Gates

- **Q35-G01:** Procurement/Finance classify which BillingSheet charge types may be payable to a party other than the shipment supplier; define the authoritative payee evidence for each.
- **Q35-G02:** Define charge-level legal payee identity, master-data relationship and effective-dated change history; do not infer party identity from Charge.Name.
- **Q35-G03:** Update the AP reporting contract so charges group by their actual payee, currency, due date and source document; reconcile statements for suppliers and non-supplier payees.
- **Q35-G04:** Define payment-time beneficiary snapshot, maker-checker and bank matching for each charge payee; preserve Q22's permitted shared bank-reference behavior.
- **Q35-G05:** Separate payable payee attribution from landed-cost allocation, tax recoverability and capitalization; preserve FIN-D001.
- **Q35-G06:** Obtain sanitized multi-payee billing sheets, carrier/clearing invoices, statutory receipts, supplier statements, bank evidence and Tally AP vouchers; independent Finance/Procurement acceptance remains outstanding.

## Disposition

Q35 confirms a source-level limitation: BillingSheetCharge has no payee identity, and AP aging attributes every charge to BillingSheet.SupplierId. Per-charge Payment identity exists, but Payment has no payee/beneficiary snapshot. This advances R04-G13 and RV01-C04 without changing FIN-D001 or Q22's shared-reference behavior. External party evidence, payee policy, runtime report tests and independent acceptance remain open. Tally remains the financial system of record pending signed FIN-R12 cutover. No application code, schema, migration, production data or financial posting changed; no tests were executed.
