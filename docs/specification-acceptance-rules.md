# Specification acceptance rules

`APP/Services/SpecificationLimits` judges a recorded result against typed limits instead of reading the specification's text.
The checker is a set of pure functions. Limits are saved on the tests of a worksheet template (below). Nothing judges a
certificate with them yet: values of a single specification, batch pinning and certificates follow separately.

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

## Not covered

Dissolution stages (Q), uniformity of dosage units (acceptance value), sampling plans, and the pharmacopoeial uniformity of weight
allowance for a few units outside the limit. Do not approximate them with these rules; a person decides those tests until QC confirms the method.
