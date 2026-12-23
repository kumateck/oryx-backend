# FIN-R01-E — Tax and localisation, market position, Tally migration and adoption

> Annex to [FIN-R01 benchmark](FIN-R01-benchmark.md). Read that document first; where the two differ, it takes precedence. Research only: no policy is approved and no implementation is released.

Research date: 2026-12-23. Design research only. Not tax, legal or accounting advice. No rate here is approved for use in ORYX.

**Labels.** V = vendor page opened. I = independent source opened (law, regulator, Big Four, audit body, SEC filing, university). C = community, reseller, competitor or press, opened. U = search result only, not opened.
"Inference" marks my own reasoning. Links are in section 7, shown as [n].

**How the scanned law was read.** The Act, the VAT guideline and the 2024 tax-invoice guideline are image PDFs on GRA's site. I read them by local text recognition. I checked section 52, the Fifth Schedule, First Schedule paragraph 12 and key guideline pages by eye. Other section references come from the recognised text, so check wording against the original before coding.

---

## 1. Ghana rules that the design must handle

### 1.1 What the sources say

| Subject | Position found | Evidence |
|---|---|---|
| Legal base | Act 1151 replaced Act 870 from 1 January 2026. Old regulations stay in force where they do not conflict. New VAT regulations are planned for 2027 | I [1][3][5] |
| Rate | VAT 15%, NHIL 2.5%, GETFund 2.5%, all on the same value: 20% in total for a domestic supply | I [2][4] |
| COVID levy | Abolished. GRA tells users to ignore the old invoice field | I [2][4] |
| NHIL and GETFund as input tax | Now deductible | I [4][3] |
| Imports | The import value includes duties and taxes "other than the Tax". EY reads this as levies still cascading at the port | I [1 s.45][3] |
| Medicines | A supply of pharmaceuticals in Ghana is **exempt**. "Pharmaceuticals" means essential drugs in HS Chapter 30 (2022) | I [1 Sch.1 para 12, s.72] |
| APIs and inputs | Supply or import of active ingredients and **selected** inputs is exempt when prescribed by the Minister. Selected imported drugs likewise | I [1 Sch.1 para 12] |
| Machinery | Machinery and parts specifically designed for manufacturing are exempt. Whether a given pharma machine qualifies needs advice | I [1 Sch.1 para 14] |
| Exports | Exported goods are zero-rated, with proof. A supply that is zero-rated is **not** an exempt supply, so zero rating wins | I [1 s.35(2), s.36, Sch.2] |
| Input tax on exempt sales | Not deductible | I [1 s.49(3)] |
| Mixed supplies | Direct attribution first. The rest: A × B/C (unattributed input tax × taxable supplies ÷ all supplies) | I [1 s.52, Sch.5] |
| Cliff edges | Taxable share below 5%: no deduction. Above 95%: full deduction. GRA may approve another method | I [1 s.52(3),(4)] |
| Time limit | Input tax deduction expires six months after it accrued. It can be taken once only | I [1 s.49(4)][2] |
| VAT withholding | Appointed agents withhold **7% of the taxable value**, issue a certificate, file and pay by the 15th of the next month. Failure to withhold and remit carries a 30% penalty | I [1 s.56-57][2] |
| Exemption from VAT withholding | Possible on application, for a good tax record | I [1 s.58][2] |
| Income tax withholding, residents | Goods 3%, works 5%, services 7.5%, above GHS 2,000 | I [6][7] |
| Income tax withholding, non-residents | 20% on goods, works or services | I [6][7] |
| Raw material import relief | Registered manufacturers in good standing with the industry association. The register now updates every six months (1 January, 1 July) | I [1 Sch.3 para 8][2] |
| VAT registration threshold | GHS 750,000. Act 1177 (2026) extended it to services | I [8] |
| Returns | Due by the last working day of the next month (Act). The guideline says "last day" | I [1 s.59][2] |
| Expense evidence | Since 1 April 2024 an expense may be disallowed for income tax without a GRA tax invoice, except for exempt supplies, payroll, imports and similar | I [9] |
| Records | Minimum six years, then destruction only with written permission. The 2024 guideline also says accounting software "shall be one that is approved" | I [10 §13] |

### 1.2 Electronic VAT invoicing (E-VAT)

- **Who is in scope.** By law, every taxable person must issue tax invoices through a certified invoicing system that is integrated with GRA (I [1 s.43]). GRA's guideline covers all VAT-registered taxpayers (I [10]).
- **Actual rollout is phased.** GRA selects taxpayers, or they may ask. Press reported just over 3,000 businesses live in June 2025 and more than 5,000 preparing (C [11]). A trade site reported an extension to "Tier-2" medium firms from 1 November 2026 but said GRA had not confirmed it (C [12]).
- **Routes.** (a) Integrate your own ERP or point-of-sale system. (b) Use GRA's free desktop, Android, web or one-off portal software (I [10 §9]).
- **Onboarding an ERP.** Form, relationship manager, API documents from GRA, integration, testing, GRA sign-off, go-live. GRA estimates one month (I [10 §10, §16]). Approval is described **per taxpayer's integrated system**. In December 2023 Deloitte said an accreditation scheme for third-party software was still being designed (I [13]). I found no later evidence that a vendor-wide certificate exists.
- **Offline.** If the taxpayer's system is offline or cannot be reached, the taxpayer must tell GRA and restore it within 24 hours (I [1 s.43(10)]). Transactions made offline are uploaded when the link returns (I [2 §8]). GRA's web page says receipts can be produced offline for up to 24 hours using a signature key (I [14]).
- **Upgrades.** GRA wants 24 hours' notice before an invoicing system is upgraded, or antivirus installed (I [2 §8]).
- **Access.** The 2024 guideline says the system must give GRA automated access to its logs, by direct database connection or files (I [10 §18]).
- **Penalty.** Up to 50,000 currency points (one point is one Ghana cedi) or three times the tax, whichever is higher, for failing to issue through, integrate or reconnect the system (I [1 s.66]).
- **One invoice per supply.** Only one tax invoice or receipt may be issued for each taxable supply (I [1 s.43(7)]).

### 1.3 Conflicts recorded, not resolved

| ID | Conflict | Why it matters |
|---|---|---|
| K1 | An older GRA page says the supplier receives the remaining **5.5%** of VAT and cites Act 870 [15]. The December 2025 guideline says **8%** [2]. The Act says 7% withheld [1] | The newer official text supports 7% and 8%. This supports the earlier arithmetic in RV01-C07. The adviser should still confirm |
| K2 | For imported services used in mixed supplies, the guideline **text** defines the divisor as taxable supplies. Its **worked example** divides by total supplies [2 §10.3]. The Act's input tax formula uses all supplies [1 Sch.5] | The text version gives a different, larger tax bill |
| K3 | For returned goods the 2024 E-VAT guideline says to cancel, reissue and give a tax **debit** note [10 §12]. The Act requires a tax **credit** note when output tax was overstated [1 s.46(6)] | Affects sales returns and the protected credit note process |
| K4 | The Act: tell GRA and restore within 24 hours. GRA page: offline receipts for up to 24 hours. A 2025 press report: invoices within 48 hours [16] | Decides how long ORYX may run disconnected |
| K5 | GRA's page states the GHS 2,000 withholding threshold **per year** [7]. PwC only says "exceeding GHS 2,000" [6] | Needs cumulative tracking per supplier if annual |
| K6 | GRA's exemption page still cites Act 870 [17] | Use the Act's schedule, not the page |
| K7 | The 2025 guideline says services have no registration threshold. Act 1177 later added one [2][8] | The guideline is out of date on this point |

**Not found:** the current prescribed list of exempt APIs and inputs under Act 1151. The 2017 list (L.I. 2255) covered 552 APIs, manufacturing inputs and packaging, and 483 imported products, with relief applied for company by company (I [18]). Whether that list still applies in full must be confirmed.

### 1.4 What this means for a medicine manufacturer (inference)

1. Local sales of essential medicines carry no VAT, so input VAT on related purchases becomes a **cost**.
2. Exports to other West African markets are zero-rated, so the matching input VAT is recoverable.
3. The export share therefore changes the recovery rate, and the 5% line is a real cliff.
4. Many buyers and most suppliers are in the VAT system, so withholding, certificates and the six-month clock still matter even when sales are exempt.
5. An exempt sale is not a "taxable supply", and section 43(6) limits tax invoices to the circumstances in section 43, so whether an exempt sale must, or may, pass through E-VAT is unclear. This is the most important question for the invoice layout.

---

## 2. Findings by topic

| # | Topic | Best approach seen, and which product | Evidence | Documented weakness or limit | What ORYX should do | How to prove ORYX is better |
|---|---|---|---|---|---|---|
| 1 | Tax rules as dated data | **Oracle Fusion**: separate steps for applicability, registration, status, rate, taxable basis, calculation and recovery. **Dynamics 365**: versioned tax features chosen per legal entity | V [19]; V [20] | Oracle's design needs heavy setup (inference). Dynamics' list of supported countries does not include Ghana, but Microsoft says other countries can use the global features. Design limit, not a defect [20] | Store each levy as its own component with dates, base, legal reference and approver. Never hardcode a rate | Load the 2025 and 2026 rules. Replay invoices dated 31 Dec 2025 and 1 Jan 2026. Every component matches an adviser's answer. A rate change needs no software release |
| 2 | Partial input tax recovery | **Business Central**: a percentage of VAT can be non-deductible and can be added to item, asset or project cost | V [21] | The percentage is a fixed setup value. It cannot be combined with unrealized VAT, and cannot be turned off once enabled. Vendor-documented limits [21] | Tag each input tax line as taxable, exempt or shared. Run A × B/C each period. Apply the 5% and 95% rules. Post the lost part to a separate statutory cost, **not** to the protected cost report (FIN-D001) | Shared input tax 50,000, taxable 400,000, exempt 600,000: recover 20,000, cost 30,000. Also test 4.99%, 5%, 95% and 95.01%. Protected report is unchanged |
| 3 | Exempt, zero-rated or taxable by product and destination | **Oracle**: rules use place, party and product [19]. ERPNext and Odoo use templates or fiscal positions (U) | V [19] | **NetSuite** lists Ghana for monthly rate updates, but says the rates are basic and not industry-specific. Ghana is not on its country-feature list [22][23]. This is a gap for medicines, not a defect | Decide by HS code, essential-drug status, destination and proof of export. Keep the reason on each line. Block "exempt" with no evidence | One product sold locally and exported in one month: exempt and zero-rated lines, both with reasons. The export with missing customs proof appears on an exception list |
| 4 | Withholding: two regimes at once | **Oracle Fusion Tax**: invoice or payment timing, item exceptions, period thresholds and rate schedules | V [24] | Oracle directs basic needs to Payables and complex needs to Tax, so there are two setup paths [24]. Odoo's opened page models withholding as a negative tax and does not describe a payment-time option [25] | Keep income tax withholding and VAT withholding as separate records, bases, certificates and due dates. Track certificates **received** from customers as an asset | Taxable value 100,000 + VAT 15,000 + levies 5,000: withhold 7,000 and pay 113,000 before income tax withholding. Certificates issued, received and remitted reconcile to the ledger |
| 5 | Input tax expiry and invoice evidence | No evidence found of a Ghana six-month warning in any product opened | None | No conclusion about absence | Show an ageing list of unclaimed input tax. Warn at 90, 120 and 150 days. Record GRA invoice number and QR check on supplier invoices. Flag expenses at risk of being disallowed | Seed 100 supplier invoices of different ages. All claims near expiry are listed. No tax is claimed twice or after six months |
| 6 | E-VAT connection and outages | **SAP** offers a document framework with status monitoring and partner-built scenarios (U: SAP pages could not be opened). A reseller's **Odoo** module queues sending in the background and does not auto-retry business rejections | C [26] | That module is built to order and claims no GRA certification [26]. Older E-VAT add-ons may predate the 2026 rules (inference) | Separate "posted", "sent", "accepted" and "rejected". Queue, sign and upload later. Show the offline clock. Log each request and reply. Notify GRA contacts by checklist, not automatically | Cut the link for 30 hours in the GRA test system. No lost, duplicate or renumbered invoice. The alert shows before hour 24. Totals match GRA's record |
| 7 | Evidence of Ghana support | **Business Central**: Ghana is available online with a **partner** localisation, hosted from South Africa | V [27] | Partner quality and E-VAT cover are not stated by Microsoft [27]. **Odoo 20**: Ghana is not in its own country package list, though many African countries are [28] | Make Ghana a core, tested package owned by ORYX. Publish the legal source and date for each rule | An independent adviser signs a public test pack before each GRA rule date |
| 8 | Tally migration | **Tally** exports masters and vouchers as XML or JSON and answers requests on a local port. Vouchers carry bill and batch allocations | V [29][30][31] | See section 4. The edit history cannot be exported [32] | Build a read-only importer with a reconciliation report before any cutover | Trial balance, bill-level debtors and creditors, stock by batch and bank items all match to 0.01, or each gap is named and signed |
| 9 | Audit trail | **Tally Edit Log edition**: always on, cannot be deleted | V [32] | In the ordinary edition an administrator can turn it off, and repair can erase it. Company feature changes are not tracked. Vendor-documented [32] | Always-on, append-only history, including settings, tax rules and bank details. Give an export for auditors | An administrator tries to switch off, edit or erase history: all attempts fail and are recorded |
| 10 | GxP boundary | **BatchMaster**, **Aptean** and **QAD** sell regulated-industry fit. BatchMaster says it has e-signatures and audit trails aligned with Part 11 | V [33]; Aptean and QAD detail U | "Aligned with" is a vendor claim, not a certificate. Compliance depends on the user's validation | Finance reads approved batch facts and never changes quality status. See section 5 | A finance user cannot change batch status by any route. The boundary document lists every shared field |
| 11 | Deployment and poor connections | **BatchMaster** (own server or cloud) and **Odoo Custom** (self-hosted allowed). **Business Central** still has supported on-site versions | V [33][34][35] | Each Business Central on-site version has about 18 months of support, so upgrades are frequent [35] | Keep on-site hosting on the customer's network. Only E-VAT, rates and backup need the internet | Run a normal day with the internet off. All posting, printing and approvals work |
| 12 | Rollout risk | No vendor is a clear model. Independent cases show what to avoid | I [36][37] | See section 6 | Phase it: shadow run, parallel close, signed cutover | Two month-ends closed in both systems with every difference explained before Tally is stopped |

---

## 3. Competitors a Ghana or West Africa medicine manufacturer may consider

Prices are vendor list prices where opened. They exclude implementation, tax and partner fees. "Not opened" means the page refused access.

| Product | Fit | Deployment | Price model seen | Ghana evidence | Commonly reported or documented failing |
|---|---|---|---|---|---|
| **SAP S/4HANA, Oracle Fusion, Dynamics 365 Finance** | Strongest breadth and control. Realistic for a large manufacturer; likely too heavy for a small plant (inference) | Oracle is cloud only (general knowledge, not checked here). Others vary | Not collected | SAP: pages could not be opened. Oracle: none found. Dynamics: not on the tax country list, global features allowed (V [20]) | High-profile overruns (section 6) |
| **NetSuite** | Mid-size, multi-company | Cloud | Not collected | Rate updates only (V [22][23]) | Needs a steady connection (inference) |
| **Business Central** | Strong mid-size finance. Manufacturing is in Premium. Pharma needs a partner add-on | Cloud or on-site | $80 Essentials, $110 Premium, $8 Team, per user per month, paid yearly (V [38]) | Partner localisation (V [27]) | Depends on partner quality. Limits in row 2 |
| **SAP Business One** | Small and mid-size, often with a pharma add-on | Cloud or on-site (U) | Not found | A 2020-21 list of 50 localisations showed South Africa and not Ghana (U) | Not verified |
| **Sage X3** | Process manufacturing with African resellers | Cloud and on-site, per a reseller (U) | Not found | Ghana payroll changes documented in 2020 (U). No E-VAT evidence found | Community posts call Part 11 validation tricky (U) |
| **Acumatica** | Mid-size | Options offered, not described on the page | By applications and usage, not per user (V [39]) | No evidence found | None verified |
| **Odoo** | Broad and low entry cost | Hosted, Odoo.sh or own server on the Custom plan (V [34]) | Per user per month. Price shown varies by country | No Ghana package in Odoo's list (V [28]). Third-party Ghana modules exist (U) | Relies on small third-party add-ons for Ghana |
| **ERPNext** | Open source, batch stock | Hosted or own server (U) | Free software, paid hosting by site (U) | Only a built-to-order module found (U) | Not verified here |
| **BatchMaster** | Formula and batch specialist | On-site and cloud (V [33]) | Not published on the page | No evidence found | Add-on version relies on another finance product (V [33]) |
| **Aptean (ProcessPro)** | The page targets chemical, nutraceutical and cannabis firms rather than pharma (V [40]) | Not stated | On request (V [40]) | No evidence found | None verified |
| **QAD** | Pharma pages stress lot traceability (V [41]) | Not stated there | Not stated | No evidence found | None verified |
| **Marg ERP** | Low-cost Indian pharma trade software | On-site or hybrid (C [42]) | About ₹8,100 to ₹25,200 one-off plus yearly support (C [42]) | Little support outside India (C [42]) | No quality management module, dated interface (C [42]) |
| **Tally** | Familiar, low cost, works offline. The incumbent | Desktop, with remote options (U) | Page not opened | Old Ghana VAT help exists for Tally.ERP 9 (V [43], thin). No E-VAT connector evidence found | Sections 2 and 4 |
| **Infor, IFS** | Not studied for this market | – | – | No evidence found | – |

**Reading of the market (inference).** For a small or mid-size plant, the likely real shortlist is Tally plus spreadsheets, Business Central or Sage X3 through a partner, Odoo with add-ons, and perhaps SAP Business One. ORYX competes on doing three things together: medicine batches, Ghana tax, and on-site running. None of the pages opened showed one product doing all three natively. That is not proof that none does.

---

## 4. Tally migration

### 4.1 What can be taken out

| Data | Available | Evidence |
|---|---|---|
| Formats | Text, Excel, HTML, JPEG, PDF, XML, JSON. JSON import needs Release 7.0. I recommend XML, because only XML carries closing balances as opening balances (inference from [45]) | V [29][44] |
| Masters | Accounting and inventory masters, with ledger balances | V [29] |
| Vouchers | All, accounting or inventory, for a chosen period. Dependent masters can be included | V [29] |
| Opening balances | Closing balances can be exported as opening balances, **in XML only** | V [45] |
| Bill-wise details | Voucher XML holds bill name, type (new, against, advance, on account) and amount | V [31] |
| Batches | Voucher XML holds godown, batch name, actual and billed quantity, and amount | V [31] |
| Batch dates | Tally tracks manufacturing and expiry dates | V [46] |
| Stock openings | Quantity, rate and value on the stock item | V [31] |
| Live access | Requests to a local port (default 9000) with a company loaded, and database-style access | V [30][47] |

### 4.2 Documented limits and traps

1. **Edit history does not move.** It cannot be exported or printed, and imported vouchers arrive as new entries (V [32]). Keep the old Tally data readable for the legal record period.
2. **Bill detail may be missing.** It exists only where bill-wise tracking was on (V [48]). A search result says earlier bills show as "On Account" if tracking was turned on late (U).
3. **Batch dates and opening batches.** The sample page I opened does not show expiry fields, opening batches or opening bills. Test on a real export.
4. **Default batch names.** Without batches, Tally uses "Primary Batch" and "Main Location" (V [31]). These are placeholders, not real batches.
5. **Splitting company data.** Open orders and cost centre balances are not carried forward. Unreconciled bank items recorded 180 days or more earlier are not carried forward (V [49]). Ask whether the file was ever split, and get the original.
6. **Text encoding.** The restricted setting can turn symbols into question marks (V [45]). Export with the default setting and check the cedi sign.
7. **No security detail** is given on the opened page for the local port (V [47]). Use it only on the server, for a short time.
8. No published size limit was found.

### 4.3 Recommended path

1. Take a full backup and a read-only copy. Record version, edition, split history and features in use.
2. Export masters, then vouchers by month, in XML. Store file hashes.
3. Load into a staging area. Never post directly.
4. Map ledgers, parties and items with a named approver. Match batches to **ORYX** batches, because ORYX is the batch authority.
5. Bring **opening balances and open bills** into the ledger. Keep old vouchers as a searchable archive, not as new postings.
6. Prove: trial balance, debtors and creditors by bill, stock by batch, bank, fixed assets, tax control accounts, unclaimed input tax with original dates, and withholding certificates still to be used.
7. Run both systems for at least two month-ends, then sign the cutover.

Annex 11 also expects migration checks that data keep their value and meaning, where GMP data are involved (I [50 §4.8]).

---

## 5. GxP rules that touch finance

| Rule | Status and content | Meaning for finance |
|---|---|---|
| **21 CFR Part 11** | FDA reads its scope narrowly. It covers electronic records required by other FDA rules, and records relied on for regulated work. Others are generally outside (I [51]). Audit trails must be secure, time-stamped and must not hide earlier entries (I [52]) | Ledgers, tax and payments are normally outside. Write down the decision |
| **21 CFR 211.196** | Distribution records need product, strength, form, consignee, date, quantity and lot number (I [53]) | If an **invoice or dispatch note is the distribution record**, it is in scope |
| **EU Annex 11** | The 2011 version is still the one listed by the Commission (I [54]). It applies to systems used in GMP activities, on a risk basis. It needs a system inventory, interface checks and access control (I [50]) | A shared ERP needs a clear map of GMP and non-GMP functions |
| **Annex 11 revision and new Annex 22 (AI)** | Drafts were consulted on in 2025. EMA's work plan targets sending final texts to the Commission in **Q4 2026** (I [55]). I found no evidence of adoption. A November 2026 article says drafts still, with no transition period announced (C [56]) | Design to the 2011 text, and review again in 2027 |
| **WHO TRS 1033 Annex 4** | Data integrity for GxP data in electronic, paper and hybrid systems. Individual logins, and controlled administrator rights (I [57]) | Good practice for finance too, but not its legal scope |
| **Ghana FDA** | The 2024 GMP guideline adopts WHO TRS 986 Annex 2 and related WHO documents, in their latest versions (I [58]). No separate Ghana data-integrity guideline was found. Ghana FDA has applied for PIC/S pre-accession (I [59]) | WHO data integrity appears to apply by reference (inference). PIC/S expectations are likely to grow |

**Usually in scope:** batch identity and genealogy, quality status and release, approved supplier status, stock movements of regulated material, dispatch and recall data, returns and destruction, and electronic signatures on these.
**Usually out of scope:** general ledger, tax, bank, payroll cost, budgets, prices and credit limits.
**Grey area, needs quality approval:** credit notes tied to returned batches, stock write-offs, stock valuation that reads batch status, and any finance screen that can change shared masters.

**Design rule.** Finance consumes approved facts one way. A late or failed finance posting must not change a quality decision. Changes to the shared interface go through change control.

---

## 6. Evidence on failed or late ERP finance projects

- **Birmingham City Council, Oracle.** A University of Sheffield report says the budget moved from £19m (2019) to £39m (2021), with £131m quoted in February 2024. It reports go-live with no parallel testing, initially no audit trail functions, weak separation of duties, a troubled bank reconciliation system and more than 70,000 transaction errors needing manual work (I [36]). The auditor's 2025 public interest report, as described in the legal press, found weak ownership, optimistic reporting and a breakdown in financial control (C [60]). This is one public body, mainly a governance and design failure.
- **A US generic medicine manufacturer, SAP, 2009-10.** Its SEC filing says the ERP was not fully working at go-live, causing a **material weakness**. Inventory costing and customer chargebacks were still not fully working months later (I [37][61]). Old, but it is the same industry and the same weak point.
- **Ghana.** A 2015 survey of Ghanaian firms confirmed only one of four relationships between ERP use and process results found in the US study (I [62]). A 2021 master's thesis with 75 staff of one organisation listed poor infrastructure, poor planning, culture, lack of knowledge and complexity as the main problems (I [63]). Small samples.
- **Averages.** Panorama Consulting's March 2026 notice says more than a quarter of projects went over budget (C [64]). An article on its 2024 report says over a third overran time and cost (C [65]). Panorama sells ERP advice. The widely quoted Gartner "70%" figure is a prediction and its page could not be opened (U), so do not use it as a measured rate.

**Lessons for ORYX.** Bank reconciliation, inventory costing, audit trail and separation of duties must work on day one. Do not go live without a parallel close. Do not customise the finance core for one client. Count unexplained differences openly every week.

---

## 7. Where ORYX could genuinely lead, and where it will not

### 7.1 Could lead

1. **Input tax recovery for medicine makers.** ORYX already knows product, batch, destination and dispatch. Of the pages opened, Business Central uses a fixed percentage set by the user, and Oracle uses configurable recovery rules. ORYX can compute recovery each month with the reason per line, and show the cost effect of exports.
2. **Ghana as a core package.** Two withholding regimes, certificates in both directions, the six-month clock, customs proof, E-VAT state and the relief register in one place. The global vendors opened show rates or partner add-ons.
3. **E-VAT with honest outage handling** on an on-site system.
4. **Proof from ledger to batch**, with a written GxP boundary.
5. **Tally exit with evidence.** A signed reconciliation pack instead of a one-off import.

These leads are possible, not achieved. Each depends on the tests in section 2.

### 7.2 Will not lead soon

1. **Country breadth.** Large vendors cover many countries. ORYX should do Ghana well, then choose one next market. Several francophone neighbours follow a different accounting framework (OHADA), which was not researched here.
2. **Tax engine depth** compared with Oracle.
3. **Track record.** No audited reference sites, analyst coverage or partner network for finance yet.
4. **Familiarity and price** compared with Tally. Accountants know it.
5. **Part 11 or Annex 11 evidence packs** compared with long-established pharma suppliers.
6. **GRA approval.** It has not been obtained, and the process is run by GRA.

---

## 8. Open questions

**Tax adviser or GRA**
1. Are exempt medicine invoices required to go through E-VAT, and in what form?
2. Which list of exempt APIs, excipients and packaging applies under Act 1151? Is L.I. 2255 still in force in full?
3. Which products are "essential drugs" in Chapter 30, and which are taxable (for example cosmetics, supplements, contract services)?
4. K1 to K7 above, especially the return and credit note procedure.
5. What does "approved accounting software" require today? Is there now an accreditation scheme for software suppliers?
6. How much database or log access does GRA ask for in practice?
7. Can NHIL and GETFund paid at import be deducted in full?
8. What base is used for income tax withholding when VAT and levies are on the invoice?
9. What will the 2027 VAT regulations and the new Customs Act (Act 1179, expected from 2027) change (I [5])?

**Accountant**
10. How should non-recoverable VAT enter statutory stock cost, and when is the period's recovery rate final?
11. How is an annual or later correction of the recovery rate posted?

**Customer**
12. VAT registration, withholding agent appointment, E-VAT onboarding status, and export share by month.
13. Tally version, edition, features, split history, and a sample XML export.
14. Does landed cost today include any input VAT or levies? If yes, the protected report must stay the same and the difference must be bridged.
15. Is the invoice or waybill used as the formal distribution record?

**Vendor demo**
16. Ask Business Central, Sage X3 and Odoo partners in Ghana to show a live E-VAT invoice, an outage, a partial return, monthly apportionment and VAT withholding certificates.

---

## 9. Sources

Date seen is the date printed on the page or document where shown. All opened 2026-12-23 unless marked.

| # | Source | Label | Date or version | Supports |
|---|---|---|---|---|
| 1 | [VAT Act 2025 (Act 1151)](https://gra.gov.gh/wp-content/uploads/2026/01/VALUE-ADDED-TAX-ACT-2025-ACT-1151.pdf) | I | Gazetted 9 Dec 2025 (scan) | Law on VAT, exemption, apportionment, withholding, invoicing |
| 2 | [GRA VAT guidelines, GRA/AG/25/002](https://gra.gov.gh/wp-content/uploads/2026/01/VAT-Guidelines-for-VAT-ACT-1151.pdf) | I | 31 Dec 2025 (scan) | Rates, 7% and 8%, outages, transition |
| 3 | [EY alert](https://taxnews.ey.com/news/2026-0163-ghanas-parliament-enacts-several-indirect-tax-related-laws-effective-1-january-2026) and [EY guide](https://ukgcc.com.gh/bfd_download/ey-reference-guide-to-the-new-vat-act-2025-act-1151) | I | 12 Jan 2026 | Changes, import cascading, savings |
| 4 | [GRA notice to VAT taxpayers](https://gra.gov.gh/news/portfolio/notice-to-all-vat-registered-taxpayers/) | I | Dec 2025 | 20%, COVID levy removed |
| 5 | [KPMG 2027 budget highlights](https://assets.kpmg.com/content/dam/kpmgsites/gh/pdf/2026-2027/KPMG%20UNDP%202027%20Budget%20Highlights.pdf) | I | Nov 2026 | 2027 regulations, Customs Act 1179 |
| 6 | [PwC Ghana withholding taxes](https://taxsummaries.pwc.com/ghana/corporate/withholding-taxes) | I | Reviewed 27 Oct 2026 | Rates |
| 7 | [GRA withholding tax page](https://gra.gov.gh/domestic-tax/tax-types/withholding-tax/) | I | Undated | Rates, annual threshold |
| 8 | [PwC significant developments](https://taxsummaries.pwc.com/ghana/corporate/significant-developments) | I | 2026 | Act 1177 threshold |
| 9 | [GRA tax invoice as proof of expense, GRA/AG/2024/001](https://gra.gov.gh/wp-content/uploads/2024/05/Guideline-on-the-requirement-to-show-Commissioner-Generals-Tax-Invoice-as-proof-of-expenses-incurred-for-Income-Tax-purposes.pdf) | I | 20 Mar 2024 (scan) | Expense evidence |
| 10 | [GRA E-VAT guidelines, GRA/AG/2024/005](https://gra.gov.gh/wp-content/uploads/2024/07/E-VAT-GUIDELINES_20240222.pdf) | I | 18 Jun 2024, written under Act 870 | Scope, routes, onboarding, records |
| 11 | [Graphic Online on E-VAT numbers](https://www.graphic.com.gh/news/general-news/ghana-news-e-vat-system-gra-signs-on-3-000-businesses-5-000-more-prepare-to-onboard.html) | C | 2 Jun 2025 | Rollout numbers |
| 12 | [Fiscal Requirements news 6142](https://www.fiscal-requirements.com/news/6142-ghana-clarifies-digital-vat-collection-rules-as-further-e-vat-expansion-is-reported-for-november-2026) | C | Oct 2026 | Unconfirmed expansion |
| 13 | [Deloitte on E-VAT](https://www.deloitte.com/gh/en/services/tax/perspectives/electronic-invoicing-regime-update-on-implementation.html) | I | 12 Dec 2023 | Third-party accreditation pending then |
| 14 | [GRA E-VAT page](https://gra.gov.gh/e-services/e-vat/) | I | Undated | Offline up to 24 hours |
| 15 | [GRA VAT withholding page](https://gra.gov.gh/?p=8032) | I | Undated, cites Act 870 | 5.5% wording |
| 16 | [Ghana News Agency](https://gna.org.gh/2025/05/gra-replaces-30-day-manual-vat-filing-with-48-hour-electronic-system/) | C | 22 May 2025 | 48 hours |
| 17 | [GRA VAT exemptions page](https://gra.gov.gh/domestic-tax/tax-types/vat-exemptions/) | I | Undated, cites Act 870 | Older exemption text |
| 18 | [IJHPM study on the medicine VAT exemption](https://www.ijhpm.com/article_4510.html) | I | Date not captured | L.I. 2255 scope, application burden |
| 19 | [Oracle tax determination](https://docs.oracle.com/en/cloud/saas/financials/26c/faitx/tax-determination.html) | V | 26C | Tax steps, recovery |
| 20 | [Dynamics 365 Tax Calculation](https://learn.microsoft.com/en-us/dynamics365/finance/localizations/global/global-tax-calcuation-service-overview) | V | 22 Sep 2026 | Versions, country list |
| 21 | [Business Central nondeductible VAT](https://learn.microsoft.com/en-us/dynamics365/business-central/finance-setup-nondeductible-vat) | V | 11 Nov 2026 | VAT in item cost, limits |
| 22 | [NetSuite tax rate update countries](https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/article_0723015941.html) | V | Undated | Ghana basic rates |
| 23 | [NetSuite SuiteTax country features](https://docs.oracle.com/en/cloud/saas/netsuite/ns-online-help/article_0625025008.html) | V | Undated | Ghana not listed |
| 24 | [Oracle withholding tax setup](https://docs.oracle.com/en/cloud/saas/financials/26c/faitx/considerations-for-setting-up-withholding-tax.html) | V | 26C | Withholding options |
| 25 | [Odoo retention taxes](https://www.odoo.com/documentation/19.0/applications/finance/accounting/taxes/retention.html) | V | 19.0 | Negative tax method |
| 26 | [Ecosire Odoo Ghana E-VAT](https://ecosire.com/apps/odoo/odoo-ghana-evat) | C | 2026 | Built to order, from $999 |
| 27 | [Business Central countries](https://learn.microsoft.com/en-us/dynamics365/business-central/dev-itpro/compliance/apptest-countries-and-translations) | V | 23 Nov 2026 | Ghana partner localisation |
| 28 | [Odoo fiscal localisations](https://www.odoo.com/documentation/20.0/applications/finance/fiscal_localizations.html) | V | 20.0 | Ghana not listed |
| 29 | [Tally export](https://help.tallysolutions.com/tally-prime/data-management/export-data-in-tally/) | V | Release 7.0, 3 Feb 2026 | Formats, options |
| 30 | [Tally integration prerequisites](https://help.tallysolutions.com/pre-requisites-for-integrations/) | V | 22 Aug 2025 | Local port access |
| 31 | [Tally sample XML](https://help.tallysolutions.com/sample-xml/) | V | Undated | Bill and batch fields |
| 32 | [Tally Edit Log FAQ](https://help.tallysolutions.com/edit-log-in-tallyprime-faq/) | V | Release 2.1 and later | Audit trail limits |
| 33 | [BatchMaster life sciences](https://www.batchmaster.com/erp-for-life-sciences/) | V | Undated | Finance options, deployment, Part 11 claim |
| 34 | [Odoo pricing plans](https://www.odoo.com/pricing-plan) | V | Undated, prices shown in CAD | Self-hosting on Custom |
| 35 | [Business Central on-site lifecycle](https://learn.microsoft.com/en-us/lifecycle/products/dynamics-365-business-central-onpremises-modern-policy) | V | 1 Oct 2026 | Support dates to April 2028 for v29 |
| 36 | [Audit Reform Lab report](https://auditreformlab.group.shef.ac.uk/downloads/bcc-report-4-08-24.pdf) | I | Aug 2024 (from file name) | Birmingham facts |
| 37 | [Hi-Tech Pharmacal 10-Q](https://www.sec.gov/Archives/edgar/data/0000887497/000119312510055008/d10q.htm) | I | Fiscal 2010 | Material weakness after ERP go-live |
| 38 | [Business Central pricing](https://www.microsoft.com/en-us/dynamics-365/products/business-central/pricing) | V | US page | Prices |
| 39 | [Acumatica pricing](https://www.acumatica.com/acumatica-pricing/) | V | Undated | Pricing model |
| 40 | [Aptean ProcessPro](https://www.aptean.com/en-US/solutions/erp/products/process-pro) | V | Undated | Target industries |
| 41 | [QAD biotech and pharma](https://www.qad.com/industries/life-sciences/biotech-and-pharmaceutical) | V | Undated | Traceability claim |
| 42 | [ERP Research on Marg](https://www.erpresearch.com/pricing/marg-erp) | C | Undated | Price, regions, gaps |
| 43 | [Tally.ERP 9 Ghana VAT registers](https://help.tallysolutions.com/article/te9rel51/Tax_International/Ghana/VAT_Registers.htm) | V | ERP 9 era | Page exists; the part read had no feature detail |
| 44 | [Tally import from XML and JSON](https://help.tallysolutions.com/import-data-from-xml-json/) | V | Release 7.0 | JSON support, order of import |
| 45 | [Tally export FAQ](https://help.tallysolutions.com/export-data-faq/) | V | Undated | XML-only openings, encoding |
| 46 | [Tally batches](https://help.tallysolutions.com/tally-prime/inventory/batches-in-tallyprime/) | V | 14 Oct 2026 | Batch dates |
| 47 | [Tally as server](https://help.tallysolutions.com/tallyprime-as-server/) | V | Undated | Data exposed |
| 48 | [Tally receivables](https://help.tallysolutions.com/manage-receivables-outstanding-tally/) | V | 16 Dec 2026 | Bill-wise setting |
| 49 | [Tally split FAQ](https://help.tallysolutions.com/split-company-data-in-tallyprime-faq/) | V | Undated | Split limits |
| 50 | [EU GMP Annex 11](https://health.ec.europa.eu/document/download/8d305550-dd22-4dad-8463-2ddb4a1345f1_en?filename=annex11_01-2011_en.pdf) | I | In operation 30 Jun 2011 | Current text |
| 51 | [FDA Part 11 scope guidance](https://www.fda.gov/regulatory-information/search-fda-guidance-documents/part-11-electronic-records-electronic-signatures-scope-and-application) | I | Date not captured | Narrow scope |
| 52 | [21 CFR 11.10](https://www.law.cornell.edu/cfr/text/21/11.10) | I | Current | Audit trail |
| 53 | [21 CFR 211.196](https://www.law.cornell.edu/cfr/text/21/211.196) | I | Current | Distribution records |
| 54 | [EudraLex Volume 4](https://health.ec.europa.eu/medicinal-products/eudralex/eudralex-volume-4_en) | I | Seen 23 Dec 2026 | 2011 version listed |
| 55 | [EMA inspectors' work plan 2026-2028](https://www.ema.europa.eu/en/documents/other/3-year-work-plan-inspectors-working-group_en.pdf) | I | 2026 | Q4 2026 target |
| 56 | [PharmaSource on Annex 11 and 22](https://pharmasource.global/content/regulation/eu-gmp-annex-11-and-annex-22-what-the-digital-rewrite-means-for-contract-manufacturing/) | C | Nov 2026 | Drafts still |
| 57 | [WHO TRS 1033 Annex 4](https://www.gmp-navigator.com/files/guidemgr/trs1033-annex4-guideline-on-data-integrity.pdf) | I | 2021 (copy on a third-party site) | Data integrity |
| 58 | [Ghana FDA GMP guideline, FDA/MFD/GDL-01/02](https://fdaghana.gov.gh/guideline-on-the-gmp-requirements-for-drug-manufacturing-facilities) | I | 26 Sep 2024 | WHO adoption |
| 59 | [PIC/S news](https://picscheme.org/en/news) | I | 3 Feb 2026 | Ghana pre-accession |
| 60 | [Local Government Lawyer](https://www.localgovernmentlawyer.co.uk/projects-and-regeneration/403-projects-news/60078-auditors-highlight-poor-oversight-and-reporting-at-city-council-over-troubled-it-programme) | C | Report dated 20 Feb 2025 | Auditor's findings |
| 61 | [Hi-Tech Pharmacal 10-K](https://www.sec.gov/Archives/edgar/data/0000887497/000119312509150977/d10k.htm) | I | Fiscal 2009 | SAP start, March 2009 |
| 62 | [AIS replication study, Ghana](https://aisel.aisnet.org/trr/vol1/iss1/4) | I | 2015 | ERP outcomes |
| 63 | [KNUST thesis](https://ir.knust.edu.gh/items/4fa5d1f6-a06b-49b9-b727-848e1a025ccf) | I | 2021 | ERP challenges |
| 64 | [Panorama notice](https://www.panorama-consulting.com/panorama-consulting-group-releases-latest-study-of-erp-implementation-outcomes-across-the-globe/) | C | 4 Mar 2026 | Budget overruns |
| 65 | [Accounting Today](https://www.accountingtoday.com/news/one-third-of-enterprise-software-projects-have-time-cost-overruns-says-report) | C | 6 Mar 2024 | Overruns |

**Refused or unreadable, so not relied on:** SAP product pages, Sage Africa, Greytrix, Odoo app store, Frappe pricing and tax documentation, Tally pricing, PwC and Crowe 2027 budget pages, Gartner, Computer Weekly, The Register, and TaxLawGH.
