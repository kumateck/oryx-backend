# Approved formula previews

An approved formula edit could display correctly in Edit while the Questions
list displayed the original expression. The editor reads governed revisions,
while the list read the original QuestionOption. That option remains the source
for legacy and historical records.

The paginated question library now projects the effective approved revision's
authoring payload into its response. It resolves the page's formula questions
in one query. A later draft, revision in review or retired revision cannot
replace that preview. Questions with no effective approved payload retain their
legacy preview. This read also supplies the question picker for templates.

The companion desktop renders the saved percentage setting, including the
multiplication by 100, in question and template previews. Successful approval
invalidates cached Questions data. Refused approval keeps the existing cache.

The existing shared-read permission gate remains on GET /api/v1/form/question.
Question viewing uses CanViewQuestions. The template picker retains its existing
template keys, and approval uses CanApproveFormulaRevision. No new grant is
introduced.

Deploy this backend and then the companion desktop through the normal release
process. Refresh Questions and search for the question's name. Compare the
configuration with its approved revision in Edit. The list continues to sort by
the original creation date.

Existing approved edits become visible through this read projection. No data
repair or migration is needed. Stored question options, response snapshots and
approval audit rows stay available for historical review. Rolling back the
application returns to its earlier preview behavior.

Regression checks cover approval and supersession with PostgreSQL audit
triggers, newer unapproved revisions, legacy fallback, missing original options,
unchanged stored options and the existing read gate. The desktop checks cover
percentage settings and cache refresh after successful and refused approval.

## Product analytical tests

Starting an assigned product test saves the effective approved formula and its authoring
configuration for each placement on its legacy worksheet. The test page uses that selection
before the first draft exists. Worksheet reads, draft validation, completeness checks,
repair previews and assay reporting use the saved selection. A later approval takes effect
on the next test. An explicit repair can apply a later approved revision to an eligible open
test, and its repair history takes precedence over the initial selection.

The start action saves the selection in the same transaction as the status change.
Existing tests that have already started keep their recorded worksheet behavior.
A question whose formula was already in use before its first draft keeps using that formula until a
revision is approved: saving or submitting an edit neither changes nor stops testing. A question that
was created as a draft, or whose approved revision was retired, blocks the start. The refusal
names every such formula and where it is waiting: a draft to submit, Formula Reviews or Formula
Approvals. Repairing a test does not approve a formula.
The same rule applies earlier, when a template is built: creating a template, or adding a section or question to one, refuses a
formula question whose formula could not start a test (`Form.FormulaApproval`). Questions already on a template are not
checked again, so that template can still be corrected. The template endpoints keep their existing policies.
Governed form revisions continue to use their approved placement bindings. The start
endpoint uses its existing `CanChangeAnalyticalTestRequestStatus` policy and checks
current grants again before saving.

Apply `20261201124000_CaptureProductTestFormulaSelections` before releasing the
companion backend and desktop build. PostgreSQL protects the saved selection from
subsequent edits.
