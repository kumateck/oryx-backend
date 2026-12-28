# Environment, health and safety (EHS)

Incidents, observations, inspections, audits, findings and the actions that follow from them. The parts arrive one after another.
So far there are the lists and rules a company sets up, the private files, who may see what, incidents and observations from the report to the finished details, findings, actions and the reminders about them,
checklists with the inspections and audits made from them, closing, regulations with their checks, licences and permits with their terms, the safety certificates of employees, and the overview.

## Set-up

| Address | Key |
| --- | --- |
| `GET /api/v1/ehs/lists/{kind}` | `CanViewEhsLists` |
| `POST /api/v1/ehs/lists` | `CanCreateEhsListItem` |
| `PUT /api/v1/ehs/lists/items/{id}` | `CanEditEhsListItem` |
| `DELETE /api/v1/ehs/lists/items/{id}` | `CanDeleteEhsListItem` |
| `GET /api/v1/ehs/rules` | `CanViewEhsRules` |
| `PUT /api/v1/ehs/rules` | `CanEditEhsRules` |

- There are ten lists: incident types, observation types, severities, injury types, finding types, cause types, effect types, regulation types, governing bodies and cost types.
  The migrations fill them with usual values, except governing bodies: these depend on the country, so that list starts empty and may be empty.
  A choice that records use cannot be deleted; switch it off instead. In every other list one choice always stays on.
- The rules are one row. Saving sends the `version` that was read, and is refused with `Ehs.Changed` when somebody saved in between.
- `auditorsNotResponsible` keeps the auditors of an audit from being responsible for its actions. It is on at the start. A client that leaves it out does not change it.
- `warnLicenceDaysBefore` (90 at the start) and `remindCheckDaysBefore` (14) are whole days from 0 to 365. A client that leaves them out does not change them.

## Who sees a record

- What a person reported themselves, and the actions they are responsible for, they can always follow with `CanViewOwnEhsWork`.
- The whole record, with its findings and actions, needs the "view all" key of that kind, or the "team" key when it belongs to somebody
  below them (`Employee.ReportingManagerId`, at any depth). Being named in a record gives no access to it.
- A record a person may not see is answered as "not found", so its existence does not show either.
- Injury details need `CanViewInjuryDetails` as well.
- A record stays in the lists, and can be closed, after the account of its reporter or of a responsible person is deleted. That name is then left out.

## Incidents and observations

All addresses are under `/api/v1/ehs`. "All or team" means one of the two view keys of that kind, for example `CanViewAllIncidents` or `CanViewTeamIncidents`.

| Address | Key |
| --- | --- |
| `POST incidents`, `PUT incidents/{id}/own-report` | `CanReportIncident` |
| `POST incidents/record` | `CanRecordIncident` and `CanViewAllIncidents` |
| `POST observations/record` | `CanRecordObservation` and `CanViewAllObservations` |
| `POST observations`, `PUT observations/{id}/own-report` | `CanReportObservation` |
| `GET incidents`, `GET incidents/{id}`, `GET incidents/{id}/history` | all or team, incidents |
| `GET observations`, `GET observations/{id}`, `GET observations/{id}/history` | all or team, observations |
| `PUT incidents/{id}/start`, `PUT incidents/{id}` | `CanEditIncident` |
| `POST incidents/{id}/witnesses`, `PUT` and `DELETE incidents/{id}/witnesses/{personId}` | `CanEditIncident` |
| `POST incidents/{id}/involved`, `PUT` and `DELETE incidents/{id}/involved/{personId}` | `CanEditInjuryDetails` and `CanViewInjuryDetails` |
| `GET incidents/{id}/costs` | `CanViewIncidentCosts` |
| `POST incidents/{id}/costs` | `CanCreateIncidentCost` and `CanViewIncidentCosts` |
| `PUT incidents/{id}/costs/{costId}` | `CanEditIncidentCost` and `CanViewIncidentCosts` |
| `DELETE incidents/{id}/costs/{costId}?version=` | `CanDeleteIncidentCost` and `CanViewIncidentCosts` |
| `PUT observations/{id}/start`, `PUT observations/{id}` | `CanEditObservation` |
| `POST observations/{id}/people`, `PUT` and `DELETE observations/{id}/people/{personId}` | `CanEditObservation` |
| `PUT observations/{id}/make-incident` | `CanEditObservation` and `CanEditIncident` |
| `GET my-work/reports`, `GET my-work/reports/{id}` | `CanViewOwnEhsWork` |
| `GET options` (sites, departments and list choices) | any key to report or to view |
| `GET people` (name and department only) | any key to report or to edit |

- Numbers look like `INC-2026-0001` and `OBS-2026-0001`. They count per kind and year and are never used twice.
- The person who reported can correct the report while it is "Reported". The EHS team starts on it first and changes it afterwards.
- Every change carries the `version` that was read. When somebody else changed the record in between, it is refused with `Ehs.Changed`.
- An observation cannot say that somebody was hurt (`Ehs.Hurt`). It is reported as an incident, or made one later. It then gets an incident number,
  and the history keeps the old one.
- Without `CanViewInjuryDetails` an incident shows only how many people were involved, and the history leaves out the lines about them.
  Witnesses, and the people in an observation, are shown to everybody who may see the record.
- The person who reported keeps seeing what they sent themselves, not what the EHS team wrote afterwards.
- Every change is a line in the history with the old and the new value, who made it and when.

### Recording in full

There are two ways in, and both make the same record. `POST incidents` and `POST observations` are the short report everybody can send; it starts as "Reported". `POST incidents/record` and `POST observations/record` are for the EHS team:
it takes the details at once, needs at least one type, and starts as "In progress". An incident also needs the severity, and says whether it is work related (which may be "not yet known"); an observation has neither, and has no costs.
The one who records it needs the key to see every record of that kind, because a team never includes oneself, and they could not open what they had just recorded. They may add files to it while it is in progress, also without the key to edit.
Only the id comes back, so people, findings and costs follow with their own addresses.

### Several sites

`siteId` is the main site. `otherSiteIds` are the further ones, for incidents and observations. Left out when saving, they stay as they are; an empty list takes them away.
The lists find a record, and its actions, under any of its sites. The KPI reports count it once, at the main site.

### Costs

- A cost has a title, a type, a currency, a date (today or earlier), a rate and a quantity (above zero, at most four decimals), and may name an action of the same incident. The server works out the total, to two decimals.
- Totals are added up for each currency and never across currencies. **Nothing is posted to finance.**
- They change only while the incident is "In progress", with the `version` of the incident.
- Without `CanViewIncidentCosts` the costs, their total and every line about them in the history are left out.

## Injuries and hours for the KPI reports

A person involved in an incident has an outcome (first aid, medical treatment, restricted work or lost time), days away and days of restricted
work, and somebody who is not an employee can be marked as a contractor. They are part of the injury details: the same two keys open them, and
their history is private. Days need the outcome they belong to. A closed incident is locked, so later days need it opened again.

`ehs/hours` holds the hours worked for each month, site and group of workers (employees or contractors). `CanViewEhsHours` reads them and
`CanRecordEhsHours` records and corrects them. `InjuryRateHours` in the EHS rules says whether injury rates are for 1,000,000 or 200,000 hours.
[KPI reports](kpi-reports.md) explains how all of this is counted.

## Checklists

| Address | Key |
| --- | --- |
| `GET /api/v1/ehs/checklists`, `GET checklists/{id}`, `GET checklists/{id}/history` | `CanViewEhsChecklists` |
| `POST /api/v1/ehs/checklists` | `CanCreateEhsChecklist` |
| `PUT /api/v1/ehs/checklists/{id}` (also switches it on or off) | `CanEditEhsChecklist` |
| `DELETE /api/v1/ehs/checklists/{id}?version=` | `CanDeleteEhsChecklist` |

- Checklists have their own tables and keys. They are not forms of the quality department: those addresses accept any one of several quality keys, and a form there changes for everybody who uses it.
- A checklist has 1 to 200 questions in order, each with an optional section. Saving sends all of them; one that is left out is removed, and one that keeps its `id` is changed.
- A question is answered with "compliant, not compliant or not applicable", a text, a date, one option, several options, files or a signature. Questions with options have 2 to 30 of them. Formulas and tables do not exist here.
- `usedFor` says whether a checklist is for inspections, audits or both. Checklists from before audits are for inspections. Left out when saving, it stays as it is.
- An inspection or audit copies the questions when it is made, so a later change never reaches it. The checklist is locked meanwhile, so it never gets half of a change.
- A checklist that an inspection or audit was made from cannot be deleted (`Ehs.ChecklistUsed`), also when that was cancelled. Switch it off instead.

## Inspections

All addresses are under `/api/v1/ehs`. "All or team" means `CanViewAllEhsInspections` or `CanViewTeamEhsInspections`; the team is that of the inspector's managers.

| Address | Key |
| --- | --- |
| `GET inspections`, `GET inspections/{id}`, `GET inspections/{id}/history` | all or team |
| `POST inspections`, `GET inspections/checklists` (names only) | `CanCreateEhsInspection` |
| `GET inspections/people` (name and department only) | a key to create, edit or view inspections |
| `PUT inspections/{id}` | `CanEditEhsInspection` |
| `PUT inspections/{id}/return` (reason) | `CanReturnEhsInspection` |
| `PUT inspections/{id}/cancel` (reason) | `CanCancelEhsInspection` |
| `GET my-work/inspections`, `GET my-work/inspections/{id}`, `PUT my-work/inspections/{id}/answers`, `PUT my-work/inspections/{id}/submit` | `CanViewOwnEhsWork`, only for one's own |

- Numbers look like `INS-2026-0001`, count per year and are never used twice.
- Status: Assigned → In progress → Submitted → Awaiting closure → Closed, or Cancelled. For the end of it see [closing](#closing-opening-again-and-cancelling). "Overdue" is worked out when it is read: past its due date and not submitted.
- The inspector must be a user who can sign in and holds `CanViewOwnEhsWork`. Only the inspector answers, adds or removes answer files, and submits. The key to edit does not change answers.
- `answers` keeps a draft and asks for nothing yet. Questions that are left out keep their answer. `submit` takes the last answers and is refused with `Ehs.Unanswered` while a required one is missing,
  and with `Ehs.NeedsComment` while something is "not compliant" without a comment.
- Until it is submitted, title, sites, notes, inspector and due date can be changed. Another inspector or due date needs a reason; the answers stay and go to the new inspector.
- After it is submitted the answers are locked. It can be returned with a reason as long as no finding or action follows from it (`Ehs.FollowedUp`).
  The history then keeps each answer that changes, with the old and the new one. Before the first return it keeps only how many answers were saved.
- Cancelling is final and cancels the unfinished actions with it.

## Audits

These are not the audits of the quality department (`QualityAudit*`), which have their own tables, keys and pages.
An EHS audit is an `EhsInspection` with `Kind` `Audit` and one `EhsAudit` beside it. What is said above about answering, returning, cancelling and locking holds for audits too; this is what differs.
"All or team" means `CanViewAllEhsAudits` or `CanViewTeamEhsAudits`; the team is that of the lead auditor's managers.

| Address | Key |
| --- | --- |
| `GET audits`, `GET audits/{id}`, `GET audits/{id}/history` | all or team |
| `POST audits`, `GET audits/checklists` (names only) | `CanCreateEhsAudit` |
| `GET audits/people` (name and department only) | a key to create, edit or view audits |
| `PUT audits/{id}` | `CanEditEhsAudit` |
| `PUT audits/{id}/return` (reason) | `CanReturnEhsAudit` |
| `PUT audits/{id}/cancel` (reason) | `CanCancelEhsAudit` |
| `PUT audits/{id}/request-closure` | `CanRequestEhsAuditClosure` |
| `PUT audits/{id}/close`, `PUT audits/{id}/return-closure` (reason) | `CanCloseEhsAudit` |
| `PUT audits/{id}/reopen` (reason) | `CanReopenEhsAudit` |
| `GET my-work/audits`, `GET my-work/audits/{id}`, `PUT my-work/audits/{id}/answers` | `CanViewOwnEhsWork`, the lead auditor and the team |
| `PUT my-work/audits/{id}/submit` | `CanViewOwnEhsWork`, the lead auditor only (`Ehs.NotLead`) |

- **The two kinds never mix.** They share a table, so every query that reads `EhsInspections` names the kind, and the keys follow from the stored kind (`EhsInspectionKeys.Of`), never from the address.
  An id of the other kind is "not found", also for somebody who holds every key. `EhsKindTests` asks this of each place; add a new place there.
- Numbers look like `EHA-2026-0001`, count per year apart from inspections, and are never used twice.
- An audit is internal, by a customer or supplier, or by an authority. An internal one needs a checklist (`Ehs.Checklist`). One from outside may have none; then the closing notes are needed to submit it (`Ehs.ClosingNotes`).
  The checklist cannot be exchanged afterwards.
- It has a scope, the standard it is measured against, and the first and last planned day. The last day is the due date. An audit from outside may lie in the past, because it can be recorded afterwards.
- `inspectorId` is the lead auditor. The team are users who can sign in and hold `CanViewOwnEhsWork`, at most 50. Auditors from outside are only a name and an organisation; they have no account and see nothing.
- Another lead auditor or other days need a reason.
- Answers are saved by question. Each answer names the `version` of its question, so two people can save different questions at the same time. When somebody else answered the same question meanwhile, nothing of
  that request is saved and the message names the question (`Ehs.AnswerChanged`). Saving answers does not ask for the version of the audit; submitting does, so the lead hands in only what they have seen.
- Closing is the approval document `EhsAuditClosure`, with its own stages in Settings.
- While the rule `auditorsNotResponsible` is on, the lead and the team cannot be given an action of their own audit (`Ehs.Auditor`). The audit lists them as `notResponsible`. Actions given before the rule was switched on stay.
- The files of an audit and its answers use the owner `Inspection`; the keys and the people who may answer follow the stored kind.
- The overview does not count audits yet.

## Regulations

All addresses are under `/api/v1/ehs`. Every write also needs `CanViewEhsRegulations`; without it the regulation is "not found".

| Address | Key |
| --- | --- |
| `GET regulations`, `GET regulations/{id}`, `GET regulations/{id}/history`, `GET actions/of-regulation/{regulationId}` | `CanViewEhsRegulations` |
| `GET regulations/options` (sites, types, governing bodies, people) | a key to view, create or edit regulations |
| `POST regulations` | `CanCreateEhsRegulation` |
| `PUT regulations/{id}`, `PUT regulations/{id}/end`, `PUT regulations/{id}/resume` (both with a reason) | `CanEditEhsRegulation` |
| `POST regulations/{id}/assessments` | `CanAssessEhsRegulation` |
| `DELETE regulations/{id}?version=` | `CanDeleteEhsRegulation` |

- The reference is used once, whatever its capitals (`Ehs.ReferenceUsed`). At least one type is needed. No sites means everywhere.
- Whoever looks after it must be a user who can sign in and holds `CanViewEhsRegulations`, because they get the reminders.
- A check (`EhsAssessment`) says "meets it", "partly" or "does not meet it", with the day and the day of the next check. A comment is needed unless it is met (`Ehs.NeedsComment`).
  A check is never changed or removed. A newer one follows it, and cannot be older than the last.
- The status is worked out when it is read and never stored: not checked, compliant, partly, not compliant, or not compliant because a licence under it ran out.
  An expired licence that is still needed decides, whatever the last check said. `checkDue` is true from the day of the next check on.
- `expiredLicences` names those licences only for a reader with `CanViewEhsLicences`.
- One with checks, licences or actions cannot be deleted (`Ehs.RegulationUsed`). It is ended with a reason.

## Licences and permits

These belong to the company. They are not permits to work, and not certificates of employees. Every write also needs `CanViewEhsLicences`.

| Address | Key |
| --- | --- |
| `GET licences`, `GET licences/{id}`, `GET licences/{id}/history`, `GET actions/of-licence/{licenceId}` | `CanViewEhsLicences` |
| `GET licences/options` (sites, governing bodies, regulations in force, people) | a key to view, create or edit licences |
| `POST licences` | `CanCreateEhsLicence` |
| `PUT licences/{id}`, `PUT licences/{id}/end`, `PUT licences/{id}/resume` (both with a reason) | `CanEditEhsLicence` |
| `POST licences/{id}/terms`, `PUT licences/{id}/renewal-applied` | `CanRenewEhsLicence` |
| `PUT licences/{id}/terms/{termId}/withdraw` (reason) | `CanWithdrawEhsLicenceTerm` |
| `DELETE licences/{id}?version=` | `CanDeleteEhsLicence` |

- A term (`EhsLicenceTerm`) is one time it was granted or renewed: the document number, the first day, and the last day it counts, or none when it does not run out.
- Terms never overlap (`Ehs.TermOverlap`). The check runs while the licence is locked, so two people who save at once cannot get past it. A term is never edited; a wrong one is withdrawn with a reason and stays visible.
- `EhsTerms` is the only place that reads terms. A licence is valid on its first and on its last day, and expired the day after.
  A term that starts the day after another one continues it. After a gap it does not: the licence is then expired during the gap, and is shown and warned as "ends soon" before it.
- "Renewal applied for" is a day and a note beside the status. The next term clears it. Warnings go on meanwhile.
- One with terms or actions cannot be deleted (`Ehs.LicenceUsed`). It is ended with a reason.

An ended regulation or licence is locked with its actions and files, is not reminded, and its unfinished actions are cancelled. Putting it back leaves those cancelled.
Neither has findings. The overview does not count them yet.

## Safety certificates

A safety certificate is a training record of HR (`TrainingRecord`) for a skill that is marked `IsSafetyCertificate`. There is no second table: what HR records shows here, and what is recorded here counts for HR,
for the roster and for signing batch steps. See [production staffing](production-staffing.md) for skills and training.

| Address | Key |
| --- | --- |
| `GET certificates` | `CanViewSafetyCertificates` |
| `GET certificates/options` (kinds of certificate and departments) | a key to view or record certificates |
| `GET certificates/people` (name and department only), `POST certificates` | `CanRecordSafetyCertificate` |
| `PUT certificates/{id}/withdraw` (reason) | `CanWithdrawSafetyCertificate`, with `CanViewSafetyCertificates` |
| `GET my-work/certificates` | `CanViewOwnEhsWork`, only one's own |

- **EHS only ever touches safety certificates.** A record or skill without the mark is "not found" at these addresses, whatever keys somebody holds. When HR takes the mark off a skill, its records disappear from EHS and stay at HR.
  HR sets the mark with `CanCreateSkill` and `CanEditSkill`.
- When a marked skill is also needed for a batch step, a certificate recorded or withdrawn here decides who may sign that step.
- Records are never changed. A renewal is the next record and the older one shows as replaced. A wrong one is withdrawn with a reason and stays in the list; the person themself no longer sees it.
- `TrainingRecords` holds the rules for HR and EHS together. Both change the records of a skill under the same lock, so a mark that is taken off and a certificate that is recorded cannot pass each other.
- One recording can be for several people; it returns the new records, so files can be added to each.
- The list puts people who still work here first, and what ends within 30 days before what has ended. A certificate counts on its last day and is expired the day after.
- The warning before it ends is HR's daily job, not `EhsRemindersService`. For safety certificates it also goes to holders of `CanRecordSafetyCertificate`. It is sent once for each record and once to each person,
  so marking a skill later does not send it again. Its related status is `EndingCertificate`, for other training `Ending`; the desktop chooses the page from it.

## Findings and actions

All addresses are under `/api/v1/ehs`. Every step also needs sight of the whole record behind it; without that the record or action is "not found".

| Address | Key |
| --- | --- |
| `GET findings/of-report/{reportId}`, `GET actions/of-report/{reportId}` | all or team, for the kind of the report |
| `GET findings/of-inspection/{inspectionId}`, `GET actions/of-inspection/{inspectionId}` | all or team, inspections |
| `GET findings/of-audit/{auditId}`, `GET actions/of-audit/{auditId}` | all or team, audits |
| `GET actions/of-regulation/{regulationId}`, `GET actions/of-licence/{licenceId}` | `CanViewEhsRegulations`, `CanViewEhsLicences` |
| `POST findings` | `CanCreateEhsFinding` |
| `PUT findings/{id}` | `CanEditEhsFinding` |
| `DELETE findings/{id}` | `CanDeleteEhsFinding` |
| `GET actions` | `CanViewAllEhsActions` or `CanViewTeamEhsActions` |
| `GET actions/{id}` | `CanViewOwnEhsWork` for one's own, a key above for the others, or a view key of the record behind it |
| `GET actions/people` (name and department only) | a key to give, edit or list actions |
| `POST actions` | `CanCreateEhsAction` |
| `PUT actions/{id}`, `POST actions/{id}/comments` | `CanEditEhsAction` |
| `PUT actions/{id}/close`, `PUT actions/{id}/return` | `CanCloseEhsAction` |
| `PUT actions/{id}/cancel` | `CanCancelEhsAction` |
| `GET my-work/actions`, `PUT my-work/actions/{id}/start`, `PUT my-work/actions/{id}/done`, `POST my-work/actions/{id}/comments` | `CanViewOwnEhsWork`, one's own actions only |

- They belong to a report or to an inspection: a new one names either `reportId` or `inspectionId`; an audit goes in `inspectionId` too, and `inspectionKind` tells which of the two an action follows from.
  An action can also follow from a regulation (`regulationId`) or a licence (`licenceId`): exactly one of the four. `recordEnded` says that this one ended. A finding of an inspection may name the question whose answer led to it.
- Findings and actions change only while the report is "In progress" or the inspection or audit is "Submitted", and actions of a regulation or licence until it ends. Afterwards they are locked with their comments and files.
- A finding of an incident or observation needs its sites, criteria, cause and effect with at least one type of each; only the recommendation may be left out (`Ehs.Site`, `Ehs.Criteria`, `Ehs.Cause`, `Ehs.Effect`).
  Findings from before this rule stay as they are until somebody changes them. A finding of an inspection or audit needs only a title, a description and a type.
- A finding is a part of its record: saving one sends the `version` of the report or inspection. A finding with actions cannot be deleted.
- An action has its own `version` and a number like `ACT-2026-0001`. It may belong to one finding of the same record.
- The responsible person must be a user who can sign in and holds `CanViewOwnEhsWork`. They see the action, but of the record only its number, title, site and status.
- Status: Open → In progress → Done → Closed, or Cancelled. "Overdue" is not a status: it is worked out from the due date when an action is read.
- Only the responsible person starts and finishes an action. Done needs a comment or a file of theirs; after a return, a new one.
- While the rule "a second person checks actions" is on, somebody else must close or return a finished action (`Ehs.OwnAction`). While it is off, Done closes it at once.
- Another person or due date needs a reason, and a new person starts from Open. A finished action must be returned before it can be changed (`Ehs.Done`).
- Returning and cancelling need a reason. Whoever holds `CanCancelEhsAction` may also cancel an action of their own; the history shows it.
- Comments have no version, because they overwrite nothing. Files go to a comment with `POST files/Action/{id}?commentId=`.

## Closing, opening again and cancelling

All addresses are `PUT` and exist under `/api/v1/ehs/incidents/{id}` and `/api/v1/ehs/observations/{id}`. Every step needs sight of the record and sends its `version`.

| Address | Key for incidents | Key for observations | From → to |
| --- | --- | --- | --- |
| `request-closure` | `CanRequestIncidentClosure` | `CanRequestObservationClosure` | In progress → Awaiting closure |
| `close` | `CanCloseIncident` | `CanCloseObservation` | Awaiting closure → Closed |
| `return` (reason) | `CanCloseIncident` | `CanCloseObservation` | Awaiting closure → In progress |
| `reopen` (reason) | `CanReopenIncident` | `CanReopenObservation` | Closed → In progress |
| `cancel` (reason) | `CanCancelIncident` | `CanCancelObservation` | Reported or In progress → Cancelled |

- Before somebody can ask, the record needs at least one type and every action closed or cancelled. An incident also needs its severity, an answer to
  "work related", and a root cause while the rule "root cause needed" is on. What is missing comes back as `missingToClose` with the record and in `Ehs.NotReady`.
  The same is checked again when it is closed, because a rule may have changed in between.
- Closing goes through the approval engine as `EhsIncidentClosure` and `EhsObservationClosure`; see [approvals](approvals.md). Settings may give each its own stages.
  Without stages anybody with the close key who may see the record decides, except the person who asked. The system never closes a record.
- Only people who may see the whole record can decide it, also when Settings names them. The department of the approver plays no part. The queue shows number and site only.
- `mayDecideClosure` says whether the reader is one of the people whose turn it is. The server checks it again when they decide.
- From "Awaiting closure" on, the record, its people, findings, actions, comments and files are locked. After a return they can be changed again.
- Opening again leaves the closed actions closed; new ones can be given. The record then goes through closing again.
- An inspection follows the same rules at `PUT inspections/{id}/request-closure` (`CanRequestEhsInspectionClosure`), `/close` and `/return-closure` (`CanCloseEhsInspection`), and
  `/reopen` (`CanReopenEhsInspection`), as the approval document `EhsInspectionClosure`. It can be asked for once it is submitted and every action is closed or cancelled.
  After a returned closing, or when it is opened again, it is "Submitted": findings and actions can be added, the answers stay locked. `/return` is another step: it sends the answers back to the inspector.
- An audit follows the rules of an inspection, with its own [keys and addresses](#audits).
- The inspector reads the status on their own page, not the closing details or reasons of the EHS team. Carrying out an inspection gives no right to decide about it.
- A record that waits to be closed is returned first and then cancelled. Cancelling is final and cancels the unfinished actions with it.
- Reasons have at most 1000 characters. They are in the history of the record, not in the approval log, which is read outside EHS.

## Printing

| Address | Key, beside one to see the record |
| --- | --- |
| `POST /api/v1/ehs/incidents/{id}/print` | `CanPrintIncident` |
| `POST /api/v1/ehs/observations/{id}/print` | `CanPrintObservation` |
| `POST /api/v1/ehs/inspections/{id}/print` | `CanPrintEhsInspection` |
| `POST /api/v1/ehs/audits/{id}/print` | `CanPrintEhsAudit` |

- The answer is everything for one sheet: the record as its page shows it, its findings, and all its actions. Comments on actions are not in it; files that were sent with them are named.
- Injury details are left out unless `withInjuryDetails` is sent, and sending it is refused without `CanViewInjuryDetails`. Left out means that they are not in the answer: who was involved, the injuries,
  and every file that shows an injury, also its name. `withInjuryDetails` in the answer says which of the two it is; the sheet must say so, and mark every page "Confidential" when they are in.
- The costs of an incident are left out unless `withCosts` is sent, and sending it is refused without `CanViewIncidentCosts`. The history line "Printed with costs" is seen only with that key.
- Files are named with their type, never sent. The client reads the pictures at the usual address with `CanViewEhsFile`. Without that key no file is named and `filesLeftOut` is true.
- It is a `POST` because it writes: the history of the record gets the line "Printed" with who and when. When injury details were included there is a second line that says so, which only people with `CanViewInjuryDetails` see.
  The version of the record does not change, so nobody's open form is out of date.
- A record can be printed in every status.

## Overview

| Address | Key |
| --- | --- |
| `GET overview` (numbers; inspections are counted for those who may see some) | any view key of incidents, observations or inspections |
| `GET overview/records` (open records with their actions; filters `kind`, `status`, `overdue`) | any view key of incidents or observations |

Both count only the records the reader may see whole. Nothing about injuries is in them, not even that somebody was hurt.

## Alerts and reminders

| Kind | Who is told |
| --- | --- |
| 200 incident reported, 201 observation reported | everybody with the view-all and the edit key of that kind, except the person who reported |
| 202 action given | the responsible person |
| 203 action returned | the responsible person |
| 204 action due or late | the responsible person; when it is late also their manager, if the rules say so |
| 205 inspection given, 206 inspection returned | the inspector |
| 207 inspection due or late | the inspector; when it is late also their manager, if the rules say so |
| 208 audit given, 209 audit returned | the lead auditor and the team; after a change only those who are new |
| 210 audit due or late | the lead auditor; when it is late also their manager, if the rules say so |
| 211 licence ends or ended | the person who looks after it; when it ended also their manager, if the rules say so |
| 212 regulation due for a check | the person who looks after it; when it is late also their manager, if the rules say so |

- When closing is returned, the person who asked gets the usual "approval rejected" alert, without the reason. When closing has stages in Settings, their approvers are alerted as for other documents. Without stages it waits in "My pending approvals" of those who may decide.
- The usual alert rules add recipients and channels to these. A report has no department yet when it is sent.
- An alert can leave Oryx by email, so it carries only numbers, titles, sites and dates: no person, injury or reason.
  When somebody was hurt, the title of the report is left out too, because it is still in the reporter's own words.
- An alert is stored in the same transaction as the change it is about. A correction tells people again only when the report becomes urgent by it.
- `EhsRemindersService` looks every hour. An action, or an inspection or audit that is not submitted, is reminded once before its due date (`remindDaysBefore`) and then every `repeatOverdueDays` while it is late.
  Each reminder has a key with the action, inspection or audit, the person, the due date and the day, so a restart or a second server sends nothing twice.
- A licence is warned about once from `warnLicenceDaysBefore` days before it ends, and then every `repeatOverdueDays` after it ended. The key holds the last day, so a renewal starts afresh. A check of a regulation works the same with `remindCheckDaysBefore`.

## Files

| Address | Key |
| --- | --- |
| `POST /api/v1/ehs/files/{owner}/{recordId}` | `CanAddEhsFile` |
| `GET /api/v1/ehs/files/{id}` | `CanViewEhsFile` |
| `DELETE /api/v1/ehs/files/{id}` | `CanRemoveEhsFile` |

A file that answers a question of an inspection is added to the owner `Inspection` with `?questionId=`. A signature is one picture; it must be removed before somebody signs again.
Other owners are `Regulation` (`CanEditEhsRegulation` to add or remove), `Assessment` (added by the person who recorded the check, while it is the newest) and `LicenceTerm` (added with `CanRenewEhsLicence`, until it is withdrawn).
Files of a check or a term are proof and cannot be removed (`Ehs.Kept`).
The record decides who may open its files, beside the key. EHS files have their own storage bucket, and the shared file address refuses that bucket.
The files of a training record use the owner `TrainingRecord`. The EHS team opens them with `CanViewSafetyCertificates` and adds them with `CanRecordSafetyCertificate`, a person opens their own, each beside the file key above, and only for safety certificates.
HR has its own addresses for the files of any training, with HR's keys: `POST training/records/{id}/files` and `GET training/files/{id}`.
These files stay with the record: nobody can remove one. A withdrawn record takes no more files, and the person can no longer open those it has.
Allowed are PNG, JPG, WebP, PDF, `.docx` and `.xlsx` without macros, up to 10 MB. The content decides the type, not the name.
Storage has no delete: a removed file can no longer be opened, but its content stays in storage.

## Logs

The activity log and the error log keep that something happened, but not the content, for everything under `/ehs` except the lists and rules.

## Keys at the start

The migration gives every active role `CanReportIncident`, `CanReportObservation`, `CanViewOwnEhsWork`, `CanAddEhsFile`, `CanViewEhsFile`
and `CanRemoveEhsFile`. All other EHS keys, with the nine for audits, the eleven for regulations and licences, the three for safety certificates, the four for printing, and the six for recording incidents and observations in full and for costs, go to nobody; an administrator gives them on the Roles page.

## Tests

`dotnet test tests/APP.Tests --filter FullyQualifiedName~APP.Tests.Ehs`. The PostgreSQL tests make and drop their own database;
set `ORYX_EHS_TEST_CONNECTION` to a local server and a role that may create databases.
