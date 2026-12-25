# FIN-R01-C — Order-to-cash, receivables and pharmaceutical revenue

> Annex to [FIN-R01 benchmark](FIN-R01-benchmark.md). Read that document first; where the two differ, it takes precedence. Research only: no policy is approved and no implementation is released.

Date: 2026-12-23. Research only. No accounting policy is approved here and nothing is released for building.

**Labels.** V = vendor page or vendor support note opened. I = independent source opened (regulator, standard setter, auditor, public issue tracker or public source code). C = community, reseller or competitor page opened. U = seen in a search result only, or the page would not open.
**How pages were read.** Microsoft pages, GitHub issues, PDFs and the GRA scan were read directly. Most other pages were read as summarised text, so check exact wording before quoting.
**Status.** Every GitHub issue below was open on 2026-12-23. "Open" does not mean confirmed by the maintainers; the label is given where it matters. SAP support notes were visible only as previews: symptom and product are shown, cause and fix need a login.
**Links.** Codes such as [M1] point to the source list in section 4.

**Protected scope.** FIN-D001 keeps the packing list, customer pricing, PFI, invoice and credit-note calculations as they are. Every recommendation below adds an accounting record beside those documents. None changes a price, quantity, total, layout or approval.

## 1. Findings by topic

### 1.1 One receivable for each legal invoice

| Item | Finding |
|---|---|
| Best approach seen | **Oracle Receivables.** A report reconciles the receivables subledger to the general ledger, opens each difference and suggests a likely cause (V [O1], 26C). |
| Documented weakness or limit | Oracle: transactions whose type has "Open Receivable" set to No still post to receivables accounts but appear under "Other Accounting"; unapplied, unidentified and on-account money needs its own accounts to reconcile cleanly (V [O1]; design limit). D365: credit management covers sales orders only. Free-text, point-of-sale and call-centre orders do not use the blocking rules or hold list, and project invoices are not supported (V [M1]; documented limit). ERPNext: the "Update Outstanding for Self" setting changes whether a credit note shows as a credit or as "paid" in the ageing report (I [E1], open, "to-validate"). |
| ORYX today | FIN-REVIEW-01 RV01-C02 found the same type of gap: commercial-transaction invoices cannot take a payment, are missing from ageing and do not use credit limit. |
| What ORYX should do | Create one open item for each legal invoice, whichever screen or order type produced it. Store the legal number, source, customer, currency, terms, due date and all document aliases. Ageing, statements, credit checks, receipts and loss provisions read only open items. |
| How to prove ORYX is better | Issue one invoice from every order type. All must appear once in ageing, statement, credit exposure and the control account. Target: zero missing, zero duplicated, zero difference, with no "other" bucket. |

### 1.2 When revenue is recognised: dispatch, delivery or acceptance

| Item | Finding |
|---|---|
| Rule | IFRS 15 uses transfer of control. Indicators are right to payment, title, possession, risks and rewards, and acceptance (para 38). If the seller can show objectively that goods meet specification, acceptance is a formality; if not, control waits for acceptance (B83–B86) (I [S1]). |
| Best approach seen | **Oracle Revenue Management.** A rule can require extra events (customer acceptance, proof of delivery or payment). Revenue is held until both the main and the extra events are met, and part quantities can be imported (V [O2], 26A). |
| Documented weakness or limit | SAP: with proof of delivery as the fulfilment event, a credit note from a return lowers contract price and invoiced amount but **not recognised revenue**, because the system also waits for proof of delivery on the return (V [P1]; S/4HANA on-premise 1511–2023; fix not visible). SAP Public Cloud 2508: wrong event-based revenue values when a delivery has a **batch split**, in the advanced intercompany flow (V [P2]; fix not visible). D365: the original Revenue recognition module was deprecated in January 2024; new users are sent to subscription billing (V [M2]). Oracle's extra events have several setup and import steps; that is complexity, not a defect. |
| What ORYX should do | Keep a dated control-transfer record per dispatch line and batch, separate from the invoice. An approved policy per customer or contract picks one trigger: dispatch, signed delivery, or acceptance. Before the trigger, the invoice may exist but revenue does not; goods that have left stay in stock as "in transit to customer". Returns use their own trigger and never wait for a delivery signature. |
| How to prove ORYX is better | Run dispatch → part delivery → acceptance → return with two batches per line and a month end between each step. Revenue and cost move together, for the right quantity and month. A return reduces revenue without any extra manual event. |

### 1.3 Credit limits, holds and override approval

| Item | Finding |
|---|---|
| Best approach seen | **D365 Finance.** Rules cover overdue days, overdue amount, expired limit, account status, payment terms, order amount and share of limit used. It has checkpoints at each posting step, a hold list, reasons, a review date, a release workflow and a manual hold (V [M1], updated 2026-09-01). |
| Documented weakness or limit | **NetSuite** warns at fulfilment but does not block it (V [N1]). The setting can also be overridden by a user if the company allows it (V [N2]); a parent's limit does not cover subcustomers (V [N3]). **Odoo 19** source builds a warning message for quotations; the check inspected returns text, not a block (I [D1]), and a forum answer says enforcement needs customisation (C [D2]). **ERPNext** delivery notes linked to a sales order skip the check unless the order check was bypassed (I [E2], develop code), and an age-based overdue block is still a request (I [E3]). **TallyPrime** lets a sales order over the limit be saved after a warning (V [T1]). **Acumatica:** an open order can still ship after the customer becomes overdue (C [A1], 2026 R1, one thread). **D365:** old credit messages still appear and cannot be suppressed, and an upgrade to 10.0.35 stopped checks for sites with no blocking rules (V [M3]). **SAP:** support notes describe order, delivery and billing exposure not matching the documents (V [P3], [P4]). **Sage X3:** its customer-hold function acts only when new orders are created (V/C [X1], 2024; author's role not stated). |
| Pattern | The recurring weak point is the **warehouse door**: products check at order entry and then warn, skip or do nothing at dispatch. |
| What ORYX should do | Exposure = open invoices + delivered not invoiced + approved orders not delivered − cleared receipts. Show cheques and undated money separately. Check at order approval **and again just before dispatch**. The hold blocks finance clearance, not the packing-list calculation. ORYX already requires finance clearance before dispatch, so this adds evidence to an existing gate. An override needs a named approver other than the requester, a reason, an amount and an expiry, and applies to one order. |
| How to prove ORYX is better | Approve an order, let an old invoice go overdue, then try to dispatch: it is held. Rebuild exposure from source documents each night: difference must be zero. Two orders approved at the same moment cannot both use the last of the limit. |

### 1.4 Receipts, deposits, unapplied cash and short payments

| Item | Finding |
|---|---|
| Best approach seen | **Oracle:** unapplying a receipt reopens the invoice and posts a dated reversal; if the original period is closed it uses an open date (V [O3], 26D). **D365** treats deposits as a liability through a separate posting profile and has a list of payments not settled (V [M4]). |
| Documented weakness or limit | Oracle: a receipt cannot be unapplied while related adjustments or an active chargeback exist (V [O3]; control). ERPNext: exchange gain can be silently missed when two parts of one foreign receipt settle one invoice (I [E4], bug, High Priority); a user limited to one company can read and reconcile another's items (I [E5], security bug); there is no saved history of who matched what (I [E6], request); refunds may default to the full credit note even when only part was collected (I [E7], request); reversal entries can go missing on un-matching with the immutable ledger on (I [E8], bug). |
| Ghana point | GRA's Act 1151 guideline says an appointed agent withholds **7% of taxable value**, pays the supplier the other 8% plus levies, and issues a certificate showing the invoice serial number. The supplier gets a tax credit (I [G1], s.12.1, signed 31-12-2025). Such a customer always pays "short". This also supports RV01-C07 on the 8% residual; the adviser should confirm. |
| What ORYX should do | Keep three separate facts: money received, money cleared at the bank, money matched to invoices. One receipt can cover many invoices, a deposit and an unapplied remainder. Matching never edits the receipt or invoice; undoing it adds a dated reversal. Post withholding to its own receivable, open until the certificate arrives. Record other short payments as named claims (damage, price, rebate, missing goods), not silent write-offs. Cap refunds at cash collected and not already used. |
| How to prove ORYX is better | One foreign-currency receipt settles three invoices and leaves a balance, is matched in two steps, then undone after month end. Customer balance is exact in both currencies, the closed month is unchanged and every step names a person and time. |

### 1.5 Statements, collections and reminders

| Item | Finding |
|---|---|
| Best approach seen | **D365:** one collections page with ageing, disputes, activities, cases and actions (V [M5]). **Odoo:** simple reminder levels by days overdue, with automatic sending and a full history (I/V [D3], 19.0 docs source). |
| Documented weakness or limit | D365 list pages depend on an ageing snapshot that must be created first (V [M5]; design trade-off, so figures can be old). Odoo tells users to reconcile the bank before sending reminders, to avoid chasing customers who have paid (V [D3]; design trade-off). Tally ages an unallocated advance from its receipt date unless the user allocates it by hand (V [T1]). |
| What ORYX should do | Build statements live from open items at a chosen date, with unapplied cash and pending credits shown. Block a reminder automatically if unmatched money or an open dispute covers the invoice. Keep separate reminder paths for private distributors, public buyers and export customers. |
| How to prove ORYX is better | Post a receipt that is not yet matched and run reminders: none goes out for the covered amount. Reprint a statement for a past date after later postings: the figures are the same. |

### 1.6 Expected credit loss

| Item | Finding |
|---|---|
| Rule | **The framework decides whether this is needed.** Full IFRS 9 requires lifetime expected losses for trade receivables with no significant financing part; a provision matrix is the usual method, grouped by similar risk and adjusted for the outlook (I [S2]). The third edition of **IFRS for SMEs did not adopt this model**; it keeps the existing impairment approach and adds an analysis by due date, from 1 January 2027 (I [S3]). |
| Best approach seen | **SAP S/4HANA:** a scheduled job multiplies the open amount by a default rate from risk class and overdue age, then posts or proposes entries (V [P5]). |
| Documented weakness or limit | The SAP training page's formula uses only default probability and open amount; no outlook step is shown (V [P5]; the page may be simplified). D365, NetSuite, Odoo, Tally: no evidence found of a general trade-receivable loss matrix. This is **not** proof that they lack one. |
| What ORYX should do | Support both frameworks from the same ageing history. Calculate loss rates from ORYX's own invoice and receipt history, by customer group (public buyer, private distributor, export). An accountant enters the outlook adjustment with a reason. Post through a proposal and approval, never automatically. Review large public-sector debts individually. |
| How to prove ORYX is better | Re-run last year's provision from stored history and get the same figure. Compare last year's provision with actual loss. An auditor can trace any rate to the invoices behind it. |

### 1.7 Returns, expired goods, recalls and refund liabilities

| Item | Finding |
|---|---|
| Rule | At the sale, recognise revenue only for goods not expected back. Record a refund liability and, separately, an asset for goods to be recovered, less recovery cost and loss of value. Update both every reporting date (IFRS 15 B20–B25). A faulty product exchanged for a good one follows warranty rules (B27) (I [S1]). |
| Why pharma differs | Expired goods normally cannot be resold, so the recovery asset may be nil (inference from B25). One US generic maker accepts returns from six months before expiry to one year after, and holds a large returned-goods reserve (I [R1], FY2023). The Ghana contract terms are unknown. |
| Best approach seen | **Marg ERP** has a dedicated breakage/expiry receipt for customer returns with rate, reason, original bill and replacement option (V [G2]; no date). **NetSuite** can take the cost from the original sale if the return authorisation route is used (V [N4]). |
| Documented weakness or limit | **Odoo 20:** returning a whole line leaves the credit note with no cost entry, and one report says the posted invoice's cost is also rewritten to zero (I [D4], [D5]; a fix was open, not merged). **NetSuite:** a stand-alone credit memo restores stock but does not credit cost of sales (V [N4]; documented limit). **ERPNext:** two routes can credit the same sale twice (I [E9], bug, reproduced on 15.124.0); a stand-alone return values FIFO stock at selling price (I [E10], labelled request). Marg lets the user pick the return rate; that is flexible but allows a rate different from the original price. |
| What ORYX should do | Keep the current credit-note calculation (original invoice price and batch; rework gives zero credit). Add around it: (a) a refund estimate per product, customer group and expiry window; (b) a physical outcome for each returned batch: resell, rework, destroy; (c) original cost restored only for goods QA accepts as usable, otherwise a loss; (d) a recall record that lists each customer, invoice, batch and quantity, estimates the total credit on day one and tracks it to the last credit note. |
| How to prove ORYX is better | Return 100% of a line by two routes: exactly one credit, with cost reversed once at original batch cost. Start a mock recall of one batch sold on 30 invoices: exposure is listed in minutes and agrees with the credit notes finally issued. Compare estimated with actual returns each quarter. |

### 1.8 Invoice correction, cancellation and reissue

| Item | Finding |
|---|---|
| Best approach seen | **Business Central:** cancelling posts a linked credit memo; correcting posts the credit memo and opens a new invoice with a new number (V [M6], updated 2026-11-16). **Odoo** can chain posted entries with a hash so later edits can be detected; it is switched on per journal (V [D3]). |
| Documented weakness or limit | Business Central: once an invoice is partly or fully paid, this shortcut is not available and the user makes a credit memo by hand (V [M6]; documented limit). SAP Public Cloud has a support note about wrongly created cancellation documents that users want to cancel (V [P6]; the "cannot be cancelled" outcome is only in the title and search result). **TallyPrime:** in the standard edition an administrator can turn the edit log off, and earlier logs can be erased by a repair afterwards. The separate Edit Log edition does not allow either (V [T2]). |
| Ghana point | Taxable persons must issue tax invoices through GRA's certified system, tell GRA within 24 hours of an outage and upload offline invoices later (I [G1], s.8). The guideline's contents list has no credit-note section. A 2024 guideline under the old Act covers credit notes (U). |
| What ORYX should do | Never edit or reuse an issued number. Use one guided action: "correct this invoice" creates the credit, the replacement and the links, and moves existing receipts to the replacement by dated re-matching. It must work **after** payment. Separate three cases: wrong document, wrong price, goods returned. The replacement uses the unchanged pricing calculation. Fiscal submission status is stored apart from accounting status. |
| How to prove ORYX is better | Correct a part-paid invoice in a closed month in one guided flow. All documents remain, receipts follow the replacement, customer balance is right, the closed month is untouched and no user can remove the history. |

### 1.9 Rebates, chargebacks and tender pricing

| Item | Finding |
|---|---|
| Rule | Rebates are variable consideration: estimate them, include only what is unlikely to reverse, and update each period (paras 50–59) (I [S1]). |
| Best approach seen | **D365 Rebate management** splits provision, actual rebate and write-off of the difference; can accrue at delivery or invoice; can limit rebates to paid invoices (V [M7], [M8]). **SAP condition contracts** separate accrual from settlement, allow a contract to start in the past and settle later changes such as returns (C [P7], SAP PRESS, updated 2025). **Oracle E-Business Suite 12.2** checks distributor chargebacks for duplicates, price, end customer, tolerance and the distributor's stock (V [O4]; older product line, not Fusion). |
| Documented weakness or limit | D365: most settings of an active deal are locked and need deactivation; only one deal workflow can be active (V [M9]; control trade-off). D365 will also calculate on ordered quantity if chosen (V [M7]). Oracle EBS: a claim lower than the accrual does not release the rest automatically (V [O4]; deliberate). SAP sells a Vistex product for chargebacks separately (U; page refused). **Model N** offers rebates, chargebacks and global tender management for pharma (V [Y1]; marketing page), which shows that large companies often need a specialist tool. |
| What ORYX should do | Start with three contract types: volume rebate, tender or institutional price support, and end-customer price claim. Read prices from the existing agreement; never recalculate the invoice. Accrue when revenue is recognised, reverse with returns, settle by linked credit note or payment. Show unused accrual by age so someone must release or keep it. Leave out US Medicaid, 340B and full chargeback exchange. |
| How to prove ORYX is better | For any rebate, show contract → invoices and batches → accrual → claim → settlement → difference on one page. Return goods after a rebate was paid: the over-payment is found automatically. Accrual roll-forward (opening, added, prior-period change, paid, closing) equals the ledger. |

### 1.10 Bonus goods, free samples and consignment

| Item | Finding |
|---|---|
| Rule | An option for free or cheaper goods on a **later** order can be a material right, so part of today's price is deferred (B39–B40). Consigned stock stays the seller's; no revenue on delivery (B77–B78) (I [S1]). Bonus units delivered in the **same** sale would normally share that sale's price across all units (my reading; accountant to confirm). Samples with no sale have no revenue (my reading; no source opened). |
| Best approach seen | **SAP** customer consignment has four clear steps: fill-up, issue, return, pick-up; invoicing happens only at issue (V [P8]). **D365** can give rebates as free items (V [M7]). |
| Documented weakness or limit | **D365: a deal that pays in goods cannot be provisioned**; provision and write-off are unavailable for item output (V [M7], [M8]), so earned bonus goods have no built-in accrual there. D365's consignment page documents **inbound** (vendor-owned) consignment only (V [M10]); that outbound is "not supported" was seen only in a search summary (U). ERPNext has no clear standard workflow for stand-alone free samples, according to an open request (I [E11]). |
| What ORYX should do | Give each zero-price line a finance reason without changing the packing list: bonus in the same sale, bonus owed later, sample, replacement, donation. Each has its own account and approval. Accrue bonus goods earned but not yet sent, at cost or as deferred revenue according to policy. Record samples by batch, recipient and purpose. Treat consigned stock as ORYX stock at the customer's place, with expiry visible, invoiced on reported use. |
| How to prove ORYX is better | "Buy 10, get 1 later" crosses a month end: the owed unit is in the accounts. Every zero-price unit shipped has a reason and account; target 100%. Consigned stock by batch equals the customer's count, with no revenue before use. |

### 1.11 Margin by customer, product and batch

| Item | Finding |
|---|---|
| Best approach seen | **D365** shows estimated rebates inside the order-line margin, but not for free-item deals (V [M8]). ERPNext's gross profit report has 13 grouping choices, including customer and item (I [E12], develop code). |
| Documented weakness or limit | **ERPNext:** batch is not one of the 13 groupings (I [E12]; a custom report could add it). **SAP:** a support note describes the batch field missing from the list for profitability characteristics, or not being derived (V [P9]; fix not visible, so do not claim it is impossible). Odoo: no official source found for margin by lot. |
| What ORYX should do | Batches are already matched to order lines, so margin can be built from facts: net price − accrued rebate − expected return − bonus share − actual batch cost − freight. Show the **protected materials-only cost** and **full accounting cost** as two labelled margins. Never mix them. |
| How to prove ORYX is better | Total batch margin equals gross profit in the ledger. When a late import charge changes a batch's cost, its margin updates and shows why, while the protected schedule stays identical. |

### 1.12 Public buyers and long collection times (Ghana context)

Search results listed several news reports of large, long-overdue public health insurance debts to Ghanaian drug suppliers, mostly 2017–2020. The two articles tried did not open, so this is **U and historical**. It still points to a design need: keep public buyers as a separate credit, reminder and loss group, and record promised payment dates and part-payments by claim. The customer must confirm how important this is.

## 2. Where ORYX could lead, and where it will not

### Where ORYX could genuinely lead

1. **Credit control at dispatch.** Several products warn, skip or stop checking at this point. ORYX already has finance clearance before dispatch, so it can close the gap without changing the packing list.
2. **Batch-true returns and recalls.** ORYX holds batch, customer, invoice, price and QA result together. It can show the money effect of a recall on the first day. Mainstream products have documented trouble with return cost, double credits or batch-split revenue.
3. **Bonus goods owed.** D365 documents that free-item deals cannot be provisioned. Bonus deals are common commercial terms, and ORYX can account for them by batch.
4. **Net margin by batch**, with materials-only and full cost clearly separated.
5. **Correcting a paid invoice in one safe flow.** Business Central documents that its shortcut stops once payment starts.
6. **Short payments caused by VAT withholding**, tracked to the certificate. This is a local need; no product was checked for it, so it is an opportunity, not a proven gap.

These are design opportunities. ORYX leads only after the tests above pass.

### Where ORYX will not lead soon

- **Breadth of credit rules, insurance and credit scoring:** D365 and SAP are years ahead.
- **Complex multi-part revenue contracts:** Oracle, NetSuite and SAP are far deeper. Most sales here should be simple goods sales, so parity is not needed.
- **US-style chargebacks, government pricing and global tender management:** Model N and Vistex are specialists.
- **Automatic cash matching at high volume and large collections teams:** needs data and bank links ORYX does not have yet.
- **Proof in use:** these products have many years of audits. ORYX has none in finance today.

## 3. Open questions

**Accountant**
1. Full IFRS or IFRS for SMEs? This decides whether expected credit loss is needed at all.
2. For each sales type, when does control pass: dispatch, signed delivery or acceptance?
3. How should same-sale bonus goods, later bonus goods, samples and donations be treated?
4. Can returned stock ever have value, or is it always written off?
5. How far back should loss and return rates look, given limited Tally history?

**Tax adviser**
6. Are the company's products exempt, zero-rated or taxable under Act 1151? (Not verified.)
7. Which rules now apply to credit notes, cancelled invoices, free goods, samples and bad debts? (No Act 1151 source opened.)
8. Which customers are appointed VAT withholding agents, and what happens if a certificate never arrives?

**Customer**
9. What do contracts say about expired and short-dated returns? What was actually accepted in the last two years?
10. Are there rebates, tender prices, bonus deals or consignment stock today, and where are they recorded?
11. Who may release a credit hold, and up to what amount? May that person also be the salesperson? (See the "Own work" decision, RV01-D01.)
12. What share of sales goes to public buyers, and how late do they pay?

**Vendor demo**
13. SAP: current status of the return revenue note [P1] and batch reporting note [P9].
14. D365: outbound consignment and general loss provisioning.
15. NetSuite: any standard way to block fulfilment on credit hold.
16. Sage X3, Infor, IFS, QAD, BatchMaster and Aptean: credit check at shipment, expired returns and rebates.

**Coverage limits.** BatchMaster's life-sciences page mentions lot recall but not receivables, returns, credit limits or rebates (V [B1]); this is not proof of absence. For Infor, only search summaries were seen (LN bills consigned stock on use, U). IFS, QAD, SAP Business One and Aptean ProcessPro: no usable evidence found for this area. ERPNext's official credit-limit manual refused to open, so its code was used instead.

## 4. Sources

"n/s" = no date or version shown on the page.

| Code | Source | Label | Product / version / date | Supports |
|---|---|---|---|---|
| S1 | [IFRS 15, 2026 issued text](https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifrs15.html) | I | 2026 edition | Control, estimates, returns, options, consignment, acceptance; cross-checked with [AASB Appendix B](https://standards.aasb.gov.au/node/128) |
| S2 | [Deloitte: loss model for trade receivables](https://iasplus.com/content/a3cc19fb-0b66-41bf-999c-96070c9873e8) | I | IFRS 9, n/s | Simplified approach required; matrix steps |
| S3 | [KPMG: IFRS for SMEs update](https://kpmg.com/xx/en/our-insights/ifrg/2024/ifrs-sme.html) | I | Updated 7 December 2026 | Expected-loss model not adopted; from 2027 |
| G1 | [GRA guideline on Act 1151](https://gra.gov.gh/wp-content/uploads/2026/01/VAT-Guidelines-for-VAT-ACT-1151.pdf) | I | Signed 31-12-2025; scan, only the contents and parts of ss. 1–8, 12–13 and 15 read | Certified invoicing, 7% withholding |
| R1 | [US generic maker 10-K](https://www.sec.gov/Archives/edgar/data/1023024/000102302424000026/anip-20231231.htm) | I | FY2023 | Expiry return window, chargeback and return estimates |
| O1 | [Receivables to ledger reconciliation](https://docs.oracle.com/en/cloud/saas/financials/26c/ocuar/guidelines-for-using-the-receivables-to-general-ledger.html) | V | Fusion 26C | Reconciliation and its limits |
| O2 | [Using Revenue Management](https://docs.oracle.com/en/cloud/saas/financials/26a/fafrm/using-revenue-management.pdf) | V | Fusion 26A | Extra satisfaction events |
| O3 | [Using Receivables Credit to Cash](https://docs.oracle.com/en/cloud/saas/financials/26d/faofc/using-receivables-credit-to-cash.pdf) | V | Fusion 26D | Unapplying receipts |
| O4 | [Channel Rebate: chargebacks](https://docs.oracle.com/cd/E26401_01/doc.122/e49077/T327028T327039.htm) | V | E-Business Suite 12.2 | Chargeback checks and accruals |
| N1 | [Credit limit warnings](https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/bridgehead_4490500811.html) | V | NetSuite, n/s | Fulfilment not blocked |
| N2 | [Credit limit preferences](https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/bridgehead_4490498729.html) | V | NetSuite, n/s | Hold modes, user override |
| N3 | [Limits and holds](https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/section_N1080144.html) | V | NetSuite, n/s | Subcustomers excluded |
| N4 | [Stand-alone credit memo](https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/bridgehead_4337971641.html) | V | NetSuite, n/s | Stock restored, cost of sales not credited |
| M1 | [Credit holds for sales orders](https://learn.microsoft.com/en-us/dynamics365/finance/accounts-receivable/cm-sales-order-credit-holds) | V | D365 Finance, 2026-09-01 | Rules, release, scope limit |
| M2 | [Revenue recognition setup](https://learn.microsoft.com/en-us/dynamics365/finance/accounts-receivable/revenue-recognition-setup) | V | D365 Finance, 2026-09-01 | Deprecated January 2024 |
| M3 | [Credit hold FAQ](https://learn.microsoft.com/en-us/dynamics365/finance/accounts-receivable/credit-hold-faq) | V | D365 Finance, 2026-09-01 | Old messages, 10.0.35 change |
| M4 | [Customer prepayments](https://learn.microsoft.com/en-us/dynamics365/finance/accounts-receivable/customer-prepayments) | V | D365 Finance, 2026-09-01 | Deposits |
| M5 | [Collections concepts](https://learn.microsoft.com/en-us/dynamics365/finance/accounts-receivable/cm-collections-concepts) | V | D365 Finance, 2026-09-01 | Collections page, ageing snapshot |
| M6 | [Correct or cancel a sales invoice](https://learn.microsoft.com/en-us/dynamics365/business-central/sales-how-correct-cancel-sales-invoice) | V | Business Central, 2026-11-16 | Correction and paid-invoice limit |
| M7 | [Rebate deals](https://learn.microsoft.com/en-us/dynamics365/supply-chain/rebate-management/rebate-management-deals) | V | D365 SCM, 2026-09-01 | Rebate basis; no provision for item output |
| M8 | [Process and post rebates](https://learn.microsoft.com/en-us/dynamics365/supply-chain/rebate-management/process-review-post) | V | D365 SCM, 2026-09-01 | Provision, write-off, margin estimate |
| M9 | [Rebate workflows](https://learn.microsoft.com/en-us/dynamics365/supply-chain/rebate-management/rebate-management-workflows) | V | D365 SCM, 2026-09-01 | Locked settings, one active workflow |
| M10 | [Set up consignment](https://learn.microsoft.com/en-us/dynamics365/supply-chain/inventory/consignment) | V | D365 SCM, 2026-09-01 | Inbound consignment process |
| P1 | [SAP note 3514325](https://userapps.support.sap.com/sap/support/knowledge/en/3514325) | V | S/4HANA on-premise 1511–2023; preview | Return revenue with proof of delivery |
| P2 | [SAP note 3700855](https://userapps.support.sap.com/sap/support/knowledge/en/3700855) | V | S/4HANA Public Cloud 2508; preview | Batch-split revenue values |
| P3 | [SAP note 2742707](https://userapps.support.sap.com/sap/support/knowledge/en/2742707) | V | ECC and S/4HANA; preview | Exposure not matching documents |
| P4 | [SAP note 3617366](https://userapps.support.sap.com/sap/support/knowledge/en/3617366) | V | ECC and S/4HANA; preview | Exposure not updating |
| P5 | [SAP Learning: credit-risk impairment](https://learning.sap.com/courses/performing-financial-closing-configuration/posting-credit-risk-based-impairment) | V | S/4HANA, n/s | Loss calculation |
| P6 | [SAP note 3494519](https://userapps.support.sap.com/sap/support/knowledge/en/3494519) | V | S/4HANA Public Cloud; preview | Cancelling a cancellation |
| P7 | [SAP PRESS: condition contracts](https://blog.sap-press.com/condition-contract-management-with-sap-s4hana) | C | 2022, updated Aug 2025 | Rebate accrual and settlement |
| P8 | [SAP Learning: customer consignment](https://learning.sap.com/courses/exploring-fashion-functions-and-business-processes-in-sap-s-4hana-for-fashion-and-vertical-business/explaining-customer-consignment-wholesale-_fb6f5f03-ab73-4df3-a15a-d5a253d0d2f6) | V | S/4HANA Fashion course, n/s | Consignment steps |
| P9 | [SAP note 2562049](https://userapps.support.sap.com/sap/support/knowledge/en/2562049) | V | S/4HANA, all versions; preview | Batch in profitability analysis |
| D1 | [Odoo sale order code](https://github.com/odoo/odoo/blob/19.0/addons/sale/models/sale_order.py) and [invoice code](https://github.com/odoo/odoo/blob/19.0/addons/account/models/account_move.py) | I | Odoo 19.0 | Credit check produces a message |
| D2 | [Odoo forum thread](https://www.odoo.com/forum/help-1/sale-warning-on-contacts-v19-295615) | C | Odoo 19, n/s; low-scored answer | Blocking needs customisation |
| D3 | Odoo docs source: [follow-up](https://github.com/odoo/documentation/blob/19.0/content/applications/finance/accounting/payments/follow_up.rst), [data inalterability](https://github.com/odoo/documentation/blob/19.0/content/applications/finance/accounting/reporting/data_inalterability.rst) | V | Odoo 19.0 | Reminders; optional hash |
| D4 | [odoo #312626](https://github.com/odoo/odoo/issues/312626) | I | Odoo 20.0, 2026-12-22, open | Full return, cost zero |
| D5 | [odoo #309795](https://github.com/odoo/odoo/issues/309795) | I | Odoo 20.0, 2026-12-10, open; fix [#309870](https://github.com/odoo/odoo/pull/309870) open | Same |
| E1 | [erpnext #58932](https://github.com/frappe/erpnext/issues/58932) | I | develop, 2026-09-09, open | Credit shown as paid |
| E2 | [Delivery note code](https://github.com/frappe/erpnext/blob/develop/erpnext/stock/doctype/delivery_note/delivery_note.py) and [customer code](https://github.com/frappe/erpnext/blob/develop/erpnext/selling/doctype/customer/customer.py) | I | develop, 2026-12-23 | Where credit is checked |
| E3 | [erpnext #65589](https://github.com/frappe/erpnext/issues/65589) | I | 2026-11-11, open request | No age-based block |
| E4 | [erpnext #65736](https://github.com/frappe/erpnext/issues/65736) | I | 2026-11-12, open bug | Missed exchange gain |
| E5 | [erpnext #70073](https://github.com/frappe/erpnext/issues/70073) | I | 2026-11-29, open security bug | Cross-company access |
| E6 | [erpnext #56971](https://github.com/frappe/erpnext/issues/56971) | I | 2026-07-09, open request | No matching history |
| E7 | [erpnext #59335](https://github.com/frappe/erpnext/issues/59335) | I | 2026-09-23, open request | Refund above cash collected |
| E8 | [erpnext #50737](https://github.com/frappe/erpnext/issues/50737) | I | 2025-11-25, open bug; reproduced on v16 | Missing reversal entries |
| E9 | [erpnext #51608](https://github.com/frappe/erpnext/issues/51608) | I | 2026-01-08, open bug | Double credit |
| E10 | [erpnext #60634](https://github.com/frappe/erpnext/issues/60634) | I | 2026-10-14, open request | Return valued at selling price |
| E11 | [erpnext #66858](https://github.com/frappe/erpnext/issues/66858) | I | 2026-11-15, open request | Free samples |
| E12 | [Gross profit report code](https://github.com/frappe/erpnext/blob/develop/erpnext/accounts/report/gross_profit/gross_profit.js) | I | develop, 2026-12-23 | Grouping choices |
| T1 | [Tally sales FAQ](https://help.tallysolutions.com/faq-sales/) | V | TallyPrime, n/s | Credit limit on orders, advances |
| T2 | [Tally edit log FAQ](https://help.tallysolutions.com/tally-prime/edit-log/edit-log-in-tallyprime-faq/) | V | TallyPrime 2.1 and later | Log can be disabled in one edition |
| A1 | [Acumatica community thread](https://community.acumatica.com/retail-113/automatically-chage-customer-status-to-credit-hold-when-invoices-are-overdue-37200) | C | 2026 R1, 2026-09-29 | Shipping after overdue |
| X1 | [Sage community article](https://communityhub.sage.com/sage-global-solutions/sage_x3/b/sage-x3-support-insights-ame/posts/customer-on-hold-functionality) | V/C | Sage X3, 2024-12-05 | Hold on new orders only |
| G2 | [Marg expiry receipt](https://care.margcompusoft.com/margerp/breakage-expiry-receive/72588/1/null) | V | Marg ERP 9+, n/s | Expiry return entry |
| B1 | [BatchMaster life sciences](https://www.batchmaster.com/erp-for-life-sciences/) | V | Marketing page, n/s | Recall mentioned |
| Y1 | [Model N pharma](https://www.modeln.com/pharma/) | V | Marketing page, n/s | Specialist scope |

**Not opened, not relied on:** ERPNext credit-limit manual, PwC IFRS 15 pharma paper, SAP Paybacks and Chargebacks page, SAP Help pages on proof of delivery and consignment (no body text loaded), 2024 GRA e-VAT guideline, Infor LN consignment page, Ghana debt news articles.
