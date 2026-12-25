# Environment, health and safety (EHS)

Incidents, observations, inspections, findings and the actions that follow from them. The parts arrive one after another.
This first part has the tables, the lists and rules a company sets up, the private files, and who may see what.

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
