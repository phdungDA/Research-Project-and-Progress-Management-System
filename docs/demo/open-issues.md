# Open issues (to create on GitHub)

Found by running the workflow and the API locally on 2026-12-11. There is no deployed build yet, so the deployed run of PLAN.md days 11–14 is still to be done. Remove a block once its Issue exists.

## 1. No deployment and no CI (module C)
Gate 2 needs the workflow on Azure. There is no App Service, Azure SQL, Storage Account or GitHub Actions workflow. Blocks E2E-01 to E2E-04 and every deployed screenshot.

## 2. Workflow steps 6–8 have no endpoints (module C)
Milestones, budgets, expenses and deliverables are missing. A project created by a decision cannot be evaluated through the API, because nothing can complete its milestones (BR-09).

## 3. The WPF project is empty (module C)
No shell, `ApiClient` or menu. Blocks all 8 screens, including SCR-04 and SCR-05 of module B.

## 4. Reports and Dashboard are missing (module C)
`GET /reports/aggregate`, `/drilldown`, `/export`.

## 5. Replace the temporary expense rejection when cancelling a project (modules B and C)
`ProjectService.RejectPendingExpensesAsync` does what `RejectPendingExpenses` of module C should do.

## 6. Seeded deliverables have no file (module C)
The rows point to `seed/<project code>/…` blobs that were never uploaded, so a download would fail.

## 7. Seed Data is incomplete (module B)
Proposals 3–12 wait for hand-written values in `HandWrittenSeedContent.cs` (SRS 10.2). Only 2 of the 9 projects load.

## 8. Vulnerable package (shared)
The build reports NU1903 (high severity) for `Microsoft.Bcl.Cryptography` 10.0.2, in Api, Infrastructure and Tests.

## 9. 415 response without `errorCode` (module A, shared error handling)
`PATCH /projects/{id}/cancel` without a body or `Content-Type` returns 415 with no `errorCode` (SRS 7.1 lists no 415).

## 10. Decide: blind review for a Research Office user who is a member (team)
A committee user who is a member of a proposal gets no reviewer names. A Research Office user who is a member still sees them.

## 11. SRS Word copy is behind `docs/SRS.md` (team)
Sections 4.4, 6.2, 7.2 and 7.3 changed in the Markdown.
