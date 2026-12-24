# FIN-R04-Q05 — Supplier credits, advances and payment-register boundary

Date: 2026-12-23. Target baseline: `desmond-latest`; documentation branch follows FIN-R04 qualification PR #2209. Status: bounded source qualification. No implementation authorization.

## 1. Exact source pins

| Source | Blob SHA | Finding |
|---|---|---|
| `APP/Services/Costing/CreditNoteService.cs` | `08233a7aacb3a176c73dd50c3044f5ff73183688` | Credit note is created for goods returned by a customer; batch/dispatch/invoice-price lineage |
| `DOMAIN/Entities/Costing/CreditNote.cs` | `f48ba03b7007e2aeee52fffbb181903fd7d5a41d` | CreditNote is keyed to CustomerId; not supplier |
| `API/Controllers/CreditNoteController.cs` | `350285816b894706efaf7588ec00fd4bc101b6a2` | Costing endpoints and customer-return purpose |
| `docs/credit-notes.md` | `437ab4ba450be990c1afb695f970ff02950d50e0` | Explicitly states credit note does not change stock or customer outstanding balance |
| `APP/Repository/PaymentRepository.Register.cs` | `bb798de2b042cd8ac007852537a3bc982a2fe985` | Payment register filters status and receipt vs outgoing by CustomerInvoice |
| `DOMAIN/Entities/Payments/PaymentRegister.cs` | `873a527ca8b2312bb6285445ea2d8e4a304ad2e0` | Register DTO includes payable identity, status, method, reference and amount |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment is a generic payable-linked approval record; no advance/credit allocation fields |
| `APP/Repository/PaymentRepository.Payables.cs` | `ab9ddef8a14cbef4ba6d6c2414c6188438e7db3a` | Supported payable sources are BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice |
| `APP/Repository/SupplierRelationshipRepository.Spend.cs` | `3107ce7710dc43d156fa06ca91d97248ff296bda` | Supplier spend sums approved payments against the three AP source types |
| `docs/payment-register.md` | `f66bd2ce5565e749ebcbb68e8b30ca8a39349267` | Register semantics; both incoming and outgoing payments use approval; only approved affect balances |

## 2. Customer credit note is not supplier credit

The current Costing credit-note service:
- requires a CustomerId and customer-dispatched batch lineage;
- distinguishes SalesReturn (credits invoice price) from Rework (zero financial credit);
- limits return quantity against packs sent less previously credited;
- snapshots product, batch, packing, invoice, quantity, price and currency details;
- routes create/approve/reject/cancel through direct approvals;
- is described in its own documentation as not changing stock or the customer's outstanding balance.

Therefore it is a customer-return document and cannot be treated as:
- supplier credit note for purchase price reduction;
- vendor debit note for returned/short/damaged material;
- supplier rebate or retrospective price adjustment;
- AP credit allocation against one or more supplier invoices;
- refund/receipt from supplier.

No supplier-owned credit-note entity or supplier AP-credit allocation was identified in this targeted search. This is a bounded negative finding, not proof that no manual/off-system practice exists.

## 3. Supplier advances and prepayments

The inspected Payment payable enum and balance dispatcher support only four payable classes: BillingSheet, ShipmentInvoice, PurchaseOrderInvoice and CustomerInvoice. No SupplierAdvance/AdvancePayment payable type or independent supplier-advance allocation source was found in this targeted search.

The current Payment record requires a payable type/id and the payable balance calculation validates the payment against the outstanding amount of that source. This is not a complete advance-payment model. Do not represent an advance as an overpayment against an invoice or as a negative invoice.

A proper supplier-advance lifecycle requires an approved request, supplier and verified beneficiary, PO/contract reference, currency, tax/withholding treatment, payment instruction, bank settlement evidence, advance balance, allocation to later supplier invoices, refund/offset handling and ageing/impairment review. Finance must approve recognition and presentation before implementation.

## 4. Payment register and spend reporting

- The payment register's `IsReceipt=true` filter means CustomerInvoice; `IsReceipt=false` means every non-CustomerInvoice payable. It is therefore an outgoing-payment view, not a supplier-only register: the filter includes all current and future non-AR payable types.
- The register supports status filtering, reference search, date sorting and payable identity. It does not, in the inspected DTO, expose supplier beneficiary, bank account, bank statement match, settlement date or AP invoice allocation.
- Supplier spend summary includes approved payments linked to BillingSheet, ShipmentInvoice and PurchaseOrderInvoice. It converts using the latest effective exchange rate on or before each PaymentDate. Missing rates produce warnings, and the base total calculation treats missing converted amounts as zero; a report can therefore understate totals if warnings are not treated as blocking.
- Supplier spend summary is payment outflow, not gross procurement spend, invoice accrual, supplier credit balance or bank-cleared cash. It must not be substituted for AP aging or bank reconciliation.

## 5. Required future finance model distinctions

Keep these events separate:
1. Supplier invoice / AP obligation.
2. Supplier credit note or debit adjustment reducing or increasing AP, with source-document and tax lineage.
3. Supplier advance/prepayment asset or control balance.
4. Payment instruction and approval.
5. Bank debit/settlement and statement match.
6. Invoice/credit/advance allocation.
7. Supplier refund, netting or repayment.
8. AP control account and supplier statement reconciliation.

No accounting entry is prescribed here. Debit/credit treatment, tax impact, landed-cost adjustment, inventory valuation and advance classification require finance-owner approval under the applicable accounting framework.

## Q18 return-boundary clarification

Q18 adds positive source qualification of internal return mechanisms that must not be confused with supplier returns: production MaterialReturnNote/ProductionFullReturn returns issued materials to departmental storage; RecoverableItemReport returns store items against an internal requisition; ItemGrn is supplier-linked receiving metadata but contains no invoice value, currency, tax or credit fields. These do not establish supplier acceptance, AP credit or cash refund. See [Q18](FIN-R04-Q18-supplier-return-boundary.md) for exact pins and proposed cases O138–O142. This strengthens, but does not exhaustively prove, the Q05 bounded negative finding.

## 6. Closure status

This source qualification establishes the boundary of existing customer-credit and supplier-payment capabilities. It does not close supplier credits, supplier advances, refund processing, bank settlement, AP control reconciliation or statutory tax applicability. These remain explicit FIN-R04 gates. FIN-D001 remains unchanged.
