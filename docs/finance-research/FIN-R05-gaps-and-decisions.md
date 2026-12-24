# FIN-R05 — Gaps and decision register

Status: proposed research gaps; none is an approved accounting policy or implementation authorization. Q01 adds the first eight gaps. Owners are role suggestions, not assignments.

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G01 | Critical, V: CommercialTransaction.GenerateInvoice stores invoice code on CommercialTransaction; selected Payment/AR paths read legacy Invoice only | Inventory all invoice writers and reports; identify legal invoice population and canonical open-item identity; prove no omission/duplication with sanitized customer/Tally records | Finance + Engineering / R05 |
| R05-G02 | Critical, V: Customer credit exposure reads approved InvoiceAmounts less approved CustomerInvoice payments | Include every eligible current and legacy open item, approved credit allocation, advances/unapplied receipts and historical cutoff; approve currency and FX policy | AR + Treasury / R05,R08 |
| R05-G03 | Critical, V: approved sales-return credit notes are documented not to change outstanding balance; selected AR query omits CreditNotes | Define legal credit-note entitlement, original invoice linkage, allocation/offset, refund, cancellation and accounting date; reconcile credit note register to AR and cash | AR + Finance / R05 |
| R05-G04 | Critical, V/S: invoice/PO approval and dispatch/delivery are separate lifecycle facts | Determine contract-specific transfer-of-control evidence and revenue/receivable recognition date; distinguish invoice issue, dispatch, POD and customer acceptance | Finance + Legal + Sales / R05 |
| R05-G05 | High, S: commercial transaction revision snapshots PFI/invoice codes and priced lines | Define supersession, cancellation, reissue, price change and partial dispatch effects on legal invoice/open-item identity; preserve original documents | Finance + Sales / R05 |
| R05-G06 | High, S: legacy Invoice carries DueDate/TermsOfPayment and multi-currency InvoiceAmount; commercial transaction inspected fields do not carry equivalent due-date/amount rows | Qualify customer terms, due-date calculation, discounts, tax, currency, FX and aging for both populations | AR + Tax / R05,R09 |
| R05-G07 | High, V: credit-note lines store original invoice number/date and price but no inspected direct invoice/transaction/payment/refund key | Prove source batch lineage and map exact credit value to original open item without relying on document number alone | AR + FG + Engineering / R05 |
| R05-G08 | High, S: selected AR/credit paths and synthetic tests do not prove production-wide coverage | Inventory all callers, alternate writers, database constraints, desktop workflows, migrations, historical reports and production/Tally reconciliation | Engineering + Finance / R05,R12 |

## Decisions requiring Finance/legal evidence

- D05-01: Which source document is the legal customer invoice for each workflow and what is its unique legal identity?
- D05-02: Which contract/customer terms establish receivable recognition, due date and revenue transfer-of-control date?
- D05-03: How are approved credit notes applied: original open item, customer account credit, future invoice offset, cash refund, or permitted combination?
- D05-04: How are deposits/advances, unapplied receipts, short/overpayments, deductions, chargebacks and write-offs represented?
- D05-05: What are functional currency, customer statement currency, rate source/date, rounding and realized/unrealized FX rules?
- D05-06: Which tax rules, exemption evidence, invoice numbering and credit-note requirements apply to each customer/product/delivery?
- D05-07: Which signed customer/Tally/dispatch evidence proves completeness and historical cutover opening AR?

## Inherited gates — explicitly retained

FIN-R05 does not close or waive:
- FIN-R02 X01–X06 discovery/source/acceptance gates and its unresolved gap/decision register.
- FIN-R03 architecture, event-routing, posting-oracle and independent acceptance/release gates.
- FIN-R04 Q01–Q35 bounded P2P findings, external evidence gaps and 248 unexecuted proposed oracles.
- FIN-D001 preservation and regression equivalence.
- FIN-R09 Ghana tax/statutory, FIN-R08 treasury/FX and FIN-R12 Tally migration/cutover dependencies.

Tally remains the financial system of record. No implementation, journal posting, policy adoption, deployment or authority switch is approved by this register.


## Q02 additions — dispatch, POD and report lineage

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G09 | Critical, V: CustomerInvoices report merges CommercialTransaction and legacy Invoice populations, but selected AR aging and customer-credit queries use legacy Invoice only | Reconcile invoice-register totals to AR open items by legal invoice identity, currency, customer, period and payment/credit state; no assumption that invoice report equals receivables | AR + Engineering / R05 |
| R05-G10 | Critical, V: current ShipmentWaybill links to LoadingRecord/CommercialTransaction; older ProductionOrderWaybill links to legacy Invoice | Map both shipment lineages to invoice, packing list, batch, customer and legal document; establish one canonical shipment/delivery slice without shadow invoices | FG + Finance + Engineering / R05 |
| R05-G11 | High, V: non-InTransit POD sets waybill coarse Status=Delivered; packing-list DeliveredAt means all waybills have POD, including partial/exception outcomes | Preserve granular ShipmentStatus and delivered quantities in financial source contract; never infer full customer acceptance from coarse DeliveredAt/Status | FG + AR / R05 |
| R05-G12 | Critical, V/S: dispatch and POD record separate batch quantities, but no accounting recognition policy is evidenced | Finance/legal approve contract-specific control-transfer event, acceptance/shortage/damage treatment, effective date and partial-delivery allocation | Finance + Legal / R05 |
| R05-G13 | High, V: credit-note sold-batch lookup uses waybill/POD or dispatched packing-list quantity and resolves commercial/legacy invoice price | Reconcile sales-return quantities and value to original invoice/open item, including partial delivery, multiple loading records and multiple waybills | AR + FG / R05 |
| R05-G14 | High, S: old and current dispatch workflows coexist with different invoice links and void/dispatch controls | Inventory active tenants, callers, migration history and deployed usage; obtain matched invoice, packing list, loading, waybill, POD, credit note and Tally examples | Engineering + Finance / R05 |


## Q03 additions — customer receipt identity and settlement

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G15 | Critical, V: PaymentBalanceQuery treats Approved Payment as paid without bank settlement/statement evidence in the inspected model | Define customer receipt recognition, settlement, value date and reconciliation evidence; separate approval from cash settlement | Treasury + AR / R05,R08 |
| R05-G16 | Critical, V: one Payment row has one PayableType/PayableId; no receipt parent or allocation table is present in inspected model | Define one external receipt identity with one-or-many open-item allocations, deterministic partial amounts and unapplied remainder | Treasury + AR / R05,R08 |
| R05-G17 | High, V: reference uniqueness is scoped to payable type/id/reference, not a unique external bank receipt | Prevent one bank statement line from being recorded more than once across invoices; preserve split allocations without duplicating cash | Treasury + Engineering / R05,R08 |
| R05-G18 | High, V: Payment records method and free-text reference but no bank account, statement line, external transaction ID or settlement date | Inventory integrations and define bank/cash/cheque evidence and matched-state contract | Treasury + Engineering / R08 |
| R05-G19 | High, V/S: PaymentBalanceQuery clamps outstanding to zero; no customer advance/unapplied receipt identity is present in inspected model | Define overpayment, deposit, customer advance, unapplied credit, refund and allocation treatment without losing credit balances | AR + Treasury / R05 |
| R05-G20 | High, S: tests cover generic payable balances and basic legacy invoice credit but not customer bank receipt allocation/reconciliation | Add customer-specific fixtures for split receipts, statement match, unapplied advance, cheque/cash, refunds, chargebacks and both invoice populations | QA + AR / R05 |

## Additional decisions requiring Finance/Treasury evidence

- D05-08: Which timestamp establishes receipt recognition: entered date, customer remittance date, bank value date, bank settlement date, approval date or allocation date?
- D05-09: Can one external receipt settle multiple invoices, and can one invoice be settled by multiple external receipts? Define allocation order and stable identity.
- D05-10: How are customer deposits/advances, unapplied balances, overpayments, refunds and chargebacks represented and reconciled?
- D05-11: Which evidence is required for bank transfer, cheque, cash and card, including bank account, statement line, value date and cleared/returned status?


## Q04 additions — credit-note lifecycle and financial application

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G21 | Critical, V: CreditNote is operational and explicitly does not change customer outstanding balance; selected AR/credit queries omit it | Define legal credit entitlement and post-approval allocation to original open item/customer credit/refund, including tax and effective date | Finance + AR + Tax / R05,R09 |
| R05-G22 | High, V: CreditNoteLine stores invoice number/date and original price snapshots but no inspected InvoiceId, CommercialTransactionId or open-item identity | Link each credit line to stable invoice/open-item source identity plus packing list and batch/quantity; retain text snapshots for print/history | AR + Engineering / R05 |
| R05-G23 | High, V: sold-batch query uses loaded packs before POD and DeliveredPacks when coarse waybill status is Delivered | Preserve granular POD state and exact accepted/returned quantity; do not infer delivered/sold quantity from coarse status alone | FG + AR / R05 |
| R05-G24 | High, V: pending/approved SalesReturn notes reserve quantity; rejected/cancelled notes release it; approved cancellation retains the number | Distinguish operational quantity release from financial reversal of an already-approved credit; retain immutable correction chain | Finance + FG / R05 |
| R05-G25 | High, S: focused credit-note and AR source paths do not demonstrate a statement/tax/refund integration | Trace rendered credit note, customer statement, Ghana tax reporting, cash refund and Tally voucher for matched examples | Finance + Tax + Treasury / R05,R09,R12 |

## Additional decisions requiring Finance/legal/tax evidence

- D05-12: Does approval of a SalesReturn credit note create a legal customer credit and at what date, or is a further customer/finance authorization required?
- D05-13: How must an approved credit note be allocated across original invoice balances, customer account credit, future invoices and refunds?
- D05-14: What tax adjustment and supporting evidence are required for sales return, re-work, damaged/short goods and post-approval cancellation?
- D05-15: When an approved note is cancelled, what linked AR/tax reversal or replacement document is required while preserving its original serial/number?



## Q05 additions — customer terms, due dates and credit enforcement

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G26 | Critical, V: current CommercialTransaction invoice generation stores invoice code/time but no TermsOfPaymentId or DueDate; Customer master has default terms | Define and snapshot terms/due-date basis for every legal customer invoice/open item while preserving commercial documents | AR + Sales + Engineering / R05 |
| R05-G27 | High, V: legacy invoice due date uses explicit request terms or customer default and nullable DueDays; focused invoice tests do not cover terms/date behavior | Qualify override authority, due-date base date, inclusive boundaries, unknown terms and frozen snapshot with customer contract examples | AR + Finance / R05 |
| R05-G28 | Critical, V/S: IsWithinCreditLimit has no production caller in focused source search; original roadmap says not to wire it into order flow automatically | Management must decide whether and where credit limits block quotations, customer PO approval, loading or dispatch, with override governance | Management + Finance / R05 |
| R05-G29 | High, V: GetAvailableCredit converts using rates effective at DateTime.UtcNow and has no as-of argument | Approve FX date/source for live credit checks and separate historical credit reconstruction from current exposure | Finance + Treasury / R05,R08 |
| R05-G30 | High, V: migration leaves ambiguous DueDays and invoice DueDate null; AR aging reports DueDateUnknown | Remediate terms from signed contracts or retain explicit unknown; do not infer zero-day terms | AR + Finance / R05,R12 |
| R05-G31 | Critical, V: credit exposure uses legacy approved InvoiceAmounts and payments only; Q01 identified omitted CommercialTransaction invoices and CreditNotes | Reconcile unified exposure before enabling credit-limit enforcement; include credits, advances and other eligible open-item states | AR + Finance / R05 |

## Additional decisions requiring Management/Finance evidence

- D05-16: Which document/status is the credit-control gate: quotation acceptance, commercial invoice approval, customer PO reconciliation, loading, dispatch or another point?
- D05-17: Can invoice-level payment terms override customer defaults; who may approve the override and what evidence is retained?
- D05-18: Is DueDate calculated from invoice generation, issue, delivery, customer receipt or another contractual date?
- D05-19: Which FX rate date/source converts open invoices into the customer's credit-limit currency?
- D05-20: How are disputed invoices, deposits, unapplied receipts, credit notes, overdue balances and approved exceptions included in credit exposure?



## Q06 additions — invoice supersession, cancellation and void

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G32 | Critical, V: current CommercialTransaction cancellation retains invoice code/history but uses transaction Status=Cancelled rather than legacy Invoice.Voided | Define legal cancellation/void evidence and customer invoice register representation for current commercial documents | Finance + Legal / R05 |
| R05-G33 | High, V: current Recost snapshots superseded PFI/invoice/line values in CommercialTransactionRevision, then clears active invoice fields | Link each superseded commercial invoice to any legal/open-item/credit adjustment identity; prove no lost or duplicate receivable | AR + Engineering / R05 |
| R05-G34 | Critical, V: legacy invoice void is blocked after dispatch or non-rejected payment and requires financial credit/reversal | Trace the required credit-note, AR allocation, tax correction, refund and bank/Tally chain after dispatch/payment | Finance + AR + Tax / R05,R09 |
| R05-G35 | High, V: customer invoice report includes only Approved current CommercialTransaction invoice, not each superseded revision; legacy report excludes Voided invoices | Define invoice register history and current-vs-superseded visibility; reconcile original, replacement and credit documents | AR + Audit / R05,R11 |
| R05-G36 | High, S: inspected tests cover operational recost/void but not end-to-end AR/tax/Tally reconciliation | Add paired fixtures across invoice, revision, dispatch, payment, credit note, refund and customer statement | QA + Finance / R05,R12 |

## Additional decisions requiring Finance/legal/tax evidence

- D05-21: What legal document and evidence cancels a commercial invoice before customer PO reconciliation?
- D05-22: When a current invoice is superseded by recost, must it be formally voided, credited or marked superseded for tax/customer register purposes?
- D05-23: What exact credit/reversal and tax correction is required after an older invoice has dispatched or received payment?
- D05-24: How are prior-period, closed-period and already-reported invoices corrected without rewriting original evidence?


## Q07 additions — customer account statement and AR completeness

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G37 | Critical, V: customer invoice register includes CommercialTransaction and legacy Invoice populations, while selected AR/credit calculations include legacy Invoice only | Establish one complete legal open-item population and prove no omission or double count across invoice lineages/revisions | AR + Sales / R05 |
| R05-G38 | Critical, V: no dedicated customer statement endpoint/DTO identified in bounded API/report search; existing invoice, payment and aging reports are separate event/balance views | Define customer account statement scope, opening/closing balance, event detail, permissions and currency/entity grouping | AR + Finance / R05 |
| R05-G39 | High, V: AR aging displays ProformaInvoice.Code rather than Invoice.Code; payment register returns PayableId but no linked invoice identity | Reconcile by immutable invoice/payment/allocation IDs and show legal invoice number separately from proforma reference | AR + Engineering / R05 |
| R05-G40 | Critical, V: AR aging source invoices and approved payments are not cutoff-filtered by the supplied asOf date; inherited FIN-R02 F01 remains open | Resolve historical event-time semantics and test invoices/payments/voids/credits before and after cutoff | Finance + Engineering / R05,R11 |
| R05-G41 | High, V: AR and customer-credit calculations clamp overpayment to zero outstanding and do not expose unapplied customer credit in these queries | Preserve customer advances/overpayments as explicit unapplied credit, allocation or refund balances | AR + Treasury / R05,R08 |
| R05-G42 | High, S: focused tests do not reconcile all invoice/receipt/credit/statement/AR/Tally sources for one customer and currency | Build independent customer-level reconciliation oracles using sanitized source and Tally evidence | QA + Finance / R05,R12 |

## Additional decisions requiring Finance evidence

- D05-25: Is the customer statement based on accounting-effective event date, recorded-state date or a separately presented pair of views?
- D05-26: What is the canonical customer open-item key across CommercialTransaction revisions, legacy Invoice/ProformaInvoice and partial invoices?
- D05-27: How are opening balances, advances, overpayments, credit notes, refunds, disputes and write-offs shown and allocated?
- D05-28: Which report is authoritative for customer-facing balance, internal credit control, AR subledger and Tally reconciliation, and what tolerances/approval govern differences?
- D05-29: What invoice number/reference must appear on customer statements and aging when legacy Invoice.Code and ProformaInvoice.Code differ?


## Q08 additions — CRM quotation, department CPO and commercial price lineage

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G43 | Critical, V: CRM and earlier CustomerController quotation APIs remain exposed and write the same CustomerQuotation entity with different pricing, approval, conversion and amendment semantics | Declare one canonical Entrance route; explicitly deprecate/restrict or isolate the other and prevent cross-route mutation/duplicate orders | CRM + Sales + Engineering / R05 |
| R05-G44 | High, V: current CRM Submit creates an Approved ProductionOrder and CPOs without customer PO attachment or separate customer acceptance check | Define what Submit authorizes, who may authorize pre-PO production exposure and what external acceptance evidence is required before loading/dispatch | Management + Sales / R05 |
| R05-G45 | Critical, V: current CRM quotation DTO/Fill does not snapshot UnitPrice, DiscountPercent or PriceListRevisionId; CurrencyId is set to base currency | Confirm whether CRM quote is quantity-only or must carry binding customer price; if priced, snapshot price/currency/source/validity and approval | Sales + Finance / R05 |
| R05-G46 | High, V: current CRM Update changes a submitted quotation/order in place without creating a revision record, reason or separate approval; older amendment route has those controls | Approve edit/revision/customer re-acceptance policy and preserve immutable before/after quotation and CPO lineage | Sales + Finance + Audit / R05 |
| R05-G47 | High, V: CommercialTransaction pricing resolves customer agreement/Price List Master at consolidation date rather than reading a CRM quotation price snapshot | Approve price-lock date/source and prove PFI/invoice price agrees with customer contract, including price-list/agreement changes between quote and packing | Finance + Sales / R05 |
| R05-G48 | High, V/S: one CPO per department is enforced, but no end-to-end oracle reconciles quote → customer order → CPO demand → packing list → commercial PFI | Reconcile department demand, actual packed quantities, customer PO and final priced document without omission or duplicate fulfilment | Production + FG + Finance / R05 |

## Additional decisions requiring Management/Finance evidence

- D05-30: Is the current CRM quotation a quantity/delivery request or a binding priced customer offer?
- D05-31: At what event does the selling price become binding, and which customer agreement/list revision/date controls later packing-list consolidation?
- D05-32: Which quotation API is canonical for Entrance, and what disposition applies to the earlier priced CustomerController route?
- D05-33: Does CRM Submit authorize production before customer PO receipt, and who approves that exposure?
- D05-34: Which submitted-order edits require immutable revision, reason, approval and renewed customer acceptance?
- D05-35: Is a matched customer PO the definitive customer acceptance control before loading, or is another signed acceptance required?


## Q09 additions — customer pricing agreement and master price governance

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G49 | Critical, V: customer agreements are created/updated/deleted under ManageCosting with no approval stage or immutable revision; the Price List Master has a separate human approval workflow | Decide agreement maker/checker/approver authority and require independently approved, effective-dated changes where contractually required | Finance + Management / R05 |
| R05-G50 | Critical, V: agreement updates mutate the same row and deletes soft-delete it; resolver reads live rows and excludes deleted agreements | Preserve immutable agreement revisions and historical lookup so past quotes/transactions can be reconstructed after amendment/retirement | Finance + Audit / R05,R11 |
| R05-G51 | High, V: overlap check is application-level; DB index is non-unique and no exclusion constraint is present in inspected schema | Enforce non-overlap under concurrent create/update at database or serializable transaction boundary; retain explicit ambiguity rejection | Engineering + Finance / R05 |
| R05-G52 | Medium, V: agreement validation checks product and packing style existence independently but not that the style belongs to the selected product | Validate composite product/packing ownership and cleanse existing invalid agreements | Costing + Engineering / R05 |
| R05-G53 | High, V: commercial transaction lines retain agreement ID and price source, while earlier quote/order models do not retain agreement revision identity | Preserve source agreement revision and price snapshot across quotation, production order, PFI and invoice lineage | Finance + Sales / R05 |
| R05-G54 | High, V: customer agreement overrides the consolidated master, but approval, expiry/fallback and exception authority are not fully governed by one signed contract | Approve precedence, expiry, missing/ambiguous price and exception policy for customer agreement versus Price List Master | Finance + Sales / R05 |

## Additional decisions requiring Finance/Management evidence

- D05-36: Which customer pricing agreements require independent approval, and who may prepare, check, approve, amend and retire them?
- D05-37: Must an agreement update create a new immutable revision with predecessor, reason and effective date rather than mutate the current row?
- D05-38: Does an active customer agreement always override the consolidated Price List Master, and what happens at expiry or when an agreement is ambiguous?
- D05-39: What is the required database/concurrency guarantee for non-overlapping agreement effective periods?
- D05-40: Which agreement/list revision and pricing date must be retained on quotation, order, commercial transaction, PFI and invoice?
- D05-41: How are invalid product/packing pairs and historic agreements with incomplete currency/effective-date evidence remediated?


## Q10 additions — manual price overrides, discounts and order-edit integrity

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G55 | High, V: earlier quotation accepts manual UnitPrice and DiscountPercent but does not retain a manual source/reason or agreement identity on the line | Define manual override authority, reason, customer evidence, approval and immutable source classification | Sales + Finance / R05 |
| R05-G56 | Critical, V: generic ProductionOrder PUT replaces order lines under CanEditOrder without checking quotation linkage or using controlled amendment workflow | Route quotation-linked order edits through approved amendment service; protect CPO/packing/fulfilment links | CRM + Production + Engineering / R05 |
| R05-G57 | Critical, V: generic update DTO omits UnitPrice, DiscountPercent and fulfilled quantities; repository re-resolves prices and replaces lines | Preserve negotiated price/discount and fulfilment history; refuse unsafe updates rather than silently resetting commercial terms | Engineering + Finance / R05 |
| R05-G58 | Critical, V: legacy PFI snapshot uses saved ProductionOrder UnitPrice/discount, while CommercialTransaction resolves current agreement/master price and then applies order discount | Select one approved price-lock/source contract and make both billing paths produce the same authorized net price | Finance + Costing / R05 |
| R05-G59 | High, V: discount is a 0–100 percentage with no threshold/approval policy in the inspected pricing request; current CRM quote does not set it | Define discount authority, limits, dual control, reason and effective validity; prohibit unauthorized zeroing or changes | Management + Finance / R05 |
| R05-G60 | High, S: focused tests do not qualify generic PUT against quotation-linked packed orders or compare PFI/CommercialTransaction price and discount outcomes | Add end-to-end protected scenarios for order edits, CPO sync, fulfilled quantity, discount and invoice parity | QA + Finance / R05,R12 |

## Additional decisions requiring Management/Finance evidence

- D05-42: Who may enter a manual unit-price override, what reason/customer evidence is mandatory, and who approves it?
- D05-43: What discount limits and approval thresholds apply by customer/product/department, and can any role approve its own override?
- D05-44: Which price source/date binds the customer: quotation, agreement revision, PFI approval, packing-list consolidation or invoice?
- D05-45: May generic ProductionOrder PUT edit a quotation-linked order, or must all such changes use the quotation amendment route?
- D05-46: How must existing negotiated discounts and fulfilled quantities be preserved through any authorized order correction?
- D05-47: Which one net-price and rounding contract must be shared by legacy PFI and CommercialTransaction billing?


## Q11 additions — customer advances, unapplied receipts and refunds

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G61 | Critical, V/S: bounded model/API search found no customer advance, deposit or unapplied receipt entity/endpoint | Define and implement a customer-level advance/unapplied receipt ledger with liability, currency and allocation semantics | Treasury + AR / R05,R08 |
| R05-G62 | Critical, V: RecordPayment requires one existing payable; CustomerInvoice resolves only to a legacy Invoice | Support pre-invoice receipt and current commercial invoice allocation without inventing a payable or duplicate cash event | AR + Engineering / R05 |
| R05-G63 | High, V: overpayment is rejected and balance queries floor outstanding at zero; no residual customer credit is exposed | Preserve overpayment/unapplied remainder or route it to an explicit refund/advance workflow | AR + Treasury / R05 |
| R05-G64 | Critical, V/S: PaymentStatus has only Pending/Approved/Rejected and RecordPayment is positive-only; no customer refund/chargeback/reversal API was identified | Define approved refund, returned cheque and chargeback lifecycle linked to original receipt and bank evidence | Treasury + Finance / R05,R08 |
| R05-G65 | Critical, V: approved operational CreditNote has no AR open-item or refund link and docs state it does not change customer outstanding | Define credit-note allocation, customer credit and cash refund as distinct linked financial events | Finance + AR + Tax / R05,R09 |
| R05-G66 | High, S: focused tests do not cover customer advances, refunds, chargebacks or statement/Tally reconciliation | Add end-to-end customer credit and refund fixtures with bank/Tally evidence and idempotent reversal cases | QA + Finance / R05,R12 |

## Additional decisions requiring Finance/Treasury evidence

- D05-48: How is money received before an invoice classified, held, recognized and later allocated or refunded?
- D05-49: Can one customer receipt be allocated to several invoices and can unapplied balances be retained across periods?
- D05-50: What authorization, beneficiary validation, bank evidence and approval are required for a customer refund?
- D05-51: How are returned cheques, chargebacks and reversed transfers represented and reconciled to the original receipt?
- D05-52: Does an approved credit note reduce the original invoice, become future customer credit or trigger cash refund, and who authorizes that choice?
- D05-53: How are foreign-currency advances, receipts and refunds valued and how are FX differences reconciled?


## Q12 additions — Tally handoff and ledger boundary

| ID | Severity / evidence | Required disposition | Owner / destination |
|---|---|---|---|
| R05-G67 | Critical, V/S: bounded application-code search found no Tally connector, voucher export or accounting sync endpoint | Obtain actual Tally export and define a controlled, idempotent handoff/reconciliation contract; keep Tally authoritative until signed cutover | Finance + Integration / R05,R12 |
| R05-G68 | Critical, V: inspected invoice, commercial, payment and credit-note models contain no GL journal/chart/period/posting identity | Do not treat operational status as accounting posting; complete separately accepted ledger design and source adapters | Finance Architecture / R03 |
| R05-G69 | High, V: customer invoice, receipt and credit reports expose operational facts without a common accounting voucher/posting reference | Establish immutable cross-system event, voucher, open-item and correction identifiers for drill-through and reconciliation | Finance + Engineering / R05,R11 |
| R05-G70 | High, V: cashflow summary projects outstanding AR/AP from operational open lines; it is not a bank/GL cashflow statement | Label projections correctly and reconcile to posted cash/bank and GL reports once authorized | Treasury + Reporting / R08,R11 |
| R05-G71 | Critical, V/P: FIN-R02 G20 requires approved Tally chart/TB/open-item/bank/stock/WIP/assets/tax/payroll export; no export or opening-balance reconciliation was inspected | Obtain signed Tally data and reconcile every control account/open item with no balancing plug | Finance + Migration / R12 |
| R05-G72 | Critical, V: FIN-R03 architecture, ledger contract and journal oracles are proposed; X01–X06/A01–A04 remain open | Complete independent policy, architecture, writer coverage, golden oracle and cutover acceptance before implementation or Tally retirement | Finance + QA + Project / R03,R12 |

## Additional decisions requiring Finance and project-owner evidence

- D05-54: Which ORYX customer events are exported to Tally, at what lifecycle boundary, with which stable source/voucher identities and idempotency rules?
- D05-55: What exact signed conditions permit Tally to cease being the financial system of record, and what rollback authority applies?
- D05-56: Which legal entity/book, chart, account, tax and dimension mappings apply to invoice, revenue, receipt, credit, refund and reversal events?
- D05-57: What approved Tally export and opening balance/history scope is available, and how are AP/AR open items, bank, inventory/WIP, assets, tax and payroll reconciled?
- D05-58: What reconciliation cadence, tolerance, owner, independent reviewer and exception escalation are required during coexistence/shadow mode?
- D05-59: Is the future accounting authority a native ORYX ledger or another approved platform, and how will duplicate posting to Tally be prevented during transition?
