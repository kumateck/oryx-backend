# Approvals

Updated 2026-12-18. This is the reference for every approval in Oryx: how one works, which documents use it, what a
rejection does, and what is still separate. Change it in the same pull request as any approval rule.

Related: [delegation](approval-delegation.md), [production department scope](production-department-scoping.md),
[HR approvals and dates](hr-approvals-and-dates.md), [alerts](alert-reliability.md).

## How an approval works

1. **Setup.** Settings, Approvals holds one workflow per document type: numbered stages, each for one person or one role,
   marked required or optional. Stage numbers are unique, except stock adjustments, where several roles may share a level.
2. **Review first, where set.** A type with a review step (Settings, Document reviews) starts its approvals only when the
   review is confirmed.
3. **Start.** `CreateInitialApprovalsAsync` copies the workflow's stages to the document. The lowest-numbered required
   stage waits for a decision and later required stages wait their turn; optional stages are open from the start. Starting again while a round is waiting changes nothing.
   When the workflow's person or role is later changed in Settings, the undecided stages of documents still waiting move to the new
   one. Signed stages and decided documents stay as they are, and added or removed stages apply only to documents submitted afterwards.
4. **Decide.** Only the person or role of an open stage may decide, or somebody they delegated to. Production staff use
   their department or division scope for the document. On every document type, an open
   stage assigned to a non-production role reaches its current members across departments,
   including documents already waiting. Somebody who leaves the role loses this at once, even with the
   page still open. It applies only to the role's own members: named people, production roles and
   delegates remain subject to the department checks, and the approve or reject permission is still needed.
   Whoever raised the document decides it too when their own name or a role they hold is on the open stage (see **Own work**).
5. **Finish.** When the last required stage is approved the document changes once, and optional stages nobody signed are closed.
   A rejection ends the round.
6. **Record.** Who, when, the decision and the comment (up to 1,000 characters) are kept on the stage and in `ApprovalActionLogs`.

When a document enters a configured approval workflow, the requester receives an **Approval assigned** notification.
It names the person or role on the open required step, including each alternative when several roles can sign the same
level. If the workflow has only optional steps, it names the open optional assignees. A signature that opens the next
required step queues another confirmation. The confirmation is saved with the document or signature and appears in the
notification bell. Automatically approved documents have no pending approval assignment.

Request detail pages can also show the live assignment beside the pending status. The read at
`GET approval/requests/{modelType}/{modelId}/routing` requires `CanViewOwnApprovalRouting` and checks that the caller
raised or prepared the stored request. Existing active roles receive this personal read key. The response uses the active
step from the current round and has no pending assignment once approval finishes, the request is rejected, or it goes
back for review or correction.

### When Settings has no document for it

The system approves the document as soon as it is submitted, and it moves to its next stage. The log row names no person and its
comment starts with `SystemAutoApproved`; the desktop shows "the system". A workflow with no stages counts as none. The document's own
checks still run first: a roster with conflicts is not published, and a receipt that does not agree with the item's ledger stays in
the receiving area. A document submitted while there was a workflow, or before this rule, is not approved later by itself: it waits,
and if its workflow is gone anybody who holds its permission decides it.

A document decided on its own page (stock transfers and the others under "Decided on the document's own page") stores no stages until its
first signature. One still waiting therefore follows the workflow as it is when someone opens their queue: a workflow set up after
the document was raised puts it in the new approvers' queue, and people outside the workflow can no longer decide it. A document the
system already approved, issued or rejected is not reopened. Approvers are not notified of these older documents; they find them in
My Pending Approvals.

These are never approved by the system: packing yield deviations, the closing of EHS incidents, observations and inspections, payroll, test results, costing price lists, shipment and stock discrepancies, stock issue
checks and QC documents (except a material retest).

Until Settings has an approval document with a required approver for payroll, price lists, shipment or stock discrepancies and test
results, submitting one is refused with a message that names the document and where to set it up (`RequiredApprovals`).
`GET approval/required-documents` says which are missing; any signed-in user may read it. The desktop shows it on those records' pages
and in Settings, Approvals. The four test result routes use the general `Response` document when they have no stages of their own, so
one document is enough for all of them. QC documents refuse the same way on their own pages. A stock issue check needs no approval
document: it is a review, and with no reviewers in Settings, Document reviews anybody who holds its key confirms it.

A type with no review set up in Settings, Document reviews goes straight on to its approval.

### Packing yield deviations

Production records its observations at an absolute variance of 2% or more. The server compares the gross packed count with the expected whole-unit yield before rounding the percentage for display. Only a variance strictly beyond ±2% creates a QA investigation. The packing record, step completion and deviation are saved together. Production, material returns and the normal finished-goods transfer process continue independently of the investigation.

Apply `AddPackingDeviations` and `GrantPackingDeviationReporting` before enabling the desktop workflow. Existing final packing roles receive `CanViewPackingDeviationStatus` with their existing access types. Assign `CanViewPendingApprovals`, `CanViewQaPackingDeviations` and the appropriate decision keys to QA reviewers. No new QA rights are granted automatically. QA opens **My pending approvals → Packing yield deviation** and records findings before approving or rejecting the deviation. A configured workflow limits decisions to current assignees. Without stages, an independent reviewer with the QA permissions must still sign.

### Returning a pending COA

**Request review** and **Request correction** send the certificate to its preparer. **Return to worksheet** sends a copy of the readings to the assigned analysts, preserves the original COA and signatures, and retires its pending stages. See [worksheet corrections](test-correction-return.md) for permissions and resubmission.

## Where the code is

| Part | File |
| --- | --- |
| Rules for stages: whose turn, next stage, when complete, starting a round | `APP/Services/Approvals/ApprovalSteps.cs` |
| A decision: who may make it, saved with its log in one transaction, and telling the requester | `APP/Repository/ApprovalDecision.cs` |
| What is particular to each document type | `APP/Repository/ApprovalDocument.cs` |
| Reading a rejection and submitting the document again | `APP/Repository/ApprovalResubmission.cs` |
| Queue | `PendingApprovalQueries`, `ApprovalDepartmentScope` |
| Documents decided on their own page: list of types, and the shared rules for them | `APP/Services/Approvals/DirectApprovalTypes.cs`, `DirectApprovals.cs` |
| Decisions with extra evidence, using the same stage rules | `ApprovalRepository` (stock adjustments, test results), `PaymentRepository`, `QcApprovalHandler` |

**To add a document type whose own page must check it before it changes** (stock, conflicts, quantities): add it to
`DirectApprovalTypes.All`, call `DirectApprovals.Automatic` when it is submitted and `DirectApprovals.Decide` just before its change,
add it to `direct-documents.ts` in the desktop, and give it a row below. Its stages are kept in `DocumentApprovals`. Call
`DirectApprovals.Restart` when what was signed changes. Set `NeverAutomatic` when it must wait for a person also without a workflow, and
`Private` when only people who may see the record may decide it: `Reach` then says who, and neither a department nor a shared role widens that.

**To add any other document type:** derive its stage table from `ResponsibleApprovalStage`, then add one entry in `ApprovalDocument.Load`,
its round in `CreateInitialApprovalsAsync`, its automatic result in `AutomaticApprovalProcessor`, its queue in
`PendingApprovalQueries`, a row in this document, and a case in `ApprovalOutcomeTests`. If it has no rejected status of its own, make the entity `IRejectable`
and add it to `ApprovalResubmission`. Do not write another copy of the stage rules.

## Three rules for every document with stages

**Own work** (owner's decision, 2026-12-19). A person named on the open stage, by name or through a role they hold, sees the document
in their queue and may approve or reject it even when they raised it. They still need the permission and must be in the document's
department scope. To have a second person decide, name somebody else in the workflow.

Whoever raised a document may not decide it when the workflow does not name them:

- through somebody else's delegation, or when they are the delegate's assignee: neither of the two may have raised it;
- when the document has no stages and is decided with a permission alone.

These rules are not about who raised a document, and they stay:

- an employee never signs their own performance review;
- nobody approves a payroll that uses pay they changed, and nobody changes their own pay;
- an analyst never signs off a QC worksheet they worked on;
- the types under "Decided by one named person" and "Kept in their own places" keep their own checks.

**Optional stages.** They are open from the start, beside the required ones, and never hold a document up. Once the last required stage is
approved they close and can no longer be signed. A workflow with only optional stages finishes on the first signature.

**Rejection.** Every document says it was rejected, and the person who raised it gets an in-app alert with the reason
(notification type 30). Documents with no rejected status of their own keep `ApprovalRejectedAt`. Their page shows who rejected
them, when and why, and somebody with the key below may correct the document and submit it again. It goes back through its review
first, when it has one.

| Endpoint | Who |
| --- | --- |
| `GET approval/rejection/{modelType}/{modelId}` | Anyone signed in who opens the record |
| `POST approval/resubmit/{modelType}/{modelId}` | The key in the table |

## Every approval

**Approve** and **Reject** are the permission needed besides being the stage's approver. "General" is
`CanApprovePendingApproval` and `CanRejectPendingApproval`.

| Document | Approve / reject permission | When approved | When rejected |
| --- | --- | --- | --- |
| Purchase requisition | General | Pending, ready to act on | Marked. Again with `CanEditRawMaterialPurchaseRequisition` or `CanEditPackageMaterialPurchaseRequisition`, by its materials |
| Trial requisition | General | Pending, ready to act on | Marked. Again with `CanCreateRndTrialBatch` |
| Stock requisition | General; reject also needs the raw or packaging reject key | Pending, ready to issue | Rejected for good; raise a new one |
| Purchase order | General | Approved | Marked. Again with `CanCreateForeignPurchaseOrder` or `CanCreateLocalPurchaseOrder`; saving corrected charges or a revision submits it too |
| Billing sheet | General | Approved | Marked. Again with `CanEditBillingSheet` |
| Proforma invoice | General | Invoice and its allocation approved | Marked. Again with `CanGenerateProformaInvoice` |
| Shipment document | General | Approved | Marked. Again with `CanEditShipmentDocument` |
| Job request | General | Approved | Marked. Again with `CanEditJobRequest` |
| Production extra material | General | In progress | Marked. Again with `CanRequestExtraPacking` |
| Finished goods transfer note | General | Approved | Marked. Again with `CanCreateFgtn` |
| Packing list (order allocation) | General | Approved | Marked. Again with `CanGeneratePackingList` |
| Production order | General | Approved | Marked. Again with `CanEditOrder` |
| R&D project | General | In development | Marked. Again with `CanEditRndProject` |
| Leave request | General | Approved | Rejected, days given back; can be applied for again |
| Overtime request, staff requisition | General | Approved | Rejected |
| Payroll run | `CanApprovePayrollRun` / `CanCancelPayrollRun` | Approved | Back to draft |
| Performance review | General | Completed | Back to the manager |
| Customer quotation | General | Accepted | Rejected |
| Supplier pricing agreement | General | Active, and prices updated | Rejected |
| R&D formulation | General | Approved | Back to draft |
| Costing price list, approved vendor list, STP revision | Their own keys (STP by material kind) | Approved or in force | Rejected; a vendor list correction is dropped. An approver may instead return a price list to its preparer for correction (`CanReturnCostingPriceListApproval`) |
| Shipment, stock discrepancy | Their own keys | Approved | Rejected |
| Stock adjustment | General | Posted to stock | Closed |
| Test results (COA) | `CanApproveResponse` / `CanRejectResponse` | Released | Rework or disposal |
| Payment | `CanApprovePayment` | Paid | Rejected |
| QC worksheets, templates, specifications, OOS, retests | Signature with password | Approved | Rejected |

Where several roles share a level on a stock adjustment, one of them is enough.

### Decided on the document's own page

These have a workflow in Settings and follow every rule above. They are listed in My Pending Approvals, which opens the document, and
the shared approve and reject endpoints refuse them (`Approval.OwnPage`). An approver needs the permission as well as the stage:
a person named in the workflow who lacks it does not see the document and cannot decide it.

| Document (type in Settings) | Approve / reject permission | Submitted when | When approved | When rejected |
| --- | --- | --- | --- | --- |
| Shift roster (`ShiftSchedule`) | `CanApproveShiftRoster` | Submitted, if the roster rule asks for approval | Published | Back to draft |
| Shift swap (`ShiftSwapRequest`) | `CanApproveShiftSwap` | The colleague agrees | The shifts change hands | Rejected |
| Packing yield deviation (`PackingDeviation`) | `CanApproveQaPackingDeviation` / `CanRejectQaPackingDeviation` | Final packing records a gain or loss strictly beyond ±2% | QA findings recorded with approval | QA findings recorded with rejection |
| Batch step exception (`StepException`) | `CanApproveStepException` | Asked for | The person may sign the step once | Refused |
| Raw material disposal (`RawMaterialDisposal`) | `CanApproveRawMaterialDisposal` / `CanRejectRawMaterialDisposal` | Requested | May be disposed of; stock leaves only when that is recorded | Rejected |
| Packaging material disposal (`PackagingMaterialDisposal`) | `CanApprovePackagingMaterialDisposal` / `CanRejectPackagingMaterialDisposal` | Requested | Same | Same |
| Issued BMR change (`IssuedBmrRevision`) | `CanApproveIssuedBmrRevision` | Requested | The dates change | Rejected |
| Stock transfer between departments (`StockTransferSource`) | `CanApproveIncomingStockTransferRequest` / `CanRejectIncomingStockTransferRequest`, in the supplying department | Requested, one for each supplier | May be issued | Rejected |
| Warehouse batch swap (`SwapRequest`) | `CanIssueRawMaterialRequisitions` or `CanIssuePackagingMaterialRequisitions` | Requested | The batches change places | Rejected |
| Store receipt (`StockEntry`) | The store's receiving area approve and reject keys | Received or uploaded | Added to stock | Rejected |
| Opening balances and stock top-ups (`StockMigration`) | `CanApproveOpeningBalances` | Approve is pressed on the checked sheet | Loaded into stock | Corrected, not rejected; a change restarts the signatures |
| Service provider's proforma invoice (`ServiceProformaInvoice`) | `CanApproveServiceProformaInvoice` | The provider's response is recorded | A service memo can be raised | No reject action |
| Customer order (`CommercialTransaction`) | `CanApproveCommercialTransaction` / `CanRejectCommercialTransaction` | The customer's PO is reconciled against the PFI | Approved to customer orders, ready for loading; the one approval covers the PFI, invoice, customer PO and packing lists | The PFI stays sent; the PO can be recorded again |
| Credit note (`CreditNote`) | `CanApproveCreditNote` / `CanRejectCreditNote` | Costing prepares a credit note for returned goods | It takes the next number of the year and the approver's signature | It is closed with the reason and uses no number; its packs can be credited again |
| Batch substitution (`BatchSubstitution`) | `CanApproveBatchSubstitution` / `CanRejectBatchSubstitution` | Loading records a swap of a packing list's packs to another eligible batch | The packs, the reservation and any loading or waybill line not yet dispatched move to the replacement batch | Nothing moves; the reason is sent to the person who recorded it |
| Incident closure (`EhsIncidentClosure`) | `CanCloseIncident` for both | The EHS team asks to close an incident | The incident is closed and locked | It goes back to "In progress"; the reason is in its EHS history |
| Observation closure (`EhsObservationClosure`) | `CanCloseObservation` for both | The EHS team asks to close an observation | The observation is closed and locked | It goes back to "In progress"; the reason is in its EHS history |
| Inspection closure (`EhsInspectionClosure`) | `CanCloseEhsInspection` for both | The EHS team asks to close a submitted inspection | The inspection is closed and locked | It goes back to "Submitted"; the reason is in its EHS history |
| Audit closure (`EhsAuditClosure`) | `CanCloseEhsAudit` for both | The EHS team asks to close a submitted EHS audit | The audit is closed and locked | It goes back to "Submitted"; the reason is in its EHS history |

A supplying store may still refuse a transfer that was approved, before it is issued, because it cannot fill it.
`CanApproveServiceProformaInvoice` is new. It was given to roles that could create service purchase orders, which used to decide this.
`CanApproveCommercialTransaction` and `CanRejectCommercialTransaction` are new oversight keys granted to nobody. Unlike other direct documents, a commercial transaction is never approved by the system: the process document gives it an approval document for the right persons. With no stages set up in Settings, any holder of the approve or reject key decides, except the person who reconciled the PO. Grant the keys to those people.
A customer order spans departments, so an approver in a Production department sees and decides it too; the keys and the workflow stages still apply.

`CanApproveBatchSubstitution` and `CanRejectBatchSubstitution` are granted to nobody as well: a substitution always waits for a person, and the person who recorded it cannot decide it.

The four EHS closures always wait for a person as well. Without stages the person who asked cannot decide. Only somebody who may see the whole record can decide it,
also as a delegate, so a stage that names somebody without that sight has to be corrected in Settings or on the Roles page. See [EHS](ehs.md).

### Decided by one named person, so without stages

They are in My Pending Approvals for that person, with the own-work and department rules, but not in Settings.

| Document | Who |
| --- | --- |
| Staff case, and an appeal | `CanDecideStaffCase`; never the person it is about, and an appeal never by whoever decided the case. The outcome is chosen at the hearing |
| Finished job, finished job order | The person who asked for the work, after it is verified |

### Kept in their own places

Quality control reviews and approvals stay where they are (owner's decision, 2026-12-13): QC worksheets, templates and
specifications, formula, form and procedure revisions, uploaded STP documents, the OOS investigation, template sharing, and material
batch release after QC. Each keeps its own checks.

## Reviews (Checked by)

A review is the check before an approval. The rules are in [document review](document-review-design.md) and the code is in
`APP/Services/Reviews`.

**On the shared review, and in My Pending Reviews:** purchase order, purchase requisition, stock requisition, stock issue check,
billing sheet, staff requisition, overtime request, leave request, job request, packing list, approved vendor list, costing price
list, structured STP revision, QC formula revision.

**Reviewed on their own pages, not in My Pending Reviews:** form revisions, procedure and template revisions (procedure, section,
form, question, activity, workflow), QC worksheets, uploaded STP documents, issued BMR changes.

Rules:

- The person who prepared a record may confirm its review (owner's decision, 2026-11-16). They approve it only when the approval workflow names them.
- People in a Production department review only their own department's records, and what they prepared themselves. A costing price
  list belongs to a division, not a department, so its named checkers and approvers see it whatever department prepared it.
- When a record is sent for review, everyone who could confirm it now gets an in-app alert (type 31), except its preparer and whoever
  sent it. When it is returned, its preparer gets one with the reason (type 32).
- A reviewer's approval delegation does not cover their reviews.

## Corrected on 2026-12-13

Each was reproduced by a test before it was fixed (`ApprovalStepTests`).

| Fault | Now |
| --- | --- |
| Rejecting a later stage could overwrite the same person's or role's earlier approval, and the document stayed in the queue | The active stage is the one rejected |
| A rejected performance review submitted again had no approver and could never finish | A rejected round is replaced by a new one |
| A purchase order rejected before its last stage had the same problem when checked again | Same |
| A workflow whose first stage was not number 1 never reached anyone | The lowest number starts |
| An optional stage signed after approval applied the approval again and could move the document's status back | The document changes once |
| Who rejected was not kept on the stage for most types, nor when for purchase orders | Both are kept |
| The stage, the document and the log were saved separately | Saved together or not at all |
| Two people deciding at once got a server error, or the second overwrote the first | One succeeds; the other is told to reload. Test results too |

Automatic escalation was removed from `ApprovalRepository`. Nothing called it, and it worked on copies, so it never had an effect.
The escalation time in a workflow is still used for HR late reminders.

## Moving to this version

`20261213075930_MarkRejectedApprovals` marks documents rejected before it as rejected, opens the required stages an optional
stage was holding up, and adds the in-app alert for rejections. It does not send alerts for old rejections.
`20261213085942_CentralizeRemainingApprovals` adds the stages of the documents decided on their own page, the two review alerts and
`CanApproveServiceProformaInvoice`.

**Before releasing, add a workflow in Settings, Approvals for every document that needs a person.** From this version the system
approves the ones with none when they are submitted: that now includes disposals, issued BMR changes, step exceptions, stock
transfers, batch swaps, store receipts, shift swaps, rosters and service invoices.

Deploy the backend before the desktop. Performance reviews already stuck by the second fault above are not repaired.

The desktop has no page for trial requisitions, so those can be submitted again only through the API.
Technology transfers are no longer approved here: they are signed on their own record ([research and development](research-and-development.md)).

## What is left

1. Alert the next approver when their turn comes, and the requester when it is approved. There is now one place for it, `ApprovalDecision`.
2. One queue response for the desktop. Today it is `approval/my-pending`, `qc/worksheets/approvals/my-pending` and
   `approval/my-pending/revisions`.
