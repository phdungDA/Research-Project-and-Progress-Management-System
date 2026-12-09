# PLAN.md — RPMS work breakdown (team of 3)

Source: SRS V4.2 ([docs/SRS.md](docs/SRS.md)) and the conventions in [AGENTS.md](AGENTS.md).
When handing a task to an AI agent, give it one item from this list plus the SRS sections it needs (for example: "Implement `POST /proposals/{id}/submit` from A week 2; read SRS 2.2, 6.2 BR-02/03/04, 7.2 and TC-04 → TC-06"), not the whole plan.
The plan assumes 6 weeks. If the deadline differs, keep the order and the two gates; only stretch or compress the weeks.

Replace `A`, `B`, `C` with the members' names and GitHub accounts:

| ID | Member | GitHub | Responsible for |
|---|---|---|---|
| A | _(name)_ | _(@account)_ | Foundation, Calls, Proposals, XML/XSD |
| B | _(name)_ | _(@account)_ | Master data, Peer review, Decisions, Final evaluation, Seed Data |
| C | _(name)_ | _(@account)_ | Project execution, Reports, WPF shell, Azure, CI |

## Overview

| | A | B | C |
|---|---|---|---|
| Endpoints (SRS 7.2) | 26 | 23 | 20 |
| Screens (SRS 6.1) | SCR-01, SCR-02, SCR-03 | SCR-04, SCR-05 | SCR-06, SCR-07, SCR-08 |
| Rules (SRS 6.2) | BR-02; BR-04 (1)(2); BR-06; BR-10 (2) | BR-01; BR-03 (2)(3); BR-04 (3); BR-05; BR-07; BR-08; BR-09 | BR-03 (4)(5); BR-04 (4)(5); BR-10 (3)(4) |
| Test cases (SRS 9.2) | 13 | 10 | 10 |

Two team-wide gates:

- **Gate 1 (end of week 1):** solution skeleton, all entities, `RpmsDbContext`, initial migration, Identity/JWT, policies, error handling and the WPF shell merged into `develop`. B and C start their APIs only after this gate.
- **Gate 2 (end of week 4):** all 69 endpoints, 8 screens, and the 9-step workflow running on Azure.

---

## A — Foundation, Calls, Proposals, XML/XSD

### Week 1 — Shared foundation (blocks Gate 1)

- [ ] Install NuGet packages: EF Core SqlServer + Design, Identity EntityFrameworkCore, JwtBearer, FluentValidation, Swagger UI
- [ ] `Rpms.Domain`: every entity and status enum for the 13 core entities + 9 support tables (SRS 5.1, 5.2); B and C review the entities of their modules
- [ ] `Rpms.Domain/ErrorCodes.cs`: every error code from SRS 6.2 and AGENTS.md section 7
- [ ] `RpmsDbContext` + EF configuration (keys, `UNIQUE`, `CHECK`, filtered PI index, `rowversion`, enums stored as strings), `InitialCreate` migration
- [ ] Identity with `int` keys, 6 roles, 60-minute JWT, lockout after 5 failed attempts
- [ ] Role-based authorization policies + shared record-level handlers: proposal/project member, PI, assigned Reviewer, committee of the Call
- [ ] `IExceptionHandler` → ProblemDetails with `errorCode`, `traceId`; business exceptions
- [ ] `IStatusHistoryService` (history written in the same transaction)
- [ ] Shared `PagedResult<T>` and list query parameters in `Rpms.Contracts`
- [ ] Swagger UI at `/swagger` with an Authorize button (JWT)
- [ ] Test project: `WebApplicationFactory` ready for integration tests

### Week 2 — Auth, Calls and Proposals API

- [ ] `POST /auth/login`
- [ ] `GET /auth/me`
- [ ] `GET /users`
- [ ] `POST /users`
- [ ] `PUT /users/{id}/roles`
- [ ] `PATCH /users/{id}/lock`
- [ ] `GET /calls`
- [ ] `GET /calls/{id}`
- [ ] `POST /calls`
- [ ] `PUT /calls/{id}` (DRAFT only)
- [ ] `DELETE /calls/{id}` (DRAFT only)
- [ ] `PUT /calls/{id}/criteria` (DRAFT only)
- [ ] `PUT /calls/{id}/committee` (DRAFT or PUBLISHED)
- [ ] `PATCH /calls/{id}/publish` — BR-06 weights sum to 100, BR-04 (1)
- [ ] `PATCH /calls/{id}/close`
- [ ] `GET /proposals` (filtered to the caller's scope, SRS 4.4)
- [ ] `GET /proposals/{id}`
- [ ] `POST /proposals` — a creator with ROLE_PI becomes the PI; a Researcher must pick a PI
- [ ] `PUT /proposals/{id}` (including keywords, milestone plan, budget items; DRAFT / REVISION_REQUIRED only)
- [ ] `DELETE /proposals/{id}` (DRAFT only, PI only)
- [ ] `PUT /proposals/{id}/members` — BR-02: at most 1 PI, the PI must hold ROLE_PI
- [ ] `POST /proposals/{id}/submit` — BR-02, BR-03 (1), BR-04 (2) in Vietnam time; resubmission increments `round_no`
- [ ] `POST /proposals/{id}/cancel` (DRAFT / SUBMITTED)

### Week 3 — XML and screens

- [ ] Load `xml/proposal_metadata.xsd` into an `XmlSchemaSet` (singleton, XXE-safe)
- [ ] `POST /proposals/import-xml` — XSD → business checks → write in 1 transaction; return every error with line/column
- [ ] `GET /proposals/{id}/export-xml` — validate again before returning
- [ ] SCR-02 Calls, Criteria & Committee (live criteria weight total)
- [ ] SCR-03 Proposals: list, detail, members, submit/withdraw

### Week 4 — Finish module A

- [ ] SCR-03: XML import showing errors by line/column; XML export; history tab
- [ ] SCR-01 Sign-in & User administration
- [ ] `GET /history?entityType=&entityId=` (permission follows the source record)
- [ ] Tests: TC-01, TC-02, TC-03, TC-04, TC-05, TC-06, TC-15, TC-16, TC-19, TC-22, TC-24, TC-31, TC-33

### Weeks 5–6

- [ ] 401/403 and rollback integration tests for all 3 modules (each member writes their own cases, A assembles the suite)
- [ ] E2E-04: import the 3 XML samples on the deployed build and capture evidence
- [ ] `AI-Usage/` folder (real cases from the whole team)
- [ ] Check that the SRS matches the code (endpoints, error codes, columns)
- [ ] Rehearse viva questions on modules B and C

---

## B — Master data, Peer review, Decisions, Final evaluation

### Week 1 — Master data and Seed Data

- [ ] Review the module B entities created by A (Organisation, Researcher, Reviewer, Review, Review_Score, COI_Declaration, Decision, Project, Final_Evaluation)
- [ ] Function computing a unit's `faculty_root` (used by BR-01)
- [ ] Design the Seed Data per SRS 5.3 (accounts, units, Calls, proposals in every status)

### Week 2 — Master data and peer review API (after Gate 1)

- [ ] `GET /organisations`
- [ ] `POST /organisations`
- [ ] `PUT /organisations/{id}`
- [ ] `GET /researchers`
- [ ] `GET /researchers/{id}`
- [ ] `POST /researchers`
- [ ] `PUT /researchers/{id}`
- [ ] `GET /reviewers`
- [ ] `POST /reviewers`
- [ ] `POST /proposals/{id}/reviewers` — list of ≥ 2 on first assignment, BR-01, BR-07, move to UNDER_REVIEW in the same transaction
- [ ] `GET /reviews` (my reviews / the RO's view)
- [ ] `GET /reviews/{id}` (a Reviewer sees only their own)
- [ ] `POST /reviews/{id}/accept` (sets `coi_confirmed_at`)
- [ ] `PUT /reviews/{id}/scores` (requires `coi_confirmed_at`)
- [ ] `POST /reviews/{id}/submit` — compute `total_score` per SRS 6.3
- [ ] `POST /reviews/{id}/decline` — a COI reason creates a `COI_Declaration`

### Week 3 — Decisions and project creation

- [ ] `GET /proposals/{id}/decisions` (score per review, round average)
- [ ] `POST /proposals/{id}/decisions` — BR-05, BR-08; APPROVED requires `approvedBudget`, `startDate`
- [ ] Create the Project on APPROVED in the same transaction: `end_date`, copy milestones by `target_month`, scale budget lines proportionally (SRS 5.2)
- [ ] `GET /projects`
- [ ] `GET /projects/{id}`
- [ ] SCR-04 Reviewer assignment & Peer review

### Week 4 — Final evaluation and full Seed Data

- [ ] `POST /projects/{id}/evaluation` — BR-05, BR-09; grade computed automatically
- [ ] `PATCH /projects/{id}/close`
- [ ] `PATCH /projects/{id}/cancel` — calls C's `RejectPendingExpenses` in the same transaction
- [ ] SCR-05 Committee: Decisions & Final evaluation (preview of the scaled budget)
- [ ] `DbInitializer` loads the full SRS 5.3 Seed Data (A contributes Calls, Proposals; C contributes Milestones, Expenses over 12 months)
- [ ] Tests: TC-07, TC-08, TC-09, TC-10, TC-11, TC-14, TC-20, TC-23, TC-25, TC-26

### Weeks 5–6

- [ ] Run the full 9-step workflow on the deployed build, log defects as Issues
- [ ] Prepare demo data for E2E-01
- [ ] Final report, slides, demo video
- [ ] Rehearse viva questions on modules A and C

---

## C — Project execution, Reports, WPF, Deployment

### Week 1 — WPF shell and infrastructure (blocks Gate 1)

- [ ] `Rpms.Wpf`: CommunityToolkit.Mvvm, main window, navigation across the 8 screens, role-based menu
- [ ] `ApiClient` (HttpClient + `Rpms.Contracts` DTOs), JWT kept in the session, 401 → back to sign-in, ProblemDetails parsing
- [ ] Sign-in screen (the UI part of SCR-01; A adds user administration)
- [ ] `ApiBaseUrl` in `appsettings.json`
- [ ] Azure: App Service (.NET 10), Azure SQL, Storage Account (private container)
- [ ] GitHub Actions: build + test on every PR; deploy the API on merge to `main`
- [ ] Review the module C entities created by A (Milestone, Deliverable, Budget, Expense)

### Week 2 — Milestones and budget API (after Gate 1, tested on seeded projects)

- [ ] `GET /projects/{id}/milestones`
- [ ] `POST /projects/{id}/milestones` — BR-04 (4)
- [ ] `PUT /milestones/{id}` — `due_date` locked once COMPLETED
- [ ] `DELETE /milestones/{id}` — not COMPLETED, no Deliverable
- [ ] `PATCH /milestones/{id}/progress` — percentage cannot drop once COMPLETED
- [ ] `GET /projects/{id}/budgets`
- [ ] `PUT /projects/{id}/budgets` — BR-03 (4): total ≤ approved budget, each line ≥ amount already spent

### Week 3 — Expenses and deliverables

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

### Week 4 — Reports and Dashboard

- [ ] `GET /reports/aggregate` — 7 KPIs per SRS 8.2, table by unit, data for 4 charts
- [ ] `GET /reports/drilldown`
- [ ] `GET /reports/export?format=json|xml|csv|pdf` (PDF with QuestPDF)
- [ ] SCR-08 Dashboard with LiveCharts2, date/unit/call/field filters, click-to-drill-down
- [ ] Tests: TC-12, TC-13, TC-17, TC-18, TC-21, TC-27, TC-28, TC-29, TC-30, TC-32

### Weeks 5–6

- [ ] Deploy the API + migrations + Seed to Azure; WPF Release build on GitHub Releases
- [ ] Postman collection + Azure environment, run with Newman in GitHub Actions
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

## Submission checklist

- [ ] API running on Azure App Service, Swagger reachable at `/swagger`
- [ ] Azure SQL holds the full Seed Data; the Dashboard shows figures for all 7 KPIs
- [ ] The WPF package on GitHub Releases runs on a machine without .NET and points to the Azure API
- [ ] All 69 endpoints and 8 screens per SRS V4.2
- [ ] All 33 test cases TC-01 → TC-33 covered by tests or Postman
- [ ] The 3 XML samples give the expected results; the database is unchanged on errors
- [ ] Evidence for E2E-01 → E2E-04
- [ ] `AI-Usage/` holds at least 3 real cases where AI suggestions were corrected or rejected
- [ ] Demo account passwords are in the handover document, not in the report or the repository
- [ ] All 3 members have rehearsed answering questions on the other two modules
