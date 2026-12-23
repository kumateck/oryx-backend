# FIN-R04-Q17 — Supplier beneficiary master controls and payment identity

Date: 2026-12-23. Baseline: `220e771b675536f3f6462669cd4e5d5b1254673a` (Q16 merged). Status: bounded source qualification; research only.

## Exact source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `DOMAIN/Entities/Procurement/Suppliers/SupplierCommercial.cs` | `504aaf71ca5275934050680bc293fd5da102e58d` | SupplierBankDetail fields and request/DTO; no approval/version/verification fields |
| `DOMAIN/Entities/Procurement/Suppliers/Supplier.cs` | `d14e61e4ed8a2a8d3dc6ff30812cfa50bff05274` | Supplier has bank-detail collection |
| `APP/Repository/SupplierRelationshipRepository.Banking.cs` | `f841f14c9fe86ec9229dd3a7c011ed4d5347f284` | Read/create/update/soft-delete bank detail methods |
| `API/Controllers/SupplierController.Banking.cs` | `458c1fedc22aad86e95d1c6d2f84dcb50478a949` | Bank-detail API routes and shared permission |
| `INFRASTRUCTURE/Migrations/20260902121047_AddSupplierRelationshipManagement.cs` | `3fd1ccba7ae92a5c8fdefd4a94eb37874ed6150b` | SupplierBankDetails schema, audit columns and foreign keys |
| `DOMAIN/Entities/Payments/Payment.cs` | `f0627a7079b809dea0d3b945b9f6653f5d38d60f` | Payment fields; no supplier bank-detail identity/snapshot |
| `API/Controllers/PaymentController.cs` | `6aaa72d6a89b9abd6ee07eaa8cdac3172c88ed5b` | Payment record/review permissions and endpoints |
| `INFRASTRUCTURE/Context/ApplicationDbContext.cs` | `4bf05f3bb46b370f916518ac3cf889ab5a704fa9` | Audit stamping of BaseEntity Created/Updated/Deleted actor/time |

## Observed supplier bank-detail lifecycle

SupplierBankDetail stores SupplierId, bank name, account number, account name, optional SWIFT/IBAN/branch address and CurrencyId. The schema includes BaseEntity audit columns and restrictive supplier/currency FKs. The inspected model and migration do not include a verified/approved state, verification evidence, approval stages, effective dates, supersession pointer, immutable revision, beneficiary-change reason or bank-account validation status.

CreateBankDetail checks supplier existence, currency existence and duplicate account number plus currency for the same supplier, then creates the record. UpdateBankDetail loads the same supplier-scoped record, checks currency and duplicate account/currency, and applies the new details directly to the existing row. DeleteBankDetail soft-deletes the row. The repository methods do not invoke an approval workflow or create a change-history record. ApplicationDbContext automatically stamps BaseEntity UpdatedAt/LastUpdatedById and DeletedAt/LastDeletedById from the current authenticated user context; this audit stamp is not a versioned before/after history or independent approval.

All four controller actions (GET, POST, PUT, DELETE) use the same CanManageSupplierContracts permission. The GET DTO returns the full account number. The inspected route does not expose a separate read-only bank-detail permission or masking behavior. This is a source-level access-policy observation, not proof that no additional network, infrastructure or UI control exists.

## Payment-to-beneficiary lineage gap

Payment stores Amount, CurrencyId, PaymentDate, Method, Reference, Notes, RecordedById, PayableType/PayableId, optional BillingSheetChargeId and approval state. It does not store SupplierBankDetailId, bank-account snapshot, beneficiary name/account snapshot, bank routing data, verification version, bank transaction ID, settlement evidence or beneficiary-change approval reference.

Consequently, the inspected payment record cannot itself prove which supplier bank account was selected at payment preparation or whether that account was verified/current when the payment was approved or executed. Supplier bank details can be edited in place or soft-deleted independently of Payment history. No supplier bank detail change was cross-referenced to a payment approval or outbound payment file in the inspected path.

The separate payroll bank-advice export is not a supplier payment instruction or settlement record and is not treated as evidence for P2P. No supplier bank payment export or bank statement reconciliation was identified in the bounded source paths/searches; this is not an exhaustive search of all external integrations or deployment infrastructure.

## Controls and limitations

- Existing source evidence supports account master CRUD and basic duplicate checks, but not beneficiary verification or maker-checker approval of changes.
- BaseEntity audit stamping identifies the last actor/time but does not retain old bank details as an immutable revision.
- Full account numbers are returned by the GET endpoint to holders of CanManageSupplierContracts.
- Payment approval status is not bank execution; no beneficiary snapshot or bank statement match is represented in Payment.
- No production bank details, beneficiary changes or payments were inspected. No bank verification documents or supplier confirmations were supplied.
- Targeted source inspection did not establish whether external bank portals, manual treasury controls or customer-specific procedures supplement this module.

## Proposed acceptance scenarios — not executed

- R04-O133: create/change supplier bank details; require independent verification evidence and authorized maker-checker approval before the new beneficiary can be used for payment.
- R04-O134: change or soft-delete a bank account after a Payment is recorded/approved; preserve the historical beneficiary snapshot/version and prevent retroactive rewriting.
- R04-O135: record Payment without a verified active beneficiary for a bank-transfer method; block or route through an explicitly approved exception with full evidence.
- R04-O136: user with read-only supplier/bank-detail access can view only appropriately masked data; cannot create/update/delete bank details or view full account number without privileged permission.
- R04-O137: beneficiary account change and payment preparation race concurrently; bind payment approval to the verified beneficiary version and require reapproval if that version changes.

## Gates

- Q17-G01: Finance/Procurement owner defines supplier beneficiary verification, evidence standards, independent approver and activation rules.
- Q17-G02: Security owner defines separate view/manage permissions, masking, audit retention and encryption-at-rest/in-transit requirements; verify deployed controls.
- Q17-G03: define immutable beneficiary revision and Payment snapshot/link contract, including pending payments when a beneficiary changes.
- Q17-G04: obtain representative sanitized supplier bank confirmation and change-history evidence; no live bank details accessed.
- Q17-G05: confirm whether an external bank portal/manual treasury control or supplier payment export exists and document authoritative settlement proof.

FIN-D001 unchanged. FIN-R02 X01–X06 and FIN-R03 X01–X06/A01–A04 remain open. Tally remains system of record pending signed FIN-R12 cutover. No code, schema, migration, production data or financial posting changed. No tests executed.
