# FIN-R05-Q06 — Customer invoice recost, supersession, cancellation and legacy void

Date: 2026-12-23. Baseline: `desmond-latest` at `b05fe3be83c092ef160ec1994ca18d696d84c4f1`. Status: **source-qualified operational lifecycle; not legal invoice-void, AR reversal or tax policy.**

## 1. Questions

1. How does the current CommercialTransaction workflow preserve invoices when packing lists change or documents are rejected?
2. When can a current commercial transaction be cancelled, and what happens to its generated PFI/invoice identity?
3. How does the older Invoice workflow void an invoice and its waybills?
4. What is the boundary after dispatch or payment, and are superseded/voided documents reconciled into customer AR?

## 2. Pinned source evidence

| Source path | Blob SHA | Inspection purpose |
|---|---|---|
| `APP/Services/CommercialTransactions/CommercialTransactionService.Documents.cs` | `7b0d72e4df57146768372deb1fa4d361153ab312` | Current transaction cancellation, status and preserved record behavior |
| `APP/Services/CommercialTransactions/CommercialTransactionService.Recost.cs` | `ba6c422551729c666cfdc5b72c23b3c97207a91a` | Recost, revision snapshot, supersession and new document numbering |
| `APP/Services/CommercialTransactions/CommercialTransactionService.CustomerOrders.cs` | `4edb16f7ec44f7cebaf14b68494313974f892f1b` | Document approval, rejection and customer PO reconciliation transitions |
| `DOMAIN/Entities/CommercialTransactions/CommercialTransaction.cs` | `40940999cd670eb5633729256552d2ea20a9c355` | Current invoice identity and immutable revision snapshot fields |
| `tests/APP.Tests/CommercialTransactions/CommercialTransactionTests.cs` | `f269219cc4c11db45f711632a3601afae1a6111e` | Recost, rejection, cancellation, numbering and PO lock regression cases |
| `APP/Services/FinishedGoods/FinishedGoodsWorkflow.Corrections.cs` | `e97c499871a1cc34fffe400e7631f54c15d81e53` | Legacy Invoice void, allocation cancel/revise and dispatch/payment lock |
| `tests/APP.Tests/FinishedGoods/FinishedGoodsWorkflowTests.cs` | `a8f2be04ff1ef1b5d1557c47d49b0db889525be0` | Legacy invoice void, waybill invalidation and reissue test |
| `APP/Repository/ReportRepository.CustomerInvoices.cs` | `554d8828abad353abdaa6c4994d147402b28aaed` | Customer invoice report eligibility for current and legacy documents |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | Legacy AR aging population and payment subtraction |
| `docs/finished-goods-workflow.md` | `3d9ac3903a697f6581e58024e3149f44c405d8a1` | Documented operational finished-goods workflow |

These exact blobs were retrieved from the stated target baseline. Tests are inspected source, not tests executed during Q06.

## 3. Observed source behavior

### 3.1 Current CommercialTransaction recost

A packing-list edit/revision marks the live CommercialTransaction RecostRequired and increments its version. Editing is locked once the customer PO is reconciled/transaction approved; damaged packs not yet replaced also block edit/recost.

Recost is allowed only when status is RecostRequired or Rejected, all included packing lists are submitted and approved again, no source packing list has been cancelled/deleted/revision-flagged, and no unreplaced loading damage remains. It re-prices the current lists at today's prices. If an earlier PFI exists, it writes a CommercialTransactionRevision snapshot with prior PFI/invoice codes and timestamps, approval/sending metadata, prior price date and serialized line amounts/quantities/currencies; then increments RevisionNumber. It replaces current lines, clears PFI/invoice/sent/approval/rejection fields and returns the transaction to Priced. The next PFI/invoice is generated with an R-number suffix and must go through approval/sending again. Tests prove the replaced document and currency totals remain in revision history and the new document is not treated as already approved.

### 3.2 Current CommercialTransaction cancellation

Cancellation requires a reason, optimistic version match and a transaction whose customer PO has not been reconciled and which is not already Approved or Cancelled. If any goods remain loaded on a live LoadingRecord, cancellation is blocked until unloaded. Once allowed, the transaction is marked Cancelled, cancellation actor/time/reason are stored, unreleased packing lists are released, and the record/prices/documents remain for history. The service comment describes its PFI and invoice as kept voided records; there is no separate legacy Invoice row to set `Voided=true`.

The customer-invoice report includes only CommercialTransaction rows with Status Approved, InvoiceCode and InvoiceGeneratedAt in the report period. Thus a cancelled transaction is excluded from that invoice report by status, while its invoice code and document history remain on the cancelled transaction. The report does not list each superseded CommercialTransactionRevision as a separate invoice row.

### 3.3 Current rejection and PO transition

Document rejection requires a reason. Before PO reconciliation, the transaction becomes Rejected and can be recosted or cancelled. If rejection occurs after PO reconciliation, the service returns the transaction to PfiSent and clears CustomerPoReconciledAt/By so the customer PO must be reconciled again after corrected documents. A matching customer PO otherwise locks the packing lists from further edit. This preserves commercial workflow state; it does not define financial reversal.

### 3.4 Older Invoice void and post-dispatch boundary

The older `FinishedGoodsWorkflow.VoidInvoice` requires finance-authorised evidence. It voids only an unpaid invoice whose packing list has not been dispatched. If the allocation has dispatched or any linked CustomerInvoice payment is not Rejected, the service refuses void with the rule that a dispatched or paid invoice requires financial credit/reversal. When permitted, it marks the Invoice voided with actor/time/reason, voids linked ProductionOrderWaybills, clears the packing list's customer waybill/commercial-clearance markers, and clears the ProformaInvoice issued-invoice linkage so a replacement invoice may be issued. The test proves the voided invoice and waybill remain in history and payment is refused against the voided invoice before reissue.

The older packing-list Cancel/Revise paths require goods to remain on site and evidence that goods were counted back/unloaded. An active invoice must be voided before allocation cancellation. A dispatched/delivered/cancelled allocation cannot be revised through this path.

### 3.5 Financial integration boundary

Current CommercialTransaction revisions are operational snapshots of commercial documents and priced lines. The current path has no legacy Invoice row or CustomerInvoice Payment open item to reverse. The legacy path protects dispatched/paid invoices from voiding and requires financial credit/reversal, but the selected void method does not itself create that credit note or AR adjustment. Q04 already establishes that the operational CreditNote does not alter customer outstanding balance and has no direct open-item identity.

Therefore the two workflows preserve document history, but the inspected paths do not establish a complete invoice supersession/void → AR credit/reversal → tax adjustment → customer statement/Tally chain.

## 4. Qualification conclusion

Current commercial recost preserves superseded PFI/invoice identifiers and line snapshots, then clears the active invoice fields and requires new documents and approval. Current cancellation is pre-PO and pre-dispatch only, preserves the cancelled transaction record and excludes it from the customer-invoice report. Legacy Invoice void is permitted only before dispatch and without a non-rejected payment; it voids linked waybills and resets the proforma linkage. After dispatch/payment the legacy path requires a financial credit/reversal instead of void.

These are operational lifecycle facts. They do not determine when a legal invoice is voided, whether a corrected invoice is a replacement or credit/rebill, how tax is adjusted, whether an AR open item is reversed, or how a cancelled/superseded invoice is represented in Tally.

## 5. Required next research

1. Map current transaction revision/cancellation and legacy invoice void/reissue to the legal invoice register and open-item identity.
2. Trace the complete credit-note/refund/AR adjustment and tax-document lifecycle after dispatch/payment.
3. Obtain sanitized examples of recost before PO, rejection after PO, pre-dispatch cancellation, legacy invoice void/reissue, post-dispatch credit note and Tally voucher.
4. Verify customer-facing invoice PDF/print, number retention, void marking, supersession references and document delivery.
5. Obtain Finance/legal/tax approval for effective date, replacement/correction and closed-period treatment.
6. Add end-to-end reconciliation cases before any implementation or Tally cutover.

## 6. Proposed controls (not decisions)

- Preserve every issued/sent invoice identity and immutable line snapshot, including superseded, rejected, cancelled and voided documents.
- Distinguish pre-issue recost, pre-PO transaction cancellation, legacy pre-dispatch invoice void, post-dispatch credit note and post-payment reversal.
- Do not reuse invoice numbers or erase superseded/voided document history.
- Every post-recognition correction must link to original invoice/open item and use approved credit/reversal/adjustment, with tax and Tally reconciliation.
- Keep operational document status separate from accounting reversal status.
- Preserve FIN-D001 and the existing FG packing-list/dispatch outputs.

## 7. Proposed status

Q06 source qualification: **bounded tranche documented**. Legal invoice/tax treatment, AR reversal mapping, customer/Tally evidence and independent acceptance remain outstanding.
