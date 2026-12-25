# Raw material reconciliation

A batch manufacturing record carries a short signed form, "Reconciliation of Material", wherever dispensed materials reach a new stage. This is that form as a procedure action (`OperationAction.RawMaterialReconciliation`, 8). On paper there is one form for the whole delivery; here the step lists every raw material of the batch, and each has its own record.

## Which materials

The lines of the batch's active stock requisitions whose material is a raw material, with the substitutes the store used, and any extra raw material issued to the batch later. One material is listed once. A material can be reconciled only after the store has issued it.

## What is recorded for each material

| On the paper form | In the record |
| --- | --- |
| Number of containers | `NumberOfContainers`, at least 1 |
| Weight check, Yes/No | `WeightCheckOk`; empty when the BMR has no weight check, as for most liquids |
| Label check, Yes/No | `LabelCheckOk` |
| Documentation checks, Yes/No | `DocumentationCheckOk` |
| Material transfer to | `TransferredTo`, the name of this step or a later one in the same batch, copied when it is recorded |
| Checked / received by, sign, date, time | `ReceivedById`, `ReceivedAt` |
| Supervisor, sign, date, time | `SupervisorId`, `SupervisedAt` |

`Quantity` and `Unit` keep what was issued when it was recorded.

## Rules

- A responsible person on the running step records one or more materials with one signature. The rest can follow later.
- A different responsible person confirms them as supervisor, one or several at once, or sends a material back with a reason.
- Any check answered No needs remarks, and the material can then only be sent back.
- A record that was sent back is kept, and the material is recorded again. A material has one standing record on a step (filtered unique index).
- The step cannot be completed until every listed raw material is confirmed. It is then completed by hand. A batch with no raw materials requested or issued cannot complete it.
- Extra stock of a material that is already reconciled does not open it again.
- Each signature passes the shift and training check (`StepSigningAction.RawMaterialReconciliation`).
- In a procedure the action must be on a critical step. It cannot share a step with an action that finishes the step itself: BMR, stock requisition, final packing, finished goods transfer or ATR.

## Permissions

`CanRecordRawMaterialReconciliation`, `CanConfirmRawMaterialReconciliation` and `CanSendBackRawMaterialReconciliation`, under Production / Products. No role has them until an administrator assigns them, and until then a step with this action cannot be completed.

## Endpoints

Under `/api/v1/production-schedule`:

- `POST activity-step/{stepId}/raw-material-reconciliation`
- `PUT activity-step/{stepId}/raw-material-reconciliation/confirm`
- `PUT raw-material-reconciliation/{id}/send-back`

A step's records carry `rawMaterialsToReconcile` (the list) and `rawMaterialReconciliations` (what was recorded).

## Deployment

Apply the migration `AddRawMaterialReconciliations`. It adds one table and changes no existing data.
