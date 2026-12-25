# Production department scoping (2026-10-31)

Production departments (Beta Lactam, Oral Solid, Oral Liquid, Ointment) work apart, and so
do the warehouses inside them. A role of the **Production** type is held by people in several of
those departments (for example nine General Manager Production users across four departments),
so anything assigned to that role is meant for the holders in the record's own department.

My Pending Approvals uses the approver's current department type. Production users
normally see work from their own department. Users outside Production see their
assigned approvals across departments.

**Non-production roles.** When an open stage names a role of the **Non-production** type, the role's
current members see and decide that document whichever department or division it belongs to. This covers
every approval type (`ApprovalRoles`), including documents that were waiting before they joined the role.
Membership is read again at each decision, so leaving the role ends the access. A named user, a production
role or a delegate still follows the department rule. Only the document waiting for that role opens; the
rest of the other department's records stay closed. Approving and rejecting still require their permissions.

**Customer orders** (`CommercialTransaction`). One approval covers packing lists of several
departments, so the department rule does not apply. A Production user sees and decides them when the
workflow names them or their role and they hold the approve or reject permission.

Finished goods are approved by **division**, not by department (2026-12-14). Beta work goes to the
Beta department, and non-Beta work to every non-Beta production department together. A Production
user sees finished goods transfer notes, finished goods stock adjustments, allocations, proforma
invoices, customer quotations and customer orders whose products are of their department's
division, whichever department made or holds them. An order or invoice with products of both
divisions reaches both. A finished goods stock adjustment needs every counted note in the division.
A delegation reaches finished goods only when both people are in the same division. Users outside
Production still see these across divisions. The division comes from `Product.Division` and the
approver's `Department.Division` (`FinishedGoodsDivision`); it is read in a separate query, because
the product and warehouse filters hide other departments from Production users and
`IgnoreQueryFilters` inside the queue query would turn off that query's other filters too.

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
