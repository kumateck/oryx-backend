# FIN-R04 — Synthetic Purchase-to-Pay acceptance and reconciliation oracles

Date: 2026-12-23. Status: proposed test specifications only. **No tests were executed and no accounting policy is approved.** All amounts and identities are synthetic.

## Oracle rules

- Every case carries entity/book, source event ID, stable source identity, revision, recognition slot, accounting date, document/functional currency, rule version and evidence hash.
- Expected journals remain conditional on accountant-approved policy. These cases first test source identity, no-duplicate, quantity/value reconciliation, authorization and blocked/no-post outcomes.
- Use exact decimal arithmetic, approved currency precision, deterministic allocation remainder and independent calculation. Never use binary floating point.
- Compare FIN-D001 operational outputs before/after any future integration using identical sanitized fixtures; no change to existing packing list, costing, invoice or dispatch behavior is accepted through this workstream.

## Core scenarios

| ID | Scenario | Required result |
|---|---|---|
| R04-O01 | Approved requisition and RFQ only | No AP, inventory or cash journal; optional commitment only if approved policy exists |
| R04-O02 | PO approved/issued, supplier has not acknowledged | Preserve internal approval and issue evidence separately; no receipt/AP/cash |
| R04-O03 | Supplier proposes changed quantity, price or source | Proposal does not mutate PO or award; new candidate revision and approval required |
| R04-O04 | Partial PO receipt across two schedules | Received, outstanding, rejected and cancelled residual quantities reconcile independently |
| R04-O05 | Receipt with no configured approval workflow | Execute only the owner-approved policy; current automatic behavior must be explicitly qualified; no assumption of finance approval |
| R04-O06 | Receipt committed but process crashes before finance intent delivery | Source commit and durable intent recover without duplicate stock or missing accounting obligation |
| R04-O07 | Supplier invoice for partially received goods | Match only eligible received/title quantity; residual remains open or exception per policy |
| R04-O08 | Invoice quantity exceeds accepted cumulative receipt | Block or route tolerance exception; no silent over-invoicing |
| R04-O09 | Same invoice submitted under changed filename/alias | Duplicate economic identity detected; no second AP |
| R04-O10 | Two concurrent invoices/payment attempts for same remaining amount | Constraint/locking prevents over-allocation and duplicate recognition |
| R04-O11 | Invoice price/UOM denominator differs from awarded quote | Preserve original bases; normalized comparison and explicit approved variance; no inferred conversion |
| R04-O12 | Supplier invoice before goods receipt | No automatic inventory; classify as advance/deposit/other only under approved policy |
| R04-O13 | Receipt before supplier invoice | GRNI/accrual only if legal/accounting recognition gate is satisfied; exact receipt slice |
| R04-O14 | Freight/clearing invoice covers multiple suppliers/lots | Allocate once with source charge, approved basis, frozen rate and deterministic remainder |
| R04-O15 | Charge appears on supplier invoice and clearing bill | Detect overlap/duplicate source charge; do not capitalize twice |
| R04-O16 | No-charge make-up for shortage | Fulfill original claim/quantity; no new AP or duplicate cost |
| R04-O17 | Rejected lot and supplier return | Reverse/claim only exact supported quantity/value; preserve original receipt and QA decision |
| R04-O18 | Supplier credit note after partial payment | Reduce exact open item; cash refund/offset separately evidenced |
| R04-O19 | Supplier advance followed by invoice | Apply advance to exact invoice portion once; remaining AP reconciles |
| R04-O20 | Payment approved but no bank debit evidence | No bank settlement journal and no claim that supplier was paid |
| R04-O21 | Bank debit with unknown/unmatched reference | Cash movement may be evidenced; leave unapplied suspense/exception per policy, do not guess supplier |
| R04-O22 | Duplicate bank statement line imported | Stable bank evidence identity prevents duplicate cash movement |
| R04-O23 | Supplier beneficiary changed immediately before payment | Hold pending independent beneficiary verification and separate payment approval |
| R04-O24 | Payment currency differs from invoice currency | Block unless approved conversion/settlement terms and rate evidence exist |
| R04-O25 | Foreign currency invoice settled at different rate | Preserve transaction rate; realize difference only under approved functional-currency policy |
| R04-O26 | Supplier statement includes unrecorded invoice/credit | Open reconciliation exception; do not create AP solely from statement without source validation |
| R04-O27 | PO cancelled after partial receipt/invoice | Cancel only unfulfilled residual; preserve accepted receipt, liability, payment and claim |
| R04-O28 | Invoice/credit arrives after period close | Apply approved current-period adjustment or controlled reopen; never silently backdate |
| R04-O29 | Supplier/site/AVL qualification expires after PO issue | Prevent new sourcing/issue as policy requires; assess existing contract and receipts separately, no retroactive rewrite |
| R04-O30 | Duplicate source writers represent same receipt/invoice | Canonical economic slot maps aliases to one effect; mismatch quarantined |
| R04-O31 | Unauthorized user approves invoice or payment | Deny; retain attempted action audit and no posting |
| R04-O32 | Payment workflow missing or empty | Enforce approved fail-closed/alternative control; current auto-approval behavior cannot be treated as accepted policy |
| R04-O33 | BillingSheet repeated payment reference | Verify uniqueness across all payable types and concurrent retries; no duplicate settlement |
| R04-O34 | Partial supplier invoice with mixed tax/charges/currencies | Independently reconcile each source amount and currency; block unsupported tax/FX assumptions |
| R04-O35 | FIN-D001 same-input regression | Existing packing list, commercial price, landed/material cost, product cost schedule, invoice/credit and dispatch outputs remain equivalent |
| R04-O36 | Reversal after invoice/receipt/payment posted | Linked reversal/adjustment only; original journal and source evidence immutable |
| R04-O37 | Tenant/entity boundary | No supplier, PO, invoice, bank, open-item or journal cross-entity leakage |
| R04-O38 | Late or out-of-order event delivery | Recognition slot and effective date preserve one economic effect; reconciliation detects missing/late events |
| R04-O39 | Failed/ambiguous external payment instruction | No false settlement; retain uncertain state and reconcile against bank evidence |
| R04-O40 | AP close anti-join | Every source receipt/invoice/credit/payment/statement obligation appears exactly once or in an owned unresolved exception |

## Reconciliation equations

- PO ordered = received + open residual + explicitly cancelled residual, adjusted only by approved revision and unit conversion.
- Receipt quantity = accepted + quarantined + rejected/returned + other explicitly dispositioned quantity; no unclassified residual.
- Invoice quantity/value = matched receipt/service slice + approved variance + unmatched exception; cumulative invoice allocation cannot exceed eligible source obligation.
- AP open balance = recognized supplier liability − approved credits/debits − allocated settlements, in original currency and functional-currency carrying basis as policy requires.
- Advance open balance = actual paid advance − immutable invoice/obligation applications − evidenced refund; never apply twice.
- GRNI balance = eligible received-not-invoiced obligations less matched invoice clearings and approved adjustments.
- Payment amount = allocated supplier open-item portions + unapplied remainder + separately identified fees/FX; bank statement total reconciles independently.
- Landed cost charge allocation sum = eligible charge amount after explicitly classified tax/recoverable/non-capitalizable portions and deterministic rounding; every allocated portion has one source charge ID.
- Supplier statement difference = supplier-reported balance less ORYX AP open items and explained reconciling items; unexplained difference remains open.

## Execution and acceptance gates

These oracles must be converted into executable tests only after X01/X02 source and contract qualification, X03 accounting policy approval, synthetic fixture approval, and independent finance/QA review. Do not claim execution from test names or source inspection. No production data, bank credentials or real supplier details belong in fixtures.


## Expanded FIN-R04 acceptance catalogue

The canonical scenario register is intentionally split across two files to preserve the original detailed source-derived oracle expansion:
- **R04-O01–O040 and R04-O192–O236:** this file, `FIN-R04-oracles.md`.
- **R04-O041–O191:** [FIN-R04-Q04-oracles.md](FIN-R04-Q04-oracles.md).

The combined registers contain **236 unique, contiguous proposed scenario IDs (R04-O01–O236)**. The six Q28 FX scenarios O198–O203 are maintained only in this file; their duplicate copy has been removed from Q04. Qualification documents Q07–Q26 may repeat their local scenario descriptions, but those copies do not create new IDs. All 236 remain proposed and unexecuted, subject to inherited X01/X02 source qualification, X03 accountant policy, X04 independent oracles, X05 migration evidence and X06 acceptance gates.

Coverage additions: Q13 service proforma-to-memo O110–O114; Q14 legacy payment writers O115–O122; Q15 ShipmentInvoice PaidAt divergence O123–O127; Q16 paid-payable mutation/deletion O128–O132; Q17 supplier-beneficiary controls O133–O137; Q18 supplier-return boundary O138–O142; Q19 receipt/invoice matching O143–O147; Q20 supplier statement/AP control O148–O154; Q21 payment approval/settlement evidence O155–O161; Q22 billing-sheet charge allocation O162–O168; Q23 StoreReceipt auto-approval/batch-posting O169–O173; Q24 supplier tax/withholding settlement O174–O180; Q25 Payment auto-approval/maker-checker O181–O185; Q26 partially linked PO lifecycle O186–O191; Q27 payment rejection/reversal O192–O197; Q28 FX valuation/completeness O198–O203; Q29 supplier invoice identity O204–O209; Q30 payment allocation/concurrency O210–O215; Q31 supplier credits/advances O216–O221; Q32 GRN atomicity/receipt lineage O222–O230; Q33 migration backfills/approval routing O231–O236.

## FIN-R04-Q27 additional acceptance oracles — proposed, not executed

| ID | Scenario | Required result |
|---|---|---|
| R04-O192 | Reject pending payment | Original payment and review evidence remain visible; no AP reduction or claim of settlement. |
| R04-O193 | Retry after external failure | Retry is linked to original attempt; identity policy prevents duplicate cash/AP effects and preserves failed attempt. |
| R04-O194 | Duplicate reference across statuses | Pending/approved/rejected non-BillingSheet rows enforce payable/reference uniqueness under concurrent retries. |
| R04-O195 | Bank return after approval | Original approved payment remains immutable; evidenced return links to reversal/adjustment and restores AP once under policy. |
| R04-O196 | Orphan polymorphic payable | Unresolvable PayableType/PayableId is quarantined/reported and cannot silently disappear from AP reconciliation. |
| R04-O197 | Status/Approved disagreement | Inconsistent state is detected; register and balance cannot silently present contradictory financial states. |

Q27 brings the catalogue to 197 proposed scenarios (R04-O01–O197). Tests remain unexecuted; policy and independent Finance/QA gates remain open.


## FIN-R04-Q28 additional acceptance oracles — proposed, not executed

| ID | Scenario | Required result |
|---|---|---|
| R04-O198 | AP/AR aging line has no FX rate | Preserve original outstanding and mark report incomplete; no silent zero liability. |
| R04-O199 | Supplier spend payment has no PaymentDate rate | Preserve original amount and mark base total incomplete. |
| R04-O200 | Aging/cashflow asOf rate versus spend PaymentDate rate | Label valuation basis; do not imply transaction-date journal. |
| R04-O201 | Rate entered, corrected or superseded | Require source, quote direction, purpose, evidence, approval and immutable lineage. |
| R04-O202 | Reporting base currency changes | Preserve effective-dated history and historical report reproducibility. |
| R04-O203 | Payment recorder attempts rate/base-currency maintenance | Enforce separate least-privilege authority and independent approval. |

Q28 brings the catalogue to 203 proposed scenarios (R04-O01–O203). Tests remain unexecuted; policy and independent Finance/QA gates remain open.


## FIN-R04-Q29 additional acceptance oracles — proposed, not executed

| ID | Scenario | Required result |
|---|---|---|
| R04-O204 | Duplicate PurchaseOrderInvoice Code | Apply the signed code scope and reject duplicate active document identity deterministically. |
| R04-O205 | Concurrent ShipmentInvoice Code | Enforce uniqueness at the persistence boundary, not only a pre-insert check. |
| R04-O206 | Concurrent BillingSheet per ShipmentInvoice | Enforce one-per-invoice if confirmed; no duplicate payable exposure. |
| R04-O207 | Update-time code collision | Apply the same identity rule to updates as creates; preserve audit history. |
| R04-O208 | Same supplier legal invoice represented across payable types | Resolve canonical legal invoice identity and recognize only approved distinct obligations. |
| R04-O209 | Reuse after soft delete | Preserve historical identity and prevent deleted-but-paid source from being silently replaced or hidden. |

Q29 brings the catalogue to 209 proposed scenarios (R04-O01–O209). Tests remain unexecuted; policy and independent Finance/QA gates remain open.


## FIN-R04-Q30 additional acceptance oracles — proposed, not executed

| ID | Scenario | Required result |
|---|---|---|
| R04-O210 | Concurrent payment recording | Relational concurrent writers cannot exceed the payable balance or violate the approved reservation policy. |
| R04-O211 | Concurrent pending approvals | At most the permitted amount is approved; losing approval receives a controlled conflict. |
| R04-O212 | Overpaid historical balance | Preserve AmountPaid and expose excess as supplier credit/unapplied amount or exception. |
| R04-O213 | Multi-currency payable allocation | Match payments to the corresponding currency component; no implicit cross-currency netting. |
| R04-O214 | Persistence failure classification | Distinguish duplicate-key conflicts from unrelated persistence failures. |
| R04-O215 | Serialization/deadlock failure | Bounded retry or explicit conflict; no lost, duplicate or contradictory payment. |

Q30 brings the catalogue to 215 proposed scenarios (R04-O01–O215). Tests remain unexecuted; relational concurrency qualification is outstanding.


## FIN-R04-Q31 additional acceptance oracles — proposed, not executed

| ID | Scenario | Required result |
|---|---|---|
| R04-O216 | Supplier return to credit entitlement | Link original supplier invoice/receipt/lot and accepted quantity; do not reuse customer CreditNote. |
| R04-O217 | Supplier credit note application | Reduce correct AP/tax open item once with original invoice and tax lineage. |
| R04-O218 | Supplier advance lifecycle | Record prepayment asset and allocate once to later invoice; retain unused balance. |
| R04-O219 | Inbound supplier refund | Match incoming bank credit to supplier credit/advance; not an outgoing Payment or duplicate AP credit. |
| R04-O220 | Internal material return isolation | Internal production return changes inventory only; no supplier AP credit without supplier evidence. |
| R04-O221 | Duplicate supplier credit/return route | Detect and settle one economic return/credit once across alternate sources. |

Q31 brings the catalogue to 221 proposed scenarios (R04-O01–O221). Tests remain unexecuted; external evidence and policy gates remain open.



## FIN-R04-Q32 additional acceptance oracles — proposed, not executed

| ID | Scenario | Required result |
|---|---|---|
| R04-O222 | Missing/duplicate batch IDs | No persisted empty GRN header or partial batch/checklist mutation. |
| R04-O223 | Failure between header and batch linking | Atomic rollback leaves no orphan header or partial links. |
| R04-O224 | GRN request replay | Return original GRN or deterministic conflict; never duplicate/reassign batches. |
| R04-O225 | Concurrent GRN assignment | Only one GRN can claim the same MaterialBatch. |
| R04-O226 | Internal production GRN isolation | Internal output GRN never creates supplier AP. |
| R04-O227 | Receipt versus AP recognition | Pending/quarantined GRN alone does not recognize AP; apply approved title/invoice/QC policy. |

Q32 brings the catalogue to 227 proposed scenarios (R04-O01–O227). Tests remain unexecuted; PostgreSQL atomicity and external receipt evidence remain open.


## FIN-R04-Q32 additional acceptance oracles — RV01-C01 correction (proposed, not executed)

| ID | Scenario | Required result |
|---|---|---|
| R04-O228 | Ordinary receipt quantity mismatch | Reconcile batch physical count against distribution/invoice allocation; route shortage/overage explicitly. |
| R04-O229 | Checklist invoice-link mismatch | Derive/validate invoice identity from the authoritative distribution. |
| R04-O230 | Multi-line distribution attribution | Allocate accepted batch quantity to each invoice line once with complete lineage. |

Q32 now contributes nine cases R04-O222–O230 and the programme catalogue totals 230 proposed scenarios. Tests remain unexecuted.


## FIN-R04-Q33 additional acceptance oracles — proposed, not executed

| ID | Scenario | Required result |
|---|---|---|
| R04-O231 | Unknown payment terms | Map only recognized patterns; report unknown labels for Finance disposition. |
| R04-O232 | Shipment invoice currency inference | Fill only complete homogeneous line currency; retain unresolved mixed/missing rows. |
| R04-O233 | Payable due-date backfill | Preserve existing dates; apply source-date/all-lines agreement rules only to nulls. |
| R04-O234 | Migration exception reconciliation | Report unresolved DueDays, PO/Shipment/BillingSheet due dates and ShipmentInvoice.CurrencyId. |
| R04-O235 | Payment workflow reassignment | Change only pending PaymentApproval assignees; preserve signed stages and Payment state. |
| R04-O236 | Legacy item charge paid flag | Do not treat ItemBillingSheetCharge.Paid as Payment or bank settlement. |

Q33 brings the catalogue to 236 proposed scenarios (R04-O01–O236). Tests and migration execution remain outstanding.


## FIN-R04-Q34 additional acceptance oracles — proposed, not executed

| ID | Scenario | Required result |
|---|---|---|
| R04-O237 | PO invoice batch line lacks exact PO item link | Require exact PO item/material/UOM linkage |
| R04-O238 | Invoiced price/UOM/currency differs from PO | Authorized tolerance/variance approval |
| R04-O239 | Payable amount assembled from charge rows | Explicit invoice line and typed charge sources, each with currency |
| R04-O240 | Missing/mixed/conflicting charge currency | Block or use approved multi-currency treatment |
| R04-O241 | Due-date basis | Use approved invoice/receipt/acceptance date, not implicit record creation date |
| R04-O242 | Ancillary charge allocation | Allocate once; preserve protected FG costing |

Q34 brings the catalogue to 242 proposed scenarios (R04-O01–O242). Tests remain unexecuted.


## FIN-R04-Q35 additional acceptance oracles — proposed, not executed

| ID | Scenario | Required result |
|---|---|---|
| R04-O243 | Multi-payee BillingSheet | Each charge appears under its actual legal payee in AP aging and supplier statements. |
| R04-O244 | Missing/ambiguous charge payee | Expose an exception; do not default to BillingSheet.SupplierId as proof of liability. |
| R04-O245 | Charge-level payment payee snapshot | Preserve the approved payee/beneficiary effective at authorization. |
| R04-O246 | Shared bank reference preservation | Keep Q22's allowed shared reference while tracing each charge/payee/currency/settlement separately. |
| R04-O247 | Statutory and ancillary payee classification | Distinguish supplier, carrier, agent and statutory authority with tax/account treatment. |
| R04-O248 | Payee versus cost allocation | Allocate costs across materials/batches without duplicating AP or changing FIN-D001 outputs. |

Q35 brings the catalogue to 248 proposed scenarios (R04-O01–O248). Tests remain unexecuted.
