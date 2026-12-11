# Seed Data design (SRS 5.3)

Owner: B. Code: `src/Rpms.Infrastructure/Seed/` (`SeedPlan.cs` holds the fixed data, `HandWrittenSeedContent.cs` the values a team member writes).

## How to load it

Seeding runs only when a demo password is configured (8+ characters with upper case, lower case and a digit). All demo accounts share it. Never commit it; it goes in the handover document.

```powershell
dotnet user-secrets set "SeedData:DemoPassword" "<password>" --project src/Rpms.Api
```

- Into a database with no unit and no call `CALL-2026-01`: the units, accounts, 4 calls and proposals 13–21, which need no review or decision value. A database with other data is left alone, with a warning.
- Proposals 1–12 (with their reviews, decisions and projects) are added **one by one**, as soon as every value of that proposal is written in `HandWrittenSeedContent.cs` (SRS 10.2: never by AI). Fill them in and restart the API; the log lists the proposals still skipped.
- **Until all 12 are written, the data does not meet SRS 5.3** (no project, so the Dashboard has no figures).
- Dates are relative to the day the data is first loaded, so the open calls stay open and the projects stay running.
- To reload from scratch (also needed for a database loaded with the earlier minimal set): `dotnet ef database drop` and start the API again.
- Deliverables are rows only: no file is uploaded to Blob storage (module C), so downloading a seeded deliverable has no file behind it.

## Units (5)

| Code | Name | Type |
|---|---|---|
| FIT | Faculty of Information Technology | FACULTY |
| FME | Faculty of Mechanical Engineering | FACULTY |
| FEE | Faculty of Electrical and Electronic Engineering | FACULTY |
| IAST | Institute of Applied Science and Technology | INSTITUTE |
| EXT | External partner organisation | EXTERNAL |

## Accounts (16)

Emails end with `@rpms.edu.vn`.

| Email | Role | Unit |
|---|---|---|
| admin | ADM | — |
| office | RO | IAST |
| committee1, committee2, committee3 | COM | IAST, IAST, FME |
| reviewer1, reviewer2, reviewer3 | REV | FME, FEE, IAST |
| reviewer4 | REV | FIT (same unit as a PI: shows COI blocking) |
| an.nguyen, pi2, pi3 | PI | FIT, FME, FEE |
| binh.tran, dung.bui, mai.do, son.ly | RES | FIT, FME, FEE, IAST |

`chau.le` (FME) is a researcher without an account, so that `xml/proposal_valid_sample.xml` can be imported into `CALL-2026-01`.

## Calls (4)

| Code | Status | Window | Criteria (weight / max score) |
|---|---|---|---|
| CALL-2025-01 | CLOSED | previous year | 40/10, 35/10, 25/5 |
| CALL-2026-01 | PUBLISHED, max 500,000,000 | open | Scientific merit 40/10, Feasibility 35/10, Budget justification 25/5 |
| CALL-2026-02 | PUBLISHED | open | 40/10, 35/10, 25/5 |
| CALL-2027-01 | DRAFT | future | weights sum to 90 (shows the BR-06 error) |

## Proposals (21)

Submission dates span at least 12 months. Proposals of CALL-2025-01 are submitted within that call's window, so that its projects have expenses over 12 months.

| # | Status | Call | PI | Field | Notes |
|---|---|---|---|---|---|
| 1 | APPROVED | 2026-01 | an.nguyen | ENGINEERING_TECHNOLOGY | ACTIVE project |
| 2 | APPROVED | 2026-01 | an.nguyen | NATURAL_SCIENCES | ACTIVE project |
| 3 | APPROVED | 2025-01 | pi2 | MEDICAL_HEALTH_SCIENCES | ACTIVE project |
| 4 | APPROVED | 2025-01 | pi3 | AGRICULTURAL_SCIENCES | ACTIVE project |
| 5 | APPROVED | 2025-01 | an.nguyen | SOCIAL_SCIENCES | ACTIVE project, approved in round 2 |
| 6 | APPROVED | 2025-01 | pi2 | HUMANITIES | ACTIVE project |
| 7 | APPROVED | 2025-01 | pi3 | ENGINEERING_TECHNOLOGY | EVALUATED project |
| 8 | APPROVED | 2025-01 | pi2 | NATURAL_SCIENCES | CLOSED project |
| 9 | APPROVED | 2025-01 | pi3 | SOCIAL_SCIENCES | CANCELLED project |
| 10, 11 | REJECTED | 2025-01 | pi2, pi3 | MEDICAL, AGRICULTURAL | |
| 12 | REVISION_REQUIRED | 2026-01 | pi2 | HUMANITIES | awaiting resubmission |
| 13–15 | UNDER_REVIEW | 2026-01, 2026-02 | an.nguyen, pi2, pi3 | mixed | ASSIGNED reviews |
| 16, 17 | SUBMITTED | 2026-02 | pi2, pi3 | mixed | ready for assignment (TC-07, TC-08) |
| 18–20 | DRAFT | 2026-01, 2026-02 | an.nguyen, pi2, pi3 | mixed | |
| 21 | CANCELLED | 2026-02 | an.nguyen | NATURAL_SCIENCES | |

## Reviews and decisions

- Every proposal that entered review (1–15) has at least 2 reviews per round; exactly 1 review is DECLINED (reason COI, with its `COI_Declaration`).
- Reviewers never share a faculty root with the PI (BR-01) and stay below `max_quota` (5).
- 13 decisions: 9 APPROVED, 2 REJECTED, 2 REVISION_REQUIRED (proposal 5 round 1, proposal 12).
- Scores, review comments, recommendations, approved budgets and rationales are written by team members.

## Projects, milestones, deliverables, budgets, expenses

| Group | Content |
|---|---|
| Projects (9) | 6 ACTIVE, 1 EVALUATED, 1 CLOSED, 1 CANCELLED; codes `RPMS-YYYY-NNN`. Projects of CALL-2025-01 start at least 12 months back. |
| Milestones (≥ 30) | about 4 per project; ≥ 5 overdue, several completed on time. |
| Deliverables (≥ 15) | SUBMITTED, VERIFIED, REJECTED. EVALUATED and CLOSED projects have every required one VERIFIED (BR-09). The files still need uploading to Blob storage. |
| Budgets | proposal items scaled to the approved amount (BR-03); all 6 categories used across the projects. |
| Expenses (≥ 40) | over 12 months, in PENDING_PI, PENDING_RO, APPROVED, REJECTED; dates within the project, APPROVED totals within each line. |

Every status above comes with its `Workflow_Status_History` rows.
