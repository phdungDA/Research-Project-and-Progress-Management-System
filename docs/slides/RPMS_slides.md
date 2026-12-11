# RPMS — presentation outline and demo video script

DRAFT. Move into slides once the screens exist. **TODO** marks what cannot be shown yet.

## Slides

1. **RPMS** — research projects from call to closure. Team of 3.
2. **Problem** — many roles, strict rules, no single record of who did what.
3. **Users** — 6 roles (use case diagram).
4. **Workflow** — 9 steps; every status change is recorded.
5. **Architecture** — API, application, domain, infrastructure; WPF talks to the API only.
6. **Database** — ERD; 13 core entities; filtered PI index, rowversion.
7. **Business rules** — BR-01 (conflict of interest), BR-03 (budget scaling), BR-09 (ready for evaluation).
8. **Security** — role policy plus record check; blind review; separation of duties.
9. **XML** — XSD errors with line and column; nothing written on failure.
10. **Dashboard** — 7 indicators, drill-down, export. **TODO**
11. **Deployment** — Azure and GitHub Releases. **TODO**
12. **Testing** — integration tests, 401/403, rollback, Newman.
13. **AI use** — what it did, three cases we corrected.
14. **Limitations and next steps.**

## Demo video (7–10 minutes)

| Time | Account | Show |
|---|---|---|
| 0:00 | — | goal and the deployed URL (**TODO**) |
| 0:45 | office | create and publish a call; weights of 90 % are refused |
| 1:45 | an.nguyen | import the valid XML, then the two invalid files; submit |
| 3:00 | office | assign reviewers; a conflicted reviewer is refused |
| 3:45 | reviewers | confirm no conflict, score, submit (use real values entered by a person) |
| 5:00 | committee1 | read scores, approve; the project and its budget appear |
| 6:00 | an.nguyen, office | milestones and an expense; the office approves it (**TODO**) |
| 7:30 | office | Dashboard before and after, drill-down, CSV (**TODO**) |
| 8:30 | committee1, office | evaluate and close; show the status history |
| 9:15 | — | security recap: a 403 and the blind review |

Every review and decision shown in the video is entered by a person through a signed-in account (SRS 10.2).
