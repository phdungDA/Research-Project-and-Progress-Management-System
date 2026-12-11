# Research Project and Progress Management System (RPMS) — Final report

**DRAFT, 2026-12-11. Drafted with AI from the SRS and the code; every member must check it before submission (SRS 10.2).** Items marked **TODO** need work that does not exist yet or something only a person can provide. The brief asks for 20–30 pages: the screenshots, the module C chapters and the member reflections are still to be added.

- Repository: https://github.com/phdungDA/Research-Project-and-Progress-Management-System
- Deployed API: **TODO** (not deployed)
- WPF release: **TODO** (not built)
- Demo video: **TODO**

## 1. Problem and scope

A university manages internal research tasks from the call for proposals to the closure of the funded project. RPMS records each step, enforces the rules on who may act and when, and reports progress and spending.

In scope: 6 roles, 13 core entities and 9 support tables, a 9-step workflow with status history, XML import and export validated by XSD, 7 indicators with drill-down and export, an ASP.NET Core API and a WPF client deployed as two tiers.

### 1.1 Implementation status

| Area | Status |
|---|---|
| Sign-in, users, calls, proposals, XML, status history | API done |
| Organisations, researchers, reviewers, peer review, decisions, projects, final evaluation | API done |
| Milestones, budgets, expenses, deliverables | **TODO** |
| Reports and Dashboard | **TODO** |
| WPF screens (8) | SCR-01 → SCR-05 done; SCR-06 → SCR-08 **TODO** |
| Azure deployment, CI | **TODO** |

## 2. Users and workflow

| Role | Main work |
|---|---|
| Researcher | drafts proposals, reports progress, records expenses |
| Principal Investigator | everything a Researcher does; manages members, submits, plans |
| Reviewer | confirms no conflict of interest, scores assigned proposals |
| Research Office | calls, master data, assignment, approval of expenses, closure |
| Committee Member | decisions and final evaluation for their calls |
| Administrator | accounts and master data; reads business data only |

Use cases: ![use cases](../diagrams/usecase.png)

The nine steps: publish call → submit proposal → assign reviewers → review → decide → plan milestones and budget → record progress and expenses → deliver outputs → evaluate and close.

Main state machines (SRS 2.2):

- Proposal: DRAFT → SUBMITTED → UNDER_REVIEW → APPROVED / REJECTED / REVISION_REQUIRED (→ SUBMITTED, next round); DRAFT or SUBMITTED → CANCELLED.
- Review: ASSIGNED → SUBMITTED or DECLINED.
- Project: ACTIVE → EVALUATED → CLOSED; ACTIVE → CANCELLED.

Any other transition returns 409. Every transition writes a `Workflow_Status_History` row in the same transaction.

## 3. Architecture

![architecture](../diagrams/architecture.png)

| Layer | Content |
|---|---|
| `Rpms.Api` | controllers (thin), authorization policies, exception handler |
| `Rpms.Application` | business services and validators |
| `Rpms.Domain` | entities, enums, error codes, pure calculations |
| `Rpms.Infrastructure` | EF Core context and migrations, Identity, XML, Seed Data |
| `Rpms.Contracts` | DTOs shared with WPF |
| `Rpms.Wpf` | MVVM client (**TODO**) |

Dependencies point inwards; WPF references only the contracts. Technology: .NET 10, ASP.NET Core, EF Core 10, SQL Server, ASP.NET Core Identity with JWT, FluentValidation, xUnit.

A request, for example "assign reviewers": the controller checks the role policy → the validator checks the format → the service loads the record, checks status and business rules → one transaction writes the data and the history → the DTO goes back as JSON. A broken rule becomes an exception that the handler turns into ProblemDetails.

## 4. Database

![ERD](../diagrams/erd.png)

Core entities: Call, Proposal, Researcher, Organisation, Reviewer, Criterion, Review, Decision, Project, Milestone, Deliverable, Budget, Expense.

Choices worth explaining:

- Integer identity keys, `DECIMAL(18,2)` for money, UTC `DATETIME2` for instants, `DATE` for business dates.
- A filtered unique index allows at most one PI per proposal even when two requests race.
- `rowversion` on Proposal and Expense detects concurrent edits.
- Foreign keys are `RESTRICT`; only children of draft records and review scores cascade.
- A project does not copy the PI or the approved budget: they are read from the members and the decision.

## 5. Business rules

| Rule | Content | Enforced in |
|---|---|---|
| BR-01 | no reviewer with a conflict of interest (member, same faculty as the PI's current unit, earlier declaration) | `ReviewService` |
| BR-02 | exactly one PI, holding the PI role | `ProposalService`, database index |
| BR-03 | budget limits; project budget lines scaled to the approved amount | `ProposalService`, `DecisionService`, `ProjectPlan` |
| BR-04 | date windows, in Vietnam time for submission | `ProposalService`, `ProjectPlan` |
| BR-05 | only committee members of the call who are not members of the proposal decide or evaluate | `DecisionService`, `ProjectService` |
| BR-06 | criteria weights sum to 100 | `CallService` |
| BR-07 | at least 2 reviewers in a first assignment, within quota | `ReviewService` |
| BR-08 | enough submitted reviews before a decision | `DecisionService` |
| BR-09 | milestones completed and required deliverables verified before evaluation | `ProjectService` |
| BR-10 | status and edit locks | every service |

Formulas:

- Review score (0–100) = Σ (score / max score × weight). Example: weights 40/35/25, maxima 10/10/5, scores 8/7/4 → 76.50.
- Approved budget lines = requested line × approved / requested, rounded down to 1,000 VND; the remainder goes to the largest line.
- Project end date = start date + duration in months − 1 day.
- Final grade: ≥ 90 EXCELLENT, ≥ 75 GOOD, ≥ 50 PASS, otherwise FAIL.

## 6. REST API

Base `/api/v1`, camelCase JSON, OpenAPI document and Swagger UI at `/swagger`. Lists take `page`, `pageSize`, `search`, `sortBy`, `sortDir` and filters, all executed in SQL.

Errors are ProblemDetails with `errorCode` and `traceId`:

| HTTP | Meaning |
|---|---|
| 400 | malformed data or XML that fails the XSD |
| 401 / 403 | not signed in / not allowed |
| 404 | not found |
| 409 | wrong status or concurrent change |
| 422 | business rule violated |

**TODO:** Swagger screenshot and the final endpoint count (SRS 7.2 plans 69).

## 7. Security

- Passwords hashed by ASP.NET Core Identity; at least 8 characters; lockout for 15 minutes after 5 failures.
- JWT valid for 60 minutes.
- Two checks: a role policy on the action, then a record-level check in the service.
- Separation of duties: no review, decision or evaluation on one's own proposal; a committee user who is a member of a proposal gets no committee view of its reviews.
- Blind review: the PI sees scores and comments after the decision, without names; the status history follows the same rule.
- XML is read with DTDs and external resources disabled.
- No secret is stored in the repository.

## 8. XML and XSD

`xml/proposal_metadata.xsd` (XSD 1.0) is embedded in the API and compiled once. Import: XSD validation, which collects every error with line and column → business checks → one transaction. Export validates the generated document again before returning it.

| Sample | Result |
|---|---|
| `proposal_valid_sample.xml` | 201 |
| `proposal_invalid_no_pi.xml` | 400, 1 error |
| `proposal_invalid_datatypes.xml` | 400, 3 errors |

**TODO:** screenshots from the deployed build (E2E-04).

## 9. Aggregation, Dashboard and reports

**TODO (module C).** Design in SRS chapter 8: 7 indicators computed with `GROUP BY` in SQL, a table by organisation, 4 charts, filters by date, unit, call and field, drill-down, export to JSON, XML, CSV and PDF. A worked example of Budget Utilisation is in [docs/demo/e2e-01.md](../demo/e2e-01.md).

## 10. WPF client

8 screens in MVVM with a menu by role, server-side paging and sorting, validation on the client and API errors shown on the form.

- SCR-01 → SCR-03: sign-in and users, calls, proposals (modules A and C).
- SCR-04: the Research Office assigns reviewers; a Reviewer confirms no conflict of interest or declines, scores each criterion with a live total and submits.
- SCR-05: the committee reads the scores of every round, decides with a preview of the scaled budget and records the final evaluation.

**TODO:** SCR-06 → SCR-08 (module C) and screenshots from the deployed build.

## 11. Deployment

**TODO (module C).** Planned: Azure App Service, Azure SQL, private Blob container, GitHub Actions; self-contained WPF on GitHub Releases pointing to the Azure URL.

## 12. Testing

Automated tests run the real API against a temporary SQL Server database.

- **TODO: update the number at submission.** On 2026-12-11 the whole suite passes locally.
- 401 and 403 are checked for every endpoint of the review and project module.
- Rollback is checked by making a later write fail for assignment, approval, cancellation and evaluation.
- One test runs the workflow from the call to closure, with a second review round; steps 6–8 are done in the database until their endpoints exist.
- The Postman collection of the review module ran with Newman: 63 requests, 79 assertions, no failure (local run).

**TODO:** test case table TC-01 → TC-33 with results; Newman report and screenshots against Azure.

## 13. Use of AI

Records are in `AI-Usage/`. Three cases in the review module where AI-written code was wrong and was corrected after a member's review:

| Case | What was wrong | Correction |
|---|---|---|
| Blind review | a PI who also sat on the committee saw reviewer names | members get no committee view |
| Conflict of interest | the PI's unit stored on the proposal was compared, not the current one | compare the current unit |
| Reviewer quota | simultaneous assignments could exceed the quota | lock the reviewer rows before counting |

Review scores, comments and decisions of the Seed Data were written by team members, not by AI.

**TODO:** tool register and the cases of modules A and C.

## 14. Team and contribution

| Member | Responsibility | In the repository on 2026-12-11 |
|---|---|---|
| Dũng | foundation, calls, proposals, XML, history | yes |
| Minh | master data, peer review, decisions, projects, Seed Data | yes |
| Trường | project execution, reports, WPF, deployment | **TODO** |

**TODO:** contribution table confirmed by every member (`docs/contribution.md`).

## 15. Limitations and further work

See [docs/demo/open-issues.md](../demo/open-issues.md). **TODO:** each member adds what they learned.
