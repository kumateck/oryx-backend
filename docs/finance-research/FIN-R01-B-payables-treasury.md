# FIN-R01-B — Purchase-to-pay, treasury, bank and foreign currency

> Annex to [FIN-R01 benchmark](FIN-R01-benchmark.md). Read that document first; where the two differ, it takes precedence. Research only: no policy is approved and no implementation is released.

Research date: 2026-12-23. Design research only. No product was tried; everything below comes from pages that were opened.

**Labels.** V = vendor documentation or support note opened. I = independent source opened. C = community, reseller, review site or competitor, opened. U = seen only in a search result. "V (code)" = the vendor's public source code, read but not run. "V (preview)" = an SAP support note where only the public symptom is visible; the cause, the fix and the current status sit behind a login. Source numbers (S1 and so on) refer to section 4.

**Main reading.** No single product is best in this area.
- SAP has the only quality-inspection invoice block found that is tied to a specific receipt, but SAP's own support notes show it failing to block and failing to release in some cases.
- Oracle has the clearest four-way match definition, a good missing-rate stop and separate payment-run approval.
- Dynamics 365 has the best documented supplier bank-change workflow, but its import path can be set to skip it.
- The largest gap found is not one missing feature. These controls are usually separate, optional settings, and each one can be bypassed by a side route: import, manual change, reversal or a self-approver.

## 1. Findings by topic

### 1.1 Invoice capture and duplicate detection

| Item | Finding |
|---|---|
| Best approach seen | **Oracle Fusion**: an extra check compares supplier, invoice type, amount, currency and date, so it does not depend on the invoice number. V [S1]. **Odoo 19** flags bills with the same reference in the same year, or the same supplier, amount and date with a different reference. V (code) [S2]. **Dynamics 365** can stop workflow submission when the number is already on a posted invoice. V [S3]. **Business Central** refuses to post when the same number, document type and pay-to supplier already exist and are not reversed. V [S4]. |
| Documented weakness or limit | Oracle's extra check is off until a lookup is created (V [S1]). It compares values as stored; no clean-up of number formats is documented (C [S5]). NetSuite's setting has a "no warning" choice, and a warn-only mode does not stop imports (V [S6]). ERPNext's check is optional and only covers one fiscal year, so the same invoice entered in the next year passes (V (code) [S7]). Business Central's check, as described, relies on the exact number. These are design limits, not defects. |
| What ORYX should do | Two layers, always on, for every route (screen, import, API). **Block:** same legal entity, supplier and cleaned invoice number (ignore case, spaces, punctuation and leading zeros), across all years, unless the earlier one was reversed. **Hold for review:** same supplier, amount and currency within a date window; same file; same supplier tax number under two supplier records; same goods receipt billed twice. An override needs a reason and a second person. |
| Proof test | Seed 200 invoices with 40 altered duplicates: O and 0 swapped, spaces, leading zeros, next year, second supplier record, import route. Target: 100% of exact-after-cleaning duplicates blocked, at least 95% of the rest held, under 2% false holds, same result by screen and import. |

### 1.2 Matching, including quality acceptance

| Item | Finding |
|---|---|
| Best approach seen | **SAP** can block an invoice while the inspection lot for that receipt has no usage decision, or was rejected. With receipt-based verification the block follows the specific receipt. V [S8]. **Oracle Fusion** defines four-way matching as order, receipt, accepted quantity and invoice, all within tolerance, before payment. V [S9]. Oracle also has a separate tolerance for exchange-rate variance. V [S10]. SAP can also send a random share of clean invoices for review. V [S8]. |
| Documented weakness or limit | **SAP:** a support note reports invoices not blocked although the inspection lot was still open. V (preview) [S11]. Another reports automatic release not working after stock left quality inspection, for movement types 103/105. V (preview) [S12]. Whether these are defects or set-up issues cannot be seen. Without receipt-based verification, any open lot on the order line blocks the invoice (V [S8]); this is a design trade-off. **Oracle:** an active tolerance with no value allows unlimited variance. V [S10]. **Dynamics 365:** the matching pages opened describe two-way, three-way, charges and totals matching. No evidence was found there of quality acceptance as a match condition; this is not proof of absence. V [S13][S14]. **NetSuite:** the 3-way workflow is an add-on that is "Not Running" after install, and partly received item receipts are not supported. V [S15][S16]. **Odoo 17:** "Should Be Paid" can be changed by hand, and an edited bill becomes "Exception" without being stopped. V [S17]. **Acumatica:** a matching hold and mismatch screen were in beta in April 2026, first aimed at 2027 R1; not a released feature in the evidence. C [S18]. |
| What ORYX should do | Make QC acceptance part of the match by batch: ordered, received, **accepted by QA**, and invoiced. States for each quantity: in quarantine, accepted, rejected, returned. Pay only the accepted quantity; hold the rest with the reason and the batch number. Release the hold from the QC decision itself, not from a nightly job or a manual release. A blank tolerance means zero, never unlimited. Keep price, quantity, charge and exchange-rate variances separate. |
| Contract point | Many import suppliers are paid before arrival, so QC acceptance cannot always come before payment. The order's payment term must say which event releases payment. If payment was made first, a QC rejection must open a supplier claim automatically (see 1.4 and 1.5). |
| Proof test | 30 receipts with partial acceptance, split batches, late rejection, and a decision reversed after approval. Target: no payable amount above accepted quantity unless a named contract exception exists; hold released within 1 minute of the QC decision; no manual release needed for clean cases. |

### 1.3 Goods received not invoiced (GRNI)

| Item | Finding |
|---|---|
| Best approach seen | **SAP** has a worklist of order items whose receipts and invoices differ, with purchase history, journal entries, notes and highlighted likely causes in one place. V [S19]. |
| Documented weakness or limit | SAP itself names this as one of the most time-consuming close tasks for many companies, and open balances need manual work. V [S19]. **TallyPrime** has a "Purchase Bills Pending" report, but an item stays open if the receipt note and purchase voucher carry different tracking numbers. V [S20]. A Sage X3 user reports differences of a few cents that stop the purchase clearing account from balancing in manual matching; one user's case only. C [S21]. |
| What ORYX should do | Link each GRNI line to receipt line, batch, order line and invoice line by identity, not by typed text. Show age, owner, cause and expected action (await invoice, claim, return, write-off). Reconcile the list to the control account every day. Write-off needs a reason and approval. Quarantined and rejected goods need their own treatment, agreed with the accountant. |
| Proof test | The GRNI list equals the ledger control account to the smallest currency unit on every day of a simulated 3-month period with late invoices, returns and price differences. Every line over 60 days has an owner and a cause. |

### 1.4 Import purchases, advances and prepayments

| Item | Finding |
|---|---|
| Best approach seen | **NetSuite** allows several prepayments on one order, posts them to a prepayment account, and applies them to bills oldest first. V [S22][S23]. **Dynamics 365** separates a prepayment invoice linked to the order from a simple journal prepayment. V [S24]. |
| Documented weakness or limit | **Dynamics 365:** one order cannot hold more than one prepayment definition; the page advises a payment journal instead. V [S24]. Automatic application fails if the prepayment is larger than the first imported invoice, and needs manual work. V [S25]. **NetSuite:** automatic application does not work when the bill is entered through the ordinary Enter Bills page, or when the prepayment has no order. V [S22][S23]. Both are documented limits. |
| Ghana rule | A 2024 Bank of Ghana notice lists the documents for import advance payments: customer instruction, valid Import Declaration Form, and pro forma or commercial invoice, plus an undertaking to submit clearing documents within 90 days (180 for long-lead capital goods). It sets a limit of US$200,000 per transaction per importer from 1 July 2024. A sales contract is optional. I [S26]. **Check with the bank that no later notice has replaced it.** |
| Accounting rule | IFRIC 22: the cost related to a foreign-currency advance uses the rate on the date the advance was first recognised. Each advance has its own date and rate. I [S27]. |
| What ORYX should do | An import file that joins order, pro forma, declaration form, advances, shipment, clearing, receipt, QC decision and final invoice. Allow several advances per order, each with its own rate and purpose. Track the clearing-document deadline and warn before it. Hold limits and day counts as dated settings with their source, not fixed in code. Never change the protected landed-cost result (FIN-D001); keep the statutory rate treatment separate from the management rate. |
| Proof test | An order with three advances at different rates, two shipments, one rejection and a final invoice. Target: each advance fully traced; remaining balance correct after every step; no advance revalued as a payable; protected management cost unchanged. |

### 1.5 Supplier credits and statement reconciliation

| Item | Finding |
|---|---|
| Best approach seen | **Oracle** can apply credits in a payment run so that the payment is not below zero. V [S28]. For supplier statement matching, the search found partner add-ons for SAP rather than a standard function. U. No evidence was found of a standard statement-matching function in the core set; one search is not proof. |
| Documented weakness or limit | No strong evidence was collected on defects here. A credit followed by a re-billed invoice can escape duplicate checks because the number and date change. C [S5]. |
| What ORYX should do | A QC rejection, short receipt or price difference creates a **supplier claim** (expected credit) that reduces the amount available to pay until settled. Import a supplier statement and sort lines into: agreed, missing in ORYX, missing at supplier, amount differs, timing. **First fix the known ORYX issue:** charges owed to clearing agents, ports and freight companies are aged under the material supplier (RV01-C04), so statements cannot agree until each charge has its own payee. |
| Proof test | 10 statements, 500 lines, 25 planted differences. Target: all 25 found and correctly typed; no unsettled claim missed when a payment is proposed. |

### 1.6 Supplier bank-detail change and payment fraud

| Item | Finding |
|---|---|
| Why it matters | The FBI's IC3 recorded 24,768 business email compromise complaints and about US$3.05 billion in losses for 2025. I [S29]. In the ACFE 2026 study, billing schemes were seen in 28% of cases in organisations under 100 staff against 18% in larger ones; check and payment tampering was 18% against 8%. Median loss for the under-100 group was US$126,000. I [S30]. |
| Best approach seen | **Dynamics 365:** protected fields, old and new values shown to the approver, and the old value stays live until approval. V [S31]. **SAP:** two-person control over sensitive supplier fields. V (preview) [S32]. **Odoo 19:** only users with a specific right can mark an account as trusted, and a trusted account number cannot be edited until trust is removed. V (code) [S33]. **Oracle:** an outside service checks that the account exists and belongs to the supplier. V [S34]. |
| Documented weakness or limit | **Dynamics 365 (confirmed):** the import setting has three choices, and one lets imports update every field with no approval. With "create proposals", the import does not start the workflow. The feature must be switched on, with fields chosen one by one. V [S31]. This is a configurable risk, not a defect. **SAP:** support notes report dual control not working for bank data in the Business Partner screen, some IBAN changes not shown in the confirmation lists, and orders still allowed while changes are unconfirmed. V (preview) [S35][S36][S32]. Fix status is not visible. **Oracle:** the check covers US accounts only, needs a paid JPMorgan subscription, and the result is for information; it does not stop payment. V [S34]. It would not help a Ghana supplier file. **Odoo:** the right to trust an account is a single-person decision in the code read. V (code) [S33]. **TallyPrime:** beneficiary details can be changed during voucher entry; the e-payments report flags a mismatch with the master. V [S37]. **Business Central:** approval for vendor bank accounts appeared as third-party apps. U. |
| What ORYX should do | One controlled path for bank **and mobile-money** details, on screen, import and API, with no "allow without approval" option. Steps: request with evidence; call back on a number held **before** the request; second person approves; waiting period before first use; warning in the payment run while the change is recent. Record who called, which number, when and the result. Freeze the approved details inside the payment batch. Alert when two suppliers, or a supplier and an employee, share an account. |
| Proof test | 20 attack attempts: import, API, one user in two roles, change after batch approval, change back after payment, new number supplied in the same request. Target: no payment to an unapproved account, and 20 of 20 visible in the audit log. |

### 1.7 Payment proposal, approval, separation of duties and small firms

| Item | Finding |
|---|---|
| Best approach seen | **Oracle:** when payment approval is on, every payment run stops after review and goes to approvers, who can remove payments before approving. V [S38]. **Dynamics 365:** a workflow setting stops a submitter from approving their own document. V [S39]. |
| Documented weakness or limit | **Oracle:** payment approval is an option that must be enabled. V [S38]. **Dynamics 365:** the self-approval stop is a setting; the page warns that a usual submitter must not be the final approver, or the workflow cannot finish. V [S39]. Journals created from bank statement lines cannot use a journal name that has an approval workflow. V [S40]. Our reading: a payment recorded from the bank feed takes a route without journal approval. Test this in a demo. **Business Central:** if one user is both requester and approver in a workflow user group, their own requests are approved automatically. V [S41]. **Sage X3:** a posted supplier invoice can be paid by proposal unless someone sets it to pending or adds a dispute code. C (Sage support blog, 2023) [S42]. |
| Small-firm practice | COSO's guidance for smaller companies accepts that staff may be too few to separate duties. A legal summary of it lists compensating steps: managers review system reports, pick transactions and check the documents, and review reconciliations. It also names management override as a risk. I [S43]. (The COSO text itself could not be opened.) |
| What ORYX should do | Default: the person who recorded a payment cannot approve or release it. Where a firm is too small, allow a **named owner exception**: set per person, with a limit, an end date and a reason; shown on the payment; reported monthly to someone else (outside accountant or second director). Without that outside review the exception is only a label. Never auto-approve. Keep four roles apart where possible: supplier bank change, invoice entry, payment approval, bank reconciliation. |
| Decision already open | ORYX today lets a recorder named in the workflow approve their own payment, by an earlier owner decision (RV01-C03, RV01-D01). The evidence supports the recommendation to end this for payments, with the exception above. The owner must decide. |
| Proof test | Try all 12 pairs of conflicting roles, plus delegation, stand-in approver and administrator. Target: every self-approval either refused or recorded under a live exception; exception report complete. |

### 1.8 Payment execution: bank files, cheques, mobile money

| Item | Finding |
|---|---|
| Best approach seen | **Oracle** covers payment files, stop-payment requests and positive-pay files for cheques in its payables guide. V, contents list only [S44]. **TallyPrime** exports payment instructions, then imports the bank's return file to update each payment as done, in progress or failed; a failed one can be reset and sent again. V [S37]. This simple loop suits smaller firms. |
| Documented weakness or limit | **TallyPrime:** direct bank connection is listed for Axis, State Bank of India and Kotak Mahindra, with an ICICI connection also in the menu. These are Indian banks; no Ghana bank is listed on that page. V [S45]. Payment status can also be set by hand. V [S37]. |
| Ghana facts | GhIPSS direct credit suits bulk supplier and salary payments: standard credits within 24 hours, express within 4 hours, near real time within minutes. I [S46]. Instant Pay runs 24/7, for businesses as well. I [S47]. In 2025 there were 5.25 million interbank cheques worth GH¢415.2 billion, average about GH¢79,000; the central bank says businesses still use cheques mainly for large payments. Instant Pay grew to GH¢712 billion. I [S48]. So **cheques cannot be left out**. |
| Mobile money | From 24 November 2026 the MTN MoMo operator applies monthly limits of GH¢150,000 (medium KYC) and GH¢300,000 (enhanced KYC); merchants and agents are told their limits directly. I (news agency reporting the operator) [S49]. Business payout limits and fees were not found. |
| What ORYX should do | One payment batch with several methods: bank file, cheque, mobile money. Lock the batch after approval; seal the file with a fingerprint so that a changed file is detected. Track each payment as approved, sent, accepted, settled, rejected or returned. "File exported" must never mean "paid". Keep a cheque register with printed, handed over, cleared, stopped, stale and void states. Hold limits as dated settings per method. Start with file export and return import for the customer's own banks; add direct links later. |
| Proof test | 100 payments with 5 rejects, 2 partial returns, one file sent twice, and one file edited after export. Target: no double payment; edited file detected; every payment ends in a true bank state. |

### 1.9 Bank statement import and matching

| Item | Finding |
|---|---|
| Best approach seen | **Dynamics 365:** checks that opening balance equals the previous closing balance, that dates do not overlap, and that lines add up to the closing balance; it also refuses a duplicate statement. V [S40]. It ships ISO 20022, BAI2 and MT940 formats. V [S50]. **TallyPrime 6:** reconciles exact matches, suggests possible ones, and imports Excel, CSV or MT940 for a listed set of banks. V [S51][S52]. **Business Central** shows which fields led to a match. V [S53]. |
| Documented weakness or limit | **Dynamics 365 (confirmed, with an important detail):** by default a rule matches the first bank document that fits. A parameter can require manual matching when several fit on amount. V [S54]. A default to avoid, not a defect. **Odoo 19 (confirmed):** with no outstanding account set, registering a payment creates no journal entry; the entry follows bank matching. It can be set up to post at once. V [S55]. So cash and payables in the ledger can lag behind payments already sent. This is a deliberate design choice. The opposite set-up, using the main bank account as the outstanding account, marks an invoice paid without bank matching. V [S55]. **ERPNext:** issue 46725 (open, labelled bug, v16) says auto-match ignores the reference number and amount. I [S56]. The current development code does require an equal reference for payment and journal entries, but amount equality is not required in auto mode. V (code) [S57]. **So the "ignores reference" part may already be fixed in development; do not repeat it as a current flaw without a test.** Issue 54932 (open, labelled valid) says the payment log does not show who changed what during reconciliation. I [S58]. |
| What ORYX should do | Auto-match only when there is **one** candidate with equal amount and direction, plus a matching reference or counterparty. Two candidates always go to a person, with reasons shown. Keep the original statement file and line unchanged. Post payments at release to a "payments in transit" account, then clear to bank on settlement, so that payables, cash and items in transit are all true at any time. |
| Proof test | 1,000 statement lines including 60 pairs with the same amount and date. Target: zero wrong automatic matches; at least 85% of lines matched without help; every match shows its reason, user and time. |

### 1.10 Bank reconciliation differences and corrections

| Item | Finding |
|---|---|
| Best approach seen | **Dynamics 365** allows a small difference within a set limit per bank account, posts it to a set account, and lets fees and interest be posted from the statement. V [S40]. **TallyPrime** lets a wrong match be changed or unlinked. V [S51]. |
| Documented weakness or limit | **Dynamics 365:** once marked reconciled it cannot be undone, and it can be marked reconciled with unmatched lines, which move to the next one. V [S40]. The page notes that some behaviour differs with the Modern feature. **Business Central:** a many-to-one match containing differences cannot be posted, even if they net to zero. V [S53]. Both are documented limits. |
| What ORYX should do | A reconciliation has a clear equation: ledger balance, plus and minus named open items, equals statement balance. It cannot be signed while an unexplained amount remains. Preparer and reviewer are different people. Reopening is allowed with a reason, keeps the earlier version, and is blocked in a locked period. Differences above the limit always need a type and an owner. |
| Proof test | 12 month-ends with bank errors, a cheque cleared at the wrong amount, late fees and one reopened month. Target: unexplained difference is zero each month; the first signed version can still be reproduced exactly. |

### 1.11 Cash forecasting

| Item | Finding |
|---|---|
| Best approach seen | **Dynamics 365** combines open sales and purchase orders, open invoices, future ledger entries, budgets, demand and supply forecasts, tax payments and outside data. V [S59]. |
| Documented weakness or limit | Its Finance Insights part, needed for outside data according to the page, is deprecated and due for removal on 8 June 2027. Only two dimensions can be used as filters. V [S59]. |
| What ORYX should do | A 13-week forecast by currency and bank account, built from real facts: approved purchase orders, advances due, shipments expected, duty and port charges, QC-held invoices, payroll dates, expected customer receipts. Use each customer's actual payment history rather than contract terms. Show three layers: certain, likely, planned. Show the USD need against USD available, because import cost is in USD. No AI claim until accuracy is measured. |
| Proof test | Back-test 26 weeks. Target: 4-week forecast within 10% of actual net cash, compared each week with a simple "same as due date" forecast; ORYX must beat it. |

### 1.12 Foreign currency: rates, realised and unrealised differences

| Item | Finding |
|---|---|
| Accounting rule | IAS 21: record at the spot rate on the transaction date; translate foreign-currency **monetary** items at the closing rate; take the differences to profit or loss, with a stated exception for some items. If a currency is not exchangeable, estimate a rate and disclose it. I [S60]. |
| Best approach seen | **Oracle** stops a payment run with a named status when a rate is missing. V [S28]. **Dynamics 365** has a simulation before revaluation and keeps the reversal and the new amount per transaction. V [S61]. **Business Central** separates unrealised from realised amounts and reverses the unrealised part on payment. V [S62]. **Odoo** posts exchange differences by itself. V [S63]. |
| Documented weakness or limit | **TallyPrime:** differences show as "Unadjusted Forex Gain/Loss" in the balance sheet until the user makes a journal and types the amount. V [S64]. A manual step, important for migration. **Dynamics 365:** revaluation skips dimension validation, and the report cannot be printed again after the run. V [S61]. **ERPNext:** two recent open issues. 71867 (15 Dec 2026): gain or loss booked twice or missed when one payment is linked to several invoices. 70075 (29 Nov 2026): an exchange journal can be posted unbalanced. I [S65][S66]. These are open reports, not confirmed by us. |
| Ghana rate source | The Bank of Ghana publishes daily buying, selling and mid rates, with a weighted median rate for the day. I [S67]. Since September 2024 the median is published as the closing rate. I [S68]. The Dynamics page opened names other providers and does not list the Bank of Ghana by name, though one provider option lets the user pick a central bank. V [S69]. |
| What ORYX should do | A rate table with source, type (buying, selling, mid, customs, contract), date, time, approver and version. **A missing rate stops the posting; it never becomes 1 or an old rate without notice.** Allow a dated fallback only by written policy and show it on the entry. Keep separate rates for customs, bank settlement, closing and management costing. Revalue per open item, preview first, reverse automatically, and make a second run safe. Do not revalue advances for goods. |
| Proof test | 50 scenarios with an independent spreadsheet: part payments, one payment for five invoices, two month-ends, payment in a third currency, credit after payment, missing rate. Target: zero difference to the smallest unit; no residual balance after full settlement; re-run adds nothing; missing rate stops 100% of cases. |

## 2. Where ORYX could lead, and where it will not

### Where ORYX could genuinely lead
These are design opportunities. None is proven until built and tested.

1. **Pay only for what QA accepted, by batch.** SAP and Oracle have the idea, but SAP's notes show the link between quality and invoice can break. ORYX already holds quarantine, batch and QC decisions in one system, so the decision and the hold can be one record. This is the strongest pharmaceutical advantage in this area.
2. **One import file from pro forma to bank settlement.** Products handle prepayments, matching and landed cost as separate functions. ORYX can join advance, declaration form, clearing deadline, batch acceptance, claim and rate, with Ghana rules as dated settings.
3. **No side doors.** The same control for screen, import and API is a simple promise that can be tested. The evidence shows several products leave this to settings.
4. **Honest small-company control.** In the pages read, self-approval is either switched off, switched on, or automatic. No limited and dated exception was seen. A visible, limited, dated owner exception with outside review fits a firm with few finance staff. Business Central's documented behaviour (auto-approval) is the clear contrast.
5. **True payment status across bank, cheque and mobile money in Ghana.** Connected banking in Tally is for Indian banks. A good file-and-return loop with the customer's own banks would already be a practical gain.
6. **Explained matching.** Refusing to guess when two items fit is a better default than taking the first.

### Where ORYX will not lead soon
- **Direct bank connections.** Large vendors and banks have many years of agreements. ORYX should start with files. Tally also has a long list of import formats.
- **Automated invoice reading and AI anomaly checks.** Oracle now ships a payables agent (V [S70]). ORYX has no data or track record here. Good duplicate rules come first.
- **Account-ownership checking.** This needs a bank or national service. No Ghana service for this was confirmed.
- **Advanced treasury:** hedging, debt, investments, netting between group companies, in-house bank. Use SAP or Oracle as the reference; do not promise it.
- **Many countries' payment formats and tax rules.** Ghana first.
- **Proven scale and audit history.** Established products have long use behind them. ORYX must earn this through a parallel run with Tally.

### Suggested order
1. Close known ORYX gaps: payee on each charge, direct "mark paid" routes, self-approval decision.
2. Supplier bank-detail control and duplicate checks.
3. Match with QA acceptance, and GRNI.
4. Payment batch, cheque register, bank file and return.
5. Bank import, matching and reconciliation.
6. Advances and foreign currency, tested together with the import file.
7. Cash forecast.

## 3. Open questions

**Accountant**
- When is a payable for quarantined goods recognised, and how are rejected goods shown?
- Which Bank of Ghana rate is used for closing, for initial recognition and for settlement: buying, selling, mid or median? Is a weekly average acceptable for daily entries?
- What is the functional currency? Import cost and management costing are in USD.
- Which advances are refundable in cash, and so may be monetary items? IFRIC 22 covers non-monetary advances.
- What bank difference may be written off, and by whom?

**Tax adviser**
- Withholding tax on advances and part payments: at which date and rate?
- Are realised and unrealised exchange differences treated differently for tax?
- Which documents are needed to deduct or claim tax on import charges paid to agents?

**Customer**
- Which banks, which file and statement formats, and is there a return file?
- How many cheques, transfers and mobile-money payments each month? Who signs?
- How many finance staff? Who could independently review an owner exception?
- Do supplier contracts allow payment to wait for QC release? Which suppliers insist on advances or letters of credit?
- May ORYX hold several bank accounts per supplier, and who has the trusted phone numbers?

**Bank or operator**
- Is the 2024 advance-payment notice still the latest? What applies above US$200,000?
- Limits and fees for Instant Pay, direct credit, cheques and business mobile-money payouts. An Instant Pay limit of GH¢50,000 was seen in a search result only (U), on a third-party site.
- Can the bank check an account name before payment?

**Vendor demos to request**
- SAP: open inspection lot, invoice, rejection, then automatic release, including the 103/105 case.
- Dynamics 365: import of a changed supplier account under each of the three settings, and two bank items of the same amount.
- Oracle: missing rate and self-approval in a payment run.
- ERPNext: repeat issues 46725, 71867 and 70075 on the current release.
- TallyPrime: duplicate supplier invoice number, edit of beneficiary details, and use with a Ghana bank statement.

**Coverage gaps.** Infor, IFS, QAD, SAP Business One, BatchMaster, Aptean and Marg were not researched here. Sage X3 and Acumatica evidence is thin and mostly from community pages. ERPNext's documentation site and forum refused automated reading, so ERPNext points come from its public code and issue tracker. TallyPrime's treatment of duplicate supplier invoice numbers: no evidence found. Letters of credit were not covered.

## 4. Sources

Page dates are those shown on the page. "ns" = not shown. All opened 2026-12-23.

| No. | Label | Product or body, version | Page date | Supports | URL |
|---|---|---|---|---|---|
| S1 | V | Oracle Fusion 26B | ns | Extra duplicate check and lookup | https://docs.oracle.com/en/cloud/saas/financials/26b/fappp/how-can-i-find-duplicate-invoices-without-considering-the.html |
| S2 | V (code) | Odoo 19.0 | branch at read date | Duplicate bill conditions | https://raw.githubusercontent.com/odoo/odoo/19.0/addons/account/models/account_move.py |
| S3 | V | Dynamics 365 Finance | 2026-11-23 | Duplicate number stops workflow | https://learn.microsoft.com/en-us/dynamics365/finance/accounts-payable/vendor-invoices-overview |
| S4 | V | Business Central | ns | Check at posting | https://learn.microsoft.com/en-us/dynamics365/business-central/across-enter-external-document-numbers |
| S5 | C | Oracle Fusion, by an invoice-software seller | ns | Limits of the checks | https://invoicedataextraction.com/blog/oracle-fusion-duplicate-invoice-check |
| S6 | V | NetSuite | ns | Duplicate number settings | https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/section_N547300.html |
| S7 | V (code) | ERPNext develop | branch at read date | Optional check, one fiscal year | https://raw.githubusercontent.com/frappe/erpnext/develop/erpnext/accounts/doctype/purchase_invoice/purchase_invoice.py |
| S8 | V | SAP S/4HANA Cloud Private Edition course | ns | Quality, amount and random blocks | https://learning.sap.com/courses/exploring-foundations-of-logistics-invoice-verification-in-sap-s-4hana-cloud-private-edition/exploring-additional-reasons-for-blocking |
| S9 | V | Oracle Fusion Procurement 26D | ns | Two-, three-, four-way | https://docs.oracle.com/en/cloud/saas/procurement/26d/oapro/match-approval-level-options.html |
| S10 | V | Oracle Fusion 26B | ns | Tolerances; empty value is unlimited | https://docs.oracle.com/en/cloud/saas/financials/26b/fappp/invoice-tolerances.html |
| S11 | V (preview) | SAP note 2810398, ECC and S/4HANA | ns | Invoice not blocked with open lot | https://userapps.support.sap.com/sap/support/knowledge/en/2810398 |
| S12 | V (preview) | SAP note 3563560, ECC and S/4HANA | ns | Automatic release not working | https://userapps.support.sap.com/sap/support/knowledge/en/3563560 |
| S13 | V | Dynamics 365 Finance | 2025-05-15 | Matching types | https://learn.microsoft.com/en-us/dynamics365/finance/accounts-payable/accounts-payable-invoice-matching |
| S14 | V | Dynamics 365 Finance | 2026-06-04 | Three-way policies | https://learn.microsoft.com/en-us/dynamics365/finance/accounts-payable/three-way-matching-policies |
| S15 | V | NetSuite | ns | Three-way workflow and limit | https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/section_4096219721.html |
| S16 | V | NetSuite | ns | Set-up; not running by default | https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/section_4096250993.html |
| S17 | V | Odoo 17 | ns | Should Be Paid, manual change | https://www.odoo.com/documentation/17.0/applications/inventory_and_mrp/purchase/manage_deals/control_bills.html |
| S18 | C | Acumatica, post by a product manager | 2026-04-15 | Beta of three-way matching | https://community.acumatica.com/distribution-6/three-way-matching-beta-testing-closed-35286 |
| S19 | V | SAP S/4HANA Cloud Private Edition course | ns | GR/IR worklist | https://learning.sap.com/courses/exploring-foundations-of-logistics-invoice-verification-in-sap-s-4hana-cloud-private-edition/explaining-gr-ir-account-maintenance-in-logistics-invoice-verification |
| S20 | V | TallyPrime | 2026-11-21 | Purchase Bills Pending | https://help.tallysolutions.com/purchase-bills-pending/ |
| S21 | C | Sage X3 | ns | One user's clearing problem | https://communityhub.sage.com/us/sage_x3/f/general-discussion/244922/manual-matching-issue-purchase-clearing-account-not-balancing |
| S22 | V | NetSuite | ns | Automatic application rules | https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/section_157372109804.html |
| S23 | V | NetSuite | ns | Prepayment overview | https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/section_156378588624.html |
| S24 | V | Dynamics 365 Finance | 2026-08-04 | Prepayment methods and limit | https://learn.microsoft.com/en-us/dynamics365/finance/accounts-payable/prepayments-invoices-vs-prepayments |
| S25 | V | Dynamics 365 Finance | 2026-08-04 | Automatic application failures | https://learn.microsoft.com/en-us/dynamics365/finance/accounts-payable/apply-prepymnts-overview |
| S26 | I | Bank of Ghana notice BG/GOV/FMD/2024/42 | 2024-06-25 | Import advance rules | https://www.bog.gov.gh/wp-content/uploads/2024/06/AMENDMENTS-TO-THE-RULES-ON-ADVANCE-PAYMENTS-FOR-IMPORTS-OF-GOODS-AND-SERVICES.pdf |
| S27 | I | IFRIC 22 (2026 issued) | 2026 | Rate for advances | https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ifric22.html |
| S28 | V | Oracle Fusion 26B | ns | Payment run stages, missing rates, credits | https://docs.oracle.com/en/cloud/saas/financials/26b/fappp/how-payment-process-requests-are-processed.html |
| S29 | I | FBI IC3 2025 report | 2025 data | Email compromise losses | https://www.ic3.gov/AnnualReport/Reports/2025_IC3Report.pdf |
| S30 | I | ACFE Report to the Nations 2026 | 2026 | Schemes and losses by size | https://www.acfe.com/en-us/-/media/files/acfe/pdfs/rttn/2026/2026-report-to-the-nations.pdf |
| S31 | V | Dynamics 365 Finance | 2026-09-22 | Bank change workflow, import setting | https://learn.microsoft.com/en-us/dynamics365/finance/accounts-payable/vendor-bank-account-workflow |
| S32 | V (preview) | SAP note 3557252, Cloud Public Edition | ns | Dual control; orders still allowed | https://userapps.support.sap.com/sap/support/knowledge/en/3557252 |
| S33 | V (code) | Odoo 19.0 | branch at read date | Trusted accounts | https://raw.githubusercontent.com/odoo/odoo/19.0/addons/account/models/res_partner_bank.py |
| S34 | V | Oracle Fusion 25D | ns | Account validation and limits | https://docs.oracle.com/en/cloud/saas/readiness/erp/25d/fins25d/25D-fin-wn-f41051.htm |
| S35 | V (preview) | SAP note 3479777, S/4HANA | ns | Dual control not working in BP | https://userapps.support.sap.com/sap/support/knowledge/en/3479777 |
| S36 | V (preview) | SAP note 3454890, S/4HANA | ns | IBAN change not displayed | https://userapps.support.sap.com/sap/support/knowledge/en/3454890 |
| S37 | V | TallyPrime 6.0 or later | 2026-11-21 | e-Payments loop | https://help.tallysolutions.com/e-payments-tally/ |
| S38 | V | Oracle Fusion 26B | ns | Payment approval | https://docs.oracle.com/en/cloud/saas/financials/26b/fappp/how-payment-approval-is-processed.html |
| S39 | V | Dynamics 365 | 2026-03-11 | Disallow approval by submitter | https://learn.microsoft.com/en-us/dynamics365/fin-ops-core/fin-ops/organization-administration/configure-approval-process-workflow |
| S40 | V | Dynamics 365 Finance | 2026-07-20 | Import checks, differences, no undo | https://learn.microsoft.com/en-us/dynamics365/finance/cash-bank-management/reconcile-bank-statements-advanced-bank-reconciliation |
| S41 | V | Business Central | 2026-06-17 | Requester who is approver | https://learn.microsoft.com/en-us/dynamics365/business-central/across-how-to-set-up-approval-users |
| S42 | C | Sage X3 support blog | 2023-07-31 | Invoice holds | https://communityhub.sage.com/sage-global-solutions/sage_x3/b/sageerp_x3_product_support_blog/posts/how-to-place-an-invoice-on-hold |
| S43 | I | Cooley summary of COSO 2006 | 2006 | Small-company controls | https://www.cooley.com/news/insight/2006/new-coso-guidance-for-smaller-companies |
| S44 | V | Oracle Fusion 26B contents list | ns | Stop payment, positive pay | https://docs.oracle.com/en/cloud/saas/financials/26b/fappp/toc.htm |
| S45 | V | TallyPrime 6.0 or later | 2026-11-21 | Connected banks | https://help.tallysolutions.com/connected-banking/ |
| S46 | I | GhIPSS | ns | Direct credit speeds | https://ghipss.net/our-services/bulk-payments/automated-clearing-house-direct-credit-ach-dc/ |
| S47 | I | GhIPSS | ns | Instant Pay | https://ghipss.net/our-services/real-time-payments/ghipss-instant-pay-gip/ |
| S48 | I | Bank of Ghana payment report 2025 | 2025 data | Cheque and transfer use | https://www.bog.gov.gh/wp-content/uploads/2026/08/Payment-Systems-Annual-Report-2025.pdf |
| S49 | I | Ghana News Agency | 2026-11-28 | Mobile-money limits | https://gna.org.gh/2026/11/momo-introduces-monthly-transaction-limits-for-kyc-customers/ |
| S50 | V | Dynamics 365 Finance | 2026-05-28 | Statement formats | https://learn.microsoft.com/en-us/dynamics365/finance/cash-bank-management/advanced-bank-reconciliation-overview |
| S51 | V | TallyPrime 6.0 or later | 2026-11-21 | Bank reconciliation | https://help.tallysolutions.com/bank-reconciliation-tally/ |
| S52 | V | TallyPrime 6.0 release notes | ns | Exact and possible matches | https://help.tallysolutions.com/tally-prime/release-notes-tallyprime-6/ |
| S53 | V | Business Central | 2026-12-08 | Match details, difference limit | https://learn.microsoft.com/en-us/dynamics365/business-central/bank-how-reconcile-bank-accounts-separately |
| S54 | V | Dynamics 365 Finance | 2026-07-14 | First match by default | https://learn.microsoft.com/en-us/dynamics365/finance/cash-bank-management/set-up-bank-reconciliation-matching-rules |
| S55 | V | Odoo 19 (18 says the same on journals) | ns | Payments without journal entry | https://www.odoo.com/documentation/19.0/applications/finance/accounting/payments.html |
| S56 | I | ERPNext issue 46725, open | 2025-03-25 | Auto-match report | https://github.com/frappe/erpnext/issues/46725 |
| S57 | V (code) | ERPNext develop | branch at read date | Current auto-match conditions | https://raw.githubusercontent.com/frappe/erpnext/develop/erpnext/accounts/doctype/bank_reconciliation_tool/bank_reconciliation_tool.py |
| S58 | I | ERPNext issue 54932, open | 2026-05-14 | Audit log gap | https://github.com/frappe/erpnext/issues/54932 |
| S59 | V | Dynamics 365 Finance | 2026-12-16 | Cash forecast | https://learn.microsoft.com/en-us/dynamics365/finance/cash-bank-management/cash-flow-forecasting |
| S60 | I | IAS 21 (2026 issued) | 2026 | Currency rules | https://www.ifrs.org/content/dam/ifrs/publications/html-standards/english/2026/issued/ias21.html |
| S61 | V | Dynamics 365 Finance | 2026-07-22 | Revaluation | https://learn.microsoft.com/en-us/dynamics365/finance/cash-bank-management/foreign-currency-revaluation-accounts-payable-accounts-receivable |
| S62 | V | Business Central | 2026-06-16 | Unrealised and realised | https://learn.microsoft.com/en-us/dynamics365/business-central/finance-how-update-currencies |
| S63 | V | Odoo 19 | ns | Automatic exchange entries | https://www.odoo.com/documentation/19.0/applications/finance/accounting/get_started/multi_currency.html |
| S64 | V | TallyPrime | 2026-11-24 | Manual forex journal | https://help.tallysolutions.com/account-for-forex-gain-or-loss/ |
| S65 | I | ERPNext issue 71867, open | 2026-12-15 | Double or missed gain | https://github.com/frappe/erpnext/issues/71867 |
| S66 | I | ERPNext issue 70075, open | 2026-11-29 | Unbalanced exchange journal | https://github.com/frappe/erpnext/issues/70075 |
| S67 | I | Bank of Ghana | 2026-12-23 | Daily rates | https://www.bog.gov.gh/treasury-and-the-markets/daily-interbank-fx-rates/ |
| S68 | I | MyJoyOnline quoting the central bank | 2024-09-26 | Weighted median method | https://www.myjoyonline.com/bog-introduces-new-methodology-for-computing-fx-market-reference-rate/ |
| S69 | V | Dynamics 365 Finance | 2026-01-13 | Rate providers | https://learn.microsoft.com/en-us/dynamics365/finance/general-ledger/import-currency-exchange-rates |
| S70 | V | Oracle Fusion 26B | ns | Payables agent | https://docs.oracle.com/en/cloud/saas/readiness/erp/26b/fins26b/26B-fin-wn-f43769.htm |

ERPNext issues were read through GitHub's public interface; status is as of 2026-12-23. The proof-test targets are proposals by this study, not vendor or industry figures.
