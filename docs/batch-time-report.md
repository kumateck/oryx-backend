# Batch time and waiting report

`GET /api/v1/report/production/batch-time` shows how long finished batches took, step by step, where they waited, and which batches are in
production now. Permission `CanViewBatchTimeReport`. Access, filters and the general rules are in
[batch-yield-report.md](batch-yield-report.md#shared-by-the-four-production-reports).

## Which batches

- **Finished**: the production activity was completed in the period.
- **Open**: in production now, whatever the period, at the first step that is not finished.
- Cancelled batches are left out, and so is stock from the old system, whose steps all have one moment.

## Figures

Clock time in hours, nights and weekends included, from the times ORYX sets when a step is started and completed. Steps are read in order:

- **Waiting** = start of the step − latest end of the steps before it, or the start of the batch.
- **Running** = end of the step − its start, or − the latest end before it when steps overlap. No hour is counted twice.
- **Not split**: the start was not recorded, the start is after the end, or the step before has no end. The time may be either.
- **Hours** = waiting + running + not split, up to the last recorded end.
- **Per operation**: medians, the longest wait, and the share of all waiting that came before it.

Example: 08:00 to 04:00 the next day is 20 hours: 7 waiting, 7 running and 6 around a step without a recorded start.

## What it does not know

- Running does not mean that people worked. The stock requisition step runs while the store issues, for example. Shifts and hours worked are not read.
- A step that was started again keeps only its latest start, so its earlier time shows as waiting.
- A step completed by the older route for analytical results has no end. It counts in `Incomplete`.

`BatchTimeline.cs` splits the time. `BatchTimeReportTests` holds the hand-worked figures.
