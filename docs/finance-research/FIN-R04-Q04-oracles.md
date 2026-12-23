# FIN-R04-Q04 — Source-derived acceptance and reconciliation oracle expansion

Date: 2026-12-23. Status: proposed specifications only. These are not executed tests, accounting-policy decisions or implementation authorization.

## Source-specific cases

| ID | Source path / behavior | Scenario | Expected result |
|---|---|---|---|
| R04-O41 | Inventory requisition create/update | Update an unsourced requisition and then attempt update after first item sourced | Pre-sourcing update permitted under current rule; post-sourcing change blocked; preserve audit snapshot requirement as an open design decision |
| R04-O42 | Supplier quotation recorder | Submit a quotation with a supplier not currently AVL-approved for the material | Reject before quote price mutation |
| R04-O43 | Supplier quotation recorder | Re-submit only a subset of quote lines | Only submitted, still-unprocessed lines change; omitted lines retain price/UOM |
| R04-O44 | Supplier quotation recorder | Submit incompatible price UOM or nonpositive quote | Reject entire payload before partial mutation |
| R04-O45 | Trusted-vendor memo | Attempt to use the same quotation line twice or choose a competing line twice | Reject duplicate use; preserve one chosen quote and set aside competing quote under existing rules |
| R04-O46 | PO invoice CRUD | Create PO invoice with manufacturer not approved for the PO/material | Reject and create no invoice |
| R04-O47 | PO invoice CRUD | Update PO invoice after downstream payment/receipt/invoice evidence exists | Must not silently rewrite the source snapshot; if current API permits it, record impact/controlled change gate before any implementation |
| R04-O48 | PO invoice CRUD | Create two PO invoice documents with same supplier document code under same legal supplier | Determine DB/API uniqueness and duplicate behavior; no second payable may be silently created |
| R04-O49 | ShipmentInvoiceCreation | Invoice quantity exceeds remaining PO quantity | Reject with no invoice or PO quantity change |
| R04-O50 | ShipmentInvoiceCreation | Submitted invoice price differs from approved PO price | Persist PO price, UOM and currency snapshot; request payload must not override |
| R04-O51 | Billing sheet create | Failure occurs after BillingSheet save but before approval initialization | Recovery detects persisted sheet without initialized workflow; no duplicate billing sheet and no silently unapproved progression |
| R04-O52 | Billing-sheet charge payment | One selected charge missing or already paid while others are valid | Reject entire batch; no partial Payment rows and no charge marked paid |
| R04-O53 | Billing-sheet charge payment | Same bank transfer reference applied to two distinct charges in one sheet | Permit if each charge identity is unique and batch is valid; preserve shared external bank reference without duplicate charge payment |
| R04-O54 | Billing-sheet charge payment | Payment workflow configured; payment pending | Charge remains unpaid until final required stage approves |
| R04-O55 | Generic payment | No workflow or zero-stage workflow | Existing convention auto-approves and logs reason; test configured tenant control policy separately |
| R04-O56 | Payment review | Payable balance falls below pending payment amount before final approval | Reject approval; do not overpay |
| R04-O57 | Payment/AP aging | BillingSheet lacks supplier or charge lacks currency | Exclude from AP aging only with visible warning and actionable reconciliation exception; never silently omit |
| R04-O58 | Payment/AP aging | PurchaseOrderInvoice has multiple charge currencies | Separate AP lines by currency; do not collapse or convert without approved FX rule |
| R04-O59 | Payment/AP aging | CustomerInvoice payment exists in shared Payment table | Include only in AR aging; never include in supplier AP totals |
| R04-O60 | Payment/AP aging | Approved payment has no bank statement evidence | Include as approved operational payment, but do not mark bank-settled or reconciled |
| R04-O61 | Receiving | StoreReceipt workflow absent and ledger balances agree | Apply current automatic receipt convention; separately record that operational stock posting is not finance approval |
| R04-O62 | Receiving | StoreReceipt workflow absent but ledger balance is inconsistent | Keep receipt in receiving area for human reconciliation; do not auto-post |
| R04-O63 | Receipt/memo alternate path | Memo payment creates a receipt and process fails between save and automatic receipt | Retry/recovery yields one stock transaction and one receipt effect; no duplicate stock |
| R04-O64 | Ghana VAT | Standard-rated local purchase with taxable base GHS 100,000 | Illustrative tax components at effective date 1 Jan 2026: NHIL 2,500; GETFund 2,500; VAT 15,000; gross 120,000, subject to exact taxable/exempt status |
| R04-O65 | Ghana withholding VAT | Buyer is an appointed withholding VAT agent and pays local standard-rated supplier | Calculate using effective approved GRA rule; issue credit certificate and reconcile withheld tax, supplier net settlement and tax remittance; block if appointment/rule version absent |

## Reconciliation invariants added

1. Every PO invoice must have a stable PO/supplier identity and a separate supplier-document identity; operational invoice code cannot be assumed to be the supplier's legal tax invoice number.
2. Every BillingSheet AP aging line must identify supplier and currency or appear in an explicit warning queue; no silent exclusion.
3. Approved Payment total, operational payable balance and bank-settled amount are separate measures. Only bank evidence can move a payment into the bank-reconciled bucket.
4. Each BillingSheetCharge has at most one non-rejected linked Payment under the dedicated writer's rule. One bank reference may legitimately cover several charges; the statement allocation must split it across those charge identities.
5. PO quantity invoiced cannot exceed ordered quantity; PO price/UOM/currency snapshot remains authoritative for shipment invoice creation.
6. AP report total by supplier/currency must reconcile to the sum of its included source obligations less approved Payment rows, with warnings and excluded source rows reconciled separately.
7. VAT/levy components and WHT amounts reconcile by effective rule, source invoice, payment event, return period and certificate/remittance; no rate can be inferred from current date alone.
8. FIN-D001 management costing/packing list outputs remain unchanged when finance-only supplier tax or ledger scenarios are exercised.

## Execution boundary

No tests were executed in this tranche. These cases require relational PostgreSQL integration tests for transaction boundaries, unique constraints, concurrent writes and retry windows; in-memory tests alone are insufficient. Any accounting journal expected in an executable test remains blocked until the responsible accountant approves the recognition policy and tax owner approves the applicable statutory rule.


## Additional treasury and FX cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O66 | Supplier bank account is edited by a user with CanManageSupplierContracts | Require independent verification and maker-checker policy before it can become payment-eligible; retain old/new values, actor, evidence and effective date |
| R04-O67 | AP aging contains a foreign-currency line with no effective reporting rate | Surface an explicit incomplete-report status; zero-converted lines must not silently make the report appear complete |
| R04-O68 | Exchange rate entered for same currency/effective date concurrently | Database uniqueness/transaction behavior prevents duplicate effective rate; conflicting corrections use controlled supersession, not silent overwrite |



## Q05 supplier-credit and advance cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O69 | Attempt to use a customer Costing credit note for a supplier purchase return | Reject category mismatch; supplier AP credit requires its own supplier/source invoice/tax-linked record |
| R04-O70 | Record a supplier advance before an invoice exists | Use a separately approved advance/prepayment lifecycle; do not force it through payable overpayment validation |
| R04-O71 | Allocate an approved supplier credit to one or more open supplier invoices | Enforce supplier, currency, tax and amount compatibility; preserve remaining credit balance and allocation history |
| R04-O72 | Supplier spend report includes an approved payment without a valid effective FX rate | Mark report incomplete and disclose unconverted amount; do not silently report a complete understated base total |
| R04-O73 | Payment register is filtered with IsReceipt=false | Label as outgoing/non-customer-invoice payments, not supplier-only, unless payable party classification proves supplier |
| R04-O74 | Supplier advance is paid and later allocated to a supplier invoice | Prevent double reduction of bank cash and AP; retain advance movement and invoice allocation trace |
| R04-O75 | Supplier issues a refund against a prior advance or overpayment | Reconcile receipt to original supplier, currency, advance/overpayment and bank evidence; preserve audit trail |
| R04-O76 | Supplier credit note changes taxable invoice amount | Preserve original invoice, credit-note tax components, effective tax rules, input-tax adjustment and supplier statement linkage |


## Q07 additional writer and settlement cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O77 | Memo item marked purchased and stock received without Payment row | Reconcile operational memo source separately; never infer bank settlement from PurchasedAt |
| R04-O78 | Approved Payment has no bank statement match | Show approved but unreconciled; exclude from bank-cleared cash |
| R04-O79 | One reference covers distinct BillingSheetChargeIds | Permit distinct unpaid charges; reject repeated charge identity |
| R04-O80 | Rejected non-BillingSheet payment reuses same payable/reference | Apply explicit reference lifecycle; preserve database uniqueness unless approved correction policy says otherwise |
| R04-O81 | Payment workflow is missing or empty | Regression-test current auto-approval behavior and separately require finance-policy decision for supplier disbursement |
| R04-O82 | Supplier bank details are changed | Require independent verification, maker/checker, effective-dated history and before/after audit |
| R04-O83 | PO invoice is edited/deleted after recognition | Require immutable source evidence and controlled financial correction/reversal |
| R04-O84 | StoreReceipt auto-posts without workflow | Prove single stock/ledger effect under retry and crash recovery; no automatic AP recognition |


## Q08 historical cutoff cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O85 | AP asOf date precedes PaymentDate | Later payment does not reduce earlier AP balance |
| R04-O86 | PaymentDate precedes asOf but approval occurs after asOf | Apply signed historical approval/recognition-time policy, not current Approved flag |
| R04-O87 | Invoice/document created after asOf | Exclude from earlier historical position |
| R04-O88 | Invoice voided or credited after asOf | Earlier historical position reflects earlier valid state; later correction appears in its effective period |
| R04-O89 | AP aging, AR aging and cashflow use the same historical cutoff | Reconcile to consistent source/open-item snapshots |


## Q09 legacy paid-flag writer cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O90 | Single legacy PaidAt endpoint invoked without Payment | Keep operational PaidAt separate; do not reduce Payment-derived outstanding or supplier spend |
| R04-O91 | Bulk legacy PaidAt endpoint with mixed valid/missing IDs | Verify every ID and enforce atomicity or explicit partial-failure result |
| R04-O92 | BillingSheet.Status is Paid but charge flags/Payment rows remain unpaid or pending | Do not equate sheet status with settlement |
| R04-O93 | Legacy PaidAt row considered for migration | Require independently evidenced amount, currency, reference and bank/Tally match before creating Payment |
| R04-O94 | Legacy endpoint is deprecated in future finance rollout | Verify desktop/API callers and backward compatibility before disabling |


## Q10 store-item vendor P2P cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O95 | ItemShipmentInvoice.PaidAt set without Payment row | Preserve paid flag as operational evidence; reconcile settlement independently |
| R04-O96 | ItemBillingSheetCharge.Paid set without Payment | Do not infer amount, currency or bank settlement from Boolean |
| R04-O97 | Vendor and Supplier records may refer to same legal party | Require verified canonical party mapping; prevent duplicate open items |
| R04-O98 | ItemGRN, ItemShipmentInvoice and ItemBillingSheet represent one store purchase | Preserve source lineage and avoid duplicate inventory/AP recognition |
| R04-O99 | Consolidated AP includes store-item vendor obligations | Include only with qualified party, source, amount, currency, due date and settlement evidence |


## Q11 memo and ItemGRN cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O100 | MemoItem.PurchasedAt set and StockEntry created | Require separate payment and receipt evidence; do not infer Payment row |
| R04-O101 | Memo.Paid becomes true after all MemoItems have PurchasedAt | Treat as aggregate operational status, not bank-cleared settlement |
| R04-O102 | ItemGRN contains invoice number and quantity but no amount/currency | Do not use as complete AP source without matched legal invoice evidence |
| R04-O103 | One store purchase appears in quotation, memo, ItemGRN and/or ItemShipmentInvoice | Deduplicate by economic purchase and quantity/receipt lineage |
| R04-O104 | ItemGRN updated or soft-deleted after finance matching | Preserve audit evidence and require controlled correction for recognized open item |


## Q12 service-provider memo cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O105 | Issued service memo marked Paid without Payment/bank evidence | Keep operational flag separate from AP and bank-settled balances |
| R04-O106 | Completed service memo marked Paid | Verify current source behavior and require product-owner policy on permitted states |
| R04-O107 | Paid memo has no provider invoice/value/currency/withholding evidence | Do not infer complete AP settlement from Boolean flag |
| R04-O108 | Service provider also appears as Supplier or Vendor | Require verified legal-party mapping and prevent duplicate open items |
| R04-O109 | One obligation appears as proforma, memo, execution, invoice and paid flag | Deduplicate economic recognition and preserve source lineage |


## Q13 service proforma-to-memo and acceptance cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O110 | Approved proforma value differs from caller-supplied service memo agreed amounts | Surface controlled variance; require reason/approval, not silent mismatch |
| R04-O111 | Proforma request persists but provider email delivery fails | Expose delivery failure/retry evidence without duplicate proforma |
| R04-O112 | No configured service-proforma approval workflow | Confirm intended auto-approval policy; do not equate with financial/treasury approval |
| R04-O113 | Execution accepted but consumed materials differ from memo allowance | Reconcile quantities/UOM/valuation and accepted service amount before AP |
| R04-O114 | Proforma, memo, accepted execution and provider invoice describe one obligation | Match scope/currency/value/credits/retention/withholding and avoid duplicate AP |


## Q14 legacy payment-writer and settlement cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O115 | ItemShipmentInvoice marked paid twice/date corrected | Preserve settlement event history; require authorized correction/reversal |
| R04-O116 | ItemBillingSheet charge batch contains missing/duplicate/already-paid/cross-sheet IDs | Atomic rejection or explicit per-item outcome; no silent partial success |
| R04-O117 | Legacy item paid marker queried in AP/Payment balances | Show legacy status separately; no double count or false settlement inference |
| R04-O118 | Store memo item purchased; receipt pending approval | Parent Paid derives correctly; receipt and cash settlement remain separate |
| R04-O119 | ServiceMemo marked paid | Require actor/date/reference/payment linkage or classify as operational-only |
| R04-O120 | Same supplier obligation represented by legacy source and shared Payment | Deduplicate stable source identity and reconcile tax/credits/retention/currency |
| R04-O121 | Payment auto-approved because workflow missing/empty | Approval status cannot imply bank/cash settlement |
| R04-O122 | Shared Payment rejected after record | Exclude from balances/reports; separately reverse/reconcile any actual disbursement |


## Q15 ShipmentInvoice PaidAt divergence cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O123 | Single legacy mark-paid sets PaidAt without Payment | Expose divergence; PaidAt is not settlement proof |
| R04-O124 | Bulk mark-paid includes valid, missing, duplicate and already-paid IDs | Atomic rejection or explicit per-item outcomes |
| R04-O125 | Payment approved while PaidAt null, or PaidAt set while Payment absent/pending/rejected | Separate and reconcile statuses; prevent duplicate payment |
| R04-O126 | Linked BillingSheet.Status set Paid while charge Payments are partial/pending | Reconcile charge-level approval and partial allocation |
| R04-O127 | No-charge make-up invoice included in mark-paid | Reject without changing related paid markers |


## Q16 paid-payable mutation cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O128 | PO invoice charge/currency/batch lines updated after pending/approved Payment | Preserve original payable snapshot; require controlled amendment/reconciliation |
| R04-O129 | PO invoice soft-deleted with Payment history | Block or linked reversal/retirement; retain AP and Payment history |
| R04-O130 | Shipment invoice total changed after partial/approved Payment | Controlled amendment; expose over/underpayment explicitly |
| R04-O131 | Shipment invoice soft-deleted with Payment rows | Prevent AP line disappearance; preserve allocation/reversal trace |
| R04-O132 | BillingSheet changed/deleted or top-up added after Paid/partial Payment | Preserve allocations; separately control new top-up obligation |


## Q17 supplier beneficiary control cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O133 | Supplier bank detail created/changed | Independent verification and maker-checker approval before use |
| R04-O134 | Bank account changed/deleted after Payment recorded/approved | Preserve historical beneficiary snapshot/version |
| R04-O135 | Bank-transfer Payment has no verified active beneficiary | Block or approved exception with evidence |
| R04-O136 | Read-only user accesses bank details | Mask account and deny write/full-detail access |
| R04-O137 | Beneficiary changes during payment preparation | Bind approval to verified version; reapprove on change |


## Q18 supplier-return boundary cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O138 | Production material returned to departmental store | Update inventory only; no supplier AP credit absent approved supplier-return document |
| R04-O139 | Recoverable store item returned against requisition | Enforce issued-minus-prior-return quantity; no supplier AP change |
| R04-O140 | ItemGrn updated/deleted after linked invoice, stock movement or Payment | Controlled correction/reversal; preserve source history |
| R04-O141 | Genuine supplier return against invoice, PO/GRN and lot | Supplier acceptance, valuation, tax decision, AP credit note and explicit allocation |
| R04-O142 | Supplier refunds cash after credit/overpayment | Separate refund receipt and bank evidence; reconcile credit/advance; do not infer settlement |


## Q19 receipt-to-invoice matching cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O143 | ShipmentInvoice created with PO quantity but no independent receipt evidence | Reject or approved receipt exception; caller quantity is not proof |
| R04-O144 | Received quantity zero/negative/greater than expected or partial | Enforce approved tolerance, partial receipt and evidence rules |
| R04-O145 | ShipmentInvoice created after physical receipt/discrepancy | Reconcile PO, supplier invoice, delivery, receipt, lot/UOM and frozen price |
| R04-O146 | PurchaseOrderInvoice and ShipmentInvoice/BillingSheet for same supplier invoice identity | Determine distinct versus duplicate obligations; prevent double AP/payment |
| R04-O147 | Partial deliveries and invoice revisions across shipment documents | Reconcile cumulative received, invoiced, accepted and payable quantities |


## Q20 supplier statement and AP control cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O148 | Historical AP aging before later-approved Payment | Exclude post-cutoff Payment from historical balance |
| R04-O149 | Supplier statement reconciled to AP invoices, credits and payments | Matched/unmatched/disputed/duplicate/timing lines with evidence |
| R04-O150 | Supplier statement includes absent invoice or credit | Controlled investigation; no automatic posting |
| R04-O151 | AP aging line has missing FX rate | Preserve original currency and visibly flag unconverted base amount |
| R04-O152 | Approved payments exceed payable | Expose governed overpayment/unapplied balance separately |
| R04-O153 | Supplier spend compared with AP and bank/Tally | Reconcile payment-only scope and timing/currency differences |
| R04-O154 | Payment initiated/approved/bank value date straddles statement date | Classify in-transit timing difference with payment and bank evidence |


## Q21 payment approval and settlement evidence cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O155 | Payment approved but bank transfer not cleared | Distinguish approval/in-transit from settlement |
| R04-O156 | Bank statement transaction has no ORYX Payment | Unmatched investigation; no automatic payable posting |
| R04-O157 | ORYX Payment lacks bank match by cutoff | Retain in-transit status with age/owner/evidence |
| R04-O158 | Transfer returned/reversed after approval | Preserve original and link reversal evidence; restore AP through controlled event |
| R04-O159 | Cheque issued but not cleared, later cleared/voided | Date-specific outstanding-cheque, clearance and void states |
| R04-O160 | Cash Payment recorded | Voucher, recipient acknowledgement and cashbook reconciliation |
| R04-O161 | Method-specific payment evidence package | Validate evidence type/reference/amount/currency/beneficiary/date |


## Q22 billing-sheet charge allocation cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O162 | Generic parent BillingSheet Payment without charge link | Require explicit allocation or classify unapplied; do not silently settle charge |
| R04-O163 | Parent-level unallocated Payment then charge-specific payment | Prevent duplicate settlement; resolve allocation |
| R04-O164 | Multiple charge Payments share one bank reference | Reconcile aggregate bank transfer to separate charge Payment rows |
| R04-O165 | Charge partly paid | Define partial allocation and Paid flag semantics |
| R04-O166 | Parent sheet has multiple currencies | Maintain separate currency allocations; no unapproved FX netting |
| R04-O167 | Charge-specific pending Payment is rejected | Keep charge unpaid and permit corrected replacement |
| R04-O168 | Charge amount amended after linked Payment | Preserve original allocation; require controlled adjustment/reversal |


## Q23 StoreReceipt auto-approval and batch-posting cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O169 | Bulk upload includes a ledger-blocked receipt | Explicit per-row outcomes; no undifferentiated success |
| R04-O170 | No StoreReceipt workflow configured | Record system auto-approval provenance; distinguish from supplier payment approval/settlement |
| R04-O171 | Memo PurchasedAt/StockEntry saved but automatic receipt is ledger-blocked | Expose pending receipt; do not imply stock is available |
| R04-O172 | Per-entry conflict after earlier batch receipts posted | Deterministic partial-commit report and idempotent retry |
| R04-O173 | StoreReceipt workflow configured | Keep entries pending until authorized approval; rejected entries do not affect stock |


## Q24 supplier tax and withholding settlement cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O174 | Supplier tax identity/status varies | Effective-dated tax profile and evidence required |
| R04-O175 | Supplier invoice VAT/NHIL/GETFund/exemption | Separate components, base, tax point, recoverability and invoice evidence |
| R04-O176 | Appointed agent VAT withholding | Gross invoice, VAT withheld, net supplier transfer and certificate/remittance |
| R04-O177 | Income-tax WHT on goods/works/services/non-resident contract | Effective category/threshold rule, tax liability and certificate |
| R04-O178 | Payment recorded net of WHT | Reconcile gross AP, net transfer and WHT liability/certificate |
| R04-O179 | Tax rate/threshold/appointment/exemption changes | Apply legally effective rule and preserve historical version |
| R04-O180 | Supplier credit note/refund reverses taxed/withheld purchase | Linked tax adjustment and certificate correction |


## Q25 Payment auto-approval and maker-checker cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O181 | Outgoing supplier Payment recorded with no workflow | Require explicit Finance/Security acceptance or independent approval before AP reduction |
| R04-O182 | Approval record exists with zero stages | Detect configuration drift and apply approved fail-safe policy |
| R04-O183 | Incoming CustomerInvoice receipt has no workflow | Decide whether incoming and outgoing payments may share automatic approval |
| R04-O184 | Configured workflow assigns recorder as approver | Apply owner decision RV01-D01; current source allows this approval ([RV01-C03](FIN-REVIEW-01-corrections.md)) |
| R04-O185 | Payable balance changes before final approval | Recheck balance and reject overpayment |


## Q26 partially linked PO lifecycle cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O186 | Cancel PartiallyLinked PO with invoice/receipt evidence | Block or preserve residual, received, invoiced and payable obligations |
| R04-O187 | Cancel fully Linked PO with AP/Payment history | Preserve procurement source and liability/settlement evidence |
| R04-O188 | Reduce PartiallyLinked PO line quantity below QuantityInvoiced | Reject or controlled amendment preserving original quantity/slice |
| R04-O189 | Remove/reassign/change-source PO line with invoice/receipt/stock evidence | Preserve immutable line and downstream source lineage |
| R04-O190 | Soft-delete PartiallyLinked PO | Preserve discoverability in procurement, AP and audit or block deletion |
| R04-O191 | Create further ShipmentInvoice after PO cancellation/revision | Enforce consistent residual quantity/lifecycle without duplicate receipt/invoice |


## Q28 FX valuation and report completeness cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O198 | AP/AR aging line has no FX rate | Preserve original outstanding and mark report incomplete; no silent zero liability |
| R04-O199 | Supplier spend payment has no PaymentDate rate | Preserve original amount and mark base total incomplete |
| R04-O200 | Aging/cashflow asOf rate versus spend PaymentDate rate | Label valuation basis; do not imply transaction-date journal |
| R04-O201 | Rate entered, corrected or superseded | Require source, quote direction, purpose, evidence, approval and immutable lineage |
| R04-O202 | Reporting base currency changes | Preserve effective-dated history and historical report reproducibility |
| R04-O203 | Payment recorder attempts rate/base-currency maintenance | Enforce separate least-privilege authority and independent approval |


## Q34 PO invoice valuation and line matching cases

| ID | Scenario | Required result |
|---|---|---|
| R04-O237 | Batch/receipt line is invoiced against a PO | Link exact PO item/material/UOM and consume remaining quantity once |
| R04-O238 | Supplier invoice unit price, UOM or currency differs from approved PO | Apply approved tolerance or require authorized variance |
| R04-O239 | Payable value assembled from invoice lines and typed charges | Every component has explicit value, currency and source; no amount inferred from batch quantity |
| R04-O240 | PO invoice charge has missing/mixed/conflicting currency | Block or use an explicitly supported multi-currency contract |
| R04-O241 | Due date derived for supplier invoice | Use approved contractual source date and preserve evidence; no silent record-creation date |
| R04-O242 | FOB/CIF/freight/insurance/duty/tax/ancillary allocation | Allocate once to correct payable/cost object without altering FIN-D001 outputs |
