# Research and development

Updated 2026-12-13. The reference for R&D: how a product goes from an idea to a bill of materials and a procedure that Production
may use. Change it in the same pull request as any R&D rule. Desktop screens: `oryx-live-desktop/docs/rnd.md`.

## The path

1. **Project.** Purpose, objective, requesting production department. Intake, then feasibility. Its approval moves it into development.
   The purpose says what R&D sets out to do; the results decide whether it succeeds. A **redevelopment** names its product from the start and keeps a
   copy of that product's bill of materials as its baseline. A **new product** has no product yet: it can be linked to one only after a trial has met
   its objective and its record has been reviewed, and must be linked before its transfer is completed.
2. **Product design.** Target profile, critical quality attributes, risks and control strategy, in one controlled document.
3. **Formula versions.** A change to an approved formula is a new version with a reason. One version is approved at a time.
4. **Procedure.** The stages, limits, calculations, checks and tests that make one formula version.
5. **Trials.** See below.
6. **Analytical methods.** Required performance, results, then validation by somebody who entered no result.
7. **Stability.** An approved protocol and a reviewed batch give a study with its pull schedule.
8. **Technology transfer.** Protocol, transfer batches, report. Completing it sends a draft bill of materials and a draft procedure to Production.
9. **Dossier.** The whole record in the order of CTD section 3.2.P.2, with a list of what is missing.

## The trial loop

`Planned -> In progress -> (Waiting for QC -> In progress) ... -> Ended -> record reviewed`

R&D starts a trial, works through its stages and sends samples to QC from the stage being worked on. QC's release lets the trial go
on. That repeats as often as needed until R&D signs the trial as ended. It can also be put on hold or aborted, with a reason.

- **Starting** copies the formula and procedure into the trial. They cannot change afterwards.
- **Control grows with the stage.** A lab trial may use a draft formula, and a draft procedure or stages written by hand. Pilot, exhibit, scale-up
  and validation batches need an approved formula, an approved procedure and a checked weight for every material.
- **One stage runs at a time, in order.** A stage can be added, skipped or repeated with a reason.
- **A stage is complete** only when everything its procedure asks for is recorded: line clearance first, then equipment and its
  calibration, parameters, yield and, where asked, a second person's check. Calculations are worked out by the server.
- **A value outside its limit is kept** and raises a deviation. So does a stage started too late after the one before it.
- **A test request** either holds the trial or is for information. A stage marked "needs QC release" needs one that holds.
- **QC decides** with a signature: release, release for development use only, reject, or send back to the analyst. The decider neither
  asked for the test nor entered a result. A rejected stage cannot be used; R&D repeats it, ends or aborts.
- **Development use only** stays on the batch: it cannot go to stability or count towards a transfer.
- **Ending** needs no open test, no running stage, every lot accounted for, an outcome, a conclusion, the yield and what happens to the product.
- **Review** is a second signature by somebody other than the person who closed the trial, once its deviations are closed.

## Materials

R&D has no department of its own and no store. **Each trial names a production department** that has a store, normally the one that makes the product, and
that department's warehouse supplies it. The department can change while no requisition is waiting; once the trial has started it needs a reason.

The server no longer creates a `Research & Development` department and `R&D Lab Warehouse` at start-up. Where an earlier release created them they
stay, but trials are not offered that department.

**A trial's requisition is an ordinary stock requisition**, the same as a production plan's:

1. R&D asks by material and quantity. Raw and packaging become two requisitions, numbered `RM/...` and `PM/...` in the same series as Production.
2. Stock is set aside at once: returned stock first, then the earliest expiry. Only released, unexpired stock that nobody else holds is used, and
   Production cannot use what a trial holds (`MaterialBatchReservedQuantities.RndMaterialLotId`). If there is not enough, nothing is created.
3. It goes through the approval set up for raw or packaging stock requisitions. A rejection frees the stock and is written on the trial.
4. The department's store sees it on its usual Issue stock requisitions page and issues it with its usual permission, voucher, issue check and bin cards.

Issue is one transaction and happens once. Two rules are stricter than Production's: nobody issues what they asked for, and the store must belong to
the requisition's department. Quantities, batches and substitutes on a trial requisition are not edited; R&D cancels it and asks again.
Stopping a trial cancels what is still waiting. Unlimited materials such as water are not asked for or weighed.

Each raw material weight is checked by a second person. Packaging is counted instead, without a balance or tare, and the count is checked too.
At the end the rest is returned, destroyed or explained; a difference above 1% of the issued quantity needs an explanation. A return goes back to
its shelf. It is written as a negative consumption event, so the stock totals still add up. Every movement points to the trial.

`POST /api/v1/requisition/issue-trial-requisition/{requisitionId}` is gone. Trial requisitions use `issue-stock-requisition` like the others.

## Controlled documents

Product design, procedure, stability protocol, transfer protocol, transfer report and development report share one table and one
lifecycle: `Draft -> In review -> Reviewed -> Approved`. Author, reviewer and approver are three people. Reviewer and approver sign, and the signature
covers a SHA-256 of the content. A new version needs a reason and replaces the old one only when it is approved. Each kind has its own five keys.

A `RndProcedure` document is what R&D writes and runs. The earlier Full Procedure template tables are unchanged and are not used by R&D.

## Stability

Conditions, months, windows and tests come from the protocol. Month 0 is tested once and counts for every condition. Taking a pull creates an
ordinary R&D test request, so QC works in one list. A pull outside its window needs a reason; a missed pull raises a deviation.
The server reports significant change and a 95% confidence trend from decided results only. They support a decision and never make one.
The shelf life concluded cannot pass twice the long-term data, nor exceed it by more than 12 months (ICH Q1).
A study that does not follow the usual months, batch size or climatic zone gets a warning, not a refusal: the protocol justifies it.

## Transfer and the bill of materials

Completing a transfer creates two `RndProductionDraft` records. Production approves, then QA releases, both with signatures; nobody who
signed the transfer approves them. Release makes the draft the product's active bill of materials. Earlier versions are kept as inactive.

This also changed the ordinary bill of materials: creating a new version no longer deletes the product's earlier ones.

## Records, signatures and history

- Every step writes a row in `RndEvents`. Signatures are in `RndSignatures` with the signer's printed name, time, meaning and a hash of what was signed.
- Entries, weights, checks, results, signatures, events and the copied formula can only be added. Database triggers refuse a change or a deletion.
- A correction is a new entry with a reason. The first one stays readable.
- Reads ignore the soft-delete filters of people, materials and units, so a record keeps its names after somebody or something is removed.
- Each write locks its trial or project row and checks permission again inside the transaction.

## Permissions

One key per task. The `RebuildRnd` migration gives the new R&D working keys to roles that already held the nearest existing one:

| Roles that held | Also receive |
| --- | --- |
| `CanEditRndTrialBatch` | Start, record, hold, end and abort trials; ask for and cancel tests; ask for, weigh and reconcile materials; raise and assess deviations; view, create and edit the six document kinds; view test requests |
| `CanViewRndProjects` | `CanViewRndDossier` |
| `CanUpdateRndProjectStatus` | `CanLinkRndProjectProduct` |
| `CanEditRndAnalyticalMethod` | `CanRecordRndMethodResult` |
| `CanCreateRndStabilityStudy` | `CanPullRndStabilitySample` |
| `CanCreateRndTechnologyTransfer` | `CanStartRndTechnologyTransfer`, `CanCancelRndTechnologyTransfer`, `CanViewRndProductionDrafts` |

**These are granted to nobody. Assign them before R&D can finish a trial:**

| Who should hold them | Keys |
| --- | --- |
| A second R&D person | `CanCheckRndTrialStage`, `CanCheckRndWeighing`, `CanReviewRndTrialRecord`, `CanCloseRndDeviation`, `CanValidateRndAnalyticalMethod`, `CanCloseRndStabilityStudy`, `CanCompleteRndTechnologyTransfer` |
| QC | `CanViewRndTestRequests`, `CanCollectRndTestSample`, `CanReceiveRndTestSample`, `CanRecordRndTestResult`, and for the person who decides, `CanDecideRndTestRequest` |
| The store | Nothing new. It uses `CanIssueRawMaterialRequisitions` and `CanIssuePackagingMaterialRequisitions` |
| Reviewers and approvers of documents | `CanReview...` and `CanApprove...` for each of the six kinds |
| Production | `CanViewRndProductionDrafts`, `CanApproveRndProductionDraft` |
| QA | `CanViewRndProductionDrafts`, `CanReleaseRndProductionDraft` |

Projects and formulas are still approved through Settings, Approvals ([approvals](approvals.md)). Everything else here is a signature on its own record.

## Deploying

1. Back up the database. Apply the migrations from `20261213134846_RebuildRnd` to `20261213181546_AddRndTrialDepartment`, in order.
2. Old stability studies, pull points, transfers and transfer approvals cannot become the new records. They are copied whole, as JSON, to
   `RndArchive` before their tables are rebuilt. Migrating down restores them.
3. Assign the keys above, and make sure each person who signs knows their password.
4. Activate the desktop release that goes with it. Its R&D pages need this backend.

## Where the code is

| Part | Place |
| --- | --- |
| Trials, tests, materials, documents, deviations, stability, transfer, dossier | `APP/Services/Rnd/` |
| Projects, formulas, methods, trial creation | `APP/Repository/Rnd*.cs` |
| Records | `DOMAIN/Entities/Rnd*/` |
| Table rules | `INFRASTRUCTURE/Context/Rnd*Configuration.cs` |
| Tests | `tests/APP.Tests/Rnd/`, `tests/APP.Tests/Authorization/RndTrialPermissionTests.cs` |
