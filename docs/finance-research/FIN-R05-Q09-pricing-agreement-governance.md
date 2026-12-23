# FIN-R05-Q09 — Customer pricing agreements and Price List Master governance

Date: 2026-12-23. Baseline: `desmond-latest` at `73e5ac36501c81265548ce42c5cd4055162b3409`. Status: **source-qualified pricing-control behavior; not approved customer contract, price-lock, approval or historical valuation policy.**

## 1. Questions

1. How do customer-specific pricing agreements override the consolidated Price List Master?
2. How are agreement effective dates, overlap, amendments and retirement controlled?
3. Are agreements independently approved and versioned?
4. Can historical price resolution be reproduced after an agreement is edited or deleted?
5. How do Price List Master revisions differ in approval, immutability and effective-date behavior?
6. Does each priced commercial transaction preserve enough source evidence to reproduce the customer price?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `APP/Repository/CustomerRepository.Pricing.cs` | `0f9068dda8ef340ff8a8a6ee4772a3f0ae2c575d` | Agreement CRUD, overlap validation, effective lookup |
| `DOMAIN/Entities/Customers/CustomerPricingAgreement.cs` | `59e52c5ee18c8fe6fb5fa071f1e94ec6b526d8e4` | Agreement fields and absence of approval/revision model |
| `API/Controllers/CustomerController.Pricing.cs` | `bf7747492feeb3bf57df43229a730de86f3288f7` | ManageCosting authorization for agreement endpoints |
| `APP/Repository/CustomerPricingResolver.cs` | `211148b97e78311a44d3a928781afd0f23a81216` | Agreement-first resolution and ambiguity behavior |
| `INFRASTRUCTURE/Context/ApplicationDbContext.cs` | `4bf05f3bb46b370f916518ac3cf889ab5a704fa9` | Agreement query filter, relations and index |
| `INFRASTRUCTURE/Migrations/20260902125444_CatchUpPendingModelChanges.cs` | `bb96b797f331f7ce15a5bae28a66c2e66ab93fa4` | Agreement database indexes and constraints |
| `APP/Services/Costing/CostingPriceListService.cs` | `98b94b898933ee7ffce986eeee8d09281ae806cf` | Consolidated Price List Master lifecycle and revisions |
| `APP/Services/Costing/CostingPriceListService.Writes.cs` | `74189cae6b778c35bbd02b67726e10e015472128` | Serializable revision writes, preparation and correction gates |
| `APP/Services/Costing/EffectiveCostingPrice.cs` | `e83410ac7d77ec82953d5cfe648fb468517a027c` | Effective date + approval date resolution |
| `DOMAIN/Entities/Costing/CostingPriceList.cs` | `58850741a179566c47c8dccb3edfde3a6cd29c6b` | Immutable approved revision and correction identity |
| `INFRASTRUCTURE/Migrations/20261121124140_AddVersionedCostingPriceLists.cs` | `a5cca5b68009551207fa169351f5a3d89081fa37` | Versioned list schema and uniqueness constraints |
| `INFRASTRUCTURE/Migrations/20261211142218_AddCostingPriceListCorrections.cs` | `b84edfca7b5d0f468a8ae079f1b36cfdf345e812` | Separate approved correction records |
| `INFRASTRUCTURE/Migrations/20261220130828_AddConsolidatedPriceListMaster.cs` | `e252b5ed577e011cda6632a0cf294630bbc811b5` | Single consolidated master constraints |
| `docs/versioned-costing.md` | `0a486a1114f8d802def3270b8d45b09aee3edee9` | Approval, effective-date, currency and consolidated-master contract |
| `docs/finance-costing.md` | `b41ff76bc3cbe0ec88b609c98244ec6dca9406c4` | Customer agreement precedence and no-approval statement |
| `tests/APP.Tests/Repository/CustomerQuotationPricingTests.cs` | `cd294e8d0c8a4acaf93d7d25cba6c144a4ef1552` | Agreement precedence, fallback, currency and ambiguity tests |
| `tests/APP.Tests/Repository/ProductionOrderPricingTests.cs` | `dc8d168dbd5f374887fb8c402d56de0bfa1f2f98` | Agreement/list price on production-order creation |
| `tests/APP.Tests/Repository/CustomerRepositoryTests.cs` | `d565d10b1209246380127c3709ccac50be17bd54` | Inclusive agreement end-date boundary |
| `tests/APP.Tests/Costing/CostingPriceListTests.cs` | `8024e1328dcb9aac2b8c43c72f341058ef13268d` | Review/approval, return, resubmit and immutable revisions |
| `tests/APP.Tests/Costing/ConsolidatedPriceListTests.cs` | `66f5b60185c33497bb977a07a167b535f8f97f20` | Single-master seeding, effective resolution and no borrowing |
| `tests/APP.Tests/CommercialTransactions/CommercialTransactionTests.cs` | `f269219cc4c11db45f711632a3601afae1a6111e` | Agreement/list source and price snapshot on commercial lines |

These hashes identify retrieved source blobs at the stated baseline. Tests were inspected, not executed in Q09.

## 3. Observed source behavior

### 3.1 Customer agreement is the first pricing authority

A CustomerPricingAgreement is keyed by customer, product and packing style and stores agreed price, currency, EffectiveFrom, optional EffectiveTo and notes. The resolver selects the active agreement for the exact triple when exactly one exists. It uses inclusive boundaries (`EffectiveFrom <= asOf`, `EffectiveTo >= asOf`). More than one match returns CustomerPricing.Ambiguous. With no active agreement, it falls back to the caller's default price, normally the effective Price List Master/product price.

The current consolidated master is one price authority across Beta and Non-Beta products; earlier division lists are retained as read-only history. Customer agreements intentionally override that master for their exact customer/product/packing style. No currency conversion occurs.

### 3.2 Agreement CRUD is mutable and has no approval workflow

The customer pricing agreement endpoints use `CanManageCosting` for list, create, update, delete and active lookup. The entity does not implement IRequireApproval and has no approval stages, revision number, supersedes link or correction record. The costing documentation explicitly says there is no approval step for customer pricing agreements.

Create validates positive price, valid effective-date order, customer/product/packing/currency existence and overlapping date ranges. Update writes the new values onto the same agreement row. Delete soft-deletes the row. The resolver queries the live CustomerPricingAgreements set and the global query filter excludes deleted rows.

The agreement's BaseEntity timestamps/actor fields are not a substitute for an immutable before/after price revision. An update changes the price/effective dates used by a future `asOf` lookup; a soft delete removes the agreement from that lookup. Thus historical price reconstruction from the live agreement table can change after maintenance, even though a previously created CommercialTransactionLine retains its own price, currency, source and agreement ID snapshot.

### 3.3 Overlap validation is application-level

The repository checks for an overlapping agreement for the same customer/product/packing style before create/update. The database index on (CustomerId, ProductId, ProductPackingId, EffectiveFrom) is a non-unique lookup index; the inspected model/migration does not declare a unique or exclusion constraint preventing intersecting effective ranges.

The resolver protects consumers by returning Ambiguous when multiple agreements match. Existing quotation and production-order tests verify that overlapping active agreements cause that failure. They do not prove that concurrent agreement writes cannot race past the pre-save overlap check.

The validation verifies that the product and packing-style IDs each exist, but the inspected method does not verify that the selected packing style belongs to the selected product. The database stores separate foreign keys and the inspected model has no composite product/packing foreign key.

### 3.4 Price List Master has stronger revision controls

The versioned Price List Master follows a separate controlled-document lifecycle:
- Draft is submitted into a review workflow; a reviewer can return it for correction and the author can resubmit.
- Confirmed review opens configured human approval stages; at least one required approval stage must exist. Missing workflow does not auto-approve.
- Approved and rejected revisions are immutable. Changes use a new revision or a separate correction record.
- Serializable write transactions, optimistic version checks, fresh actor permission checks and unique open-revision/line constraints protect edits.
- A revision is usable only when both EffectiveFrom and ApprovedAt are on or before the requested as-of time. Late approval does not retroactively price earlier dates.
- One consolidated master prices every product once effective. Earlier Beta/Non-Beta lists remain history. A missing/unpriced exact packing style does not borrow another style's price.

### 3.5 Source lineage differs between agreements and price-list revisions

CommercialTransactionLine snapshots UnitPrice, DiscountPercent, Amount, CurrencyId, PriceSource, CustomerPricingAgreementId and PriceListRevisionId. This provides the commercial document with both the amount and selected source identity.

CustomerQuotationItem and ProductionOrderProducts retain unit price/currency and PriceListRevisionId where the earlier priced workflow sets them, but the inspected models do not carry a CustomerPricingAgreementId or immutable agreement revision ID. The current CRM quantity-only quotation path does not snapshot a price at all; Q08 records that separate gap.

The source therefore provides stronger transaction-level provenance for commercial lines than for the editable agreement record or every earlier quotation/order line. This matters when explaining why a price changed or reconstructing which signed customer agreement authorized a historical quote.

### 3.6 Test coverage

CustomerQuotationPricingTests prove one active agreement wins, no agreement falls back to list price, currency is retained/validated and two active agreements are ambiguous. ProductionOrderPricingTests prove agreement precedence and ambiguity at order creation. CustomerRepositoryTests prove the agreement end-date boundary is inclusive.

CostingPriceListTests and ConsolidatedPriceListTests cover human review/approval, returned corrections, resubmission, immutable approved revisions, late/effective dates, master seeding and no price borrowing. CommercialTransactionTests prove the agreement ID or price-list revision/source is retained on commercial transaction lines.

The focused tests do not cover agreement create/update overlap validation under concurrent writes, product/packing mismatch, approval/dual control for agreements, immutable agreement amendment history or historical price resolution after agreement update/deletion. No tests were executed in this research tranche.

## 4. Qualification conclusion

Customer-specific agreements intentionally take precedence over the one consolidated Price List Master. However, the two pricing authorities have different governance: the master is versioned, reviewed, approved and immutable after approval; customer agreements are mutable CRUD records with no approval/revision workflow. Overlap is checked in application code, while the database index is non-unique. Historical resolver calls read the current agreement record and exclude soft-deleted rows.

This is a source-qualified control and reproducibility gap, not a claim that current customer prices are incorrect. It does not decide whether all agreements need approval, whether updates should create new effective-dated revisions, or whether the customer agreement should remain the first pricing authority.

## 5. Required next research

1. Obtain signed customer pricing agreements for representative customers/products/packing styles, including amendments, expiry and currency terms.
2. Confirm who may create, change, approve and retire a customer agreement, and whether independent Finance approval is required.
3. Define immutable agreement revision/effective-date semantics and historical lookup behavior after correction or termination.
4. Add a database-safe overlap invariant or equivalent serializable write guarantee and verify concurrent create/update behavior.
5. Verify product/packing-style ownership at agreement creation/update and reconcile all existing agreement rows for invalid pairs.
6. Define agreement-versus-master precedence, expiry/fallback behavior and what happens when an agreement price is missing or ambiguous.
7. Ensure quotation, production order, commercial transaction, PFI and invoice all retain sufficient agreement/list revision identity and exact price/currency snapshots.

## 6. Proposed controls (not decisions)

- Preserve one consolidated Price List Master for all products; retain customer agreements only as explicit, separately governed exceptions.
- Version customer agreements immutably: changes create a successor with reason, actor, approval, effective-from/to and predecessor identity; never overwrite a historical price.
- Prevent overlapping active agreements at both application and database/concurrency layers.
- Enforce that ProductPackingId belongs to ProductId.
- Keep agreement approval and master price-list approval policies explicit and independently permissioned.
- Snapshot the selected agreement or price-list revision, price, discount, currency and pricing date on every binding commercial document.
- Historical resolution must use the agreement revision and price-list correction that were valid and approved at the event cutoff, not today's mutable row.
- Preserve FIN-D001 and the existing per-pack/currency rules.

## 7. Proposed status

Q09 source qualification: **bounded tranche documented**. Customer contract evidence, agreement approval/immutability policy, overlap concurrency qualification, historical valuation acceptance and implementation authorization: **outstanding**.
