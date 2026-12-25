# FIN-R05 — Order-to-Cash research

Date: 2026-12-23. Status: **workstream opened; Q01 is a bounded source-qualification tranche, not accepted accounting policy or implementation authorization.**

## 1. Baseline and authority

Repository: `kumateck/oryx-backend`; target branch: `desmond-latest`. Q01 research branch was created from verified target commit `b0b0d2d4ea12216a0adca6190d6a60133bb8029b`. At baseline, no open repository PRs were returned. The branch is documentation-only.

Carry forward without waiver:
- FIN-D001 protected finished-goods packing-list, commercial costing, price resolution, PFI/invoice/credit outputs, stock allocation, partial receipts, batch substitutions and dispatch workflow.
- FIN-R02 discovery and all its unresolved X01–X06 closure/acceptance gates.
- FIN-R03 architecture proposals, 119-event routing, posting oracles and all acceptance/release gates.
- FIN-R04 bounded P2P research Q01–Q35 and 248 proposed, unexecuted oracles; no independent acceptance or implementation release.
- Tally remains financial system of record until FIN-R12 evidence, reconciliation and signed cutover.

## 2. Scope

Order-to-Cash covers customer commercial terms and order acceptance; PFI and invoice lifecycle; dispatch, delivery and transfer of control; revenue and receivable recognition; cash receipts and allocation; credit notes, returns, refunds and rework; customer credit limits; AR aging, statements and reconciliation; disputes, write-offs and bad debt; and customer master, terms, tax and currency dependencies.

This workstream must distinguish:
1. customer-facing commercial price and invoice output;
2. operational shipment/dispatch/delivery and batch custody;
3. accounting revenue recognition and contract asset/liability;
4. AR legal open items and due dates;
5. cash receipt, bank settlement and application;
6. return/credit entitlement and actual refund/offset.

No one status or document should silently stand in for another.

## 3. Q01 focus

Q01 qualifies the repository's customer-invoice populations and the credit-note boundary. The central question is whether the current CommercialTransaction invoice pathway and the older Invoice/ProformaInvoice pathway converge into one receivable population or remain separate. The inspection also checks whether customer credit notes reduce the current AR/credit exposure.

See [Q01 source qualification](FIN-R05-Q01-commercial-invoice-receivables.md), [gaps](FIN-R05-gaps-and-decisions.md) and [proposed oracles](FIN-R05-oracles.md).

## 4. Research method and source limits

Each tranche records the target commit, source path, blob SHA, observed behavior, source lineage, limitation and proposed acceptance cases. Reuse FIN-R02–R04 findings rather than repeating completed work. Search all source writers, report queries, entity relationships, migrations, tests and desktop/API callers relevant to the next question.

The current repository inspection is not an exhaustive audit of all invoice generation, dispatch, delivery, tax, payment, return, migration or reporting paths. No production database, tenant configuration, customer contract, bank statement, Tally export, signed accounting policy or deployed runtime was inspected in Q01. Absence from the selected methods is not proof of absence from every alternate writer.

## 5. Non-negotiable controls

- Preserve FIN-D001 outputs and all original customer-facing documents and revision history.
- Do not create a second receivable by shadow-copying a commercial invoice into the legacy Invoice table without a canonical source identity and duplicate prevention.
- Invoice issuance, legal entitlement, transfer of control, revenue recognition, due date, receipt, settlement and allocation remain distinct events.
- A credit note, sales return, rework, customer refund, replacement and stock receipt are not interchangeable.
- Keep commercial selling price separate from manufacturing cost and statutory inventory valuation.
- Proposed accounting treatments remain blocked pending Finance approval, legal/tax evidence and FIN-R03 rule/period/entity gates.
- No application/schema/migration/production data changes in research PRs.

## 6. Workstream exit requirements

FIN-R05 cannot be considered complete until:
1. every invoice and credit-note writer is mapped to a canonical economic open-item identity;
2. invoice/contract/dispatch/delivery evidence and revenue-control recognition policy are approved;
3. payment receipts, allocations, refunds, chargebacks and write-offs reconcile to bank evidence;
4. customer credit limits and AR aging include every eligible open item and credit/settlement state with historical as-of behavior;
5. currencies, due dates, tax and legal entity rules are qualified;
6. protected FG workflows and customer outputs pass regression equivalence;
7. synthetic scenarios and sanitized customer/Tally examples are independently accepted;
8. inherited R02/R03/R04 gates and external Finance/legal evidence are explicitly dispositioned.

No research completion alone authorizes implementation, changes Tally authority, or closes inherited gates.


## 4. Q02 — Dispatch, proof of delivery and invoice-report lineage

Q02 follows the commercial invoice through the current ShippingService workflow and compares it with the older invoice-linked FinishedGoodsWorkflow. It also qualifies the customer-invoice report population and the semantics of partial/exception POD.

### 4.1 Customer invoice report is not AR aging

`ReportRepository.GetCustomerInvoices` deliberately combines two populations: approved CommercialTransaction records with a generated invoice code/date, and earlier non-voided `Invoice` records. For commercial transactions it uses the transaction's invoice-generation timestamp and commercial line amounts. For the earlier route it uses the invoice's saved currency amounts; it uses proforma line detail only when the per-currency line totals agree with saved invoice amounts within the source tolerance, otherwise it falls back to the saved totals.

This report is an invoice register/report, not proof that either population is represented in PaymentRepository AR aging or customer credit exposure. Q01 remains correct about the selected AR/credit paths; Q02 narrows the scope: at least one customer-invoice report already merges both invoice populations.

### 4.2 Current CommercialTransaction shipping lineage

The current shipping model is `CommercialTransaction → LoadingRecord → LoadingRecordLine → ShipmentWaybill → ShipmentWaybillLine`. A transaction may be loaded across multiple loading records. Loading can occur before customer-order approval; waybill issue and dispatch wait until that approval. One waybill is issued per loading record from actual loaded packs; issuing it does not move stock. Dispatch issues the loaded quantity batch-by-batch once, and marks the shipment in transit.

POD records per-line delivered packs. Delivered requires all loaded packs; PartiallyDelivered requires some but not all; delivery exceptions require notes. For any non-InTransit POD status, the coarse waybill Status becomes Delivered. The packing-list DeliveredAt marker is set when all its waybills have a POD/status other than ReadyForDispatch. That marker therefore means all waybills have a POD/status submission, not that all dispatched packs were accepted. Per-line delivered quantity and granular ShipmentStatus must remain authoritative for reconciliation.

The current ShipmentWaybill links to LoadingRecord and does not have a direct InvoiceId in the inspected entity; LoadingRecord links to CommercialTransaction, which holds invoice code/generation metadata.

### 4.3 Older invoice-linked finished-goods workflow

The older FinishedGoodsWorkflow creates a ProductionOrderWaybill linked to a legacy Invoice. It requires the invoice to belong to the packing-list allocation and a verified customer PO. Commercial clearance requires an issued invoice, confirmation of payment or credit terms, reason and customer authorization reference. Dispatch also requires loading, costing confirmation, commercial clearance, the invoice-linked waybill and eligible batch stock. Delivery records receiver, POD reference, condition and accepted/damaged/short quantities summing exactly to dispatched quantity.

The older void path refuses simple invoice void after dispatch or after a non-rejected CustomerInvoice payment exists; dispatched or paid invoices require financial credit/reversal. This is a second lineage, not a synonym for current ShipmentWaybill workflow.

### 4.4 Credit-note batch lineage

The sold-batch query derives sold quantity from non-ready shipment waybills (using delivered packs when the waybill has advanced, otherwise loaded packs) or from dispatched packing lists without waybills. Pricing resolves approved CommercialTransaction invoice lines first and falls back to the latest non-voided legacy Invoice linked to the proforma. Pending-approval and approved sales-return quantities are counted against sold quantities. This preserves operational batch/price lineage but does not allocate a credit to an AR open item or record a refund/bank settlement.

### 4.5 Q02 conclusion

The invoice report combines both invoice populations, but the selected AR aging/credit paths do not. Current and older dispatch paths carry different invoice links. Dispatch and POD are distinct; a coarse DeliveredAt/Status can mean POD recorded even where some goods were short or excepted. No source inspection establishes legal transfer of control or revenue recognition policy. Q02 adds proposed scenarios R05-O17–O28; all remain unexecuted.

See [Q02 source qualification](FIN-R05-Q02-dispatch-pod-revenue-boundary.md).


## 5. Q03 — Customer receipts, payment application and bank settlement

Q03 qualifies the customer-side use of the shared Payment model. It does not repeat FIN-R04's supplier bank-settlement research or Q01's discovery that CommercialTransaction invoices are not supported by the current CustomerInvoice payable.

The inspected Payment model stores amount, currency, PaymentDate, method, free-text reference, recorder, payable type/ID and approval state. It has no bank account, bank statement line, external bank transaction, settlement date or receipt-parent/allocation identity. The balance query subtracts approved Payment rows from one payable. Thus approval is the operational event that reduces the current balance; it is not proof of bank settlement or statement reconciliation.

One Payment row applies to one payable. The unique reference index is scoped to PayableType + PayableId + Reference, not a unique external bank receipt across the customer. This permits the same reference on multiple invoice IDs but does not prove that such rows are valid portions of one bank receipt. The current payment register's receipt filter and AR/credit calculations still consume only legacy CustomerInvoice Payment rows.

Q03 identifies a customer receipt identity/allocation/settlement gap. It adds proposed scenarios R05-O29–O40; all are unexecuted. See [Q03 source qualification](FIN-R05-Q03-customer-receipt-settlement.md). FIN-R04-Q21/Q25 and R02 historical-cutoff gates remain inherited, not reopened or closed.


## 6. Q04 — Sales-return credit-note lifecycle and original-sale lineage

Q04 qualifies the operational credit-note source rather than repeating the high-level AR gap. The sold-batch query resolves both current CommercialTransaction and older ProformaInvoice/Invoice pricing, uses exact batch quantity and applies the discount on current commercial lines. SalesReturn creates a monetary note at the original selling price; Rework is zero-value.

Pending and approved SalesReturn notes reserve the credited quantity. Rejected and cancelled notes release it. Approval assigns the official annual number only at final approval; a later cancellation retains that number. The operational docs explicitly state that the credit note does not change stock or customer outstanding balance, and the selected AR/credit queries do not apply the note to an open item.

This means the operational quantity/price calculation is substantially specified, while the legal credit, AR allocation, tax adjustment, refund and cancellation reversal remain unqualified. Q04 adds R05-O41–O52; all are proposed and unexecuted. See [Q04 source qualification](FIN-R05-Q04-credit-note-lifecycle.md).


## 7. Q05 — Customer terms, invoice due dates and credit-limit enforcement

Q05 compares the legacy Invoice due-date contract with the current CommercialTransaction invoice path. Legacy CreateInvoice selects an explicit terms override or the customer's default TermsOfPayment, stores the chosen terms and freezes a nullable DueDate from DueDays. Ambiguous migrated terms remain unknown.

The current CommercialTransaction invoice method stores invoice code/time/actor but no terms or due date, even though Customer has a default TermsOfPaymentId. The customer invoice register can list that commercial invoice, but the selected AR aging path has no due-date record for it.

Q05 also confirms that GetAvailableCredit is a calculation over the legacy invoice/payment population and current FX rates. IsWithinCreditLimit is not called by the inspected order-creation paths; the original roadmap explicitly reserved automatic enforcement as a management decision. Do not add a block until exposure completeness and the precise enforcement stage are approved.

Q05 adds R05-O53–O64; all remain proposed and unexecuted. See [Q05 source qualification](FIN-R05-Q05-customer-credit-terms.md).


## 8. Q06 — Customer invoice recost, supersession, cancellation and legacy void

Q06 qualifies correction and retirement behavior across the current CommercialTransaction workflow and the older Invoice workflow. Current recost stores the previous PFI/invoice codes, timestamps, priced lines and sending/approval metadata in CommercialTransactionRevision, clears active invoice fields, and requires a new suffixed document and approval. Current cancellation is allowed only before customer PO reconciliation and after any loaded goods have been unloaded; it retains the cancelled transaction and document codes.

The legacy Invoice path allows void only while the packing list is undispatched and no non-rejected CustomerInvoice payment exists. It voids linked waybills and clears the proforma's active invoice link. After dispatch or payment it explicitly requires financial credit/reversal. Q04 shows the operational CreditNote is not itself an AR adjustment.

Q06 therefore identifies the missing end-to-end supersession/void → AR → tax → customer statement/Tally chain. It adds R05-O65–O76; all remain proposed and unexecuted. See [Q06 source qualification](FIN-R05-Q06-invoice-revision-void.md).


## 9. Q07 — Customer account statement, AR completeness and reconciliation

Q07 compares the customer invoice register, receipt register, AR aging and credit-status calculation. The invoice register includes current CommercialTransaction invoices and legacy Invoice records, but reports invoice activity only. The selected AR aging and customer credit calculations use legacy Invoice records and approved CustomerInvoice payments; they do not include current CommercialTransaction invoices or approved credit-note allocations in the inspected paths.

The payment register is a receipt/payment event list keyed by PayableId and does not show a linked legal invoice number, allocation parent, bank-cleared state or resulting open-item balance. The AR line uses ProformaInvoice.Code as its displayed document code rather than Invoice.Code. Overpayments are clamped from invoice outstanding rather than carried as an unapplied customer credit in these calculations.

The supplied AR `asOf` date affects aging buckets and FX rate resolution, but the source invoice query and approved-payment aggregation are not cutoff-filtered. This preserves FIN-R02 F01 as an open historical cutoff gate. A separate recorded-state report-history mechanism exists, but Q07 does not assume that the relevant AR/customer invoice endpoints are enrolled or that recorded-state equals accounting-effective history.

No dedicated customer statement endpoint was identified in the bounded API/report search. Q07 therefore records a source completeness and reconciliation gap, not a claim that no external/manual statement exists. It adds R05-O77–O88; all remain proposed and unexecuted. See [Q07 source qualification](FIN-R05-Q07-customer-account-reconciliation.md).


## 10. Q08 — CRM quotation submission, department orders and commercial price lineage

Q08 qualifies the current CRM path described by the Entrance finished-goods workflow. It is a quantity/delivery request: submit creates one approved customer ProductionOrder and one department CPO per represented department, with CPO demand linked to the order. The current CRM quote does not snapshot a unit price or discount. Submitted edits update the same quotation/order/CPOs until full packing, with a packed-quantity floor but no explicit new quotation revision/reason/approval record in that route. Hold/release uses required notes and a separate history list.

Commercial price is established later when Costing consolidates actual packing lists. The transaction stores the price source and pricing date, resolves the active customer agreement or effective Price List Master, applies the production-order discount, and prices actual packed quantities. The PFI/invoice then share that price snapshot; the customer PO must match the PFI exactly before the transaction becomes Approved.

The repository also retains the earlier priced CustomerController quotation route and amendment workflow on the same CustomerQuotation entity. It has different price, approval, conversion and revision semantics. The CRM migration resets pre-existing root quotations to Draft and detaches old ProductionOrder source links, but does not remove the earlier route from the inspected API. The canonical Entrance route and binding price/acceptance point remain explicit decisions.

Q08 adds R05-G43–G48 and R05-O89–O100; all scenarios are proposed and unexecuted. See [Q08 source qualification](FIN-R05-Q08-crm-quotation-order-price-lineage.md).


## 11. Q09 — Customer pricing agreements and Price List Master governance

Q09 compares the two live pricing authorities. The customer agreement for the exact customer/product/packing style wins first; otherwise the effective consolidated Price List Master applies. Agreement CRUD is available under ManageCosting and has no approval workflow. Create/update validates effective-date overlap in application code, update mutates the existing row and delete soft-deletes it. The database index is non-unique, and the resolver reads live agreements through a query filter that excludes deleted rows.

By contrast, the Price List Master is a controlled revision: draft → review → required human approval, immutable approved/rejected revisions, separate approved corrections, and activation only when both EffectiveFrom and ApprovedAt are reached. Late approval does not retroactively affect earlier pricing. The first master seeds historical Beta/Non-Beta price history and thereafter remains the single consolidated authority.

CommercialTransactionLine retains the actual price, currency, source and agreement/list revision identity. Earlier quotation/order records retain amounts and some list revision IDs but not a customer agreement revision identity. Historical agreement reconstruction is therefore weaker than the transaction's own price snapshot.

Q09 adds R05-G49–G54 and R05-O101–O112; all scenarios are proposed and unexecuted. See [Q09 source qualification](FIN-R05-Q09-pricing-agreement-governance.md).


## 12. Q10 — Manual price overrides, discounts and production-order edit integrity

Q10 qualifies the earlier priced quotation path and the generic production-order update route. The earlier quotation accepts manual UnitPrice and DiscountPercent, or resolves price from agreement/master. Conversion copies price, currency, list revision and discount into ProductionOrderProducts. Controlled amendments require reason, revision, approval and packed-quantity/stock safeguards.

However, the generic ProductionOrder PUT is separately authorized by CanEditOrder. It replaces order lines from a request DTO that has no UnitPrice, DiscountPercent or fulfilled-quantity fields, re-resolves price and does not check quotation linkage, CPO synchronization, packing/fulfilment state or a live commercial transaction. This is a separate order-mutation path outside the controlled amendment contract.

The legacy PFI snapshot uses saved ProductionOrder UnitPrice and applies its discount. The current CommercialTransaction pricing service resolves agreement/master price at consolidation date and applies the order discount; it does not read the stored UnitPrice. Q10 records the need for one authorized price-lock/source contract and consistent billing paths.

Q10 adds R05-G55–G60 and R05-O113–O124; all scenarios are proposed and unexecuted. See [Q10 source qualification](FIN-R05-Q10-discount-price-override-controls.md).


## 13. Q11 — Customer advances, unapplied receipts, refunds and chargebacks

Q11 qualifies whether the current customer receipt model can represent cash received before invoice, excess customer credit or cash returned to a customer. The Payment writer accepts only positive amounts against one existing payable; CustomerInvoice resolves only to a non-voided legacy Invoice. Amounts above current outstanding are rejected. The selected balance calculations floor outstanding at zero and do not expose an unapplied remainder.

Payment has only Pending/Approved/Rejected states and no refund, reversal, chargeback or bank-settlement identity. The inspected PaymentController has no customer advance, receipt-allocation, refund or chargeback endpoint. Approved operational credit notes also have no AR open-item/refund link; the docs explicitly state they do not change customer outstanding balance.

A bounded search found no CustomerAdvance, CustomerDeposit, CustomerRefund, UnappliedReceipt or customer Chargeback source model/API. This does not exclude manual/external bank processes. Q11 adds R05-G61–G66 and R05-O125–O136; all scenarios are proposed and unexecuted. See [Q11 source qualification](FIN-R05-Q11-customer-advances-refunds.md).


## 14. Q12 — Tally handoff, ledger boundary and customer subledger reconciliation

Q12 verifies the boundary between ORYX operational finance records and the financial system of record. The inspected invoice, commercial transaction, payment and credit-note models store operational documents and approval/pricing facts, but no general-ledger journal, chart-account, accounting-period or Tally voucher identity was found. The bounded source search found no Tally connector, voucher export or GL posting API.

The existing AR/AP aging and cashflow summary are calculated from operational invoices/charges and approved payments. Cashflow summary groups projected outstanding inflows/outflows by due-date buckets; it is not a bank ledger, posted cash ledger, trial balance or GL-based cashflow statement.

FIN-R02 F07 records no demonstrated general ledger and G20 requires signed Tally export/reconciliation. FIN-R03 proposes a native accounting architecture, but its decision and release gates remain open; its routes and journal oracles are conditional research artifacts. FIN-D001 remains binding and protects the existing finished-goods management costing and documents.

Q12 adds R05-G67–G72 and R05-O137–O148; all scenarios are proposed and unexecuted. See [Q12 source qualification](FIN-R05-Q12-tally-ledger-handoff.md). Tally remains the financial system of record until independent reconciliation and cutover are signed.


## 15. FIN-R05 bounded research exit assessment

The current Q01–Q12 source-qualified tranche sequence is documented and merged. The consolidated assessment records 72 gaps, 148 proposed/unexecuted scenarios, all twelve PRs, external evidence dependencies and inherited FIN-R02/R03/R04 gates. This is not formal workstream closure or implementation release. See [FIN-R05 bounded research exit assessment](FIN-R05-exit-assessment.md). Tally remains the financial system of record and FIN-D001 remains binding.
