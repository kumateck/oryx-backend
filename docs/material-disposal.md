# Expired material disposal

Open **Warehouse → Expired materials**, open an expired batch and choose
**Request disposal**. Select the shelf holding the material and record the reason.
The request covers the quantity on that shelf. When a lot is on more than one
shelf, each shelf has its own request and audit trail.

Open **Material disposals → Awaiting approval** to approve or reject someone
else's request. Approval records the decision and leaves stock on the shelf.

**My Pending Approvals** shows separate counts for raw and packaging disposals you
can approve or reject, and links to the matching tab of the disposal register.
The counts exclude your own requests and apply the pending queue's department
scope. Decisions are recorded in the register.
After physical disposal, open **Approved for disposal** and choose **Record
permanent disposal**. Enter the disposal evidence or certificate reference.

Completion records the quantity removed in the bin card and inventory ledger,
decrements the batch's stock, and retires the shelf stock row. The **Disposed**
tab retains the material, batch, AR number, quantity, shelf, people, timestamps,
approval reason and disposal reference.

The API rechecks effective expiry, live reservations, the shelf's ownership and
the quantity at each step. A live retest extension makes the stock ineligible.
The requested and approved quantity must match the quantity that is posted.

Assign the necessary **Warehouse / Expired Material Disposal** permissions
separately for raw and packaging materials. View, request, approve, reject and
complete each have their own grant. View and review are departmental unless the
actor also has the cross-department expiry grant. Requesting and completing
are limited to the actor's own stores. No roles are automatically granted the
new permissions.

Apply `20261202115755_AddExpiredMaterialDisposal` before enabling the workflow.
The integration test uses a disposable loopback database named
`oryx_material_disposal_test` via `ORYX_MATERIAL_DISPOSAL_TEST_CONNECTION`.
