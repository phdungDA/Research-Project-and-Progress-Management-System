# AGENTS.md — RPMS (Research Project and Progress Management System)

Guidance for people and AI agents writing code in this repository. Read the whole file before changing code.

## 1. Sources of truth

Order of precedence when sources disagree:

1. The assignment brief SSI-08 (`Software Systems Integration Final Test Requirements.docx`, shared by the team, not in the repository). Its requirements are summarised in SRS sections 4.5 and 10.4; check the brief itself only when those sections are unclear.
2. [docs/SRS.md](docs/SRS.md) — SRS V4.2: workflow, state machines, BR-01 → BR-10, ERD, 69 endpoints, 7 KPIs, 33 test cases. Diagrams are in `docs/diagrams/`. The Word copy for submission (`../RPMS_SRS_V4.2_NET10_EN.docx`) must stay in sync with it.
3. This file (coding conventions).
4. Existing code.

Rules:
- Do not invent business rules. If the SRS does not cover a case → ask the team, record the decision in the SRS, then write the code.
- Use the SRS names exactly: statuses (`UNDER_REVIEW`…), error codes (`ERR_…`), rule IDs (`BR-03`), screen IDs (`SCR-04`), test case IDs (`TC-11`).
- If the code has to differ from the SRS (changed endpoint, new column, new error code) → update `docs/SRS.md` in the same Pull Request and tell the team so the Word copy is updated too.

SRS quick reference:

| Need to know | SRS section |
|---|---|
| 9-step workflow, state machines of 7 entities | 2.1, 2.2 |
| Who can do what, data scope | 4.4 (permission matrix) |
| Columns and constraints of each table | 5.1, 5.2 |
| Seed Data | 5.3 |
| Rules BR-01 → BR-10, HTTP codes | 6.2 |
| Review score formula | 6.3 |
| JSON contract, endpoint catalogue, XML/XSD | 7.1, 7.2, 7.3 |
| 7 KPI formulas, filters, date boundaries | 8.1, 8.2 |
| Test cases TC-01 → TC-33, E2E | 9.2, 9.3 |

## 2. Technology

| Layer | Technology |
|---|---|
| API | ASP.NET Core 10 Web API (Controllers), C# 14 |
| Data | EF Core 10 (Code-First, SQL Server provider), SQL Server 2022 / LocalDB for development, Azure SQL when deployed |
| Security | ASP.NET Core Identity (`int` keys) + JWT Bearer, 60 minutes, no refresh token |
| Validation | FluentValidation (server), `INotifyDataErrorInfo` (WPF) |
| API docs | `Microsoft.AspNetCore.OpenApi` (`/openapi/v1.json`) + Swagger UI at `/swagger` |
| XML | `System.Xml.Schema` (`XmlSchemaSet`, XSD 1.0) |
| Files | Azure Blob Storage (private container, SAS links) |
| PDF reports | QuestPDF (Community license) |
| Frontend | WPF .NET 10, MVVM with CommunityToolkit.Mvvm, LiveChartsCore.SkiaSharpView.WPF |
| Tests | xUnit, `WebApplicationFactory`, Postman/Newman |

Do not use: AutoMapper (now commercially licensed; map DTOs by hand), MediatR, Repository/UnitOfWork wrappers around EF Core (services use the `DbContext` directly), lazy loading.

## 3. Solution structure

```
RPMS/                          ← repository root
├─ RPMS.slnx
├─ global.json              pins the .NET SDK (10.0.404, roll forward to newer feature bands)
├─ dotnet-tools.json        local tools (dotnet-ef 10.0.16)
├─ README.md
├─ AGENTS.md                  ← read by Codex/Copilot; CLAUDE.md imports it for Claude Code
├─ CLAUDE.md
├─ PLAN.md
├─ docs/
│  ├─ SRS.md                  SRS V4.2 (Markdown)
│  └─ diagrams/               use case, architecture, ERD
├─ src/
│  ├─ Rpms.Api/                ASP.NET Core Web API: Controllers, Program.cs, Policies, ExceptionHandler
│  ├─ Rpms.Application/        Business services, validators, state machines, KPIs
│  ├─ Rpms.Domain/             Entities, status enums, error code constants
│  ├─ Rpms.Infrastructure/     Persistence/ (RpmsDbContext, Configurations, Migrations), Identity, Blob, DbInitializer (Seed)
│  ├─ Rpms.Contracts/          Request/response DTOs shared by the API and WPF
│  └─ Rpms.Wpf/                WPF application (MVVM)
├─ tests/
│  ├─ Rpms.Tests/              Unit + integration tests
│  │  └─ api/RPMS*.postman_collection.json
│  └─ Rpms.Wpf.Tests/          WPF ApiClient and ViewModel tests (net10.0-windows)
└─ xml/                        proposal_metadata.xsd + 3 sample files
```

Dependency direction (never reverse it):

```
Rpms.Api ──► Rpms.Application ──► Rpms.Domain
   │               │
   │               └──► Rpms.Contracts
   └──► Rpms.Infrastructure ──► Rpms.Application, Rpms.Domain
Rpms.Wpf ──► Rpms.Contracts   (WPF does NOT reference Domain, Application or Infrastructure)
Rpms.Tests ──► Api, Application, Domain, Infrastructure, Contracts   (not Wpf: net10.0-windows)
Rpms.Wpf.Tests ──► Wpf, Contracts
```

- `Rpms.Application` reaches the data through an `IRpmsDbContext` interface (declared in Application, implemented in Infrastructure).
- `Rpms.Domain` depends on nothing but the BCL.
- Inside each project, code is grouped by module folder (`Calls/`, `Proposals/`, `Reviews/`…), not by kind (`Services/`, `Dtos/`).

## 4. Module ownership

Each person owns a whole module: entities, services, controllers, DTOs, WPF screens and tests. Task lists per person are in [PLAN.md](PLAN.md).

| Person | Module folders | Endpoints (SRS 7.2) | Screens | Test cases |
|---|---|---|---|---|
| A | `Auth`, `Users`, `Calls`, `Proposals`, `Xml`, `History` + the shared foundation | 26 | SCR-01, 02, 03 | TC-01→06, 15, 16, 19, 22, 24, 31, 33 |
| B | `Organisations`, `Researchers`, `Reviews`, `Decisions`, `Projects` (create, evaluate, close, cancel) + Seed Data | 23 | SCR-04, 05 | TC-07→11, 14, 20, 23, 25, 26 |
| C | `Milestones`, `Deliverables`, `Budgets`, `Expenses`, `Reports` + WPF shell, Azure, CI | 20 | SCR-06, 07, 08 | TC-12, 13, 17, 18, 21, 27→30, 32 |

Shared files — change only through a Pull Request reviewed by A: `RpmsDbContext`, `Program.cs`, `Rpms.Domain/Enums/*`, `ErrorCodes.cs`, the Authorization Handlers, `IStatusHistoryService`.

An agent working in module X only edits files of module X. If a change is needed in another module or a shared file → stop and write down the exact change for the owner.

## 5. Workflow for one feature

Follow this order; finish each step before the next:

1. **Read the SRS:** find the endpoint row in 7.2, the transition in 2.2, the BR rules in 6.2, the permissions in 4.4, the test cases in 9.2.
2. **Entity + EF configuration** (`Rpms.Domain`, `Rpms.Infrastructure/Configurations`): columns, keys, `UNIQUE`, `CHECK`, indexes exactly as in 5.1/5.2.
3. **Migration:** only A creates migrations (they all change the shared `ModelSnapshot`, so parallel migrations conflict). B and C who need a column or index change send A the exact EF configuration change; A adds it in one migration and merges it. At most one migration per PR.
4. **DTOs** (`Rpms.Contracts/<Module>`): `record` types, field names matching the JSON in 7.1.
5. **Validator** (FluentValidation): format checks only (required, length, ranges) → 400.
6. **Service** (`Rpms.Application/<Module>`): check record-level permission, current status, BR rules → write the data + status history in **one** `SaveChangesAsync`/transaction.
7. **Controller** (`Rpms.Api/Controllers`): thin; add `[Authorize(Policy = …)]`, call the service, return the right HTTP code (201 with `Location`, 204…).
8. **Tests:** one valid and one violating case per BR; implement the matching SRS TC-xx cases; add the requests to the Postman collection.
9. **WPF screen:** the ViewModel calls `ApiClient`, validates on the client, shows errors from ProblemDetails.
10. **Pull Request** into `develop` (section 12).

## 6. C# conventions

- `Nullable` and `ImplicitUsings` enabled; file-scoped namespaces; `TreatWarningsAsErrors` in Domain/Application.
- All I/O is `async`, method names end in `Async`, take a `CancellationToken ct` and pass it to EF.
- Read-only queries use `AsNoTracking()` and `Select` straight into DTOs; never return entities from controllers.
- Paging, filtering and sorting run in SQL (`IQueryable`), never `ToList()` then filter in memory.
- Data types:
  - Money: `decimal` → `DECIMAL(18,2)`; scores: `DECIMAL(5,2)`.
  - Business dates (`open_date`, `due_date`, `expense_date`…): `DateOnly` → `DATE`.
  - Timestamps (`submitted_at`, `decided_at`…): UTC `DateTime` → `DATETIME2`. Never `DateTime.Now`; get the time from an injected `TimeProvider` so it can be tested.
  - Enums are PascalCase in C# and stored as upper snake case strings (`UnderReview` → `UNDER_REVIEW`) by `UpperSnakeEnumConverter`, applied to every enum property by the convention in `RpmsDbContext`; JSON uses the same strings (`JsonNamingPolicy.SnakeCaseUpper`).
  - `int IDENTITY` primary keys; `rowversion` on `Proposal` and `Expense`.
- Naming: PascalCase for classes and methods; database columns become snake_case automatically (convention in `RpmsDbContext`, so do not call `HasColumnName`); table names are set with `ToTable` exactly as in the SRS (`Proposal`, `Review_Score`).
- Foreign keys are `RESTRICT` by default; only the children of a DRAFT Call/Proposal and `Review_Score` cascade (list in `RpmsDbContext`).
- Get the caller from `ICurrentUser` (never `HttpContext`). For lists use `ListQuery` (derive it for module filters, with a validator inheriting `ListQueryRules<T>`) and `ToPagedResultAsync` after ordering and projecting in SQL.
- Request DTOs are validated by FluentValidation: write an `AbstractValidator<TRequest>` in `Rpms.Application/<Module>`; it is found automatically and runs before the action (400 `ERR_VALIDATION` with per-field `errors`). Do not use DataAnnotations.
- Do not catch the general `Exception` in services; throw `BusinessRuleException(errorCode, message)`, `ForbiddenException`, `StateTransitionException`, `NotFoundException` and let the `IExceptionHandler` turn them into ProblemDetails.
- Never log personal data, passwords or tokens.

## 7. API contract

- Base `/api/v1`; camelCase JSON; dates `yyyy-MM-dd`; timestamps ISO 8601 with a `Z` suffix.
- Lists: `page` (default 1), `pageSize` (default 20, max 100), `search`, `sortBy`, `sortDir`, plus module filters. Response: `{ items, page, pageSize, totalCount, totalPages }` (`PagedResult<T>` in Contracts).
- Errors: ProblemDetails (RFC 9457) always carrying `errorCode` and `traceId`; 500 never exposes a stack trace.

| Situation | HTTP | errorCode |
|---|---|---|
| Malformed data (FluentValidation) | 400 | `ERR_VALIDATION`, with per-field `errors` |
| XML fails the XSD | 400 | `ERR_XML_SCHEMA_INVALID`, with `errors[]` holding `line`, `column`, `message` |
| Not signed in / token expired | 401 | — |
| Role lacks permission | 403 | — (Policy) |
| Record outside the caller's scope | 403 | `ERR_FORBIDDEN_RESOURCE`, `ERR_NOT_PROJECT_PI`, `ERR_COMMITTEE_UNAUTHORIZED` |
| Not found | 404 | `ERR_NOT_FOUND` |
| Invalid status transition / write conflict | 409 | `ERR_INVALID_STATE_TRANSITION`, `ERR_CONCURRENCY_CONFLICT`, `ERR_COI_NOT_CONFIRMED` |
| Business rule violation | 422 | the BR code from SRS 6.2 (`ERR_BUDGET_EXCEEDED`, `ERR_REVIEWER_COI_DETECTED`, …) |

Every error code is a constant in `Rpms.Domain/ErrorCodes.cs`; no `"ERR_…"` string literals scattered in the code.

## 8. Authorization

- 6 roles: `ROLE_RES`, `ROLE_PI`, `ROLE_REV`, `ROLE_RO`, `ROLE_COM`, `ROLE_ADM`. `ROLE_PI` includes every permission of `ROLE_RES`.
- Two checks in the API:
  1. **Role policy** on the controller/action: use the constants in `Rpms.Api/Authorization/Policies.cs` (one per row of the SRS 4.4 matrix, for example `Policies.ManageCalls`); `PolicyMatrixTests` compares them with the matrix.
  2. **Record-level permission** in the service, through `IRecordAccessService` (`Is…Async` returns a bool, `Ensure…Async` throws 403 with the SRS error code): proposal/project member, PI (`is_pi`), assigned Reviewer, committee of the Call. Load the record first (404 when missing), then check. Roles that see "All" (Research Office…) skip the check with `ICurrentUser.IsInRole`.
- Lists are filtered to the caller's scope (SRS 4.4); never trust filters sent by WPF.
- Separation of duties: nobody reviews, decides or approves expenses for a proposal/project they are a member of; the Admin only reads business data.
- WPF hides menus by role only to keep the UI tidy; it never replaces the API checks.
- Every row of the 4.4 matrix has at least one test returning 403.

## 9. Business invariants that are easy to get wrong

Check this list during code review:

- **Status history:** every transition of Call, Proposal, Review, Project, Deliverable, Expense calls `IStatusHistoryService.Record(...)` before the same `SaveChangesAsync` (for a new entity, open `db.Database.BeginTransactionAsync`, save, record, save, commit). No transition outside the SRS 2.2 table.
- **PI (BR-02):** exactly one `is_pi = true` at submission; only accounts with `ROLE_PI` can be the PI.
- **COI (BR-01):** compare the `faculty_root` of the Reviewer's unit with that of the PI's unit (`EXTERNAL` units compare `org_id` directly); also block proposal members and any `COI_Declaration` from any round.
- **Assignment (BR-07):** the first assignment of each round sends a list of ≥ 2 Reviewers; create the Reviews and move to `UNDER_REVIEW` in the same transaction; if one reviewer fails, reject the whole list.
- **Review form:** scores can be saved/submitted only when `coi_confirmed_at` is set; the Reviewer sees the full proposal only after confirming.
- **APPROVED decision:** requires `approvedBudget ≤ requestedBudget` and `startDate`; `end_date = start_date + duration_months months − 1 day`; budget lines = proposal items × approved/requested, rounded down to 1,000 VND, remainder added to the largest line (total equals `approved_budget` exactly). Project, Milestones, Budgets, Decision and history are written in one transaction.
- **Submission deadline (BR-04):** in Vietnam time: `[open_date 00:00, close_date 23:59:59]` in `Asia/Ho_Chi_Minh`, converted to UTC before comparing; resubmission after `REVISION_REQUIRED` is not bound by `close_date`.
- **ACTIVE project (BR-10):** milestones, deliverables, expenses and budgets change only while the Project is `ACTIVE`. Cancelling a project moves `PENDING_*` expenses to `REJECTED` in the same transaction.
- **Budget (BR-03):** when the RO approves: approved expenses + the new one ≤ the line's `planned_amount`; when the PI edits the budget: each line ≥ the amount already spent.
- **Overdue** is computed (`due_date < today` and not `COMPLETED`), never stored.
- **Hard delete** only for Call `DRAFT`, Proposal `DRAFT`, and Milestones that are not `COMPLETED` and have no Deliverable.
- **KPIs:** formulas exactly as SRS 8.2, aggregated with `GROUP BY` in SQL; a zero denominator returns `null`.

## 10. XML/XSD

- Schema: `xml/proposal_metadata.xsd` (XSD 1.0, namespace `http://rpms.edu.vn/schema/proposal`). Embed it as a resource of Infrastructure; load it once into an `XmlSchemaSet` (singleton).
- Read with `XmlReader` using `DtdProcessing = Prohibit` and `XmlResolver = null`; collect **all** errors with line/column before returning 400.
- Import order: XSD → business checks (Call `PUBLISHED` and open, budget totals, `TargetMonth ≤ Duration`, investigator emails match existing Researchers, caller is the PI in the file or the RO) → write in one transaction. A failure at any step leaves nothing in the database.
- Export: build the XML, validate it again with the same schema before returning it.
- The 3 sample files in `xml/` are fixed test data: valid; missing PI (1 error); wrong data types (3 errors). Never edit them to make a test pass.

## 11. WPF

- MVVM with CommunityToolkit.Mvvm (`ObservableObject`, `[ObservableProperty]`, `[RelayCommand]`); code-behind holds pure view code only.
- Call the API through one typed `ApiClient` (HttpClient + System.Text.Json, with the DTOs from `Rpms.Contracts`); keep the JWT in session memory; on expiry go back to the login screen.
- Read `ApiBaseUrl` from `appsettings.json`; the Release build points to the Azure URL, never to `localhost`.
- Client-side validation with `INotifyDataErrorInfo`; API errors (ProblemDetails, `errors[]`) are shown next to the field or in an error list.
- Menus and buttons follow the roles from `GET /auth/me`.
- Lists use a DataGrid with server-side paging/filtering/sorting.
- WPF holds no business rules beyond validation that reports errors early.

## 12. Git and Pull Requests

- Branches: `main` = deployed code; `develop` = integration; `feature/<issue-id>-<short-name>`.
- Small commits referencing the issue: `#12 Check BR-02 on proposal submission`. Everyone commits their own code (the course grades individual contribution from the commit history).
- Commit messages, PR titles and descriptions, code comments and documentation are written in English.
- PRs into `develop`: approved by ≥ 1 other member; GitHub Actions build + tests green before merging. Until CI exists (end of day 2), run `dotnet build RPMS.slnx` and `dotnet test RPMS.slnx` locally before merging.
- The PR description lists: related endpoints/BR/SCR/TC; whether it has a migration; SRS sections changed (if any).

## 13. Common commands

```powershell
dotnet build RPMS.slnx
dotnet test RPMS.slnx
dotnet run --project src/Rpms.Api
dotnet ef migrations add <Name> --project src/Rpms.Infrastructure --startup-project src/Rpms.Api --output-dir Persistence/Migrations
dotnet ef database update --project src/Rpms.Infrastructure --startup-project src/Rpms.Api
dotnet user-secrets set "ConnectionStrings:Rpms" "<connection string>" --project src/Rpms.Api
dotnet user-secrets set "Jwt:SigningKey" "<random string, 32+ characters>" --project src/Rpms.Api
dotnet publish src/Rpms.Wpf -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

The EF tool is a local tool pinned in `dotnet-tools.json`: run `dotnet tool restore` once after cloning.
Development uses LocalDB by default (`appsettings.Development.json`); to use another SQL Server, override `ConnectionStrings:Rpms` with User Secrets.
The API refuses to start without `Jwt:SigningKey`. On startup it applies migrations (`Database:MigrateOnStartup`), creates the 6 roles and, if `SeedAdmin:Email`/`SeedAdmin:Password` are set, the seed Administrator.
Integration tests use `RpmsApiFactory` (`tests/Rpms.Tests/Infrastructure`): a temporary LocalDB database and generated credentials per test class.

## 14. Secrets and AI usage

- Never commit connection strings, JWT keys, Blob keys or demo passwords. Use User Secrets in development and App Settings on Azure.
- Never paste personal data, keys or connection strings into AI tools.
- Never use AI to produce review scores, review comments or committee decisions (SRS 10.2). In `DbInitializer` these values are written by team members by hand; an agent may write the seeding code but must leave those values for a person to fill in.
- Whenever AI is used for significant code, record it in the `AI-Usage/` folder (prompt, output, what was kept, changed or rejected and why). Record only real cases; agents must never fabricate evidence.

## 15. Definition of Done

A task is done only when:

- [ ] The endpoint matches SRS 7.2, including the 400/401/403/404/409/422 responses.
- [ ] Every status transition writes a history row in the same transaction.
- [ ] Unit tests for each related BR (valid + violating) and the SRS TC-xx cases are green.
- [ ] The request is in the Postman collection.
- [ ] Swagger shows the request/response correctly.
- [ ] The WPF screen calls the endpoint, validates on the client and shows API errors.
- [ ] The PR is approved and merged into `develop`.
