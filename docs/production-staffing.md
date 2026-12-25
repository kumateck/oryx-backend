# Production staffing

What a line needs on a shift, what people are trained in, who may sign a batch step, and what one shift tells the next. Rosters themselves are in [shift rostering](shift-rostering.md).

Nothing here changes an existing site until it is set up. With no signing rules every step is signed as before, and with no staffing needs no roster is short.

## Skills and training

A skill names something a person must be trained in, how many months the training lasts, and the batch steps (operations) that need it. A skill can be marked as supervisory.

A skill can also be a safety certificate, with the body that usually issues it. Its records then show on the EHS pages too, where the EHS team can record and withdraw them with its own keys: see [EHS](ehs.md#safety-certificates). HR keeps every record and key it had.

`isSafetyCertificate` and `usuallyIssuedBy` may be left out when a skill is saved. They then stay as they are; an empty text clears the issuer.

A training record says who completed which skill, when, and the last valid day. Records are never edited or deleted. Later training replaces the earlier one, and a wrong record is withdrawn with a reason. `APP/Services/Training/CurrentTraining` decides who is trained on a day; use it everywhere.

A record can have a document number, who issued it, and files such as a scan of the certificate. All are optional. Files are private: they are stored as [EHS files](ehs.md#files), open only for people who may see the record, and stay with it.

`POST training/records` returns the ids of the new records, one for each person.

A daily job tells holders of `CanCreateTrainingRecord`, and the person themselves, once about each record that runs out within 30 days. For a safety certificate it also tells holders of `CanRecordSafetyCertificate`. Nobody is told twice.

## Staffing needs

A need belongs to a department and a line (shift category), for one shift type or for every shift. It sets the smallest team, how many of them are supervisors, and how many must hold each skill. A need for one shift is used in place of the line's need for every shift.

`StaffingCheck` compares the needs with a roster. It also counts people whom the department's other schedules put on the same line and shift. The roster state returns what is short as `gaps`. They are only shown, unless the roster rules have `StopShortRosters`; then submitting or publishing is refused with `ShiftRoster.Short`.

## Signing a batch step

`StepSigningCheck` runs before a step is started or completed, final packing is recorded or a transfer note is raised. It checks, as the signing rules say:

- **Shift:** the person has a published roster shift or approved overtime now, with the grace minutes on either side. Clock-in readings are not used, because they arrive later from an outside system.
- **Training:** the person has current training in every skill the step's operation needs.

| Mode | What happens |
| --- | --- |
| Not checked | Nothing |
| Warn | `ProductionStep.ReasonNeeded`. Send the same request again with a reason and it is signed |
| Stop | `ProductionStep.ExceptionNeeded`. The person asks for an exception and someone else decides |

A `StopFrom` date turns Warn into Stop on that day. While a request waits, the answer is `ProductionStep.ExceptionWaiting`.

An approved exception is used once, within 24 hours, by that person, for that step and action. An exception for being off shift does not cover missing training. Nobody decides their own request. Each reason, request and decision is kept, and signing with one is written to the batch's activity log.

A login with no active employee counts as a problem, because neither check can be made. Steps that the system completes after other work, such as issuing a batch record, releasing a test or issuing stock, are not checked.

## Shift handover

The shift that is leaving writes one handover for each line, day and shift: work done, problems, equipment, safety and the batches still open. It stays a draft until it is handed over, and is never changed after that. Someone else receives it, with a comment if needed.

People work with the handovers of their own department and the ones under it, or all of them with `CanPlanAllDepartmentShifts`. Signed handovers stay readable when a line or shift is deleted later.

## Endpoints

| Endpoint | Key |
| --- | --- |
| `GET training/skills` | `CanViewSkills` |
| `POST`, `PUT`, `DELETE training/skills` | `CanCreateSkill`, `CanEditSkill`, `CanDeleteSkill` |
| `GET training/records`, `GET training/files/{id}` | `CanViewTrainingRecords` |
| `POST training/records`, `POST training/records/{id}/files`, `GET training/trainees` | `CanCreateTrainingRecord` |
| `PUT training/records/{id}/withdraw` | `CanWithdrawTrainingRecord` |
| `GET staffing-needs` | `CanViewStaffingNeeds` |
| `POST`, `PUT`, `DELETE staffing-needs` | `CanCreateStaffingNeed`, `CanEditStaffingNeed`, `CanDeleteStaffingNeed` |
| `GET`, `PUT step-signing/rules` | `CanViewStepSigningRules`, `CanManageStepSigningRules` |
| `GET step-signing/exceptions` | `CanViewStepExceptions` |
| `POST step-signing/exceptions` | The key of the step, final packing or transfer note being signed |
| `PUT step-signing/exceptions/{id}/approve`, `reject` | `CanApproveStepException` |
| `GET shift-handovers` | `CanViewShiftHandovers` |
| `POST`, `PUT`, `DELETE shift-handovers`, `PUT shift-handovers/{id}/hand-over` | `CanWriteShiftHandover` |
| `PUT shift-handovers/{id}/receive` | `CanReceiveShiftHandover` |

The migration `AddProductionStaffingLink` adds the tables and gives the new keys to roles that hold the matching existing key. Staffing needs use a unique index that treats empty values as equal, which needs PostgreSQL 15 or later.
