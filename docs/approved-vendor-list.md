# Approved vendor list

Date: 2026-11-19. QA's Approved Manufacturer List for Raw Materials (Annexure QAD/SOP/007/A03-06), as a document with revisions.

## Model

- `ApprovedVendorLists`: Annexure No., Revision No., Supersedes, the revision it was revised from, and a status. Status is Draft, Pending (in review or awaiting approval), Approved (the current list), Superseded or Rejected. Filtered unique indexes allow one current list and one revision in preparation (Draft or Pending).
- `ApprovedVendorListLines`: material (raw only), manufacturer, supplier, Qty/Pack (kg), approval month and validity month. Months are stored as their first day. Procurement can no longer use a line from the first day of its validity month (owner, 2026-11-20): a line valid to "Jun 27" is refused from 1 June 2027. The validity month must therefore be after the approval month.
- `ApprovedVendorListApprovals`: its approval stages.

Lines reuse the material ↔ manufacturer (`ManufacturerMaterials`) and supplier ↔ manufacturer ↔ material (`SupplierManufacturers`) mappings. A new manufacturer or supplier name creates the record (`CanCreateManufacturer` / `CanCreateVendor`). A missing mapping is added (`CanUpdateManufacturerDetails` / `CanUpdateVendorDetails`, or the create key for a new record). Grants are reloaded before the write.

## Flow

1. **Prepare** (`POST approved-vendor-list`, first list only) or **revise** (`POST approved-vendor-list/revise`, from the current approved list). A revision's Supersedes is the current revision number, and its revision number must be higher.
2. **Save draft** (`PUT approved-vendor-list/{id}/draft`) keeps the revision in Draft. It can start with zero materials. New manufacturer and supplier names are stored on the draft until submission. Saving and submitting require the current draft version so concurrent changes are detected.
3. **Submit for review** (`POST approved-vendor-list/{id}/submit`) requires at least one line. It resolves and creates mappings with the relevant master-data permissions, changes the revision to Pending and opens the document review (Checked by).
4. **Correct** (`PUT approved-vendor-list/{id}`) while a list is awaiting review or returned. The edit is recorded on the review. A returned list is sent back for review with the edit key. Correcting the current approved list opens a new review on the same record and keeps its Revision No. and Supersedes values. The last signed details control procurement and current-list printing until final approval.
5. Confirming the review starts the approval engine (`ApprovedVendorListApprovalHandler`). Without a configured workflow the list is approved automatically after the check. Final approval applies a correction to the same revision. Approval of a numbered revision makes its predecessor Superseded. Older corrections saved as separate records keep their history, and the overview lists only the last approved copy of each corrected revision.
6. Rejected corrections restore the same list to Approved with its last signed details. Rejected numbered revisions and all review and approval decisions are retained for audit.
7. **Delete** (`DELETE approved-vendor-list/{id}`) is available for any revision and requires `CanDeleteApprovedVendorList`. It removes the selected revision from list, detail, print, review and approval queues. Deleting a draft requires a reason. The deletion time and actor, reason, lines, review and approval history, and links from later revisions are retained. Deleting the current list ends its procurement restrictions until another revision is approved. Deleting a revision in preparation frees that slot for a replacement.

## Procurement blocking (`ApprovedVendorRules`)

Owner's decisions (2026-11-19):

- A material with no line on the current approved list is unrestricted.
- A listed material may use only a supplier, or manufacturer, on one of its lines that has not lapsed.
- A lapsed or missing line blocks that supplier or manufacturer for that material only.

| Where | Checks |
| --- | --- |
| Sourcing create and update (`RequisitionRepository`) | supplier per material |
| Recording quotation prices (`SupplierQuotationPriceRecorder`) | the quotation's supplier for each priced material |
| Awarding quotations (`ProcessQuotationAndCreatePurchaseOrder`), all checked before any order is created | supplier per material |
| Purchase order create, and revision AddItem | the order's supplier per material |
| PO invoice create and update | each manufacturer against the order's supplier and materials |
| Shipment invoice create and update | manufacturer per material through the order's supplier |

Errors are validation errors that name the supplier or manufacturer and the material. They say whether the line is missing or lapsed, and when it lapsed.

## Permissions

| Key | Endpoints | Granted by migration to |
| --- | --- | --- |
| `CanViewApprovedVendorList` | list, read, options, mappings; review read | nobody |
| `CanCreateApprovedVendorList` | create | nobody |
| `CanEditApprovedVendorListDraft` | save draft | holders of either create or revise, with the same access types |
| `CanSubmitApprovedVendorList` | submit draft for review | holders of either create or revise, with the same access types |
| `CanEditApprovedVendorList` | correct; review resubmit | nobody |
| `CanDeleteApprovedVendorList` | delete a revision in any status | nobody; assign explicitly (Quality Assurance → Approved Vendor List) |
| `CanReviseApprovedVendorList` | revise | nobody |
| `CanReviewApprovedVendorList` / `CanReturnApprovedVendorList` | review confirm / return | nobody |
| `CanApproveApprovedVendorList` / `CanRejectApprovedVendorList` | approval decide (`DecisionKey`) | nobody |
| `CanPrintApprovedVendorList` | print | nobody |
| `CanViewApprovedVendorEligibility` (Procurement) | eligibility | holders of the sourcing, quotation response, vendor pricing selection, PO create/revise, PO invoice and shipment invoice create/edit keys (`GrantApprovedVendorEligibility`) |
