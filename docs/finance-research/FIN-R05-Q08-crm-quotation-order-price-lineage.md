# FIN-R05-Q08 — CRM quotation submission, department orders and commercial price lineage

Date: 2026-12-23. Baseline: `desmond-latest` at `9cca299a98f0369171408b8a2e4ae8d931b2cef4`. Status: **source-qualified operational workflow comparison; not approved customer-acceptance, price-lock, revenue or accounting policy.**

## 1. Questions

1. What does current CRM quotation submission authorize and create?
2. How are the customer order and department CPOs linked to the quotation?
3. Can a submitted quotation be changed, and what revision/approval evidence is retained?
4. When is customer price established: quotation entry, production order, packing-list consolidation or PFI?
5. Does the repository still expose the earlier priced quotation API alongside the newer CRM workflow?
6. How is the customer's PO reconciled to the PFI before loading?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `APP/Services/Crm/CrmQuotationService.cs` | `cb00695dd3403c0de6d3031ce960ba98f4374557` | CRM draft, submit, update, hold, CPO synchronization |
| `API/Controllers/CrmQuotationController.cs` | `15f19db98d04ef90f9dbe26638fd7e51014af9a9` | Current CRM routes and permissions |
| `DOMAIN/Entities/Customers/CrmQuotationDtos.cs` | `9ef07e98c7d411b5ffab36febed2992c52a7b25a` | CRM DTO and derived status |
| `DOMAIN/Entities/Customers/CustomerQuotation.cs` | `696278ab942a9a508dbe387799e41bb36644815c` | Shared quotation entity and revision/price fields |
| `APP/Services/Crm/CrmProductionOrders.cs` | `d91debf34c9d0230d45ee232a7493709eaff123f` | Department demand and quotation lineage |
| `INFRASTRUCTURE/Migrations/20261220193445_CrmQuotationsAndProductionOrders.cs` | `020c7c3ea76076fef021732b24971442d34069e0` | CRM schema, unique CPO key and legacy reset |
| `tests/APP.Tests/Crm/CrmQuotationTests.cs` | `d707c6089dd5840b938f71769e181a8f8a5ca0c8` | Submit/CPO creation, live edits, packed floor, hold |
| `tests/APP.Tests/Crm/CrmQuotationPostgresTests.cs` | `ea5dd0f73eaad91a4df3770288a2e37f64389967` | Migration and CPO uniqueness |
| `APP/Repository/CustomerRepository.Quotations.cs` | `6055450fba19d7524c0fe092887cde64812bf460` | Earlier priced quotation creation |
| `APP/Repository/CustomerRepository.Conversion.cs` | `710829fc8d689371f5eec4f3d9678bbb5e1eb6eb` | Earlier single-order conversion |
| `APP/Repository/CustomerRepository.QuotationApproval.cs` | `da5ad40fb5210963a4522f16df8b4eb71af9acf0` | Earlier quotation approval path |
| `APP/Repository/CustomerRepository.Amendments.cs` | `3fe56ae4ef99dbd48498ceb271c71a11ee9d31d0` | Earlier amendment revision/approval |
| `APP/Repository/QuotationAmendments.cs` | `98688d671ceb5d3985e922064777903bd7cce1c9` | Earlier amendment apply and stock safeguards |
| `API/Controllers/CustomerController.Quotations.cs` | `0dc9dcc0f24a65b72612a52137aaa98a44f72ac7` | Earlier quotation API remains exposed |
| `APP/Repository/CustomerPricingResolver.cs` | `211148b97e78311a44d3a928781afd0f23a81216` | Agreement/list price precedence |
| `APP/Services/CommercialTransactions/CommercialTransactionService.Documents.cs` | `7b0d72e4df57146768372deb1fa4d361153ab312` | Packing-list consolidation |
| `APP/Services/CommercialTransactions/CommercialTransactionService.Pricing.cs` | `842025b2a0f740e932071f569b066d4d8b830314` | Price source/date and actual packed quantity |
| `APP/Services/CommercialTransactions/CommercialTransactionService.CustomerOrders.cs` | `4edb16f7ec44f7cebaf14b68494313974f892f1b` | PFI/invoice, approval and customer PO match |
| `APP/Services/CommercialTransactions/CommercialTransactionService.Sending.cs` | `5c76a4b911bd5e3cda1e454875841dccffbacefd` | PFI/packing-list customer delivery |
| `DOMAIN/Entities/CommercialTransactions/CommercialTransaction.cs` | `40940999cd670eb5633729256552d2ea20a9c355` | Price source snapshots and customer PO fields |
| `tests/APP.Tests/CommercialTransactions/CommercialTransactionTests.cs` | `f269219cc4c11db45f711632a3601afae1a6111e` | Current pricing, approval and PO tests |
| `tests/APP.Tests/FinishedGoods/PackingListRevisionTests.cs` | `2df5b6c004d678f6fe3d4a6c592dbc06f3733320` | Earlier amendment/approval path |
| `docs/finished-goods-workflow.md` | `3d9ac3903a697f6581e58024e3149f44c405d8a1` | Entrance finished-goods operating contract |

Hashes identify retrieved blobs at the stated baseline. Tests were inspected, not executed in Q08.

## 3. Observed source behavior

### 3.1 Current CRM quotation is a quantity/delivery request

`CrmQuotationService.Create` creates a draft with customer, quotation date, required delivery date, notes and product/packing quantities. Its CRM DTO exposes no unit price, discount or price-list source. `Fill` writes product, packing, quantity, shipper and loose-pack values, but does not populate the entity's UnitPrice, DiscountPercent or PriceListRevisionId. It sets CurrencyId to the configured base currency and refuses creation if no base currency exists.

When submitted, `Submit` creates one customer ProductionOrder (`PO-{quotation.Code}`) and copies requested quantities by product/packing. It marks the order Approved and links SourceCustomerQuotationId. The quotation becomes ConvertedToOrder and Approved, with SubmittedAt/SubmittedById. The service comment says the process has no separate approval of the customer order: submitting the quotation generates it. No customer PO attachment or external customer-signature check is required by this submit method.

### 3.2 One CPO per department

The service groups production-order lines by product DepartmentId and creates one DepartmentProductionOrder per represented department. CPO demands point to the same customer order product/packing lines. The CRM production-order view reads demand quantities from the live customer order. A filtered unique index enforces one active CPO per quotation/department. CRM tests prove one order and one CPO per represented department; a PostgreSQL test verifies duplicate CPO insertion is rejected.

### 3.3 Submitted edits mutate the live order

CRM Update uses CanAmendCustomerQuotation for a submitted quotation and changes the existing customer order and CPO demands. It allows additions, increases, reductions and removals while the order is not fully packed. It refuses reducing a line below packs already on packing lists and blocks edits after full packing.

This path replaces quotation items on the same record. It does not create a new amendment entity, increment Revision, set AmendmentReason or require a separate approval stage. That differs from the earlier CustomerRepository.Amendments route, which creates `{code}-R{n}`, requires a reason, sends the amendment for approval, checks departed packs/available FG stock and marks earlier revisions superseded. Hold/release in the CRM path requires a note and records actor/time/history; a held quotation permits no other action.

### 3.4 Commercial price is established later

The current CRM quote does not freeze a unit price. Its ProductionOrderProducts are created with the quotation currency but no UnitPrice. When Costing consolidates submitted/approved packing lists into a CommercialTransaction, the service prices the selected lists at PricedAt.

For each line, PriceLines resolves the active customer pricing agreement for customer/product/packing at that pricing date, otherwise the effective Price List Master/product price. It reads the discount from the production-order line, prices actual packs on the packing list, and stores UnitPrice, DiscountPercent, Amount, CurrencyId, PriceSource, CustomerPricingAgreementId and PriceListRevisionId on the commercial transaction line.

The finished-goods workflow allows packing lists to contain more or fewer packs than the quotation request within stock/workflow limits. Costing therefore prices actual packed quantity. This is not evidence of a frozen selling price at quotation. If Entrance expects a quote price to bind the customer, that must be represented by a signed agreement or price snapshot; the source does not decide the contract.

### 3.5 PFI, invoice approval and customer PO are later controls

The current commercial transaction generates a PFI and then an invoice from the same priced transaction; the invoice is generated from the PFI's prices. The PFI, invoice and packing lists go through document approval. After approval, the PFI and packing lists are sent to the customer; the sending service explicitly does not send the invoice.

The customer PO is recorded after PFI sending. The API requires a PO number/date and attachment. RecordCustomerPo requires every PFI line to appear exactly once with matching packs, unit price and currency. Mismatches are refused. If documents were already approved, a matching PO moves the transaction to Approved; otherwise it returns to AwaitingApproval. Approved is the customer-order/ready-for-loading state. CRM submit creates production demand; the later PO is reconciled against the PFI before the commercial transaction is approved for loading.

### 3.6 Earlier priced quotation API remains exposed

The earlier CustomerController.Quotations route family remains exposed alongside CrmQuotationController. CustomerRepository.CreateQuotation accepts explicit unit prices or resolves a customer pricing agreement/list price, stores price and optional PriceListRevisionId, and uses the older send/approval/convert flow. Its conversion creates one ProductionOrder. The earlier send test demonstrates that with no quotation approval workflow configured, the approval engine auto-approves the quotation; with a configured workflow it remains pending until approval.

The newer CRM route uses the same CustomerQuotation table but different DTOs, status progression, pricing semantics and department-CPO generation. The CRM migration resets pre-existing root quotations to Draft and detaches their old ProductionOrder.SourceCustomerQuotationId links so later CRM submit creates fresh customer order/CPOs. The inspected migration does not remove the earlier API route. This creates a route-governance question: which lifecycle is canonical for new Entrance work, and may both write paths operate on the same records?

## 4. Qualification conclusion

The current CRM flow is a quantity/delivery request and production-demand generator, not a priced customer quotation. It creates one customer order and one department CPO per department at submission, and allows controlled edits to the same quotation/order until fully packed. Commercial selling price is resolved later when Costing consolidates actual packing lists, using the customer agreement or Price List Master effective at that time. The customer PO is matched line-by-line to the PFI before the transaction reaches Approved.

The earlier priced CustomerController quotation API remains present and uses different approval, pricing, conversion and amendment behavior on the same entity. This does not prove that both routes are used in production or that customer prices are wrong; it means the repository contains two contracts and the canonical Entrance route, binding price point and customer-acceptance evidence need confirmation.

## 5. Required next research

1. Obtain signed Entrance CRM/quotation instructions and sanitized examples of customer quote, CPOs, packing lists, PFI, PO, invoice and actual customer price agreement.
2. Confirm whether CRM quote is intentionally quantity-only or whether GM/customer-approved per-pack selling prices must be captured before production.
3. Approve the commercial price-lock point: quotation date, customer PO/PFI approval, packing-list consolidation, invoice generation or another contractual event.
4. Disposition the earlier CustomerController.Quotations route: deprecate, restrict, migrate or preserve as a distinct legacy workflow.
5. Decide whether submitted CRM quote edits require reason, immutable revision, independent approval and customer re-acceptance.
6. Reconcile one CPO per department and its demands to source customer order, packing lists, CommercialTransaction and final PFI.
7. Confirm whether customer PO is the required customer-acceptance evidence and how pre-PO production exposure is authorized.

## 6. Proposed controls (not decisions)

- Declare one canonical customer quotation workflow for Entrance; isolate any legacy priced route.
- Separate quantity/delivery request from binding priced offer. If a price is promised, snapshot price, discount, currency, source agreement/list revision, validity and approval on an immutable revision.
- Keep quotation submission, production authorization, PFI/invoice approval, customer PO acceptance, dispatch and revenue recognition as distinct states.
- Make submitted-order changes traceable to actor, reason, before/after lines and effective time; require customer re-acceptance where contractually material.
- Maintain one CPO per department and reconcile its demand from the canonical customer order.
- Price actual packed quantities only where the customer contract permits that basis; preserve the exact price/date on PFI/invoice.
- Preserve FIN-D001 and all existing FG outputs.

## 7. Proposed status

Q08 source qualification: **bounded tranche documented**. Canonical route, customer contract/pricing evidence, price-lock policy, edit/revision authority, independent Finance acceptance and implementation authorization: **outstanding**.
