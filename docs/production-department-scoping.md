# Production department scoping (2026-10-31)

Production departments (Beta Lactam, Oral Solid, Oral Liquid, Ointment) work apart, and so
do the warehouses inside them. A role of the **Production** type is held by people in several of
those departments (for example nine General Manager Production users across four departments),
so anything assigned to that role is meant for the holders in the record's own department.

My Pending Approvals uses the approver's current department type. A Production user
only sees approvals for their own department, including named and delegated
assignments. Users outside Production see their assigned approvals across departments.

| Area | Where | Change |
| --- | --- | --- |
| My Pending Approvals, counts and queue-based decisions | `ApprovalDepartmentScope`, `PendingApprovalQueries` | Use the record's department. For material stock adjustments, every counted shelf must be in the approver's department. If a record has no owning department field, use its employee or author where applicable. A delegation must satisfy both people's department scopes. |
| Alerts | `AlertDepartments`, `AlertProcessor` | People in a Production department receive only alerts about their own department. Everyone else receives every alert their rules give them, whichever department it came from. The department comes from the alert, or else from its record: batch records, production steps and exceptions, leave, overtime, staff requisitions, rosters, swaps, handovers, training, contracts, leavers and shipments (which can serve several). Named assignees are always kept. |
| Production board | Migration `ScopeProductionStepAssigneesToDepartment`, step-user query filter | Runs started before role scoping (May 2026) listed every production manager. Unfinished steps of unfinished runs drop people from another production department when someone who stays covers the same action. Removed step assignees are now hidden, which they previously were not. Down restores exactly the rows the migration hid. |

New runs were already scoped when steps are created (`ProductionScheduleRepository`, Aug 2026),
and products are already filtered to the user's department by the global query filter.

Checked against the 2026-10-30 client copy (in a rolled-back transaction): the repair hides 555
assignments on 3 May runs, and all 70 step/action pairs remain covered.

Expired-material alerts go to the production departments whose warehouses hold the batch, on a shelf or as
issued stock, the same test as the expired materials page. When no department can be found for an alert,
production people are left out and everyone else in the rule is told.

The rule looks at the type of department a person sits in, never at the name of their role, so it holds for every
role. Alerts that choose people by permission follow it too (`AlertDepartments.MayTell`): step exceptions, ending
training, contracts and probation, late leavers, and planners of every department. If only people in another production
department hold the permission, nobody is told. Roster alerts still go first to the roster's department and its parent.

Not changed: users assigned explicitly on a product route are kept as configured.
