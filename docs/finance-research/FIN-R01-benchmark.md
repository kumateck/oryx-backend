# FIN-R01 — Financial module benchmark

Date: 2026-12-23. Status: research prepared for review. No accounting policy is approved, no product is selected and no implementation is released. Tally remains the financial system of record. [FIN-D001](FIN-D001-protected-fg-costing.md) is unchanged.

**Question.** Which product does each part of finance best, where does each one fail, and what should ORYX do so that it becomes the first choice for pharmaceutical manufacturers?

## 1. Short answer

1. **No product is best at everything.** Each area has a different leader. ORYX should copy the best principle in each area, not one product.
2. **The most common flaw is not a missing feature.** Controls exist but are optional, or can be bypassed by an import, a manual change or an administrator.
3. **ORYX's best opening is quality and batch data.** It already holds batch, quarantine, QA decision, dispatch and import facts. Finance built on them can answer questions that need several modules or add-ons elsewhere.
4. **ORYX does not lead in finance today.** It has no posted ledger. Every lead below is a design opportunity until its test passes.
5. **Winning order:** match the basics accountants expect, make controls impossible to bypass, then add the pharmaceutical features.

## 2. Method and evidence

Five studies cover the area. Each annex has its sources, page dates and versions.

| Annex | Area |
|---|---|
| [A](FIN-R01-A-inventory-costing.md) | Inventory value, landed cost, batch cost, quality-related losses |
| [B](FIN-R01-B-payables-treasury.md) | Purchase-to-pay, bank, treasury, foreign currency |
| [C](FIN-R01-C-receivables-revenue.md) | Order-to-cash, credit control, returns, rebates |
| [D](FIN-R01-D-ledger-close-controls.md) | Ledger, close, controls, reports, assisted automation |
| [E](FIN-R01-E-tax-market-migration.md) | Ghana tax, rival products, Tally migration, GxP boundary |

Evidence labels: **V** vendor page opened; **I** independent source opened; **C** community, reseller, press or competitor page opened; **U** seen in search results only.

Rules used:

- A documented limit, an open bug report and a fixed bug are different things. Fixed bugs are not used against a product.
- "No evidence found" does not mean the product lacks the feature.
- No product was run. No 1–5 scores are given, because public pages cannot support a fair score.
- Claims marked † in section 3 were read a second time at the source while this comparison was written. Other claims rest on one reading recorded in the annex.

## 3. Best of each product, its flaw, and the ORYX answer

| ID | Area | Take the principle from | Flaw or limit to avoid | ORYX rule | Decisive test |
|---|---|---|---|---|---|
| R01-C01 | Ledger | SAP: one journal shared by finance and controlling | Oracle and D365 keep subledgers that are transferred later, so entries can be left behind (V) | Write the subledger item and its journal in one database transaction. Keep the operational records separate | Stop the worker at every step of 10,000 postings: no item without its journal |
| R01-C02 | Late import cost | Oracle actual cost: late charges follow the material into work orders, transfers and sales † | Oracle average cost expenses the consumed share †. Sage X3 can ignore some closed-period adjustments without listing them in the log † | Follow the batch chain: raw stock, WIP, finished goods, cost of sales, quality loss. Post in the open period. Never skip silently | Annex A test T5: 1,000 splits 300 / 200 / 150 / 300 / 50, before and after a transfer |
| R01-C03 | Month-end costing | Business Central: late costs move to the next open period † | D365 inventory close can take from minutes to several hours †. Odoo 20 WIP entries are manual and not tied to order progress † | Cost each event as it happens. Month end checks the result instead of calculating it | A stopped run restarts and gives the same result |
| R01-C04 | Quality losses | SAP: lowest-value procedures. D365: batch blocking | No opened page showed a reject, expiry or recall decision leading to a proposed accounting entry | Each quality decision proposes an entry with evidence. Finance approves. Finance never changes quality status | Quarantine → rejected → destroyed records one loss, not two |
| R01-C05 | Invoice matching | Oracle: four-way match using accepted quantity †. SAP: invoice block until the inspection decision † | SAP notes report blocks not applied and not released †; cause and fix status are not public. An empty Oracle tolerance allows unlimited variance † | Pay only the quantity QA accepted, by batch. The QA decision itself releases the hold. An empty tolerance means zero | 30 receipts with part acceptance and late rejection: nothing payable above the accepted quantity without a named exception |
| R01-C06 | Supplier bank changes | D365: approval workflow, old value stays live until approved | An import setting can allow changes without approval †. Oracle's account check is informational and does not stop payment † | One controlled route for screen, import and API. A call-back, a second person and a waiting period | 20 attack attempts: no payment to an unapproved account |
| R01-C07 | Payment approval | Oracle: every payment run stops for approval when enabled | Business Central automatically approves a requester who is also an approver †. **ORYX today:** a named recorder can approve their own payment | The recorder cannot approve. A small firm may use a named, limited, dated exception reviewed by an outsider; a large one gets no exception | Try 12 conflicting role pairs, delegation and administrator |
| R01-C08 | Bank matching | D365: statement checks. Tally: payment file and return file | D365 takes the first match by default; a setting can require manual matching †. Odoo 19 creates no journal for a payment when no outstanding account is set † | Match automatically only when there is one candidate. Post released payments to "in transit" | 1,000 lines with 60 look-alike pairs: no wrong match |
| R01-C09 | Foreign currency | Oracle: a missing rate stops the payment run | TallyPrime shows an unadjusted difference until the user records a journal †. ERPNext has open reports of double, missed and unbalanced exchange entries † | A missing rate stops posting. Each rate has a source, type, date and approver. Advances keep their own rates | 50 scenarios against an independent calculation: zero difference |
| R01-C10 | Credit control | D365: rules, hold list, reasons and release workflow | NetSuite warns at fulfilment but does not block †. D365 blocking rules cover sales orders only † | One open item per legal invoice. Check exposure at order approval and again just before dispatch | An invoice becomes overdue after order approval: dispatch is held |
| R01-C11 | Returns, recall and correction | Business Central: linked credit memo and replacement. Marg: expiry-return entry | Business Central's shortcut stops once an invoice is part-paid †. Odoo 20 has open reports of zero cost on full returns †. An SAP note reports revenue not reduced on a return † | One guided correction, also after payment. Original cost returns only for goods QA accepts. A recall lists its money effect on day one | Mock recall of a batch on 30 invoices: exposure equals the credits finally issued |
| R01-C12 | Bonus goods and rebates | D365: provision, actual and write-off kept separate | D365 cannot provision a deal paid in goods † | Accrue bonus goods owed. Every zero-price line has a finance reason. The packing list does not change | "Buy 10, get 1 later" across a month end |
| R01-C13 | Reconciliation and close | D365: scheduled reconciliation. NetSuite: tasks created from real pending work | D365's page covers payables, receivables, tax and bank, and does not list inventory †; an exception could show as addressed although its journal was never posted (Microsoft says release 10.0.46 improved this) † | Reconcile inventory, GRNI, WIP and finished goods too. A task turns green only on proof, and red again after a late change | 100 planted differences: all found, none closed falsely |
| R01-C14 | Period control | Odoo: irreversible hard lock †. IFS: "finally closed" | NetSuite reopens all later closed periods with the one reopened †. Oracle's strict close is optional † | Strict close on by default. Reopening needs a reason, a second person, a scope and an expiry. Later periods stay closed | 1,000 postings race a close: none lands in the closed period |
| R01-C15 | History and audit trail | D365: saved reports keep their top-level balances. Tally Edit Log edition: log cannot be disabled † | D365 drill-down uses current data and may differ from the saved report †. In ordinary TallyPrime the log can be disabled and then erased by a repair †. Tally can renumber later vouchers † | Store effective date and recorded date. Posted lines and numbers never change, with no setting to allow it | Re-run a signed-off month after 200 late entries: identical at every level |
| R01-C16 | Tax | Oracle: tax rules in separate steps. Business Central: partly deductible VAT | Business Central uses a set percentage. NetSuite lists only basic, non-industry rates for Ghana † | Dated rules with a legal source. Work out recovery each month from actual taxable and exempt sales | Annex E topic 2, including the 5% and 95% cut-offs |
| R01-C17 | Assisted automation | D365 design: own identity, limits, reasons and undo | Several features are preview, restricted or need long history | Rules first. Assistance may find, explain and draft. It may not post, approve, clear or close | Works fully when switched off; no entry posted without a person |
| R01-C18 | Daily use | Tally: fast keyboard entry (judgement, not tested) | Larger products need heavy setup (judgement) | Full keyboard entry, paste from Excel with row errors, "what blocks my close" page | Five accountants time 10 common tasks in both |

## 4. The flaws that repeat

| Pattern | Seen in | ORYX principle |
|---|---|---|
| Control is a setting that someone can leave off | Oracle strict close, Odoo hash chain, ERPNext immutable ledger, ordinary Tally edit log | Core controls have no off switch |
| Side routes skip the control | D365 bank-detail import, manual "paid" status in Tally, unlinked return credits | The same check on screen, import and API |
| The system warns and continues | NetSuite fulfilment, Tally and Odoo credit limits | Hold, and give a named person a recorded way to release |
| Finance learns late | Batch transfer, month-end cost runs, manual WIP | Post each event once, as it is approved |
| Old figures cannot be reproduced | D365 drill-down, voucher renumbering | Two dates on every fact |

**ORYX has some of the same flaws now.** Direct "mark paid" routes, own-payment approval, edits after payment and customer invoices missing from ageing are recorded in [FIN-REVIEW-01](FIN-REVIEW-01-corrections.md), FIN-R04 and FIN-R05. They must be closed before any claim of leadership.

## 5. Where ORYX can lead

In order of value to a pharmaceutical manufacturer:

1. **Pay only for what QA accepted, by batch** (C05).
2. **Quality decisions with a money value:** reject, expiry, rework and recall (C04, C11).
3. **One trace** from customer invoice to batch, material lot, supplier invoice and journal (C01, C02).
4. **True batch profit:** price less rebates, bonus goods, returns, full batch cost and freight. The protected materials-only cost and the full accounting cost stay separate and are reconciled, never mixed.
5. **Daily proof that stock equals the ledger**, by batch and by stock state (C13).
6. **Ghana medicine tax as a core package** (C16).
7. **One import file** from pro forma, declaration and advances to clearing, QA decision, claim and bank settlement.
8. **On-site operation** when the internet is down, with an honest E-VAT outage record.

**Limits of this claim.** SAP and Oracle already do parts of items 1, 2 and 3. No opened page showed medicine batches, Ghana tax and on-site running together natively, but vendor demonstrations must test that.

## 6. Where ORYX will not lead soon

- Group consolidation, many country tax packs and deep treasury.
- Direct bank connections. Start with bank files and return files.
- US-style chargebacks and global tender pricing.
- Automation trained on long history. ORYX has no finance history.
- Proven volume, audited reference customers and a large pool of trained accountants.
- Tally's price and familiarity.

Do not promise these. "Number one" should first mean number one for medicine manufacturers in Ghana, starting with a large one, then nearby markets.

## 7. Product by product

| Product | Best at | Main caution for this customer |
|---|---|---|
| SAP S/4HANA | One journal; quality-linked invoice block; depth of costing | Realistic at this customer's size. Cost and long projects (judgement). Some support notes show quality, return and credit links failing in certain cases |
| Oracle Fusion | Late cost, tax rules, four-way match, payment runs | Important controls are optional |
| Dynamics 365 Finance | Credit control, supplier bank workflow, reconciliation workspace | Inventory close time; reconciliation page does not list inventory |
| NetSuite | Close checklist, multiple books | Credit warning only at fulfilment; reopening affects later periods; cloud only (not checked here) |
| Business Central | Late-cost forwarding, linked corrections; Ghana available through a partner † | Pharmaceutical and Ghana depth depend on partners |
| Sage X3 | Pre-close report, lot cost option | Thin public evidence; some late adjustments skipped |
| Odoo | Simple use, hard lock, low entry cost | No Ghana package in its own list †; manual WIP; open return-cost reports |
| ERPNext | Open code, stock check at close | Several open accounting reports; depends on version |
| TallyPrime | Familiar, fast, works offline; the migration baseline | Controls depend on edition and settings |
| Acumatica | Period states, anomaly detection | Late cost can go to a variance account (C) |
| IFS, Infor | Period control (IFS) | Little public finance detail found; Infor M3 documentation was unavailable |
| BatchMaster, Aptean, QAD | Formula, lot trace, regulated-industry fit | Finance detail not found, or supplied by another product |
| Marg ERP | Medicine trade and expiry returns | Little evidence of manufacturing finance or Ghana use |
| Model N, Vistex | Pharmaceutical rebates and chargebacks | Specialist tools, not an ERP |

**Likely real shortlist (judgement).** For a large Ghana manufacturer, which is the first customer: SAP S/4HANA, Oracle, Dynamics 365, Sage X3, or staying with Tally and spreadsheets. For smaller ones: Business Central, Odoo with add-ons, and SAP Business One.

## 8. Ghana findings that change the design

Read in the scanned VAT Act 2025 (Act 1151) and GRA guideline. A tax adviser must confirm all of them. Details and seven source conflicts are in [Annex E](FIN-R01-E-tax-market-migration.md).

1. **A supply of pharmaceuticals in Ghana is exempt** (First Schedule, para 12) †. The Act defines these as essential drugs in HS Chapter 30, so each product needs classifying.
2. **Zero rating takes priority over exemption** (s.35(2)) †. Exports with proof can therefore recover input tax that local exempt sales cannot.
3. **Input tax on exempt sales is not deductible** (s.49(3)) †. It becomes a cost. It must not silently enter the protected cost reports.
4. **Shared input tax is apportioned** (s.52) †. Taxable share below 5%: nothing is deductible. Above 95%: all is.
5. **Input tax expires after six months** (s.49(4)) †.
6. **Tax invoices for taxable supplies need a certified system linked to GRA** (s.43) †. An outage must be reported and fixed within 24 hours. Whether exempt medicine sales must, or may, use it is **not settled**. This decides whether the protected invoice layout needs an exception (RV01-D03).
7. **VAT withholding:** 7% withheld, 8% plus levies paid to the supplier, certificate issued † (guideline s.12.1). This supports RV01-C07.
8. **Import advances:** a 2024 Bank of Ghana notice sets US$200,000 per transaction and a 90-day document deadline (180 days for capital goods) †. Check that no later notice replaces it.

## 9. Recommended order

This follows FIN-REVIEW-01 section 5 and adds the benchmark results. It is a proposal.

1. **Decide:** accounting framework, cost formula, tax classification, payment self-approval, and who signs.
2. **Close today's gaps:** one open item per invoice, a payee per charge, no direct "paid" routes, no edits after payment.
3. **Foundation:** ledger, periods, permanent history, two dates, posting rules (C01, C14, C15).
4. **Cash and obligations:** payables, QA match, bank details, payments, bank, receivables, tax (C05–C10, C16).
5. **Stock value:** landed cost, WIP, batch cost, quality losses (C02–C04).
6. **Pharmaceutical lead:** recall value, bonus goods, true batch profit (C11, C12).
7. **Prove:** two month-ends beside Tally, with every difference explained, before cutover.

One case supports step 7. A University of Sheffield report on Birmingham City Council describes a go-live without parallel testing, no initial audit trail and more than 70,000 transaction errors needing manual work †. A US generic medicine maker also reported a material weakness after its go-live, with inventory costing not fully working (I, [Annex E](FIN-R01-E-tax-market-migration.md) section 6).

## 10. Inputs to the other workstreams

| Workstream | Take from here |
|---|---|
| FIN-R04 | C05–C07; duplicate-invoice rules; supplier claim on QA rejection |
| FIN-R05 | C10–C12; dated transfer of control per dispatch line and batch |
| FIN-R06 | C02, C03; estimate, actual and variance per charge |
| FIN-R07 | C04; normal capacity, normal loss, rework, potency |
| FIN-R08 | C08, C09; cheque register, bank return files, mobile money, 13-week forecast |
| FIN-R09 | C16; section 8 and conflicts K1–K7 |
| FIN-R10 | Budget commitments that release once; asset register equal to ledger. **Payroll products were not studied** |
| FIN-R11 | C13–C15, C17; IFRS 18 from 1 January 2027, if full IFRS applies |
| FIN-R12 | Annex E section 4: XML export, bill and batch detail, edit history that cannot be exported |

## 11. Questions that need people

**Owner**
- May a recorder approve their own payment? Recommendation: no, and no exception at this customer's size (RV01-D01).
- Answered 2026-12-23: the first customer is a large manufacturer that deals in USD. See [FIN-PLAN-01](FIN-PLAN-01-first-release.md).

**Accountant**
- Full IFRS or IFRS for SMEs? This decides expected credit loss and IFRS 18.
- Which cost formula? IAS 2 says specific identification is inappropriate for large numbers of interchangeable items †, so batch **tracing** does not automatically mean batch **valuation**.
- When does control of goods pass: dispatch, signed delivery or acceptance?

**Tax adviser**
- Which products and inputs are exempt? Do exempt invoices go through E-VAT?

**Customer**
- Tally version, edition, split history and a sample XML export.
- Banks and file formats, export share, contract terms for expired goods, bonus deals and rebates.

**Vendor demonstrations:** ask each shortlisted vendor to run the tests for C02, C04, C05 and C11 live, and the Ghana partners to show an E-VAT invoice, an outage and a partial return.

## 12. Earlier claims corrected

| Claim | Result |
|---|---|
| ERPNext's closing voucher does not lock the period | Wrong for v15 and v16: the code refuses earlier-dated entries |
| ERPNext issues 65885, 66074 and 67757 are current costing flaws | Closed as fixed †. Do not use |
| SAP parallel accounting excludes product cost by period | Not confirmed and possibly outdated. Do not use |
| SAP Business One note 3768155 shows wrong batch issue cost | It concerns the standard cost update only |
| Tally renumbers vouchers after a deletion | Only with automatic numbering set to "Renumber Vouchers", the default for new and migrated companies † |
| Odoo lock dates allow exceptions | True for the softer locks, not for the hard lock † |

## 13. Limits

- Public documents only. No product was run, no vendor was contacted and no licence price was negotiated.
- Some SAP notes show only the symptom. Several sites refused access; each annex lists them.
- The Ghana Act and guideline are scans read by text recognition, with key pages checked by eye. Check wording against the originals before building a rule.
- Vendor products change. Repeat any deciding claim before a sales or selection decision.
- Test targets are proposals, not industry figures. None has been run.
- Not covered: payroll products, letters of credit, the accounting framework used in francophone West Africa, and detailed licence cost.
