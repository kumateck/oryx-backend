# FIN-R05-Q10 — Manual price overrides, discounts and production-order edit integrity

Date: 2026-12-23. Baseline: `desmond-latest` at `7de399d7f960d1a9602559d88d53bd843737f11d`. Status: **source-qualified price/discount and order-edit behavior; not approved discount policy, price-lock or implementation authorization.**

## 1. Questions

1. How are manual unit-price overrides and discounts entered on the earlier priced quotation path?
2. Are negotiated price and discount carried into the customer production order?
3. Can a generic production-order update bypass the quotation amendment, approval and packed-quantity safeguards?
4. Do the legacy ProformaInvoice and current CommercialTransaction paths use the same price/discount basis?
5. Are price source, override reason, discount authority and downstream invoice snapshots preserved?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `APP/Repository/CustomerRepository.Quotations.cs` | `6055450fba19d7524c0fe092887cde64812bf460` | Manual price, resolved price and discount on quotation creation |
| `DOMAIN/Entities/Customers/CustomerQuotationDtos.cs` | `240aab26a57a008d273537233362841292f8c06d` | Optional UnitPrice and 0–100 DiscountPercent request fields |
| `DOMAIN/Entities/Customers/CustomerQuotation.cs` | `696278ab942a9a508dbe387799e41bb36644815c` | Quotation item price, discount and list-revision fields |
| `APP/Repository/QuotationOrders.cs` | `4a8074f022251b186ab464cfe0b66e3ac7f36611` | Negotiated price/discount copied to production-order lines |
| `APP/Repository/CustomerRepository.Amendments.cs` | `3fe56ae4ef99dbd48498ceb271c71a11ee9d31d0` | Controlled amendment reason, permission, revision and approval |
| `APP/Repository/QuotationAmendments.cs` | `98688d671ceb5d3985e922064777903bd7cce1c9` | Applying approved price/discount and fulfilment/stock safeguards |
| `DOMAIN/Entities/ProductionOrders/CreateProductionOrderRequest.cs` | `66e54925f4163d02f3e848ee535e49742232e7bc` | Generic production-order update request fields |
| `DOMAIN/Entities/ProductionOrders/ProductionOrder.cs` | `67656b695730210b073117d3a4a7e7815082ce2e` | ProductionOrderProducts price/discount and TotalValue calculation |
| `APP/Repository/ProductionOrderRepository.cs` | `dc342d65a7c058c7071d8cd9c58f3c7492012459` | Generic update, current price re-resolution and legacy PFI price snapshot |
| `API/Controllers/ProductionOrderController.cs` | `aba208cf94a8842c7086f9f50b575446ff43b075` | PUT route authorization via CanEditOrder |
| `APP/Services/CommercialTransactions/CommercialTransactionService.Pricing.cs` | `842025b2a0f740e932071f569b066d4d8b830314` | Current transaction price re-resolution and order discount use |
| `APP/Services/CommercialTransactions/CommercialTransactionService.Documents.cs` | `7b0d72e4df57146768372deb1fa4d361153ab312` | Commercial transaction creation and price snapshot |
| `APP/IRepository/IProductionOrderRepository.cs` | `4a5bfb6947cebf933811e368b3f1135fd6894fd7` | Generic order update interface |
| `tests/APP.Tests/Repository/CustomerQuotationPricingTests.cs` | `cd294e8d0c8a4acaf93d7d25cba6c144a4ef1552` | Quotation agreement/list/manual price resolution |
| `tests/APP.Tests/Repository/CustomerRepositoryTests.cs` | `d565d10b1209246380127c3709ccac50be17bd54` | Negotiated price/discount conversion and quotation approval |
| `tests/APP.Tests/FinishedGoods/PackingListRevisionTests.cs` | `2df5b6c004d678f6fe3d4a6c592dbc06f3733320` | Approved amendment, stock, packed quantity and list revision |
| `tests/APP.Tests/CommercialTransactions/CommercialTransactionTests.cs` | `f269219cc4c11db45f711632a3601afae1a6111e` | Commercial price-source and amount snapshots |
| `docs/finished-goods-workflow.md` | `3d9ac3903a697f6581e58024e3149f44c405d8a1` | Current CRM/FG amendment and billing workflow |

Hashes identify retrieved source blobs at the stated baseline. Tests were inspected, not executed in Q10.

## 3. Observed source behavior

### 3.1 Earlier priced quotation permits manual unit price and discount

`CreateCustomerQuotationItemRequest` exposes optional UnitPrice and DiscountPercent. Quotation creation validates discount within 0–100. If UnitPrice is supplied, it is used directly and no PriceListRevisionId is assigned. If omitted, the service resolves the customer agreement or effective list price and records the PriceListRevisionId when the master supplies it. The quotation item stores UnitPrice, DiscountPercent, currency at quotation level and optional PriceListRevisionId.

The quotation itself is sent through the existing approval process. However, the line does not store a PriceSource enum, CustomerPricingAgreementId, manual-override reason or per-line approver. A manually entered price and an agreement-derived price can therefore both have a null PriceListRevisionId and cannot be distinguished from the item snapshot alone.

### 3.2 Conversion carries negotiated price and discount

`QuotationOrders.Build` copies quotation item UnitPrice, PriceListRevisionId, quotation CurrencyId and DiscountPercent to ProductionOrderProducts. The order line's TotalValue is quantity × UnitPrice × (1 − DiscountPercent/100). The source tests verify that conversion carries negotiated price and discount.

The controlled amendment route requires CanAmendCustomerQuotation, a non-empty reason, a valid amendment date and a serializable transaction. It creates a new `{code}-R{n}` CustomerQuotation, preserves the full proposed line set, sends it for approval and only applies the change to the order after approval. A line with no new price keeps the existing order price; an explicit price override clears the inherited PriceListRevisionId. The amendment checks that quantities do not fall below packs already departed and that increases after fulfilment are supported by eligible finished-goods stock. It flags on-site packing lists for revision.

### 3.3 Generic production-order PUT bypasses that amendment contract

The generic `PUT /api/v1/production-orders/{id}` endpoint is authorized by CanEditOrder and calls `ProductionOrderRepository.UpdateProductionOrder`. That method loads the order, replaces its Products collection from `CreateProductionOrderRequest`, maps the request onto the order and re-runs current price resolution. The inspected request DTO contains product, quantity, packing, shipper and loose fields; it does not contain UnitPrice, DiscountPercent, PriceListRevisionId or fulfilled-quantity history.

The generic update method does not check SourceCustomerQuotationId, call AmendQuotation/QuotationAmendments, require an amendment reason, create a quotation revision, request quotation approval, enforce the packed-quantity floor, verify free finished-goods stock, synchronize DepartmentProductionOrder demands or refuse an order already linked to a live commercial transaction. It therefore exposes a separate mutation path for quotation-linked orders. Since it replaces the order lines with request-mapped lines, existing price/discount and fulfilled-quantity data are not explicitly preserved by this method.

This is a source-level bypass risk; no live request was executed and no production record was changed. The focused search did not identify a test covering this generic update path against a quotation-linked, partially packed or commercially priced order.

### 3.4 The legacy PFI and CommercialTransaction paths price differently

The legacy `ProductionOrderRepository.SnapshotProformaPrices` uses a saved ProductionOrder UnitPrice and currency when present, applying its DiscountPercent to the PFI unit price. Older rows without saved price/currency fall back to the resolver.

The current `CommercialTransactionService.PriceLines` does not read ProductionOrderProducts.UnitPrice. It resolves the customer agreement or effective Price List Master at the transaction's PricedAt date, then applies DiscountPercent from the ProductionOrder line to the actual packed quantity. The commercial line stores the resolved unit price, discount, amount, currency and source identity.

The two billing paths therefore do not have identical price-lock semantics. A manually negotiated UnitPrice carried from an earlier quotation into ProductionOrder may be used by the legacy PFI snapshot but re-resolved from current agreement/master if the packing list enters the CommercialTransaction path. The discount is read from the order in both paths, but the generic PUT request does not carry it and the current CRM quotation path does not set it.

### 3.5 Test coverage

Quotation pricing tests cover agreement/list fallback and currency behavior. Customer repository tests cover quotation approval and conversion of negotiated price/discount. PackingListRevisionTests cover controlled amendment reason, approval, packed quantity and stock safeguards. CommercialTransactionTests cover agreement/list source and transaction-line price snapshots.

The focused search did not identify tests for generic production-order PUT on a quotation-linked order, preservation of existing fulfilment rows, price/discount preservation after PUT, CPO synchronization, or parity between the legacy PFI and CommercialTransaction price bases. No tests were executed in this tranche.

## 4. Qualification conclusion

The earlier priced quotation route supports manual UnitPrice and DiscountPercent, and the controlled amendment route has reason, revision, approval and fulfilment safeguards. However, the generic ProductionOrder PUT route can replace lines under CanEditOrder without those quotation controls, while its request omits price/discount fields and its repository method re-resolves price.

The legacy PFI snapshot uses stored order price/discount; the current CommercialTransaction path re-resolves unit price at packing-list consolidation and reads only the order discount. This creates a source-qualified risk of negotiated price/discount divergence and an alternate order-mutation path that must be resolved before implementation.

This does not decide whether discounts are allowed, the permitted override authority, or which pricing date is contractually binding. No production update or live financial document was executed.

## 5. Required next research

1. Obtain signed customer price/discount schedules and examples of approved manual price overrides, discounts, amendments and customer POs.
2. Identify every role granted CanEditOrder and determine whether the generic PUT is still required for quotation-linked orders.
3. Trace all production-order update callers and establish whether any use the generic PUT after packing, PFI or CommercialTransaction creation.
4. Reconcile the legacy PFI and CommercialTransaction pricing rules and select one approved price-lock/source contract.
5. Define discount limits, maker/checker thresholds, override reason, approval, validity and audit requirements.
6. Preserve existing fulfilled quantities, CPO demand and packing-list links when any legitimate order revision is applied.
7. Add end-to-end tests for manual override, discount, order edits, amendment approvals, price changes, PFI and invoice consistency.

## 6. Proposed controls (not decisions)

- Route every edit to a quotation-linked ProductionOrder through one controlled amendment service; reject generic PUT or delegate it to that service.
- Require actor, reason, before/after values, approval and customer re-acceptance for financially material price/discount changes.
- Keep price source explicit: customer agreement revision, Price List Master revision or authorized manual override.
- Preserve the negotiated UnitPrice, DiscountPercent, currency and fulfilled quantity history across order edits.
- Select one approved price-lock date and ensure both legacy PFI and CommercialTransaction paths consume the same authorized price snapshot.
- Keep discount separate from price source; apply it once, with explicit precision/rounding and no silent reset.
- Preserve FIN-D001 and the existing customer packing-list/finished-goods process.

## 7. Proposed status

Q10 source qualification: **bounded tranche documented**. Production-order edit authorization, discount policy, price-lock decision, legacy/current billing parity, independent Finance acceptance and implementation authorization: **outstanding**.
