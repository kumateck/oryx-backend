# FIN-R04 — Purchase-to-Pay gaps and proposed decisions

Date: 2026-12-23. Status: open research register. Items below are not approved accounting policies or implementation authorization.

## Carried decisions and protected boundaries

- FIN-D001 remains binding and unchanged.
- FIN-R03 F03-D01–D12 remain proposals pending their named gates.
- FIN-R03 X01–X06 remain open; FIN-R02 is not exhaustively closed.
- FIN-R03 E001–E017 remain the R04-owned event identities. This register does not replace or renumber them.
- Tally remains authoritative for financial books until signed FIN-R12 cutover.

## Gap register

| ID | Gap / question | Evidence currently available | Required disposition / owner |
|---|---|---|---|
| R04-G01 | Complete committed writer inventory for requisitions, awards, POs and amendments | SCM-11/14 targeted repository evidence | Engineering: all API, desktop, SQL, jobs, import and repair writers |
| R04-G02 | Exact PO revision and supplier acknowledgement effective semantics | SCM-14 selected source and Oracle/Microsoft/SAP benchmarks | Procurement + legal: binding/effective contract policy and immutable history |
| R04-G03 | Supplier invoice identity, duplicate prevention and corrected invoice lifecycle | PO invoice model and shipment invoice source | Finance + engineering: legal invoice key, aliases, constraints and concurrency |
| R04-G04 | Exact invoice-to-PO/receipt matching at line/schedule/lot slice | Selected model includes PO invoice batches/charges; matching coverage incomplete | Finance + QA + engineering: three-/four-way policy, tolerances and exception owners |
| R04-G05 | Receipt automatic approval when no workflow configured | Receiving method explicitly supports automatic path | Owner: decide whether default automatic receipt is acceptable; map tenant configuration and authority |
| R04-G06 | GRN split saves and receipt atomicity across all entry points | FIN-R02 identified split GRN saves; selected receiving method saves stock/log together | Engineering: all writers, transaction boundaries, crash/retry and reconciliation |
| R04-G07 | Supplier advances, deposits and proforma payments | Payment model and R03 E004 route | Accountant: classification, open-item model, application and refund policy |
| R04-G08 | Supplier-disbursement suitability of missing/empty Payment workflow convention | Existing approval docs and regression test explicitly define auto-approval as intentional repository-wide behavior | Finance/security: decide whether supplier disbursement needs a mandatory configured workflow or separate treasury control; do not classify as a code defect |
| R04-G09 | Complete BillingSheet charge payment idempotency and reference semantics | Dedicated route prevents a second non-rejected payment per charge; tests allow one bank reference across distinct charges | Engineering: verify PostgreSQL constraints and all alternate callers; shared reference across charges is an intentional supported case |
| R04-G10 | Payment record vs payment instruction vs bank debit vs allocation | Payment entity lacks bank statement line/account/value-date/beneficiary match fields in inspected model; AP aging sums approved rows | Treasury/engineering: identify external bank integration, if any, and prove independent settlement reconciliation |
| R04-G11 | Supplier beneficiary change verification and bank-detail change governance | SupplierBankDetail CRUD exists; update uses CanManageSupplierContracts and no explicit approval/version/LastUpdatedBy write or independent verification was demonstrated in selected method | Finance/security: independent callback/evidence, maker-checker, cooling, effective-dated beneficiary snapshot and payment-time match |
| R04-G12 | Supplier credit, refunds, debit notes and rejected goods | R03 E013–E016; exact refund writer unresolved | Finance + engineering: source linkage, reversal and cash refund distinction |
| R04-G13 | Freight, clearing, duty, tax and ancillary charge allocation | SCM-13/15 and FIN-D001 P01–P05 | Finance: payee, capitalization, recoverability, allocation, rounding and FX |
| R04-G14 | Title, risk, Incoterm and recognition date | Contract/Incoterm evidence not complete | Legal + accountant: per contract and applicable law; no generic assumption |
| R04-G15 | Foreign currency and rate governance across invoice, reporting, payment and close | ExchangeRate stores RateToBase/EffectiveDate; AP/AR/cashflow reports convert at as-of date; transaction-date FX journal use and rate provenance are not demonstrated | Accountant/treasury: functional currency, source/rate type, quote direction, effective time, precision, approvals, corrections and realized/unrealized FX |
| R04-G16 | Ghana tax and withholding treatment for supplier invoices/services/imports | GRA Act 1151 administrative guideline, GRA VAT/WHT/import pages and Companies Act s127 source pins added in FIN-R04-Q03; VAT withholding pages conflict on residual rate | Ghana tax specialist: resolve current Act 1151 implementation, supplier/buyer status, registration, exemptions, recoverability and effective dates before configuration |
| R04-G17 | Supplier statement and AP control reconciliation | No complete end-to-end statement writer/source evidence | Finance: invoice/credit/payment/advance matching and aging |
| R04-G18 | Budget commitment and PO encumbrance interaction | R03 proposal and existing approval structures | Controller: select memorandum/commitment policy and release on partial fulfillment/cancel |
| R04-G19 | Service procurement lifecycle | Goods-focused operational evidence | Department owner: milestones, deliverables, service acceptance, retention and tax |
| R04-G20 | Tally AP opening balances, advances and open receipts | FIN-R12 pending | Finance + migration owner: signed supplier-level open-item bridge and control-account reconciliation |
| R04-G21 | Role and segregation-of-duties matrix for procurement, invoice, beneficiary and payment | Operational permissions/approvals partly inspected | Security + finance: maker/checker, delegated scope, no self-approval, revocation |
| R04-G22 | Period cutoff, late invoices and closed-period receipt/credit corrections | FIN-R03 ledger controls proposed | Controller: accrual cutoff, current-period adjustment and authorized reopen policy |

## Proposed decision subjects

| ID | Proposed direction for review | Not approved |
|---|---|---|
| R04-D01 | Demand, sourcing, award, PO, receipt, invoice, AP and payment are distinct bounded states and records | State machine implementation |
| R04-D02 | Exact supplier/manufacturer/site/AVL/source/pack and award lineage is mandatory at sourcing and issue | Qualification policy details |
| R04-D03 | Immutable PO and supplier document revisions with exact acknowledgements | Legal effectiveness |
| R04-D04 | Three-way match baseline for goods, milestone acceptance for services, risk-based additional evidence | Tolerance values and legal mandate |
| R04-D05 | GRNI only from eligible receipt/title slice under approved policy | Recognition date/account mapping |
| R04-D06 | Supplier advances are independent open items and are applied by immutable allocation | Statutory classification |
| R04-D07 | Approved payment is not bank settlement; bank evidence and supplier allocation are independent | Payment execution authority/integration |
| R04-D08 | Beneficiary changes require independent verification and separate authorization | Exact cooling period and reviewer |
| R04-D09 | One source charge is allocated once across eligible cost objects; no duplicate capitalization | Costing formula and tax recovery |
| R04-D10 | Rejected goods, returns, supplier credits and cash refunds are separate linked effects | Exact liability/inventory/claim policy |
| R04-D11 | All matching and payment caps are concurrency-safe and constraint-backed | Schema or code changes |
| R04-D12 | AP close reconciles source completeness, supplier statements, open items, advances, GRNI and bank settlement | Close calendar and materiality thresholds |

## Required evidence before decision acceptance

Each decision needs: source code and caller evidence, applicable supplier/customer contract, current primary legal/accounting source where relevant, exact policy owner, synthetic expected outcome, failure/exception behavior, independent reviewer, effective date and explicit acceptance record. No silence, existing code behavior or vendor benchmark constitutes approval.


## Q02/Q03 updated dispositions
- R04-G05 (receipt auto-approval) remains an intentional existing convention when StoreReceipt workflow is absent; finance and operations must decide whether that is suitable for Entrance and ensure it cannot be confused with AP recognition.
- R04-G06 includes the separately persisted BillingSheet then approval-initialization boundary, in addition to the receipt save-path checks.
- R04-G08 is reclassified from presumed missing-control defect to finance suitability decision for an intentional generic convention.
- R04-G09 is reclassified: shared bank references across distinct BillingSheet charges are explicitly tested as valid; exact charge idempotency is the key.
- R04-G10 requires external bank evidence qualification; approved Payment is not proof of settlement.
- R04-G16 now has current Ghana source evidence, but the VAT withholding source inconsistency is an explicit blocker to rate configuration.


## Q02/Q03 additional dispositions
- Supplier bank-detail CRUD and a unique supplier/account/currency index are verified; independent beneficiary change verification, approval, change history and payment-time snapshot remain open.
- Reporting exchange rates are implemented as currency + RateToBase + EffectiveDate. The AP/AR/cashflow report uses the latest rate on or before as-of date; this does not establish transaction-date accounting FX.
- Missing FX rates are warnings, and the inspected AP aging builder sets rate to zero for the affected line. Data-quality warnings therefore require explicit review and cannot be ignored at signoff.


## FIN-R04-Q05 additional open gates
- Supplier credit/debit notes: no supplier AP credit document/allocation found in targeted source; define supplier return, price adjustment, rebate, overbilling and tax-credit processes.
- Supplier advances: no payable type or independent advance allocation found; define recognition, approvals, settlement, allocation, refund and ageing.
- Payment register classification: IsReceipt=false is all non-CustomerInvoice payables, not strictly supplier AP; decide whether future non-AP outflows need explicit categories.
- Supplier spend report completeness: missing FX rate warning is accompanied by zero base conversion in totals; define blocking/incomplete status and preserve excluded amount visibility.
- Customer credit-note separation: existing customer return note is explicitly not a customer-balance adjustment; its sales/AR financial effect is a separate customer-side scope and must not be repurposed for AP.


## FIN-R04-Q07 additional gates
- **Q07-G01 — memo purchase reconciliation:** `MarkMemoItemAsPaid` creates a stock receipt without a Payment row. Reconcile this operational source to supplier cash/expense evidence and Tally; do not treat PurchasedAt as bank settlement.
- **Q07-G02 — payment settlement:** Payment approval has no bank statement line or settlement identity. Define statement ingestion, allocation, matching, reversals, bank fees and unmatched balances.
- **Q07-G03 — supplier beneficiary controls:** supplier bank CRUD is protected by contract-management permission and duplicate key only in the inspected path. Require independent account verification, maker/checker, effective-dated history and audit before disbursement.
- **Q07-G04 — payment index and deployment:** verify the two payment-reference migrations are applied in each target DB and test concurrent BillingSheet charge payment under PostgreSQL. Rejected-reference reuse policy remains explicit.
- **Q07-G05 — PO invoice correction:** define immutable supplier-document evidence, invoice number uniqueness, approval and post-recognition correction/reversal policy.
- **Q07-G06 — complete writer inventory:** finish X01/X02 over every API, desktop/offline, background, import, raw SQL, repair and migration path. Search results alone are not closure.


## FIN-R04-Q08 high-priority historical reporting gate
- **Q08-G01 / FIN-R02 F01 — historical AP/AR cutoff:** current `asOf` is used for due-date buckets and FX, but not for source-document inclusion or approved payment sums. Later-dated/backdated payments, later approvals, later invoice voids and later credits can distort prior-period reports. Require signed temporal semantics, reconstructable event history, AP/AR/cashflow parity and PostgreSQL regression before historical close use.


## FIN-R04-Q09 additional alternate-writer gates
- **Q09-G01 — legacy PaidAt reconciliation:** compare every ShipmentInvoice.PaidAt record to approved Payment rows, supplier statements, bank evidence and Tally.
- **Q09-G02 — no blind Payment backfill:** PaidAt alone has no amount, currency, method, reference or bank proof; preserve it as legacy evidence until independently qualified.
- **Q09-G03 — bulk paid-flag atomicity:** the bulk endpoint performs two set-based updates without an explicit transaction and does not verify all IDs matched. Test all-or-nothing behavior and missing IDs.
- **Q09-G04 — BillingSheet state alignment:** distinguish BillingSheet.Status=Paid from individual BillingSheetCharge.Paid and approved charge-linked Payment rows.
- **Q09-G05 — endpoint consumer migration:** qualify desktop/API consumers and authorize a backward-compatible deprecation plan before disabling legacy PaidAt endpoints.


## FIN-R04-Q10 store-item vendor P2P gates
- **Q10-G01 — Vendor/Supplier identity:** establish legal-entity equivalence only from verified evidence; current Vendor and Supplier models are distinct.
- **Q10-G02 — store paid-flag reconciliation:** reconcile ItemShipmentInvoice.PaidAt and ItemBillingSheetCharge.Paid against vendor statements, bank/cash evidence and Tally.
- **Q10-G03 — store source overlap:** map ItemGRN, ItemShipmentInvoice, ItemBillingSheet and memo records to one economic purchase without duplicate AP/inventory.
- **Q10-G04 — enterprise AP coverage:** decide and document whether store-item vendor obligations join native AP or a controlled separate adapter; do not silently exclude them.
- **Q10-G05 — store writer inventory:** complete import, receipt, repair, desktop/offline and background writer qualification for store procurement.


## FIN-R04-Q11 memo and ItemGRN gates
- **Q11-G01 — memo payment proof:** reconcile Memo.Paid and each MemoItem.PurchasedAt to cash/bank/vendor/Tally evidence; do not create Payment from flags.
- **Q11-G02 — memo valuation/currency:** qualify vendor quotation, MarketRequisitionVendor, price/UOM and currency source before treating memo value as an AP amount.
- **Q11-G03 — ItemGRN boundary:** ItemGRN records invoice number and quantity, not invoice value, tax or payment; require matched legal invoice and ownership evidence.
- **Q11-G04 — alias deduplication:** link quotation, memo, StockEntry, StoreReceipt, ItemGRN, ItemShipmentInvoice and ItemBillingSheet to one economic purchase and receipt.
- **Q11-G05 — source audit:** qualify ItemGRN/memo update, soft-delete, import, repair, offline and authorization pathways.


## FIN-R04-Q12 service-provider P2P gates
- **Q12-G01 — paid-flag reconciliation:** reconcile ServiceMemo.Paid to provider invoices, accepted work, cash/bank evidence and Tally.
- **Q12-G02 — state policy discrepancy:** product owner must confirm Issued-only versus current Issued-or-Completed paid transition.
- **Q12-G03 — provider party identity:** verify ServiceProvider legal identity and mapping to Supplier/Vendor without inferred merges or duplicate open items.
- **Q12-G04 — service invoice and tax:** establish invoice, accepted amount, tax/withholding, retention and payment allocation evidence.
- **Q12-G05 — AP integration:** decide whether service obligations join shared AP through a controlled adapter or remain separate; no Paid-flag backfill.


## FIN-R04-Q13 service proforma and accepted-service value gates
- **Q13-G01 — proforma-to-memo value:** decide whether memo agreed service/material values must equal approved proforma values or require a controlled variance/accepted-work adjustment with reason and approval.
- **Q13-G02 — provider notification delivery:** qualify persisted request versus email delivery, retry/outbox and evidence; API success is not proof of provider receipt.
- **Q13-G03 — automatic proforma approval:** product/Finance owner must approve the no-workflow auto-approval risk treatment; it must not be represented as treasury approval.
- **Q13-G04 — accepted service liability:** define final value from execution, verified completion, requester acceptance and actual consumed-material quantities/UOM/valuation.
- **Q13-G05 — provider invoice and AP evidence:** obtain sanitized provider invoice, accepted work, tax/withholding/retention and Tally/bank match evidence.


## FIN-R04-Q14 legacy payment writer gates
- **Q14-G01:** confirm current/legacy scope of item shipment invoice and item billing charge flows.
- **Q14-G02:** match item invoice/charge, supplier invoice, GRN and Tally source evidence.
- **Q14-G03:** define Store Memo PurchasedAt and ServiceMemo Paid separately from payment instruction, approval and settlement.
- **Q14-G04:** sanitized production extracts and supplier statements quantify legacy flags and overlap; no production data accessed.
- **Q14-G05:** bank/cash evidence, reversals, partial allocations, FX and value dates.
- **Q14-G06:** exhaustive desktop/API/import/job/migration/SQL/database writer inventory.
- **Q14-G07:** resolve no-workflow Payment auto-approval under inherited maker-checker gates.
- **Q14-G08:** independent authorization and actor/audit review for all mark-paid endpoints.


## FIN-R04-Q15 ShipmentInvoice PaidAt divergence gates
- **Q15-G01:** decide authoritative status semantics for ShipmentInvoice.PaidAt versus shared Payment and BillingSheet.Status.
- **Q15-G02:** obtain sanitized single/bulk direct-paid cases and match Payment rows, bank statements and Tally.
- **Q15-G03:** define repair/migration for historical PaidAt rows without Payment reference; PaidAt alone is not settlement proof.
- **Q15-G04:** define atomic bulk behavior for duplicate/missing/already-paid IDs and per-invoice audit evidence.
- **Q15-G05:** reconcile parent BillingSheet.Status=Paid with charge-level Payment approvals and partial allocations.


## FIN-R04-Q16 paid-payable mutation gates
- **Q16-G01:** define immutability/amendment rules once a payable has pending or approved Payment.
- **Q16-G02:** decide revision/debit-credit/reversal treatment for source changes after Payment; preserve approved original amounts.
- **Q16-G03:** define deletion policy with Payment history; AP reports must not silently omit a paid/part-paid source.
- **Q16-G04:** define BillingSheet top-up semantics, allocation priority and approval after prior partial/full payments.
- **Q16-G05:** obtain sanitized mutation histories and supplier statement/Tally evidence.


## FIN-R04-Q17 supplier beneficiary controls
- **Q17-G01:** define supplier beneficiary verification, evidence standards, independent approver and activation rules.
- **Q17-G02:** define separate view/manage permissions, masking, audit retention and encryption requirements; verify deployed controls.
- **Q17-G03:** define immutable beneficiary revision and Payment snapshot/link contract, including pending payments when beneficiary changes.
- **Q17-G04:** obtain sanitized supplier bank confirmation and change-history evidence; no live bank details accessed.
- **Q17-G05:** confirm external bank portal/manual treasury control or supplier payment export and authoritative settlement proof.


## FIN-R04-Q18 supplier-return boundary gates
- **Q18-G01:** define supplier-return initiation, supplier acceptance, goods disposition, valuation and AP credit-note ownership.
- **Q18-G02:** define supplier credit-note tax evidence, VAT/WHT adjustment and effective-date rules for local/imported goods.
- **Q18-G03:** map ItemGrn, ItemShipmentInvoice, ItemBillingSheet, stock movements and Payment into one economic-purchase/receipt lineage; define safe GRN correction/deletion.
- **Q18-G04:** obtain sanitized supplier-return, credit-note, refund and Tally/bank examples; none supplied/accessed.
- **Q18-G05:** establish external/manual/offline supplier-return workflow; targeted code search is not exhaustive.


## FIN-R04-Q19 receipt-to-invoice matching gates
- **Q19-G01:** define authoritative physical receipt evidence by procurement class and whether ShipmentInvoice creation requires receipt or approved exception.
- **Q19-G02:** define expected/received quantity semantics, tolerance, partial delivery, UOM conversion, discrepancy and rejected-quantity treatment.
- **Q19-G03:** map ShipmentInvoiceItem, PO QuantityInvoiced, ShipmentDocument, ShipmentDiscrepancy, StockEntry/StoreReceipt and ItemGrn to canonical receipt/lot events.
- **Q19-G04:** confirm whether PurchaseOrderInvoice, ShipmentInvoice and BillingSheet are distinct obligations, parent/child records or legacy alternatives; define unique supplier invoice identity and no-double-count policy.
- **Q19-G05:** obtain sanitized PO, supplier invoice, delivery note, GRN, discrepancy, billing-sheet and Tally samples for complete and partial-delivery cases.


## FIN-R04-Q20 supplier statement and AP control gates
- **Q20-G01:** define supplier statement format, statement date/balance semantics, currency, opening/closing balance and evidence.
- **Q20-G02:** define historical AP cutoff across source recognition, approval date, PaymentDate, bank value date and FX rate date.
- **Q20-G03:** define invoice/credit/payment matching, tolerances, duplicate detection, disputes, unapplied cash/credits and adjustment approval.
- **Q20-G04:** obtain sanitized supplier statements matched to ORYX invoices/payments, bank statements and Tally for local and foreign suppliers.
- **Q20-G05:** reconcile AP aging source coverage and supplier spend scope, including legacy item/store/service writers and soft-delete/correction lineage.
- **Q20-G06:** independent Finance review approves reconciliation equations and historical-as-of cases before implementation or execution.


## FIN-R04-Q21 payment settlement and evidence gates
- **Q21-G01:** define approval, payment instruction, value date and settlement states and which state reduces AP.
- **Q21-G02:** define evidence requirements by BankTransfer, Cheque, Cash, CreditCard and Other.
- **Q21-G03:** define bank statement import/matching, duplicates, unmatched transactions, fees, FX, value dates and cutoff.
- **Q21-G04:** define returned/reversed payment treatment, linked reversal events, supplier notification and AP restoration.
- **Q21-G05:** obtain sanitized bank statement, transfer advice, cheque, cash voucher, card settlement and Tally examples; none accessed.
- **Q21-G06:** independent Finance/Treasury review approves settlement-state model and method-specific acceptance cases.


## FIN-R04-Q22 billing-sheet charge allocation gates
- **Q22-G01:** define whether BillingSheet Payment must be charge-specific or may be parent-level; define generic route allocation.
- **Q22-G02:** define full/partial charge payment semantics, Paid flag meaning and pending/rejected replacement behavior.
- **Q22-G03:** define shared bank reference matching for one bank transfer covering multiple charge Payment rows.
- **Q22-G04:** define multi-currency allocation, discounts, withholding, fees and unapplied amounts.
- **Q22-G05:** reconcile historical parent-level Payments lacking BillingSheetChargeId against charge balances with sanitized billing-sheet and bank/Tally evidence.
- **Q22-G06:** independent Finance review approves charge allocation equations and regression oracles before implementation.


## FIN-R04-Q23 StoreReceipt auto-approval and batch-posting gates
- **Q23-G01:** decide whether no-workflow StoreReceipt auto-approval is acceptable by store/procurement class; define mandatory workflow where needed.
- **Q23-G02:** define bulk upload atomicity or partial-success contract, per-entry status/result reporting and retry/idempotency.
- **Q23-G03:** define reconciliation queue/escalation for pending StockEntry rows blocked by ledger validation.
- **Q23-G04:** separate memo PurchasedAt, supplier payment approval, bank settlement and physical stock receipt in status and reconciliation.
- **Q23-G05:** obtain live tenant workflow configuration and sanitized successful/rejected/ledger-blocked receipt examples; none accessed.


## FIN-R04-Q24 supplier tax and withholding gates
- **Q24-G01:** confirm Entrance VAT-withholding-agent appointment/effective dates and resolve Act 1151/GRA guidance conflicts with adviser.
- **Q24-G02:** define effective-dated supplier tax identity, residency, legal form, TIN/VAT status, WHT category, thresholds, exemptions and treaty evidence.
- **Q24-G03:** define VAT/NHIL/GETFund/import VAT components, tax point, recoverability and invoice evidence.
- **Q24-G04:** define gross AP, net supplier remittance, VAT-WHT, income-tax WHT, retention and tax payable/certificate/remittance events.
- **Q24-G05:** obtain sanitized supplier invoices, VAT/E-VAT evidence, WHT certificates, tax receipts, Tally postings and bank evidence.
- **Q24-G06:** independent Ghana tax adviser/accountant approves rates, thresholds, exemptions, certificates, statutory calendars and regression cases.


## FIN-R04-Q25 Payment auto-approval and maker-checker gates
- **Q25-G01:** decide whether outgoing supplier payments require an independent approval stage in every tenant; determine whether no-workflow auto-approval may reduce AP.
- **Q25-G02:** define fail-safe behavior for missing/zero-stage Approval configuration and configuration-drift monitoring.
- **Q25-G03:** decide whether incoming CustomerInvoice receipts may share the same automatic approval default as outgoing supplier disbursements.
- **Q25-G04:** verify role assignments, separation of duties, delegation, self-review and privileged override for CanRecordPayment/CanApprovePayment.
- **Q25-G05:** obtain sanitized tenant workflow configuration and Payment approval/action-log samples, including system-auto-approved outgoing payments.
- **Q25-G06:** approve method-specific controls for bank transfer, cheque, cash, card and other; keep approval distinct from settlement.


## FIN-R04-Q26 partially linked PO lifecycle gates
- **Q26-G01:** define whether partially linked POs may be edited, revised, cancelled or deleted and permitted residual quantity rules.
- **Q26-G02:** define immutable PO line revisions and amendment treatment after invoiced, shipped, received, accepted or paid quantity.
- **Q26-G03:** require cross-document checks for ShipmentInvoice, ShipmentDocument, discrepancy, StockEntry/GRN, PurchaseOrderInvoice, BillingSheet and Payment before cancellation/deletion.
- **Q26-G04:** define cancelled/revised/deleted PO discoverability in procurement pipeline, AP, audit and historical reporting.
- **Q26-G05:** obtain sanitized full/partial fulfilment, cancellation, supplier change, invoice correction and Tally/AP examples; none accessed.
- **Q26-G06:** independent Procurement and Finance review approves transition matrix and regression oracles before implementation.


## FIN-R04-Q27 payment rejection, retry, reversal and payable-integrity gates

- **Q27-G01 — rejected-payment retry identity:** the non-BillingSheet duplicate query and filtered unique index include rejected/pending rows; define safe retry/reference reuse without deleting history.
- **Q27-G02 — bank-return and failed-instruction lifecycle:** define evidence, returned/failed/recall/chargeback states and AP restoration point; Q21's approval-versus-settlement distinction remains controlling.
- **Q27-G03 — immutable reversal:** define linked reversal/adjustment event and original-payment retention; no destructive edit/delete of approved payment evidence.
- **Q27-G04 — polymorphic payable integrity:** define canonical source identity, orphan detection, soft-delete/amendment handling and anti-join reconciliation for PayableType/PayableId.
- **Q27-G05 — status consistency:** define invariant between PaymentStatus, Approved, approval stages and balance/report inclusion; detect inconsistent rows.
- **Q27-G06 — independent acceptance evidence:** obtain sanitized bank, supplier and Tally examples and independent Finance/QA approval; none accessed in Q27.


## FIN-R04-Q28 FX valuation and completeness gates
- **Q28-G01:** approve functional currency, quote convention, rate types and distinct transaction/payment/closing/average-rate purposes.
- **Q28-G02:** define authoritative rate sources, evidence retention, timing, precision, rounding, stale-rate limits and correction/supersession.
- **Q28-G03:** define missing-rate report behavior; preserve original amounts and mark base totals incomplete or blocked from signoff.
- **Q28-G04:** reconcile AP/AR/cashflow as-of valuation and supplier spend payment-date valuation; define realized/unrealized FX separately.
- **Q28-G05:** define effective-dated base-currency change control and historical report reproducibility.
- **Q28-G06:** define separate rate/base-currency permissions, maker-checker and role grants; obtain sanitized Tally/bank/rate-source samples.


## FIN-R04-Q29 supplier invoice identity and duplicate payable gates

- **Q29-G01 — document meaning:** Procurement/Finance classify each PO invoice, ShipmentInvoice and BillingSheet as internal document, supplier legal invoice, shipment evidence, charge statement or separate payable.
- **Q29-G02 — code uniqueness scope:** define global/type/supplier/fiscal-year uniqueness, normalization, update-time collision behavior and historical duplicates.
- **Q29-G03 — BillingSheet cardinality:** confirm one BillingSheet per ShipmentInvoice and enforce it safely under concurrency; reconcile existing duplicates if any.
- **Q29-G04 — canonical legal invoice identity:** resolve Q19-G04 and cross-document parent/child lineage; prevent duplicate AP when one supplier invoice appears in multiple payable types.
- **Q29-G05 — identity immutability:** define code changes and soft-delete/reuse after Payment, receipt, stock, tax or statement evidence; Q16 remains controlling.
- **Q29-G06 — external acceptance evidence:** obtain sanitized supplier invoices, PO invoices, shipment invoices, billing sheets and Tally AP vouchers; independent Procurement/Finance review required.


## FIN-R04-Q30 payment allocation/concurrency gates

- **Q30-G01:** Define whether pending payments reserve payable balance immediately or only on approval; use one consistent model across record, approval, reports and settlement.
- **Q30-G02:** Validate Serializable behavior on the supported PostgreSQL version with concurrent recording and approval integration tests.
- **Q30-G03:** Define overpayment, unapplied cash, supplier credit balance, refund and offset handling; retain original Payment amounts.
- **Q30-G04:** Classify persistence exceptions by provider/constraint; distinguish duplicate from other persistence failures and define retryable errors.
- **Q30-G05:** Define multi-currency payable allocation, precision and rounding for split-currency source documents.
- **Q30-G06:** Obtain independent Finance/QA approval and sanitized bank/AP evidence; not accessed in Q30.


## FIN-R04-Q31 supplier credit, advance, return and refund gates

- **Q31-G01:** Classify supplier returns, rejected receipts, claims, credit/debit notes, rebates and refunds as distinct financial events.
- **Q31-G02:** Define supplier advance asset recognition, authorization, bank settlement, invoice allocation, refund and unused balance.
- **Q31-G03:** Define supplier credit note tax/VAT/withholding treatment, currency, original invoice linkage and allocation across open items.
- **Q31-G04:** Define inbound refund evidence, bank reconciliation, supplier statement matching and balance recognition point.
- **Q31-G05:** Obtain sanitized supplier return, credit/debit note, advance, refund bank advice and Tally vouchers; none accessed in Q31.
- **Q31-G06:** Independent Finance/QA acceptance; Q05/Q18 research is supplemented, not policy-approved.

## FIN-REVIEW-01 corrections
Corrections C01–C07, missing topics T01–T06 and owner decisions D01–D05 are tracked in [FIN-REVIEW-01](FIN-REVIEW-01-corrections.md). In particular, RV01-D01/D02 require owner disposition; Q25 maker-checker gates remain open.



## FIN-R04-Q32 GRN atomicity and receipt-recognition gates

- **Q32-G01:** Make GRN header, batch assignment, checklist status and audit events one atomic transaction.
- **Q32-G02:** Define idempotency/replay and reject already-linked batches except through governed correction.
- **Q32-G03:** Validate missing/duplicate/ineligible batch IDs before persistence.
- **Q32-G04:** Define eligible receipt/title/QC/ownership slice for GRNI/AP; GRN alone is not supplier invoice or settlement.
- **Q32-G05:** Keep supplier GRN, internal production GRN, StoreReceipt and ItemGRN source classifications separate.
- **Q32-G06:** Execute PostgreSQL failure-injection/concurrency tests and obtain sanitized GRN, PO, supplier invoice and Tally evidence; none accessed in Q32.


## FIN-R04-Q32 correction RV01-C01 — receipt lineage and quantity gates

- **Q32-G07:** Define ordinary raw/packaging physical count versus distributed/invoice quantity, partial receipt, overage/shortage, tolerance, rejected quantity and make-up delivery behavior.
- **Q32-G08:** Make DistributedRequisitionMaterial.ShipmentInvoiceId authoritative for Checklist; reject or derive conflicting caller-supplied Checklist.ShipmentInvoiceId.
- **Q32-G09:** Define exact per-invoice-line allocation of accepted physical batch quantities for distributions spanning multiple ShipmentInvoiceItems; reconcile ReceivedQuantity as derived evidence, not proof of receipt.


## FIN-R04-Q33 cashflow migration and approval routing gates

- **Q33-G01:** Finance maps all legacy TermsOfPayment labels to DueDays; unknown labels remain unresolved.
- **Q33-G02:** Only complete homogeneous ShipmentInvoice item currencies may backfill invoice currency; reconcile unresolved rows.
- **Q33-G03:** Finance approves PO invoice, ShipmentInvoice and BillingSheet due-date source-date rules and historical aging effects.
- **Q33-G04:** Extend read-only migration validation to all backfilled payable due dates and ShipmentInvoice.CurrencyId; reconcile with Tally.
- **Q33-G05:** Verify workflow reassignment preserves signed PaymentApproval stages and does not alter Payment.Status/Approved.
- **Q33-G06:** Reconcile legacy ItemBillingSheetCharge.Paid flags with payment/bank evidence; Q14 gate remains open.


## FIN-R04-Q34 PO invoice valuation and matching gates

- **Q34-G01:** Define PO item → supplier invoice line → shipment/receipt batch → GRN crosswalk, including partial deliveries and multiple invoices.
- **Q34-G02:** Approve quantity, UOM, price-UOM, currency, price variance tolerances and exception authorization.
- **Q34-G03:** Define whether PurchaseOrderCharge contains full legal invoice value or ancillary charges only; classify tax, freight, insurance, duty and non-capitalizable amounts.
- **Q34-G04:** Approve invoice date, receipt/acceptance date and contractual due-date basis for live creation and historical migration; reconcile Q33's differing backfill.
- **Q34-G05:** Define deterministic charge allocation and prevent duplicate capitalization; preserve FIN-D001 protected FG costing.
- **Q34-G06:** Obtain sanitized supplier invoice, approved PO, distribution/GRN and Tally examples; independently approve expected quantity/value/currency outcomes.


## FIN-R04-Q35 BillingSheet charge payee/AP integrity gates

- **Q35-G01:** Classify which BillingSheet charge types may be owed to a party other than the shipment supplier; require authoritative payee evidence.
- **Q35-G02:** Define charge-level legal payee identity, master-data relationship and effective-dated change history; never infer payee from Charge.Name.
- **Q35-G03:** AP reporting groups charges by actual payee, currency, due date and source document; reconcile supplier and non-supplier statements.
- **Q35-G04:** Define payment-time beneficiary snapshot, maker-checker and bank matching; preserve Q22's shared-reference behavior.
- **Q35-G05:** Separate payee attribution from landed-cost allocation, tax recoverability and capitalization; preserve FIN-D001.
- **Q35-G06:** Obtain sanitized multi-payee billing sheets, carrier/clearing invoices, statutory receipts, supplier statements, bank evidence and Tally AP vouchers; independent acceptance remains open.
