# Attendance import and reports

Staff clock in on the customer's own attendance system. Its Excel export is uploaded to Oryx, so every figure here is
as current as the last upload. Nothing may depend on knowing who is on site now; live rules use the roster.

## Import

`POST /api/v1/attendance-records/upload` (`CanSubmitAttendanceReportUpload`), multipart field `attendance`, `.xlsx`.

- One file may cover several days. Good rows are saved. Each bad row is returned with its number and the reason.
- Columns are found by heading (`EmpId`, `Staff number`, `Time`, `WorkState` and similar). Without known headings they are
  staff number in column 1, time in column 3 and state in column 4.
- Times are real Excel dates, `dd/MM/yyyy HH:mm[:ss]` or `yyyy-MM-dd HH:mm[:ss]`. They are the site's wall clock, stored as
  UTC, which is the same thing in Ghana. A site in another time zone would need a conversion here.
- A record is the same person, second and state. Records already saved are counted and left alone, so sending a file twice
  changes nothing. Uploads take turns through an advisory lock.
- Nothing is edited or deleted by an upload.

`POST .../upload/{date}` stays for clients that cannot show skipped rows. It takes one day and refuses the file if any row is bad.

## Corrections by HR

When the attendance system missed a clock-in or clock-out, HR enters it with a reason. It is stored in `AttendanceCorrections`,
beside the uploaded records, which never change.

| Endpoint | Key |
| --- | --- |
| `GET attendance-records/corrections` | `CanViewAttendanceCorrections` |
| `GET attendance-records/corrections/people` | `CanCreateAttendanceCorrection` |
| `POST attendance-records/corrections` | `CanCreateAttendanceCorrection` |
| `PUT attendance-records/corrections/{id}/withdraw` | `CanWithdrawAttendanceCorrection` |

- A correction counts like a clock-in or clock-out in every report, and the day is marked `corrected`.
- It does not make a day count as uploaded, so it cannot turn anyone else's day into an absence.
- It is withdrawn with a reason, not edited or deleted. A withdrawn line stops counting and stays in the list.
- Nobody corrects their own attendance. Future times, and the same state within 5 minutes of another record, are refused.
- No role gets these keys from the migration. An administrator assigns them.

## How attendance becomes shifts

`AttendanceRules` pairs clock-ins with clock-outs and `AttendanceBook` sets them against the roster. Every report reads the
same lines.

- Work belongs to the rostered shift it overlaps most, so a night shift stays on the day it started.
- The same state again within 5 minutes is one press. A clock-out more than 20 hours after a clock-in is not its pair.
- A clock-in or clock-out without a pair belongs to a shift up to 6 hours away. Its hours are unknown and count as none.
- Only shifts on a published roster count. A draft is not yet what staff were asked to work.
- Work without a shift is kept on the day it started. Gaps under 4 hours continue the same day.
- The shift's unpaid break is taken off planned hours. It is taken off worked hours too, less any part of it that was
  clocked, when the person worked more than half the shift. A paid break is taken off only when it is clocked.
- A shift that runs on public holidays is expected to be worked on them.
- Someone is absent only when the shift has ended, a clock-in exists for that day somewhere on site, and there is no
  approved leave, absence, official duty, suspension or public holiday.
- A missing clock-out is reported only once attendance exists for the day the shift ended. Until then it is not finished.

## Reports

| Endpoint | Key | Longest period |
| --- | --- | --- |
| `GET attendance-records/reports/exceptions` | `CanViewAttendanceExceptionsReport` | 92 days |
| `GET attendance-records/reports/hours` | `CanViewAttendanceHoursReport` | 92 days |
| `GET attendance-records/reports/trend` | `CanViewAttendanceTrendReport` | 366 days |

All take `startDate`, `endDate` and an optional `departmentId`, and follow the shared department rule for reports.
Migration `20261212100000_GrantAttendanceReportPermissions` gives the first two to roles with
`CanViewDailyAttendanceReport` and the trend to roles with `CanViewDepartmentAttendanceReport`.

Extra hours are time beyond the planned shift plus all work without one. They are not approved overtime and do not reach
payroll. Every minute late or early is reported.

`attendance-records/settings` (`CanViewAttendanceSettings`, `CanManageAttendanceSettings`, given to no role) holds the
company's limits: late after more than 15 minutes, early by any minute, and work outside a shift from 30 minutes. A change
applies to every report at once, past days included. An approved exit pass, absence, leave or official duty for the day
excuses lateness and leaving early.

## Daily summary and dashboard

`general-summary` and `export` take an optional `date`, because attendance is often uploaded a day later. Each person is
counted once: present, absent, permission (an approved one or two day absence), leave, unpaid leave, sick, maternity,
official duty, suspended or not recorded. Absent has the meaning above. Staff numbers are everybody employed that day.
Present staff are split by when their shift starts: early morning from 05:00, morning from 07:00, afternoon from 11:00 and
night from 17:00. Sick and maternity leave are recognised by those words in the name of the leave type.

The HR dashboard and the daily attendance rate compare people who came with people absent without a reason. Staff on leave
or without a shift are in neither. A dashboard period over 366 days uses its last 366 days.

## Corrected

- `general-summary` failed when anyone was on official duty without a leave type. It also took any day of a schedule as
  today's shift, and left out people who came in without one. They now count as present, in none of the shift columns.
- `daily-summary` failed for anyone without a shift and measured night shifts within one calendar day.
- The HR dashboard counted clock-ins as people, so a clocked break raised attendance.
