# Product procedure copying and ATR stages

Copying a procedure (to/from products in the same or another department) keeps every
step, person, role and instruction. Each ATR instruction is linked to the **receiving**
product's own analytical raw data (ARD) for the same test stage and analysis type. The
sending product's document is never kept.

## Before saving

`GET /api/v1/product/{productId}/procedure-atr-matches?sourceArdIds=...` answers, for each
ARD in the procedure being copied, what the receiving product has: `Ready` (with its own
ARD), `Missing`, `Duplicate` (more than one for that stage and type) or
`SourceUnavailable`. It needs any key that changes a product's procedure. The desktop shows
the result per product and step, and keeps the copy blocked while an ATR is not settled:

- **Remove from list** removes that ATR from the copy. A critical step left with nobody
  assigned is left out as well, because nobody could complete it; the screen says so first.
- **Ask QC** calls `POST /api/v1/product/{productId}/procedure-atr-requests`. It alerts
  everyone who holds `CanCreateProductArd` through the normal alerts (kind 37,
  `ProductAtrNeeded`), once a day per product, stage and type. The caller needs an add,
  edit or delete key for the product's procedure on the page they use. No request record
  is kept: the copy unblocks when QC has created the document and the user checks again.

## When saving

`POST /api/v1/product/{productId}/routes` refuses (`Route.AtrProduct`) a procedure holding
an ATR with no ARD, a removed ARD or another product's ARD. One message names every affected
step, whose ATR it is and what to do. Nothing is replaced silently and the existing procedure
is kept. This covers copies and ordinary saves, including an older procedure that already
holds a wrong link: open the step and select the product's own ATR.

Before 22 December 2026 the server replaced a foreign ARD with the product's own while
saving. A desktop released before then sends the sending product's ARDs, so its copies of
procedures with ATRs are refused until the matching desktop release is active.

The server reloads the actor's grants inside the replacement transaction immediately before
writing. Add, edit and delete requirements come from the actual changes. The procedure is
replaced atomically. There is no new permission key and no migration.

## Finding procedures copied with the wrong ATR

Run `detect_foreign_procedure_atrs.sql` (read only). The first result lists saved procedures
whose ATR belongs to another product, was removed or was never selected, and how many own
documents fit (`own_matches`). The second lists batches started from such a procedure; a
batch keeps the links its procedure had when production started.

- `own_matches` = 1: open the product's procedure, select its own ATR at that step and save.
  This keeps the normal permission checks and audit.
- `own_matches` = 0: QC creates the ARD first. More than 1: QC keeps one first.
- Running batches: use the existing production procedure repair after the product's procedure
  is corrected. Leave finished batches as they are; they are records.

A bulk correction would be a separate, approved data repair.

Validation is covered by `ProductProcedureCopyTests`, existing product permission
and deleted-product tests, and the desktop procedure mapping, copy-hook and editor
selection tests. The optional PostgreSQL test uses
`ORYX_PROCEDURE_COPY_TEST_CONNECTION` to create/drop its own disposable database;
it executes the real stage-resolution query and deliberately fails an insert to
verify that the prior procedure and assignments survive rollback. It also runs the
detection script against a correct and an incorrect procedure.

The first version was verified on 21 November 2026: 26 focused backend/permission/deleted-product checks
passed; a second run including permission-catalog checks and the real PostgreSQL
rollback test passed all 22 checks. Desktop mapping/copy/editor suites passed all
17 checks, including both copy directions, denied writes, per-target stage errors
and the preselected Bulk document in the editor. TypeScript and API generation
checks passed. React Doctor reported no issues after correcting the review list's
stable keys. No application database was migrated and no deployment was performed.
