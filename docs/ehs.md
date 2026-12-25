# Environment, health and safety (EHS)

Incidents, observations, inspections, findings and the actions that follow from them. The parts arrive one after another.
So far there are the lists and rules a company sets up, the private files, who may see what, and incidents and observations from the report to the finished details.
Findings, actions, closing and inspections follow.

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
