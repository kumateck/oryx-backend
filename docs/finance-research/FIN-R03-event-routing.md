# FIN-R03 — 119 candidate event routes
Research crosswalk only; no approval to post. Source facts, individual evidence links, V/S/P statuses and R02 residuals remain authoritative in [R02 individual dispositions](FIN-R02-event-disposition.md). Routes are *review queues*, not one-journal-per-event. N still can supply evidence for another route. Each route has a canonical obligation/movement/settlement identity and recognition slot, not a new obligation for every document/status. A route may resolve as no-post.

| Route | Meaning / canonical boundary |
|---|---|
| N | No GL on this boundary alone |
| P | Procurement obligation / acquisition / claim |
| S | Settlement evidence / allocation / advance |
| V | Valuation / cost layer / physical movement |
| C | Correction / reversal |
| R | Revenue / contract / credit or impairment |
| F | Finance-native policy / statutory / close |
| M | Migration / opening bridge |
 
Economic alias policy to qualify:
- Procurement: supplier legal invoice line + supplier/PO/shipment lineage; receipt/title slices separate acquisition from payable; billing sheet charge/invoice/settlement are related not independently capitalized. Zero-charge make-up shares original shortage/claim.
- Settlement: bank evidence unique per bank account/statement line or external settlement ID, allocations unique per payment/open item/portion. Approval, PaidAt and advice do not duplicate cash movement. Distinguish advance from obligation settlement.
- Valuation: material, item or FG immutable actual stock movement ID + quantity slice, valuation component and originating lot; bin, audit, transaction history, issue log and aggregate are aliases. R&D immediate issue and consumption one value effect; physical move, consume and return separately qualified for ordinary production. Top-up cost component unique by approved charge line/allocation, trace consumed share into downstream layers. Exception, recall and destruction reference physical item and original loss/settlement.
- Revenue: entity + original customer/contract + legal invoice identity and aliases + delivery/control slice; invoice vs control recognition distinct; POD revision posts only actual approved delta; customer transfer custody and no-charge rework no new entitlement. Credit entitlement and actual cash refund distinct; original invoice party remains authoritative.
- Migration: signed cutover batch/source record and reconciliation mapping; synthetic FG production not a current acquisition, opening values once; replacement and top-ups reconcile rather than double opening. Disabled upload not an active writer.
- Corrections: unique correction request referencing original economic slot and journal; partial adjustment tracks unadjusted balance; legal document correction separate from GL. No destructive replay.
 
| ID | Source level | Route | Individual residual from R02 (must be satisfied before posting) | Research owner |
|---|---|---|---|---|
| E001 | V | N | requisition/quote award only; confirm accepted PO lineage | R04 |
| E002 | V | N | PO state/commitment; invoice liability separate | R04 |
| E003 | V | N | proforma request/response; match actual final invoice and advance | R04 |
| E004 | P | S | unsupported advance recognition; define advance/open-item policy | R04 |
| E005 | V | P | source invoice lines and PO identity; legal liability and ownership | R04 |
| E006 | S | P | operational logistics not evidence of title; Incoterm/contract | R04 |
| E007 | V | P | charges and workflow; determine accrual/clearing payee | R04 |
| E008 | V | S | charge link and payment approval; bank proof | R04 |
| E009 | V | P | clearing/waybill/arrival separate; transfer of title/FX policy | R04 |
| E010 | V | N | distribution and checklist; prevent acquisition duplication | R04 |
| E011 | V | P | GRN quarantine and split saves; committed batch/ownership | R04 |
| E012 | V | N | approved/shelf states; no new acquisition on release | R04 |
| E013 | S | P | verify rejection/return writer; impairment and claim | R04 |
| E014 | V | P | discrepancy evidence; claim policy | R04 |
| E015 | V | P | zero-price approved make-up and request key; no new AP | R04 |
| E016 | S | P | supplier credit/refund and exact return writer not verified; external docs | R04 |
| E017 | P | C | current edits/flags not a financial reversal; approved immutable correction | R04 |
| E018 | V | N | preview no commit | R06 |
| E019 | V | V | posted USD management costs; preserve FIN-D001 and incremental statutory layer | R06 |
| E020 | V | V | top-up lineage to on-hand/used cost; period policy | R06 |
| E021 | V | C | cancellation within posting month; signed financial reversal | R06 |
| E022 | V | N | fee/rate versions; no GL configuration | R06 |
| E023 | V | M | opening replacement/top-up quantity; reconcile signed value | R06 |
| E024 | V | V | quantity movements; internal vs legal ownership | R06 |
| E025 | V | V | approved variance and distinct quantity representations | R06 |
| E026 | V | V | damage loss and corrections; original carrying cost | R06 |
| E027 | V | N | request/retest status; impairment policy | R06 |
| E028 | V | V | completed disposal; no duplicate impairment | R06 |
| E029 | V | P | purchase/paid status; liability and settlement evidence | R06 |
| E030 | V | P | document-only GRN vs actual accepted stock | R06 |
| E031 | V | V | exact partial issue; attribution/classification | R06 |
| E032 | S | V | recoverable custody vs expense; actual return writer remains | R06 |
| E033 | V | V | discrepancy or data repair; only actual variance value | R06 |
| E034 | V | N | plan and order; no unconditional posting | R07/R10 |
| E035 | V | N | reserve; no GL till economically relevant movement | R07/R10 |
| E036 | V | V | actual movement, bin card and source reservation | R07/R10 |
| E037 | V | V | actual consume versus extra issue; approved cost quantity | R07/R10 |
| E038 | V | V | received return; originating cost/period | R07/R10 |
| E039 | V | V | repair/unstart; verify actual affected allocation | R07/R10 |
| E040 | S | V | labour allocation not demonstrated; approved time/basis | R07/R10 |
| E041 | P | V | resource plan isn't overhead accounting; capacity policy | R07/R10 |
| E042 | S | V | QA sampling/status established; actual sample consumption unknown | R07/R10 |
| E043 | V | V | R&D immediate consumption/return, exclude from protected schedule | R07/R10 |
| E044 | S | V | deviation state; actual scrap cost and recognition open | R07/R10 |
| E045 | V | V | FGTN send; trace completion to owned FG receipt | R07/R10 |
| E046 | V | V | physical vs saleable/damaged counts; valuation | R07/R10 |
| E047 | V | V | repair/return, partial receipts; actual economic delta | R07/R10 |
| E048 | V | N | eligibility/quality approval distinct from impairment | R07/R10 |
| E049 | V | N | supplied reference cost, not GL proof | R07/R10 |
| E050 | V | V | job attributed item vs issue; expense/capital | R07/R10 |
| E051 | P | F | calibration/equipment evidence not fixed asset subledger | R07/R10 |
| E052 | V | N | customer agreed/fallback and price master; freeze commercial basis | R05 |
| E053 | V | N | allocation and packing list; no revenue | R05 |
| E054 | V | N | preview/recost version, source frozen amounts | R05 |
| E055 | V | N | distinguish document approval/customer PO and contract | R05 |
| E056 | V | R | two invoice populations; unified receivable recognition | R05 |
| E057 | V | N | custody/loading/waybill; no shipment recognition yet | R05 |
| E058 | V | R | dispatch stock and POD; approved transfer-of-control rule | R05 |
| E059 | V | S | legacy invoice payment; advance/settlement proposed | R05 |
| E060 | V | C | void/revise restrictions; linked financial correction | R05 |
| E061 | V | R | recall cases; impairment obligation policy | R05 |
| E062 | V | R | original prices/rework zero; AR posting and entitlement | R05 |
| E063 | V | R | external settlement reference; economic dedupe | R05 |
| E064 | V | R | disposal/reconciliation; no double loss | R05 |
| E065 | S | R | credit query verified; actual ECL provision absent | R05 |
| E066 | V | S | payment approval/auto, no bank evidence | R08 |
| E067 | P | S | bank statement/settlement subsystem not demonstrated | R08 |
| E068 | S | F | observed configuration, revaluation/settlement design open | R08 |
| E069 | V | N | draft submits and computes; no GL merely submit | R10 |
| E070 | V | F | final human approval, liability policy | R10 |
| E071 | V | S | process and advice not verified bank transfer | R10 |
| E072 | V | S | exports; statutory liability/payment separately qualified | R10 |
| E073 | V | P | proforma/issue/job; accepted service obligation | R10 |
| E074 | V | S | paid flag only; settlement proof | R10 |
| E075 | P | F | payroll calculation observed; product tax/remittance legal policy unverified | R09 |
| E076 | P | F | commitment source only; financial budget engine not demonstrated | R03/R11 |
| E077 | P | F | general ledger manual journal capability not identified | R03/R11 |
| E078 | P | F | period lock, close and financial statements not demonstrated | R03/R11 |
| E079 | P | M | quantity import exists; Tally monetary migration not established | R12 |
| E080 | P | F | legal entity and intercompany consolidation unverified | R12 |
| E081 | V | V | restricted custody/return/cancel, not credit automatically | R05/R06 |
| E082 | V | V | custody to department; cost/ownership distinction | R05/R06 |
| E083 | V | V | new transfer receipt lineage; no invented output | R05/R06 |
| E084 | V | V | RLD/RWB send-back; no-charge not new sale | R05/R06 |
| E085 | V | V | destruction/complete; loss once | R05/R06 |
| E086 | V | V | customer custody transfer/reverse; no new AR | R05/R06 |
| E087 | V | V | overlap closure; dedupe loss/settlement | R05/R06 |
| E088 | V | P | memo paid items and stock entry; no bank proof | R04 |
| E089 | V | P | manual vs automatic receipt, exactly once | R04 |
| E090 | V | N | rate config and base changes; immutable original values | R08 |
| E091 | V | M | direct FG import; synthetic completed schedule vs opening | R06/R12 |
| E092 | V | N | disabled legacy material upload, no posting | R06/R12 |
| E093 | V | M | replacement and prior write-off quantity, opening bridge | R06/R12 |
| E094 | V | V | refill matching or new lot; actual valuation | R06/R12 |
| E095 | V | V | damage create/update/delete; signed delta | R06/R12 |
| E096 | V | V | variance; bin/audit ledger same change | R06/R12 |
| E097 | V | V | report/approve/reconcile; one source | R06/R12 |
| E098 | V | V | post-issue adjustment; original source vs delta | R06/R12 |
| E099 | V | N | unused hold release/rebind, no GL absent actual effect | R06/R12 |
| E100 | V | N | equivalent unit conversion, zero monetary effect | R06/R12 |
| E101 | V | N | sentinel not valued as inventory | R06/R12 |
| E102 | V | V | physical receipt/move; actual prior issue value | R06/R12 |
| E103 | V | S | manual shipment paid flag vs payment rows | R04/R08 |
| E104 | V | S | unsupported indirect AP flags | R04/R08 |
| E105 | V | R | invoice identities differ from aging | R05 |
| E106 | V | N | document-only GRN vs stock entry | R06/R12 |
| E107 | V | M | alternate material batch import, cutover evidence | R06/R12 |
| E108 | V | N | maintenance recomputation; no new economic event | R06/R12 |
| E109 | V | V | individual/completion attribution; match physical issue | R10 |
| E110 | V | C | cancel approved unprocessed; reversal policy | R10 |
| E111 | V | R | POD exceptions vs header; actual received qty | R05 |
| E112 | V | C | edit/soft delete; posted history protected | R04 |
| E113 | V | V | R&D issue immediate consumption; not movement only | R07 |
| E114 | V | V | negative return and disposal/variance disposition | R07 |
| E115 | V | N | beneficiary master; no settlement | R08 |
| E116 | V | N | current exposure only, no ECL | R05 |
| E117 | V | N | quality state, no new monetary acquisition | R06/R07 |
| E118 | V | N | master/export only; approved pay liabilities separate | R09/R10 |
| E119 | V | N | read-only, payment-date range and limited AP population | R04/R11 |

Coverage: 119 unique IDs, N:30, P:14, S:10, V:38, C:5, R:9, F:8, M:5. Generated from exact merged R02 register and independently checked for unique coverage by script; routing semantic review, X01–X06 and rule/acceptance qualification remain open. Non-posting route denotes only the observed boundary, not every possible downstream effect. No runtime tests.
