# Environment, health and safety (EHS)

Incidents, observations, inspections, findings and the actions that follow from them. The parts arrive one after another.
So far there are the lists and rules a company sets up, the private files, who may see what, incidents and observations from the report to the finished details, findings, actions and the reminders about them,
closing a report, and the overview. Inspections follow.

## Set-up

| Address | Key |
| --- | --- |
| `GET /api/v1/ehs/lists/{kind}` | `CanViewEhsLists` |
| `POST /api/v1/ehs/lists` | `CanCreateEhsListItem` |
| `PUT /api/v1/ehs/lists/items/{id}` | `CanEditEhsListItem` |
| `DELETE /api/v1/ehs/lists/items/{id}` | `CanDeleteEhsListItem` |
| `GET /api/v1/ehs/rules` | `CanViewEhsRules` |
| `PUT /api/v1/ehs/rules` | `CanEditEhsRules` |

- There are seven lists: incident types, observation types, severities, injury types, finding types, cause types and effect types.
  The migration fills them with usual values. A choice that records use cannot be deleted; switch it off instead. One choice always stays on.
- The rules are one row. Saving sends the `version` that was read, and is refused with `Ehs.Changed` when somebody saved in between.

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
| `POST observations`, `PUT observations/{id}/own-report` | `CanReportObservation` |
| `GET incidents`, `GET incidents/{id}`, `GET incidents/{id}/history` | all or team, incidents |
| `GET observations`, `GET observations/{id}`, `GET observations/{id}/history` | all or team, observations |
| `PUT incidents/{id}/start`, `PUT incidents/{id}` | `CanEditIncident` |
| `POST incidents/{id}/witnesses`, `PUT` and `DELETE incidents/{id}/witnesses/{personId}` | `CanEditIncident` |
| `POST incidents/{id}/involved`, `PUT` and `DELETE incidents/{id}/involved/{personId}` | `CanEditInjuryDetails` and `CanViewInjuryDetails` |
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

## Findings and actions

All addresses are under `/api/v1/ehs`. Every step also needs sight of the whole record behind it; without that the record or action is "not found".

| Address | Key |
| --- | --- |
| `GET findings/of-report/{reportId}`, `GET actions/of-report/{reportId}` | all or team, for the kind of the report |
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

- Findings and actions change only while the report is "In progress". Afterwards they are locked with their comments and files.
- A finding is a part of the report: saving one sends the `version` of the report. A finding with actions cannot be deleted.
- An action has its own `version` and a number like `ACT-2026-0001`. It may belong to one finding of the same report.
- The responsible person must be a user who can sign in and holds `CanViewOwnEhsWork`. They see the action, but of the report only its number, title, site and status.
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
- A record that waits to be closed is returned first and then cancelled. Cancelling is final and cancels the unfinished actions with it.
- Reasons have at most 1000 characters. They are in the history of the record, not in the approval log, which is read outside EHS.

## Overview

| Address | Key |
| --- | --- |
| `GET overview` (numbers) | any view key of incidents or observations |
| `GET overview/records` (open records with their actions; filters `kind`, `status`, `overdue`) | any view key of incidents or observations |

Both count only the records the reader may see whole. Nothing about injuries is in them, not even that somebody was hurt.

## Alerts and reminders

| Kind | Who is told |
| --- | --- |
| 200 incident reported, 201 observation reported | everybody with the view-all and the edit key of that kind, except the person who reported |
| 202 action given | the responsible person |
| 203 action returned | the responsible person |
| 204 action due or late | the responsible person; when it is late also their manager, if the rules say so |

- When closing is returned, the person who asked gets the usual "approval rejected" alert, without the reason. When closing has stages in Settings, their approvers are alerted as for other documents. Without stages it waits in "My pending approvals" of those who may decide.
- The usual alert rules add recipients and channels to these. A report has no department yet when it is sent.
- An alert can leave Oryx by email, so it carries only numbers, titles, sites and dates: no person, injury or reason.
  When somebody was hurt, the title of the report is left out too, because it is still in the reporter's own words.
- An alert is stored in the same transaction as the change it is about. A correction tells people again only when the report becomes urgent by it.
- `EhsRemindersService` looks every hour. An action is reminded once before its due date (`remindDaysBefore`) and then every `repeatOverdueDays` while it is late.
  Each reminder has a key with the action, the person, the due date and the day, so a restart or a second server sends nothing twice.

## Files

| Address | Key |
| --- | --- |
| `POST /api/v1/ehs/files/{owner}/{recordId}` | `CanAddEhsFile` |
| `GET /api/v1/ehs/files/{id}` | `CanViewEhsFile` |
| `DELETE /api/v1/ehs/files/{id}` | `CanRemoveEhsFile` |

The record decides who may open its files, beside the key. EHS files have their own storage bucket, and the shared file address refuses that bucket.
Allowed are PNG, JPG, WebP, PDF, `.docx` and `.xlsx` without macros, up to 10 MB. The content decides the type, not the name.
Storage has no delete: a removed file can no longer be opened, but its content stays in storage.

## Logs

The activity log and the error log keep that something happened, but not the content, for everything under `/ehs` except the lists and rules.

## Keys at the start

The migration gives every active role `CanReportIncident`, `CanReportObservation`, `CanViewOwnEhsWork`, `CanAddEhsFile`, `CanViewEhsFile`
and `CanRemoveEhsFile`. All other EHS keys go to nobody; an administrator gives them on the Roles page.

## Tests

`dotnet test tests/APP.Tests --filter FullyQualifiedName~APP.Tests.Ehs`. The PostgreSQL tests make and drop their own database;
set `ORYX_EHS_TEST_CONNECTION` to a local server and a role that may create databases.
