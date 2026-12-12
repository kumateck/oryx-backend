# Shift rostering

Every change to a roster passes one check on the server, `APP/Services/Shifts/ShiftRoster`, which applies the limits in `ShiftRules`. Assigning, importing, swapping and editing all use it. Add new ways to change a roster there too.

## Which days are rostered

A person is put on the days the shift type runs (`ApplicableDays`), from today or the schedule's start, whichever is later, to its end. Public holidays are left free unless the shift type has `RunsOnHolidays`. Approved leave and suspension take out only those days. An exit pass does not.

## What is refused

| Check | Rule |
| --- | --- |
| Person | Active, and in the schedule's department |
| Shift type | Belongs to the schedule |
| Overlap | No two shifts at the same time, including across midnight |
| Hours | Saved and planned shifts together stay within the daily limit and the Monday-to-Sunday weekly limit. The weekly limit is an average over the policy's `AveragingWeeks` (1 to 4), and every run of that many weeks must pass |
| Daily rest | The policy's hours between one shift and the next |
| Weekly rest | Every run of work is followed by the policy's weekly rest within seven days of its start |

The hours and rest rules use the working-hours policy in force on each day. Without a policy only the other checks apply. A deleted policy no longer applies.

`ShiftType.UnpaidBreakMinutes` is 0 or at least 60, and shorter than half the shift. It is not counted as working time, so 08:00 to 17:00 with a 60-minute break is 8 hours. It still counts as time at work for overlaps and rest. A shorter break is paid, so it stays at 0.

The check and the save happen under one lock per department, so two planners cannot both pass it for the same person.

Days with too few people, supervisors or trained staff are listed with the roster, and refused only when the roster rules say so. See [production staffing](production-staffing.md).

## Crews and patterns

A **crew** is a name, a department and its people. A person is in one crew at a time, and must be active in the crew's department when it is saved. Someone who leaves later stays listed with `CanBeRostered` false and is skipped when the crew is rostered.

A **pattern** is a cycle of up to 56 days, each a shift type or a day off. It belongs to no department. A shift type used by a pattern cannot be deleted.

`RosterCrews` puts several crews on a schedule in one step. `PatternStartDate` is day 1 of the pattern and `StartsOnDay` is the day each crew is on then, so three crews starting on days 1, 8 and 15 of a 21-day pattern cover three shifts between them. Send the same `PatternStartDate` for the next schedule to continue the rotation. With `ReplaceExisting`, the crews' shifts still to come on that schedule are replaced, except for anyone who is refused. Changing a crew or a pattern afterwards does not change shifts already rostered.

Every person goes through the same check as an assignment made by hand. Two things are advice only and come back as `Warnings`: more than three nights in a row, and a rotation that goes from night to afternoon to morning. A night shift is one with at least three hours between midnight and 05:00. The pattern list also shows the average weekly hours, and in `Problem` why the limits in force would refuse it.

## Draft, approval and publishing

A roster is a draft, then submitted, then published (`ShiftSchedule.RosterStatus`). Staff see only published rosters, and only those count in attendance reports and in finding rest days for overtime pay. The limits above count drafts too, so two rosters cannot promise the same person.

- **Submit** puts every shift still to come through the check again. It finds leave approved after rostering, people who left, and stricter limits, and refuses until they are corrected.
- **Approve** publishes. Anyone who planned shifts on the roster or submitted it cannot approve it. **Return** needs a reason; **withdraw** takes it back to draft. A submitted roster cannot change.
- **After publishing**, each change needs `CanChangePublishedShiftRoster` and a `reason`, raises `RosterVersion`, tells the people whose shifts differ, and keeps the shifts added and taken off in `ShiftRosterEvents` and `ShiftRosterChanges`. Cancelling a published schedule follows the same rule. History rows are only added.
- Every write starts with `OpenRoster` and ends with `SaveRoster` (`ShiftScheduleRepository.Approval.cs`). New ways to change a roster must use both.

`ShiftRosterRules` holds the company's choices, with these defaults: approval required, 14 days' notice, staff may ask for swaps. Without approval, submitting publishes. Late publishing is allowed. A daily job reminds planners, or approvers once submitted, from three days before the notice date and then weekly.

**Departments.** Planners and approvers work on their own department and its sub-departments. `CanPlanAllDepartmentShifts` covers every department. `ShiftPlanner` reads both from the database.

## Swaps and My shifts

`my-shifts` returns the signed-in person's own published shifts. No employee id is taken from the request.

A person asks a colleague in their department to take a shift, or to exchange it for one on the same roster. The colleague agrees, then someone with `CanApproveShiftSwap` who is neither of them approves. Both people pass the roster check when it is asked for, agreed and approved, with the exchanged shifts taken off first. Staff are told only that a colleague cannot take the shift, never why. A request stops if either shift changed, and expires when the day passes. An approved swap raises the version like any other change.

When the rule is "supervisors only", staff cannot ask. When swaps are not allowed, `POST shift-schedules/swap` is refused too.

A planner does not need either person to have an account. `POST shift-schedules/swap` replaces one person with another, or exchanges their shifts when `Return` names the second person's shift on the same schedule. Both pass the roster check with the two shifts taken off first.

## Endpoints

| Endpoint | Permission | Notes |
| --- | --- | --- |
| `POST shift-schedules/assign` | `CanCreateShiftSchedule` | People can be added to a shift that already has staff |
| `POST shift-schedules/assign/import` | `CanSubmitShiftScheduleReportUpload` | Saves the good rows and lists the others |
| `PUT shift-schedules/{id}/update-schedule` | `CanEditShiftSchedule` | Adds or removes people from `scheduleDate` to `endDate`; without `endDate`, that day only |
| `POST shift-schedules/{id}/roster-crews` | `CanCreateShiftSchedule` | All crews follow one pattern |
| `shift-crews` | `CanViewShiftCrews`, `CanCreateShiftCrew`, `CanEditShiftCrew`, `CanDeleteShiftCrew` | `GET shift-crews/candidates` lists a department's active people by name for the add and edit forms |
| `shift-patterns` | `CanViewShiftPatterns`, `CanCreateShiftPattern`, `CanEditShiftPattern`, `CanDeleteShiftPattern` | |
| `POST shift-schedules/swap` | `CanEditShiftSchedule` | One day |
| `GET shift-schedules/{id}/roster` | `CanViewShiftSchedule` | Status, what to correct, and history |
| `POST shift-schedules/{id}/roster/submit`, `/withdraw` | `CanSubmitShiftRoster` | |
| `POST shift-schedules/{id}/roster/approve`, `/return` | `CanApproveShiftRoster` | |
| `shift-roster-rules` | `CanViewShiftRosterRules`, `CanManageShiftRosterRules` | |
| `GET my-shifts`, `GET my-shifts/swaps` | `CanViewOwnShifts` | |
| `my-shifts/swaps` and its accept, decline, cancel; `my-shifts/{id}/colleagues` | `CanRequestShiftSwap` | |
| `shift-swaps`, `/{id}/approve`, `/{id}/reject` | `CanViewShiftSwapRequests`, `CanApproveShiftSwap` | |

Migration `20261212132100_AddShiftCrewsAndPatterns` gives the new keys to the roles that hold the matching shift schedule key.

Migration `20261212134939_AddRosterApprovalAndSwaps` adds the approval and swap keys. Submitting goes to roles that create schedules; approving, changing published rosters, deciding swaps and setting the rules to roles that manage the working hours policy; own shifts and asking for swaps to roles that see their own payslip. Roles that view or create schedules keep every department. Schedules that already have people on them start as published, version 1. It also adds an in-app alert for notification types 23 (roster) and 24 (swap).

Assigning, importing, changing and rostering crews answer 200 with `ShiftRosterResultDto`: who was assigned and for how many days, who was skipped and why, the holidays left free, and the shifts removed. When nobody could be assigned they answer 400 with the reasons.

Shifts that have passed cannot change. Once people are on a schedule its dates, department and their shift types are fixed, and so are the times, days, break and holiday setting of those shift types.
