# Contracts, leavers, recruitment and staff cases

What surrounds an employee record: the contract someone is on, filling a vacancy, what happens when they leave, and discipline and grievance cases. Leave is in [leave balances](leave-balances.md) and pay in [payroll](payroll.md).

## Contracts and job history

Each person has at most one current contract: permanent, fixed term, or casual and temporary. A new contract closes the current one on its first day; closed contracts are kept. `PUT employment-contract/{id}` only corrects a mistake. The employee's `Type` follows the current contract.

Employment rules hold the usual lengths, the probation, the longest temporary work without a break, how early to remind, and the usual notice. The defaults are 6 months' probation, 12 months fixed term, 3 months temporary with a limit of 6, and 30 days for both reminder and notice. They fill in forms and drive reminders. Notice is a guide and is not enforced.

`APP/Services/Employees/ContractWatch` decides what needs attention: no contract, a contract or probation that ends within the reminder period or has ended, and temporary work that reaches the limit. Temporary contracts that follow each other without a day's gap count together. Use it wherever this is asked. Casual staff already past the limit with no contract recorded are one alert a month, so a company that starts using contracts is not sent one for each person.

`JobHistory` records a change of department, position, grade or type of employment, and somebody leaving or coming back, with the names as they were. It starts with this release; earlier moves are not known.

## Leavers

1. **Start.** Reason, day of notice and last day. The checklist is copied from the settings, so later changes to the settings do not affect people already leaving.
2. **Sign off.** Each line belongs to a department, or to HR when none is set. Signing off needs `CanClearLeaverItem`, and covers only the person's own department; somebody who also holds `CanEditLeaver` can sign off any line.
3. **Complete.** From the last day, once every line is signed off and the unused leave days to pay are entered (0 is accepted). The employee becomes inactive with the last day as exit date, the contract closes, and the sign-in is closed.
4. **Cancel**, with a reason, when the person stays.

The reason, notes, leave and final pay are returned only to people who manage leavers; a department sees the name, last day and checklist. Nobody handles their own leaving. The unused leave figure is worked out by the server; payroll does not pay it or the final pay note automatically.

## Recruitment

A vacancy comes from an approved staff requisition, one for each, and takes its position, department and number of people. Candidates move through applied, shortlisted, interview, offer made, offer accepted and hired. They can be turned down or withdraw, with a reason, until they are hired.

Interview results are added, never changed. The offer's terms are returned only to holders of `CanMakeJobOffer` or `CanHireCandidate`. Hiring sends the existing onboarding invitation with the type of employment offered, and the vacancy is filled when every position is taken. Nothing else is sent to candidates.

`DELETE recruitment/candidates/{id}` removes the details of someone no longer being considered. Only that somebody applied remains.

## Discipline and grievance cases

A case that names the signed-in person is reported as not found, whatever their permissions. Notes are added, never changed.

A case is opened, can have a hearing, is decided, and can be appealed. Someone other than whoever decided must answer the appeal. Warnings and suspensions need a last day. `StandingWarnings` shows the strongest one that counts on the employee record, puts it back to the earlier one when it ends, and leaves a status that was set by hand. A dismissal does not end employment: start a leaver.

## Staff asking to change their own details

Employees see their own contact, bank and identity details and ask for changes. HR approves or rejects; nobody decides their own request. An approved bank change updates the pay record as well as the employee record.

## Staff loans and advances

Money lent to an employee without interest and taken back from pay. This is not an expense advance, which Finance keeps in the ledger.

1. **Ask.** The employee asks on My loans, or HR enters it for them. An advance is taken back in one month. One loan and one advance can be open at a time.
2. **Approve** or reject. Whoever entered the request cannot approve it. The limits are checked again.
3. **Pay out**, by somebody other than the approver. This records the payment and plans the months. Nothing is sent to the bank.
4. **Take back.** Each month is a one-off payroll deduction that carries the loan's id, on the first of the month, so it falls in one payroll whichever day the payroll month begins. A month counts as repaid when its payroll is approved. A cancelled payroll gives it back.

What is repaid is always read from the payslips and the repayments by hand, and never stored. `StaffLoanBook` works it out. A deduction that belongs to a loan cannot be deleted in payroll.

- Money paid back by hand shortens the plan from its last month.
- The plan can be moved to other months, but never the months a payroll already holds. The monthly limit does not hold for somebody who is leaving, so the rest can come from final pay. The payroll checks and the leaver page say when something is still owed.
- A loan that will not come back is written off with a reason.

The limits are company settings: a loan of up to 3 months' basic salary over at most 12 months, an advance of up to 30% of a month's basic salary, at most 33% of basic salary taken in a month for everything owed, and 6 months of service. A payroll adviser should confirm how a larger or longer interest-free loan is taxed before these are raised. 0 stops new loans or advances. Refusals never state a salary.

Changing what a loan takes from pay waits while a payroll is being prepared, so a payslip and a plan never disagree.

## Medical checks

HR sets the kinds of check, how often they repeat and which departments need them. None is set up at first. Each result says whether the person is fit, fit with limits or not fit for their work. The form asks HR not to write what the doctor found. Only the keys below open these records, and results are not shown to managers, Finance or the person.

`MedicalWatch` decides who needs a check: the kind covers them and none was done, or the latest one says when to come back. Changing how often a check repeats does not move dates already set. A result does not block shifts or signing.

## Daily jobs

`HrDailyJobs` ends warnings whose last day has passed. It reminds holders of `CanCreateEmploymentContract` once about each contract or limit that is near or over, and holders of `CanConfirmProbation` about probations. Holders of `CanCompleteLeaver` are reminded every week about leavers whose last day has passed, because those people can still sign in. Nobody is reminded about themselves.

Holders of `CanRecordMedicalCheck` get one count a week of the medical checks that are due. Each person is reminded once about their own check, without its kind.

## Endpoints

| Endpoint | Permission |
| --- | --- |
| `GET employment-contract`, `GET employment-contract/employee/{id}` | `CanViewEmploymentContracts` |
| `POST employment-contract`, `PUT employment-contract/{id}` | `CanCreateEmploymentContract`, `CanEditEmploymentContract` |
| `PUT employment-contract/{id}/confirm`, `/extend-probation` | `CanConfirmProbation` |
| `GET`, `PUT employment-contract/rules` | `CanViewEmploymentRules`, `CanManageEmploymentRules` |
| `GET leaver`, `GET leaver/{id}` | `CanViewLeavers` |
| `GET leaver/options`, `POST leaver` | `CanCreateLeaver` |
| `PUT leaver/{id}`, `/cancel` | `CanEditLeaver` |
| `PUT leaver/{id}/items/{itemId}` | `CanClearLeaverItem` |
| `PUT leaver/{id}/complete` | `CanCompleteLeaver` |
| `GET`, `PUT leaver/checklist` | `CanViewLeaverChecklist`, `CanManageLeaverChecklist` |
| `GET recruitment/vacancies`, `/{id}` | `CanViewVacancies` |
| `GET recruitment/vacancies/choices`, `POST recruitment/vacancies` | `CanCreateVacancy` |
| `PUT recruitment/vacancies/{id}`, `/close` | `CanEditVacancy` |
| `GET recruitment/vacancies/{id}/candidates`, `GET recruitment/candidates/{id}` | `CanViewCandidates` |
| `POST recruitment/vacancies/{id}/candidates` | `CanCreateCandidate` |
| `PUT recruitment/candidates/{id}`, `/shortlist`, `/close` | `CanEditCandidate` |
| `PUT recruitment/candidates/{id}/interview`, `POST …/interview-notes` | `CanRecordInterview` |
| `PUT recruitment/candidates/{id}/offer`, `/accept-offer` | `CanMakeJobOffer` |
| `PUT recruitment/candidates/{id}/hire` | `CanHireCandidate` |
| `DELETE recruitment/candidates/{id}` | `CanDeleteCandidate` |
| `GET staff-case`, `GET staff-case/{id}` | `CanViewStaffCases` |
| `GET staff-case/people`, `POST staff-case` | `CanCreateStaffCase` |
| `PUT staff-case/{id}`, `/hearing`, `/appeal`, `/close`, `POST …/notes` | `CanEditStaffCase` |
| `PUT staff-case/{id}/decide`, `/decide-appeal` | `CanDecideStaffCase` |
| `GET my-details`, `POST my-details/changes`, `PUT …/withdraw` | `CanViewOwnDetails`, `CanRequestOwnDetailChange` |
| `GET employee-detail-changes`, `PUT {id}/approve`, `/reject` | `CanViewEmployeeDetailChanges`, `CanApproveEmployeeDetailChange`, `CanRejectEmployeeDetailChange` |
| `GET my-loans`, `POST my-loans`, `PUT my-loans/{id}/withdraw` | `CanViewOwnLoans`, `CanRequestOwnLoan` |
| `GET staff-loans`, `/{id}` | `CanViewStaffLoans` |
| `GET staff-loans/options`, `POST staff-loans` | `CanCreateStaffLoan` |
| `PUT staff-loans/{id}/approve`, `/reject`, `/cancel` | `CanApproveStaffLoan`, `CanRejectStaffLoan`, `CanCancelStaffLoan` |
| `PUT staff-loans/{id}/pay-out`, `/plan`, `/write-off` | `CanPayOutStaffLoan`, `CanChangeStaffLoanPlan`, `CanWriteOffStaffLoan` |
| `POST staff-loans/{id}/repayments`, `DELETE …/{repaymentId}` | `CanRecordStaffLoanRepayment`, `CanDeleteStaffLoanRepayment` |
| `GET`, `PUT staff-loans/rules` | `CanViewStaffLoanRules`, `CanManageStaffLoanRules` |
| `GET medical-checks`, `/due` | `CanViewMedicalChecks` |
| `GET medical-checks/options`, `POST medical-checks` | `CanRecordMedicalCheck` |
| `PUT`, `DELETE medical-checks/{id}` | `CanEditMedicalCheck`, `CanDeleteMedicalCheck` |
| `GET`, `POST medical-check-types`, `PUT`, `DELETE /{id}` | `CanView…`, `CanCreate…`, `CanEdit…`, `CanDeleteMedicalCheckType` (`CanViewMedicalCheckTypes` to read) |

## Deployment

Migration `20261212185841_AddContractsLeaversRecruitmentAndCases` adds the tables, a default leaver checklist of five lines, two alerts, and the keys for roles that hold a related one: `CanViewEmployeePrivateDetails` gives viewing contracts and the case keys, `CanUpdateEmployeeInfo` the contract, rules and leaver keys, `CanRegisterEmployee` the recruitment keys, and `CanViewOwnLeave` gives `CanRequestOwnLeave`. Review who receives the case keys before go-live.

Migration `AddStaffLoansAndMedicalChecks` adds the loan and medical check tables. Its keys are granted to nobody.

Existing employees have no contract until one is recorded, and are listed as needing attention.

## Not covered

- Files such as a CV or evidence. Stored files need access checks of their own first.
- Letters, offer documents and messages to candidates or to the person in a case.
- Paying unused leave and notice from the leaver record.

## Acting for another employee

HR enters requests for any employee, whether or not they have an account. An account only adds the choice of doing it themselves.

`POST performance/reviews/{id}/self-assessment/on-behalf` needs `CanRecordSelfAssessment`, which migration `RecordSelfAssessmentForOthers` gives to roles holding `CanManagePerformanceCycles`. The review keeps the name of the person who entered it. It is refused for the caller's own review and for a review where the caller is the reviewer, so one person never writes both sides.

Signing batch steps and handing over a shift stay with the person concerned, because the signature must be their own.

## Private details of an employee

Private details have three groups, each with its own permission. The server leaves a group out of every reply for anyone without its key, except on the person's own record, and keeps the stored values when they save the employee.

| Group | Fields | See | Change |
|---|---|---|---|
| Personal | birth date, address, marital status, religion, family and contacts | `CanViewEmployeePrivateDetails` | the same key with `CanUpdateEmployeeInfo` |
| Bank | bank account number | `CanViewEmployeeBankDetails` | `CanEditEmployeeBankDetails` |
| Identity | SSNIT and Ghana Card numbers | `CanViewEmployeeIdentityNumbers` | `CanEditEmployeeIdentityNumbers` |

`PUT employee/{id}/bank-details` and `PUT employee/{id}/identity-numbers` change one group on its own. Salaries are paid to the account on the compensation record, which keeps its own keys.

Migration `AddAttendanceCorrections` gives the view keys to roles holding `CanViewEmployeePrivateDetails`, and the change keys to roles holding both that key and `CanUpdateEmployeeInfo`, so nobody loses a task. An administrator can then take them away from roles that do not need them.
