# Credit notes (Costing)

A credit note records goods a customer returned, by batch.

- **Prepare** (`POST /api/v1/costing/credit-notes`, `CanCreateCreditNote`): the customer, the number of the waybill the goods
  came back on, and the batches. Batches come from `GET credit-notes/sold-batches`: only batches that were dispatched to that
  customer, with the number, date and price of the invoice that sold each. The price is never typed. It is the price after
  any discount, from the approved commercial transaction or, for older sales, from the invoice of the proforma route.
- **Sales Return** credits quantity × the invoice price. **Re-work** goods are repaired and sent back, so the line credits nothing.
- A batch cannot be returned for more packs than the customer received less the packs already credited. Notes waiting for approval
  count. Rejected and cancelled notes do not.
- One note has one currency. A batch without an invoice price can only be returned for re-work.
- **Approve / reject** (`CanApproveCreditNote` / `CanRejectCreditNote`): a direct approval (`docs/approvals.md`). The person who
  prepared it cannot decide it unless a workflow names them. The approver is the manager who signs the printed note.
- **Number**: `001/12/26` is number, month and year of approval. The count covers all departments and starts again from 001 each
  January. A note takes its number when approved, so a rejected one leaves no gap.
- **Cancel** (`CanCancelCreditNote`), with a reason, before or after approval. An approved note keeps its number.

A credit note does not change stock and does not change the customer's outstanding balance.

Migrations: `AddCreditNotes` adds the tables. `GrantCreditNoteKeys` gives each key to the roles that hold the matching
commercial transaction key: view, create, approve, reject and cancel.
