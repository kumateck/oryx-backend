# Return submitted tests for correction

## Before COA generation

QC checking can return the current submitted product, raw material, or packaging worksheet to **Under test**. A nonblank reason (at most 2000 characters) is required. The original submitted response, formula evidence and authors remain immutable. A linked correction draft retains its answers, question/revision identities, repaired formula configuration, sample and field assignments. Governed formula execution and repaired results must be recalculated in the new cycle; previous finalization evidence is never reused.

When recalculating a repaired field, Oryx follows the recorded returns for the same test and form to identify the current draft. A request for a previous response cannot recalculate the new draft. If multiple worksheets remain without a return linking them, Oryx reports a worksheet conflict and leaves the results unchanged.

Only assigned analysts with current testing permission may edit or resubmit a correction. A certificate is blocked until it is resubmitted. Product analysis actor/date are recorded on resubmission. Material retests reopen their own testing progress and leave the batch frozen. Checked, approved, rejected, superseded, and formal QA rework records cannot use this pre-COA action. Existing post-approval rework remains separate.

The history shows every return's actor, time and reason on both the checking and analyst entry/progress pages. Product history is under Quality Control / Analytical Test Request Products; raw/packaging history is under Quality Control / Goods Receipt Note. Administrators explicitly assign the six new permissions; none are automatically granted:

- CanReturnProductTestForCorrection / CanViewProductTestCorrectionHistory
- CanReturnRawMaterialTestForCorrection / CanViewRawMaterialTestCorrectionHistory
- CanReturnPackagingMaterialTestForCorrection / CanViewPackagingMaterialTestCorrectionHistory

Each variant has a permission-named GET and POST at `/api/v1/test-corrections/{responseId}/product`, `/raw-material` or `/packaging-material`. The server checks the stored kind, current grants and record state; variant paths cannot authorize another kind. Correction and legacy certificate writes share subject locks inside transactions. The unique source response prevents duplicate returns. History and returned response/answer evidence have PostgreSQL write guards, with application guards as well. Deploy `AddTestCorrectionReturns` and the backend before the desktop. No existing records or grants are rewritten.

Validation covers variant deny/allow, reason validation, repeated cycles, copied answers, resubmission gates, retest holds, repaired formula pins, named endpoint policies, catalog registration, and PostgreSQL audit protection/concurrent returns. Frontend tests cover reasons, variant endpoints, history-only access, wrong-kind permission and stale certificate errors. Browser visual verification was unavailable in this chat; no live database or deployment was changed.

## From a pending COA

**Return to worksheet** requires an assigned approver, the current COA version and a reason of 1–2000 characters. The server checks the actual test kind and the active approval stage. A pending request with the preparer must be resolved first. Formal rework and closed records retain their existing workflows.

The original readings, checked certificate and prior signatures stay on file. The remaining stages close without a rejection. The analyst and preparer receive an in-app notice. The correction history records the reviewer, time and reason. The analyst corrects and submits the copied worksheet, then the checker generates a new certificate to start approval at the first stage.

Assign the applicable new permission under Quality Assurance / Pending Approvals. None are granted automatically. Each route is a POST under `/api/v1/pending-certificates/{responseId}/`.

| Path | Permission |
| --- | --- |
| `product/worksheet-return` | `CanReturnProductCertificateToWorksheet` |
| `raw-material/worksheet-return` | `CanReturnRawMaterialCertificateToWorksheet` |
| `packaging-material/worksheet-return` | `CanReturnPackagingMaterialCertificateToWorksheet` |
