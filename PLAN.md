# PLAN.md — RPMS work breakdown (team of 3)

Source: SRS V4.2 ([docs/SRS.md](docs/SRS.md)) and the conventions in [AGENTS.md](AGENTS.md).
When handing a task to an AI agent, give it one item from this list plus the SRS sections it needs (for example: "Implement `POST /proposals/{id}/submit` from A, days 3–5; read SRS 2.2, 6.2 BR-02/03/04, 7.2 and TC-04 → TC-06"), not the whole plan.
The plan covers **2 weeks (14 days)**; day 1 is the day coding starts. Each section below is a block of days, and the two gates are fixed points the whole team works towards.

Daily routine:

- Morning: pull `develop`, 10-minute sync (what was merged, what is blocked).
- Open small PRs and merge them the same day; do not keep a branch open for more than 2 days.
- Evening: tick the finished items in this file in your own PR.

A, B and C below refer to these members:

| ID | Member | GitHub | Responsible for |
|---|---|---|---|
| A | Dũng | @phdungDA | Foundation, Calls, Proposals, XML/XSD |
| B | Minh | @Minhnhie123 | Master data, Peer review, Decisions, Final evaluation, Seed Data |
| C | Trường | @hoangtruong05 | Project execution, Reports, WPF shell, Azure, CI |

## Overview

| | A | B | C |
|---|---|---|---|
| Endpoints (SRS 7.2) | 26 | 23 | 20 |
| Screens (SRS 6.1) | SCR-01, SCR-02, SCR-03 | SCR-04, SCR-05 | SCR-06, SCR-07, SCR-08 |
| Rules (SRS 6.2) | BR-02; BR-04 (1)(2); BR-06; BR-10 (2) | BR-01; BR-03 (2)(3); BR-04 (3); BR-05; BR-07; BR-08; BR-09 | BR-03 (4)(5); BR-04 (4)(5); BR-10 (3)(4) |
| Test cases (SRS 9.2) | 13 | 10 | 10 |

Two team-wide gates:

- **Gate 1 (end of day 2):** solution skeleton, all entities, `RpmsDbContext`, initial migration, Identity/JWT with `POST /auth/login` and `GET /auth/me`, policies, error handling, a minimal Seed Data set and the WPF shell merged into `develop`. A merges the entities, `RpmsDbContext` and the initial migration first (end of day 1) so B and C can write their services on day 2; their endpoints go into `develop` only after this gate.
- **Gate 2 (end of day 10):** all 69 endpoints, 8 screens, and the 9-step workflow running on Azure. Days 11–14 are for tests, evidence, the report and the viva, not for new features.

---

## A — Foundation, Calls, Proposals, XML/XSD

### Days 1–2 — Shared foundation (blocks Gate 1)

- [x] Install NuGet packages: EF Core SqlServer + Design, Identity EntityFrameworkCore, JwtBearer, FluentValidation, Swagger UI
- [x] `Rpms.Domain`: every entity and status enum for the 13 core entities + 9 support tables (SRS 5.1, 5.2); B and C review the entities of their modules
- [x] `Rpms.Domain/ErrorCodes.cs`: every error code from SRS 6.2 and AGENTS.md section 7
- [x] `RpmsDbContext` + EF configuration (keys, `UNIQUE`, `CHECK`, filtered PI index, `rowversion`, enums stored as strings), `InitialCreate` migration; afterwards A is the only one who adds migrations (AGENTS.md section 5)
- [x] Identity with `int` keys, 6 roles, 60-minute JWT, lockout after 5 failed attempts
- [x] Role-based authorization policies + shared record-level handlers: proposal/project member, PI, assigned Reviewer, committee of the Call
- [x] `IExceptionHandler` → ProblemDetails with `errorCode`, `traceId`; business exceptions
- [x] `IStatusHistoryService` (history written in the same transaction)
- [x] Shared `PagedResult<T>` and list query parameters in `Rpms.Contracts`
- [x] Swagger UI at `/swagger` with an Authorize button (JWT), enabled in every environment including Azure (the template maps OpenAPI only in Development; SRS 4.2)
- [x] `POST /auth/login`
- [x] `GET /auth/me`
- [x] Test project: `WebApplicationFactory` ready for integration tests (first real test replaces the template)

### Days 3–5 — Users, Calls and Proposals API

- [x] `GET /users`
- [x] `POST /users`
- [x] `PUT /users/{id}/roles`
- [x] `PATCH /users/{id}/lock`
- [x] `GET /calls`
- [x] `GET /calls/{id}`
- [x] `POST /calls`
- [x] `PUT /calls/{id}` (DRAFT only)
- [x] `DELETE /calls/{id}` (DRAFT only)
- [x] `PUT /calls/{id}/criteria` (DRAFT only)
- [x] `PUT /calls/{id}/committee` (DRAFT or PUBLISHED)
- [x] `PATCH /calls/{id}/publish` — BR-06 weights sum to 100, BR-04 (1)
- [x] `PATCH /calls/{id}/close`
- [x] `GET /proposals` (filtered to the caller's scope, SRS 4.4)
- [x] `GET /proposals/{id}`
- [x] `POST /proposals` — a creator with ROLE_PI becomes the PI; a Researcher must pick a PI
- [x] `PUT /proposals/{id}` (including keywords, milestone plan, budget items; DRAFT / REVISION_REQUIRED only)
- [x] `DELETE /proposals/{id}` (DRAFT only, PI only)
- [x] `PUT /proposals/{id}/members` — BR-02: at most 1 PI, the PI must hold ROLE_PI
- [x] `POST /proposals/{id}/submit` — BR-02, BR-03 (1), BR-04 (2) in Vietnam time; resubmission increments `round_no`
- [x] `POST /proposals/{id}/cancel` (DRAFT / SUBMITTED)

### Days 6–8 — XML and screens

- [x] Load `xml/proposal_metadata.xsd` into an `XmlSchemaSet` (singleton, XXE-safe)
- [x] `POST /proposals/import-xml` — XSD → business checks → write in 1 transaction; return every error with line/column
- [x] `GET /proposals/{id}/export-xml` — validate again before returning
- [ ] SCR-02 Calls, Criteria & Committee (live criteria weight total)
- [ ] SCR-03 Proposals: list, detail, members, submit/withdraw

### Days 9–10 — Finish module A

- [ ] SCR-03: XML import showing errors by line/column; XML export; history tab
- [ ] SCR-01 Sign-in & User administration
- [x] `GET /history?entityType=&entityId=` (permission follows the source record)
- [ ] Postman requests with assertions for Auth, Users, Calls, Proposals, XML and History in a `tests/Rpms.Tests/api/RPMS.*.postman_collection.json` file, in business-workflow order (right after `GET /history`, before the WPF screens)
- [ ] Tests: TC-01, TC-02, TC-03, TC-04, TC-05, TC-06, TC-15, TC-16, TC-19, TC-22, TC-24, TC-31, TC-33

### Days 11–14 — Tests, evidence, submission

- [ ] 401/403 and rollback integration tests for all 3 modules (each member writes their own cases, A assembles the suite)
- [ ] E2E-04: import the 3 XML samples on the deployed build and capture evidence
- [ ] `AI-Usage/` folder (real cases from the whole team)
- [ ] Check that the SRS matches the code (endpoints, error codes, columns)
- [ ] Rehearse viva questions on modules B and C

---

## B — Master data, Peer review, Decisions, Final evaluation

### Days 1–2 — Master data and Seed Data

- [x] Review the module B entities created by A (Organisation, Researcher, Reviewer, Review, Review_Score, COI_Declaration, Decision, Project, Final_Evaluation)
- [x] Function computing a unit's `faculty_root` (used by BR-01)
- [x] Design the Seed Data per SRS 5.3 (accounts, units, Calls, proposals in every status); review scores, comments and decision rationales are written by hand, not by AI (SRS 10.2) — [docs/seed-data.md](docs/seed-data.md)
- [ ] Minimal Seed Data in `DbInitializer`, merged by the end of day 2 (part of Gate 1): one account per role, the 5 units, 1 PUBLISHED Call with criteria and committee, 2 ACTIVE projects with milestones and budgets, so B and C can test their endpoints from day 3

### Days 3–5 — Master data and peer review API (after Gate 1)

- [x] `GET /organisations`
- [x] `POST /organisations`
- [x] `PUT /organisations/{id}`
- [x] `GET /researchers`
- [x] `GET /researchers/{id}`
- [x] `POST /researchers`
- [x] `PUT /researchers/{id}`
- [x] `GET /reviewers`
- [x] `POST /reviewers`
- [x] `POST /proposals/{id}/reviewers` — list of ≥ 2 on first assignment, BR-01, BR-07, move to UNDER_REVIEW in the same transaction
- [x] `GET /reviews` (my reviews / the RO's view)
- [x] `GET /reviews/{id}` (a Reviewer sees only their own)
- [x] `POST /reviews/{id}/accept` (sets `coi_confirmed_at`)
- [x] `PUT /reviews/{id}/scores` (requires `coi_confirmed_at`)
- [x] `POST /reviews/{id}/submit` — compute `total_score` per SRS 6.3
- [x] `POST /reviews/{id}/decline` — a COI reason creates a `COI_Declaration`

### Days 6–8 — Decisions and project creation

- [x] `GET /proposals/{id}/decisions` (score per review, round average)
- [x] `POST /proposals/{id}/decisions` — BR-05, BR-08; APPROVED requires `approvedBudget`, `startDate`
- [x] Create the Project on APPROVED in the same transaction: `end_date`, copy milestones by `target_month`, scale budget lines proportionally (SRS 5.2)
- [x] `GET /projects`
- [x] `GET /projects/{id}`
- [ ] SCR-04 Reviewer assignment & Peer review

### Days 9–10 — Final evaluation and full Seed Data

- [ ] `DbInitializer` loads the full SRS 5.3 Seed Data, merged by the end of day 9 so the Dashboard has data (A contributes Calls, Proposals; C contributes Milestones, Expenses over 12 months)
- [x] `POST /projects/{id}/evaluation` — BR-05, BR-09; grade computed automatically
- [x] `PATCH /projects/{id}/close`
- [x] `PATCH /projects/{id}/cancel` — calls C's `RejectPendingExpenses` in the same transaction
- [ ] SCR-05 Committee: Decisions & Final evaluation (preview of the scaled budget)
- [x] Tests: TC-07, TC-08, TC-09, TC-10, TC-11, TC-14, TC-20, TC-23, TC-25, TC-26

### Days 11–14 — Tests, evidence, submission

- [ ] Run the full 9-step workflow on the deployed build, log defects as Issues
- [x] Prepare demo data for E2E-01
- [ ] Final report, slides, demo video
- [ ] Rehearse viva questions on modules A and C

---

## C — Project execution, Reports, WPF, Deployment

### Days 1–2 — WPF shell and infrastructure (WPF shell blocks Gate 1; Azure and CI also finish by day 2 but do not block others)

- [ ] `Rpms.Wpf`: CommunityToolkit.Mvvm, main window, navigation across the 8 screens, role-based menu
- [ ] `ApiClient` (HttpClient + `Rpms.Contracts` DTOs), JWT kept in the session, 401 → back to sign-in, ProblemDetails parsing
- [ ] Sign-in screen (the UI part of SCR-01; A adds user administration)
- [ ] `ApiBaseUrl` in `appsettings.json`
- [ ] Azure: App Service (.NET 10), Azure SQL, Storage Account (private container)
- [ ] GitHub Actions on `windows-latest` (the solution contains the WPF project, which does not build on Linux runners): build + test on every PR; deploy the API on merge to `main`
- [ ] Review the module C entities created by A (Milestone, Deliverable, Budget, Expense)

### Days 3–5 — Milestones and budget API (after Gate 1, tested on the 2 seeded ACTIVE projects)

- [x] `GET /projects/{id}/milestones`
- [x] `POST /projects/{id}/milestones` — BR-04 (4)
- [x] `PUT /milestones/{id}` — `due_date` locked once COMPLETED
- [x] `DELETE /milestones/{id}` — not COMPLETED, no Deliverable
- [x] `PATCH /milestones/{id}/progress` — percentage cannot drop once COMPLETED
- [x] `GET /projects/{id}/budgets`
- [x] `PUT /projects/{id}/budgets` — BR-03 (4): total ≤ approved budget, each line ≥ amount already spent

### Days 6–8 — Expenses and deliverables

- [ ] `GET /projects/{id}/expenses`
- [ ] `POST /projects/{id}/expenses` — BR-04 (5), project ACTIVE; created by the PI → starts at PENDING_RO
- [ ] `PATCH /expenses/{id}/confirm` (PI)
- [ ] `PATCH /expenses/{id}/approve` (RO) — BR-03 (5), never for a project the RO is a member of
- [ ] `PATCH /expenses/{id}/reject`
- [ ] `RejectPendingExpenses(projectId)` for B's cancel-project endpoint
- [ ] `GET /projects/{id}/deliverables`
- [ ] `POST /projects/{id}/deliverables` (multipart, stored in Blob, max 20 MB)
- [ ] `PUT /deliverables/{id}` (resubmit after REJECTED)
- [ ] `GET /deliverables/{id}/file` (read-only SAS link, 10 minutes)
- [ ] `PATCH /deliverables/{id}/verify` (RO verifies / rejects with a reason)
- [ ] SCR-06 Projects, Milestones & Deliverables
- [ ] SCR-07 Budget & Expenses

### Days 9–10 — Reports and Dashboard

- [ ] `GET /reports/aggregate` — 7 KPIs per SRS 8.2, table by unit, data for 4 charts
- [ ] `GET /reports/drilldown`
- [ ] `GET /reports/export?format=json|xml|csv|pdf` (PDF with QuestPDF)
- [ ] SCR-08 Dashboard with LiveCharts2, date/unit/call/field filters, click-to-drill-down
- [ ] Tests: TC-12, TC-13, TC-17, TC-18, TC-21, TC-27, TC-28, TC-29, TC-30, TC-32

### Days 11–14 — Tests, evidence, submission

- [ ] Deploy the API + migrations + Seed to Azure; WPF Release build on GitHub Releases
- [ ] Postman collection + Azure environment, run with Newman in GitHub Actions (each member adds the requests of their own modules as they finish them; C assembles them and runs the collection against Azure)
- [ ] API test evidence from real runs against the deployed URL: Newman report and result screenshots
- [ ] Evidence for E2E-01, E2E-02, E2E-03
- [ ] Go through the submission checklist (end of this file)
- [ ] Rehearse viva questions on modules A and B

---

## Where modules meet

| Item | Written by | Used by | Note |
|---|---|---|---|
| Entities, `RpmsDbContext`, initial migration | A | B, C | Each module owner reviews their entities before merge |
| Record-level Authorization Handlers | A | B, C | No private copies |
| `IStatusHistoryService` | A | B, C | Call it before the same `SaveChangesAsync` |
| `ApiClient`, navigation, WPF menu | C | A, B | Each person builds their own screens |
| Project, Milestones, Budgets created on APPROVED | B | C | C only reads them |
| `RejectPendingExpenses` | C | B | Called inside the cancel-project transaction |
| Seed Data | B | A, C | A and C contribute their module's data |

## If the team falls behind

Check progress at the end of day 5 and day 8. If a member is more than one day behind, move tasks in this order rather than skipping required items:

1. Another member who is ahead takes whole endpoints (not half of one) from the late module; the owner still reviews the PR.
2. Drop extras that go beyond the brief's minimum, and update `docs/SRS.md` in the same PR: PDF export (keep JSON/XML/CSV), charts 3 and 4 (keep 2 chart types), running Newman in GitHub Actions (run it locally instead).
3. Never drop: deployment of both tiers, XSD validation with the 3 samples, the aggregate report with filters and drill-down, the 9-step workflow with status history, authorization, `AI-Usage/`.

## Submission checklist

- [ ] API running on Azure App Service, Swagger reachable at `/swagger`
- [ ] Azure SQL holds the full Seed Data; the Dashboard shows figures for all 7 KPIs
- [ ] The WPF package on GitHub Releases runs on a machine without .NET and points to the Azure API
- [ ] All 69 endpoints and 8 screens per SRS V4.2
- [ ] All 33 test cases TC-01 → TC-33 covered by tests or Postman
- [ ] The 3 XML samples give the expected results; the database is unchanged on errors
- [ ] Evidence for E2E-01 → E2E-04
- [ ] API test collection and evidence (required by the brief): `tests/Rpms.Tests/api/` holds the Postman collection, the environment file, the Newman report and result screenshots from a run against Azure
- [ ] `AI-Usage/` holds at least 3 real cases where AI suggestions were corrected or rejected
- [ ] Demo account passwords are in the handover document, not in the report or the repository
- [ ] All 3 members have rehearsed answering questions on the other two modules
