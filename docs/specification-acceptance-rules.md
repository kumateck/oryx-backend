# Specification acceptance rules

`APP/Services/SpecificationLimits` judges a recorded result against typed limits instead of reading the specification's text.
The checker is a set of pure functions. Limits are saved on the tests of a worksheet template, and a single product or material
specification can set its own. A certificate of analysis judges each test with them.

| Rule | Example |
| --- | --- |
| Range | 95.0% to 110.0% |
| Maximum | NMT 0.2% |
| Minimum | NLT 3.0 kg/cm² |
| Target | 850 mg ± 5%, 34 °C ± 1 °C |
| Deviation from average | each unit within ± 7.5% of the average |
| Each unit | every tablet 90 mg to 110 mg |
| Total | total impurities NMT 1.0% |
| Presence | absence of Escherichia coli in 1 g |
| Expected answer | White or off-white |
| Descriptive | the analyst's recorded decision |
| Microbial count | 100 cfu/ml (Maximum acceptable count = 200 cfu/ml) |

## Behaviour

- A result that is missing is `Pending`. One that cannot be read, converted, or placed on one side of the limit is `NeedsReview`. Neither is a pass.
- "<10" is anything below 10: it meets a maximum of 10, and is undecided against a maximum of 5.
- A result is compared as recorded. It is rounded first only when the rule sets decimal places.
- Limits are inclusive unless the rule says a result on the limit fails.
- A count above the stated limit complies up to the maximum acceptable count, with a note. Without that count a person decides.
- An answer that is on neither the approved nor the failing list goes to a person.
- When a test has several rules, all must be met.

## Saved limits

`GET` and `PUT /api/v1/form/{formId}/limits` read and change the limits of a template's tests (`FormSectionLimitService`).

- Each limit names the question of the test whose answer it checks, its rule, the stage it applies to, and its source and edition.
- A change adds a row to `FormSectionLimitRevisions` with who, when and why. Rows are never edited or removed; an empty list means the limits were taken away.
- A change needs a reason and clears the approval of the material and product specifications that use the template. The first limits of a template no specification uses need no reason.
- A change made from an older revision is refused, and one bad limit saves none of the request.
- A rule is refused when it cannot read the answer of its question, or approves an answer the question does not offer.
- A template with limits cannot be replaced as a whole (`PUT /api/v1/form/{formId}`), and a question under a limit cannot be swapped for another one.
- A limit whose question was removed stays on record and checks nothing; it must be set again.
- Keys: `CanViewTemplateLimits` and `CanEditTemplateLimits`. Roles that could view, create or edit templates received them.

## A specification's own limits

`GET` and `PUT /api/v1/{material-specifications|product-specifications}/{id}/acceptance-limits` (`SpecificationLimitService`).

- They replace the template's limits test by test. A test without its own keeps the template's; an empty list goes back to them.
- A change adds a row to `SpecificationLimitRevisions`, always needs a reason, and clears the approval of that specification only.
- Rows that share a specification number are one document and change together. An item added to the document later uses the document's limits.
- A question that has a microbial limit on the specification keeps it and cannot get a second limit here.
- A later change of the template's limits does not alter a specification's own.
- Reading one specification returns `ownLimits`, the wording its page and print use in place of the template's.
- Keys: `CanView…` and `CanEdit…` for `ProductAcceptanceLimits`, `RawMaterialAcceptanceLimits` and `PackagingMaterialAcceptanceLimits`. Roles that could view or edit the specification received them.

## Certificates

`CertificateAcceptance` judges material batches and product test stages when a certificate is submitted or resubmitted. For each test it uses:

1. the specification's own limits;
2. else the template's limits;
3. else the usual check, as before.

- It does not drop to the next step when a limit exists but the result cannot be read against it: a person decides.
- "Complies" and "Does not comply" are fixed by the limits. The preparer decides only what the limits leave open, and must decide it before submitting, unless the test is left off the certificate.
- Results that assay reporting fully converted, and questions with a microbial limit on the specification, keep their own check. A test must meet all of them.
- Intermediate and bulk stages use the in-process limits of a test when it has any, otherwise its release limits. Shelf-life limits never judge a certificate.
- When a limit is used, the item's specification must be approved.
- Calculated results come from the server's calculation. If it is unavailable, a person decides.
- The limits, results, verdicts and who decided are kept in `Responses.AcceptanceSnapshotJson`. A later change of a limit does not alter a submitted certificate. Certificates submitted earlier have no snapshot and stay as they were.
- The certificate prints the specification's own limit in place of the template's wording.

## Not covered

Dissolution stages (Q), uniformity of dosage units (acceptance value), sampling plans, and the pharmacopoeial uniformity of weight
allowance for a few units outside the limit. Do not approximate them with these rules; a person decides those tests until QC confirms the method.
