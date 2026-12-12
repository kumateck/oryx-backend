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
- Nothing is edited or deleted by an upload. Correcting a missing clock-in waits for the customer to say who may do it.

`POST .../upload/{date}` stays for clients that cannot show skipped rows. It takes one day and refuses the file if any row is bad.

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
payroll. Every minute late or early is reported. Work outside a shift is listed from 30 minutes
(`AttendanceReports.OutsideShiftMinutes`). That limit is provisional until the customer sets theirs.

## Corrected

- `general-summary` failed when anyone was on official duty without a leave type. It also took any day of a schedule as
  today's shift, and left out people who came in without one. They now count as present, in none of the shift columns.
- `daily-summary` failed for anyone without a shift and measured night shifts within one calendar day.
- The HR dashboard counted clock-ins as people, so a clocked break raised attendance.
