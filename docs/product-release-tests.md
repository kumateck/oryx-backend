# Tests required before a batch is released

Two parts of the QA batch release work: which tests a product must pass, and who worked on each production step. Neither changes how a batch becomes approved today.

## Required tests

Each product has a list of the stages (intermediate, bulk, finished) that must be tested before QA may release a batch.

- A product nobody has set up uses the standard list: the finished stage.
- At least one stage is always required.
- Whether the finished stage also needs microbial analysis comes from the product's verified microbial requirement, the same one a test request reads. It is shown with the list and is not set here.
- Every change adds a row to `ProductReleaseTestRevisions` with the person, time and reason. The highest number is in force. Rows are never changed.
- A person who saves over a list that changed after they opened it is asked to load it again.

`GET` also returns what would stop a required test from being requested for a new batch:

| Gap | Meaning |
| --- | --- |
| `AnalyticalRawData` | The product does not have exactly one verified document of that kind for the stage |
| `ProcedureStep` | No critical step of the procedure asks for the stage's test |

## Who worked on a step

`ProductionActivityStep.StartedById` and `CompletedById` are filled in when the step is saved (`ApplicationDbContext.RecordProductionStepPeople`), so every task that moves a step on is covered: starting and completing by hand, issuing, requisitions, packing, transfers and test results. A step moved on by the system names nobody. Steps from before this change stay empty: nobody is guessed.

`GET production-schedule/activity/{activityId}/step/{stepId}/records` returns them as `startedBy` and `completedBy`.

## Permissions

`CanViewProductReleaseTests` and `CanEditProductReleaseTests`, under Quality Assurance / Products. No role has them until an administrator assigns them.

## Endpoints

- `GET /api/v1/product/{productId}/release-tests`
- `PUT /api/v1/product/{productId}/release-tests`

## Deployment

Apply the migration `AddProductionStepPeopleAndReleaseTests`. It adds two optional columns and one table, and changes no existing data.
