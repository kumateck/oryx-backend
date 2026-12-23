# FIN-R04-Q09 — Legacy shipment-invoice paid-flag writer versus Payment subledger

Date: 2026-12-23. Target: `desmond-latest`, baseline `5069a48a9862f8490b0b1d478ab75597e93e06d4` (merged PR #2212). Status: source-confirmed alternate-writer mismatch; research only. No code or production data changes.

## 1. Source pins

| Source | Blob SHA | Qualified boundary |
|---|---|---|
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | Single and bulk shipment invoice PaidAt writers |
| `API/Controllers/ProcurementController.cs` | `910816592ace96b63acc03f9b4362298fdc598a8` | Two `CanRecordPayment` endpoints for legacy paid flags |
| `DOMAIN/Entities/Shipments/ShipmentDocument.cs` | `015b3254b73fda526b5a855ce0b20221bdf117ea` | ShipmentInvoice.PaidAt field |
| `APP/Repository/PaymentBalanceQuery.cs` | `bb2812445b7090918ff1f5ce78ac0951405d4b16` | Payable balance derives from approved Payment rows |
| `APP/Repository/PaymentRepository.ReportData.cs` | `b0457f582cedc97df38ee84be7c4080296240318` | AP aging derives payment sums from approved Payment rows |
| `APP/Repository/SupplierRelationshipRepository.Spend.cs` | `3107ce7710dc43d156fa06ca91d97248ff296bda` | Supplier spend derives from approved Payment rows |
| `DOMAIN/Entities/PurchaseOrders/BillingSheet.cs` | `c37c1aec4435145c078c080568460f492a993300` | BillingSheet.Status and individual charge.Paid are separate fields |
| `APP/Repository/ProcurementRepository.cs` | `643610e6f9ee1c0bc08dd7c2bbc0d1c79335f0a7` | Shipment invoice detail reads PaymentBalanceQuery for amount paid/outstanding |

## 2. Legacy PaidAt endpoints

The Procurement API exposes:
- `PUT /api/v1/procurement/shipment-invoice/paid/{shipmentInvoiceId}`
- `PUT /api/v1/procurement/shipment-invoice/paid/multiple`

Both are authorized with `CanRecordPayment`. Their controller descriptions say they mark shipment invoices as paid and record the time.

The single writer:
1. loads the ShipmentInvoice and its items;
2. rejects a no-charge shortage make-up invoice;
3. loads the associated BillingSheet, if any, and sets `BillingSheet.Status = Paid`;
4. sets `ShipmentInvoice.PaidAt` to the supplied date or current UTC;
5. saves the two entities.

It does not call `PaymentRepository.RecordPayment`, create a Payment row, capture amount/currency/method/reference, record a bank account/beneficiary or attach bank settlement evidence.

The bulk writer:
1. rejects an empty list and no-charge shortage make-up IDs;
2. uses one `ExecuteUpdateAsync` to set `ShipmentInvoice.PaidAt` and updater;
3. uses a second `ExecuteUpdateAsync` to set associated `BillingSheet.Status = Paid`;
4. does not call PaymentRepository or create Payment rows.

The bulk method has no explicit transaction around the two set-based updates in the inspected source. It also does not verify that every requested ID matched a ShipmentInvoice before returning success. These are source observations; runtime failure and data impact have not been tested.

## 3. Mismatch with the current payment subledger

Other inspected current finance paths derive amounts paid from approved Payment records:
- `PaymentBalanceQuery` sums approved Payment rows for the payable type/id/currency.
- ShipmentInvoice detail calls PaymentBalanceQuery and sets `AmountPaid` and `OutstandingBalance` from that result.
- AP aging `LoadPaymentSums` includes approved Payments for ShipmentInvoice and the other payable types.
- Supplier spend summary includes approved Payments linked to ShipmentInvoice, BillingSheet and PurchaseOrderInvoice.

Those paths do not include ShipmentInvoice.PaidAt as an amount-paid substitute. Therefore, invoking either legacy PaidAt endpoint can make the operational ShipmentInvoice (and associated BillingSheet status) say paid while the Payment-derived balance and supplier spend/AP reports still show the full amount outstanding. This mismatch is directly implied by the inspected source; actual production use/frequency is unknown.

This is not evidence that every historical PaidAt record is wrong. It is a requirement to reconcile legacy flags against actual cash evidence and Payment rows before migration or cutover. Do not backfill Payment rows from PaidAt alone: PaidAt contains no amount, currency, method, reference or bank proof.

## 4. Finance and migration disposition

Before enabling native finance or relying on AP balances:
- inventory all ShipmentInvoice rows with PaidAt set and compare to approved Payment rows, supplier statements, bank statements and Tally;
- determine whether each PaidAt entry represents actual payment, manual status override, partial payment, offset, or other operational convention;
- resolve amount/currency/reference/settlement from independent evidence;
- preserve the original PaidAt value and actor as legacy evidence, without treating it as a posted settlement;
- prevent new usage of the legacy endpoints only after a separately approved backward-compatible migration plan and consumer impact review;
- define how BillingSheet.Status relates to charge-level Payment records and individual charge.Paid flags.

No automatic journal or Payment backfill is authorized. No live data or current production endpoint use was inspected.

## 5. Additional proposed acceptance scenarios

Not executed:
- R04-O90: invoke single legacy PaidAt endpoint without a Payment; show operational PaidAt separately and do not reduce Payment-derived outstanding or supplier spend.
- R04-O91: invoke bulk legacy PaidAt endpoint; verify every requested ID matched and both updates are atomic, or expose a partial-failure state.
- R04-O92: associated BillingSheet.Status is Paid while one or more BillingSheetCharge.Paid flags and linked Payment rows remain unpaid/pending; do not equate sheet status with settlement.
- R04-O93: migrate a legacy PaidAt row; require independently evidenced amount, currency, reference and bank/Tally match before creating any Payment/open-item settlement.
- R04-O94: future finance rollout deprecates or gates legacy PaidAt endpoints; verify existing UI/desktop callers and backward compatibility before disabling.

## 6. Gates

- Q09-G01: reconcile legacy PaidAt records against Payment, bank and Tally evidence.
- Q09-G02: decide whether PaidAt is retained as operational status, mapped to payment evidence or retired; no automatic conversion.
- Q09-G03: test bulk update atomicity and requested-ID completeness.
- Q09-G04: qualify desktop and external API callers before endpoint deprecation.
- Q09-G05: preserve FIN-D001, R02/R03 gates, and Tally authority until signed FIN-R12 cutover.

This is a source-confirmed mismatch and an open qualification gate, not an approved code-change instruction. FIN-D001 remains unchanged.
