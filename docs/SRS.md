<!-- Markdown copy of RPMS_SRS_V4.2_NET10_EN.docx for developers and AI agents. Keep it in sync with the Word document (the Word file is the submission copy). -->

# MASTER SOFTWARE REQUIREMENTS & ARCHITECTURE SPECIFICATION

(SRS AND SYSTEM DESIGN — CONSOLIDATED REPORT)

**TOPIC SSI-08: RESEARCH PROJECT AND PROGRESS MANAGEMENT SYSTEM** (RPMS)

> **PROJECT PROFILE & TECHNOLOGY STACK (.NET 10 LTS — V4.2)**
>
> • Document ID: RPMS-MASTER-SRS-2026-V4.2 — course Software Systems Integration, academic year 2026–2027.  
> • Agreed technology stack: ASP.NET Core 10 Web API (.NET 10 LTS / C# 14) | Entity Framework Core 10 | Microsoft SQL Server (Azure SQL Database) | WPF (.NET 10) Desktop Client | RESTful JSON | OpenAPI 3.1 / Swagger UI | XML & XSD 1.0 Validation.  
> • Two-tier deployment: Backend API + database on Microsoft Azure (App Service + Azure SQL Database + Blob Storage); the WPF frontend is released as an installable package on GitHub Releases and calls the deployed API over HTTPS.  
> • Reference standards: ISO/IEC/IEEE 29148:2018 (requirements specification), UML 2.5, OpenAPI 3.1, W3C XSD 1.0, RFC 9457 (Problem Details), euroCRIS CERIF (reference model for research data).  
> • Last updated: 09/12/2026 | Status: baseline for coding, testing and deployment, aligned with "Software Systems Integration Final Project Requirements".  

| Chapter | Main content | Brief requirements covered |
|---|---|---|
| Chapter 1 | Problem context, scope / out of scope, glossary | Section I — Project objective |
| Chapter 2 | 9-step workflow, state machines (Status History), 6 user roles | Required user roles; Main business workflow; One multi-step workflow with status history |
| Chapter 3 | Use case diagram (UML 2.5) & specification of 12 use cases | Use case diagram (Section V) |
| Chapter 4 | 4-layer architecture, two-tier deployment on Azure + WPF, security, permission matrix, compliance matrix | Required architecture; Deployment of both tiers; Authentication & RBAC |
| Chapter 5 | ERD, 13 core entities + support tables, Seed Data | Core data entities; Database diagram; Seed data sufficient for all reports |
| Chapter 6 | 8 WPF screens, 10 business rules BR-01 → BR-10, review score formula | Business rules and validation; >= 5 screens; Client + server validation |
| Chapter 7 | REST conventions & JSON contract, endpoint catalogue, XML/XSD (1 valid + 2 invalid) | Required REST API scope; Swagger/OpenAPI; XML and XSD requirement |
| Chapter 8 | 7 report indicators, summary table, 4 chart types, filters, drill-down, export | Required data aggregation and reports |
| Chapter 9 | Test strategy, API test cases, E2E scenarios on the deployed system | Security, validation, error handling & tests; End-to-end evidence |
| Chapter 10 | Team process, AI-Usage records, deliverables, mapping to the marking scheme | Sections III, IV, V, VI, IX of the brief |

## CHAPTER 1. PROBLEM CONTEXT AND SYSTEM OVERVIEW

### 1.1 Real-world context & business problems

Every year, universities and research institutes run several calls for research proposals (institutional projects, key projects, industry collaboration projects). The current process is scattered across paper forms, email and separate spreadsheets, which causes the following bottlenecks:
- **1. Incomplete and inconsistent submissions:** Proposals arrive through several channels and often lack a Principal Investigator (PI), exceed the call budget ceiling or use the wrong metadata format, so officers must check them by hand.
- **2. Conflicts of interest (COI) in peer review:** Manual reviewer assignment can give a proposal to someone from the PI's own unit or to a member of the proposal itself, which undermines objectivity.
- **3. Weak budget and progress control:** After approval, milestones, deliverables and expenses are tracked late, leading to overdue work or spending beyond budget lines.
- **4. Hard to aggregate figures and exchange data:** Management and the Scientific Committee have no dashboard for approval rates, disbursement or overdue work, and there is no standard exchange format (XML/XSD) for proposal metadata.
- **5. Decisions are hard to trace:** Nobody records who changed a record's status, when and why, so complaints are hard to answer.

RPMS digitises the whole lifecycle of a research task: publish call → submit proposal → assign reviewers → peer review → committee decision → plan milestones and budget → track progress, deliverables and expenses → final evaluation. The system consists of an ASP.NET Core 10 Web API, EF Core 10, SQL Server and a WPF (.NET 10) application, deployed as two independent tiers.

### 1.2 Scope and out of scope

| Group | Content |
|---|---|
| In scope (required by brief SSI-08) | • 6 roles: Researcher, Principal Investigator, Reviewer, Research Office, Committee Member, Administrator.<br>• 13 core entities: Call, Proposal, Researcher, Organisation, Reviewer, Criterion, Review, Decision, Project, Milestone, Deliverable, Budget, Expense.<br>• Workflow: Publish call → submit → assign reviewers → review → approve/reject → plan milestones/budget → progress → deliverables → evaluation.<br>• Rules: block reviewer COI, mandatory PI, budget/date checks, committee authority checks.<br>• XML/XSD proposal metadata (title, field, investigators, duration, budget, keywords, milestones).<br>• Reports: proposal volume, approval, active projects, budget utilisation, milestone completion, overdue work, planned/actual expenditure. |
| Out of scope (recorded for future work) | • Pre-screening before peer review; extension or change requests; templated mid-term reports.<br>• Email/deadline reminders; digital signing of decisions; direct integration with ministry-level systems.<br>• COI checks based on co-authored publications (needs a publication database); blocking disbursement by milestone.<br>• Refresh tokens / single sign-on (SSO); a web application alongside WPF. |

### 1.3 Glossary and abbreviations

| Term | Full name | Meaning in RPMS |
|---|---|---|
| RPMS | Research Project and Progress Management System | The system for managing research projects and their progress. |
| Call | Research Call | A call for proposals: submission window, budget ceiling, scoring criteria, responsible committee. |
| PI | Principal Investigator | Leader of a proposal/project; each proposal/project has exactly 1 PI. |
| Co-I | Co-Investigator | A member (co-author) of the proposal. |
| COI | Conflict of Interest | A conflict of interest between a reviewer and the assigned proposal. |
| Round | Review round | Review round; increases by 1 each time the PI resubmits after a REVISION_REQUIRED decision. |
| BR | Business Rule | Business rules BR-01 → BR-10 (Chapter 6). |
| KPI | Key Performance Indicator | Aggregate indicator shown on the Dashboard (Chapter 8). |
| RBAC | Role-Based Access Control | Role-based authorization with ASP.NET Core Identity + JWT, combined with per-record (resource-based) checks. |
| XSD | XML Schema Definition 1.0 | The proposal_metadata.xsd schema used to validate XML before writing to the database. |
| WPF | Windows Presentation Foundation | The .NET 10 desktop application (MVVM) that forms the RPMS user interface. |

## CHAPTER 2. BUSINESS WORKFLOW AND THE 6 USER ROLES

### 2.1 9-step business workflow (Multi-Step Workflow with Status History)

Every status change of a Call, Proposal, Review, Project, Deliverable or Expense writes one row to the Workflow_Status_History table (entity type, entity id, old status, new status, actor, UTC timestamp, note). The history row is written in the same transaction as the business operation.

| Step | Name | Actor | Processing & status change |
|---|---|---|---|
| Step 1 | Publish Call | Research Office | Create the Call, its Criteria (weights sum to 100%, BR-06) and the committee list. Call: DRAFT → PUBLISHED. |
| Step 2 | Submit Proposal | Researcher, PI | Draft the proposal or import XML (XSD). The PI submits once BR-02/03/04 are met. Proposal: DRAFT → SUBMITTED. |
| Step 3 | Assign Reviewers | Research Office | Assign a list of Reviewers in one call: the first assignment needs >= 2 valid reviewers (BR-07); the system blocks COI (BR-01) and checks quotas. In the same transaction: create ASSIGNED Reviews and Proposal: SUBMITTED → UNDER_REVIEW. While UNDER_REVIEW, the RO may add 1 replacement reviewer. |
| Step 4 | Review | Reviewer | The Reviewer confirms having no COI (sets coi_confirmed_at, only then sees the full text) or declines with a reason (COI / OTHER; a COI reason also creates a COI_Declaration). Score each Criterion, comment, recommend. Review: ASSIGNED → SUBMITTED or DECLINED. |
| Step 5 | Approve / Reject (Committee decision) | Committee Member | With enough reviews (BR-08) and the right authority (BR-05), issue a Decision: APPROVED / REVISION_REQUIRED / REJECTED. APPROVED carries approved_budget and start_date and automatically creates the Project (ACTIVE), copying milestones and budget lines (budget scaled to the approved amount, BR-03). |
| Step 6 | Plan Milestones & Budget | Principal Investigator | The PI adjusts Milestones within the project dates (BR-04) and the budget per category: total <= approved budget, each line >= amount already spent (BR-03). |
| Step 7 | Progress & Expenses | PI, Researcher, Research Office | Only while the Project is ACTIVE (BR-10): update Milestone %; record an Expense (expense_date within the project dates, BR-04) → PI confirms → RO approves (BR-03). Overdue milestones are computed, not stored. |
| Step 8 | Deliverables | PI, Researcher, Research Office | Upload reports, papers, software, datasets, optionally linked to a Milestone; the RO verifies them. Deliverable: SUBMITTED → VERIFIED / REJECTED. |
| Step 9 | Final Evaluation | Committee Member, Research Office | When every Milestone is completed, every required Deliverable is VERIFIED and no Expense is still PENDING_PI / PENDING_RO (BR-09), the committee scores the final evaluation; the RO closes the project. Project: ACTIVE → EVALUATED → CLOSED. |

### 2.2 State machines of the entities

Any transition not listed below is rejected by the API with HTTP 409 ERR_INVALID_STATE_TRANSITION (BR-10). Hard delete only applies to records that have not entered the workflow (Call DRAFT, Proposal DRAFT, a Milestone with no deliverable that is not COMPLETED).

| Entity | Statuses | Valid transitions (actor) |
|---|---|---|
| Call | DRAFT, PUBLISHED, CLOSED | DRAFT → PUBLISHED (RO, BR-06); PUBLISHED → CLOSED (RO closes manually, no background job). Deletable while DRAFT. Criteria are locked after publishing; the committee list can still be edited while PUBLISHED. |
| Proposal | DRAFT, SUBMITTED, UNDER_REVIEW, REVISION_REQUIRED, APPROVED, REJECTED, CANCELLED | DRAFT → SUBMITTED (PI); SUBMITTED → UNDER_REVIEW (RO, same transaction as the first assignment of >= 2 Reviewers); UNDER_REVIEW → APPROVED / REJECTED / REVISION_REQUIRED (COM); REVISION_REQUIRED → SUBMITTED (PI resubmits, round_no + 1; RO assigns reviewers for the new round); DRAFT / SUBMITTED / REVISION_REQUIRED → CANCELLED (PI withdraws; from REVISION_REQUIRED instead of resubmitting, so an abandoned proposal does not stay open). Deletable while DRAFT (PI). |
| Review | ASSIGNED, SUBMITTED, DECLINED | ASSIGNED: the Reviewer confirms no COI (sets coi_confirmed_at, status unchanged); ASSIGNED → SUBMITTED (Reviewer finishes scoring, requires coi_confirmed_at); ASSIGNED → DECLINED (Reviewer declines with reason COI / OTHER; RO assigns a replacement). |
| Project | ACTIVE, EVALUATED, CLOSED, CANCELLED | Created as ACTIVE when Decision = APPROVED; ACTIVE → EVALUATED (COM, BR-09); EVALUATED → CLOSED (RO); ACTIVE → CANCELLED (RO, reason required; every PENDING_PI / PENDING_RO Expense becomes REJECTED in the same transaction). |
| Milestone | PLANNED, IN_PROGRESS, COMPLETED | PLANNED → IN_PROGRESS when completion_pct > 0; → COMPLETED when completion_pct = 100. Once COMPLETED, the % cannot drop and due_date cannot change. "Overdue" is computed: due_date < today and not COMPLETED. |
| Deliverable | SUBMITTED, VERIFIED, REJECTED | SUBMITTED → VERIFIED / REJECTED (RO, rejection needs a reason); REJECTED → SUBMITTED (a member re-uploads the file via PUT /deliverables/{id}). |
| Expense | PENDING_PI, PENDING_RO, APPROVED, REJECTED | Created by a Researcher: PENDING_PI → PENDING_RO (PI confirms); created by the PI: starts at PENDING_RO; PENDING_RO → APPROVED (RO, BR-03); PENDING_PI / PENDING_RO → REJECTED. |

### 2.3 Business analysis of the 6 user roles

One account can hold several roles (for example both ROLE_RES and ROLE_REV). ROLE_PI includes every permission of ROLE_RES. Besides the system role, PI operations are also checked per record: the user must be the member with is_pi = true on that proposal/project (ERR_NOT_PROJECT_PI, HTTP 403).
- **Rule for assigning the PI:** only a member whose account holds ROLE_PI can have is_pi = true (BR-02). A creator with ROLE_PI automatically becomes the PI; a Researcher without ROLE_PI can still create a draft but must choose a PI with ROLE_PI, who then manages the members and submits.

#### 1. Researcher (ROLE_RES)
- **Draft proposals:** Create a draft Proposal in an open Call; update the description, field, keywords, milestone plan and planned budget items.
- **XML exchange:** Export the metadata of their own proposals to XML (importing is done by the PI named in the file or by the Research Office).
- **Progress, deliverables, expenses:** Update milestone completion %, upload Deliverables and create expense requests in projects they belong to.

#### 2. Principal Investigator (ROLE_PI)
- **Manage members:** All Researcher permissions; manage the list of Co-Investigators; each proposal has exactly 1 PI (BR-02).
- **Submit and withdraw:** Check the conditions (PI, budget, deadline) and submit; withdraw (CANCELLED) before peer review starts; when revisions are requested, either resubmit or withdraw.
- **Planning and expense confirmation:** Adjust Milestones and Budget after approval; confirm members' expense requests before they go to the Research Office.

#### 3. Reviewer (ROLE_REV)
- **Confirm or declare COI:** Before seeing the full text of an assigned proposal, the Reviewer confirms having no conflict of interest (POST /reviews/{id}/accept) or declines with reason COI / OTHER (the review becomes DECLINED; a COI reason is stored in COI_Declaration).
- **Scoring:** Score each Criterion (0 → max_score), write comments, choose a recommendation FUND / REVISE / REJECT and submit. A Reviewer cannot see other reviewers' reviews.

#### 4. Research Office (ROLE_RO)
- **Manage calls:** Create Calls, set the submission window, budget ceiling, criteria (summing to 100%) and committee, then publish.
- **Master data and assignment:** Manage Organisations, Researchers, Reviewers; assign reviewers with automatic COI and quota checks.
- **Monitoring and disbursement:** Track progress, verify Deliverables, approve expenses, close projects and use the reports.

#### 5. Committee Member (ROLE_COM)
- **Decisions:** See aggregated review scores for the Calls they are responsible for and issue Decisions; for APPROVED, enter the approved budget (<= requested budget) and the project start date (default: the 1st of next month). One committee member issues the decision on behalf of the committee; each round has a single decision.
- **Final evaluation:** Give the final evaluation score (0–100) and conclusion for eligible projects; the system grades it from the score (section 5.2).

#### 6. Administrator (ROLE_ADM)
- **Accounts and roles:** Create accounts, grant/revoke roles, lock accounts; manage shared master data (Organisation, Researcher, Reviewer). For business data (proposals, reviews, decisions, projects, expenses) the Admin is read-only; sees all reports.

## CHAPTER 3. OVERALL USE CASE DIAGRAM

The diagram shows the interactions between 6 actors and 12 use cases, covering the lifecycle from publishing a call to the final evaluation of a project.

![usecase.png](diagrams/usecase.png)

*Figure 3.1: Overall use case diagram of RPMS (UML 2.5)*

### 3.1 Summary of the 12 use cases

| UC ID | Use case | Actor | Preconditions & rules applied |
|---|---|---|---|
| UC-01 | Manage & Publish Research Call | Research Office | Configure Criteria and committee; weights sum to 100% (BR-06) before PUBLISHED; open_date < close_date (BR-04). |
| UC-02 | Draft & Manage Proposal | Researcher, PI | Call is PUBLISHED; editable only while the Proposal is DRAFT or REVISION_REQUIRED, deletable only while DRAFT (BR-10); the proposal must have a PI holding ROLE_PI (BR-02). |
| UC-03 | Import / Export Proposal XML | PI, Research Office (import and export); Researcher (export own) | «extend» UC-02. XML must be valid against proposal_metadata.xsd; on error the whole file is rejected, nothing is written partially. |
| UC-04 | Submit / Withdraw Proposal | Principal Investigator | Exactly 1 PI (BR-02); requested_budget <= max_budget (BR-03); within [open_date, close_date] (BR-04). |
| UC-05 | Assign Reviewers | Research Office | «include» Check Reviewer COI & Quota (BR-01, BR-07); the first assignment is a list of >= 2 Reviewers and, on success, moves to UNDER_REVIEW in the same transaction. |
| UC-06 | Declare COI & Submit Peer Review | Reviewer | Assigned in the current round; has confirmed no COI before seeing the full text and scoring; scores every Criterion; the review is bound to the signed-in account. |
| UC-07 | Issue Committee Decision | Committee Member | Member of the Call committee (BR-05); >= 2 SUBMITTED reviews (BR-08); APPROVED needs approved_budget <= requested_budget and start_date; creates the Project, milestones and the scaled budget (BR-03). |
| UC-08 | Plan Milestones & Budget | Principal Investigator | Project ACTIVE; due_date within [start_date, end_date] (BR-04); budget total <= approved_budget and each line >= amount already spent (BR-03). |
| UC-09 | Track Progress, Deliverables & Expenses | PI, Researcher, Research Office | Project ACTIVE (BR-10); is a project member (or RO); expense_date within the project dates and not after today (BR-04); approved spending + new expense <= budget line (BR-03). |
| UC-10 | Final Evaluation & Closure | Committee Member, Research Office | Every Milestone COMPLETED, required Deliverables VERIFIED (BR-09); committee authority (BR-05). |
| UC-11 | View Reports & Dashboard | RO, Committee, Admin, PI | 7 indicators, summary table, charts, date/dimension filters, drill-down, export. A PI sees only their own projects. |
| UC-12 | Manage Users, Roles & Master Data | Administrator (RO: master data) | The Admin manages accounts and roles; the RO manages Organisations, Researchers, Reviewers. |

## CHAPTER 4. SYSTEM ARCHITECTURE AND TWO-TIER DEPLOYMENT

RPMS uses a layered architecture (Clean Architecture) on .NET 10 LTS. The presentation tier is a WPF application on the user's machine; the server tier consists of the ASP.NET Core 10 Web API, EF Core 10 and Azure SQL Database. The two tiers communicate only through REST/JSON over HTTPS; XML/XSD is used to import/export proposal metadata.

![architecture.png](diagrams/architecture.png)

*Figure 4.1: RPMS system architecture (WPF .NET 10 → ASP.NET Core 10 Web API → EF Core 10 → Azure SQL)*

### 4.1 The 4 architecture layers

| Layer | Technology | Responsibilities |
|---|---|---|
| 1. Frontend Tier (WPF .NET 10) | • WPF (.NET 10, net10.0-windows), MVVM with CommunityToolkit.Mvvm.<br>• HttpClient (typed client) + System.Text.Json; DTOs shared through the Rpms.Contracts project.<br>• LiveChartsCore.SkiaSharpView.WPF for charts. | • 8 business screens, shown by role.<br>• Client-side validation (INotifyDataErrorInfo) before sending requests.<br>• Calls the deployed API over HTTPS (ApiBaseUrl in appsettings.json), keeps the JWT in session memory. |
| 2. API & Security Layer | • ASP.NET Core 10 Web API (Controllers).<br>• ASP.NET Core Identity + JWT Bearer + Authorization Policies.<br>• Microsoft.AspNetCore.OpenApi (OpenAPI 3.1) + Swagger UI at /swagger.<br>• System.Xml.Schema (XmlSchemaSet, XmlReader). | • /api/v1/* endpoints (CRUD, search, filter, sort, paging, detail, aggregation).<br>• XSD validation of XML before opening a transaction.<br>• Central exception handling with IExceptionHandler, returning ProblemDetails (RFC 9457) with standard HTTP codes. |
| 3. Application & Domain Layer | • C# 14; FluentValidation; manual DTO mapping (no AutoMapper, which has moved to a commercial licence).<br>• Services: Workflow & Status History, Review & COI, Decision, Project/Milestone/Budget, XML Import/Export, Reporting. | • Server-side validation and the 10 rules BR-01 → BR-10.<br>• Drives the state machines and writes history in the same transaction.<br>• Computes KPIs, groups data, applies filters, handles cancelled/inactive records. |
| 4. Data Access & Database Tier | • EF Core 10 Code-First Migrations, LINQ.<br>• Azure SQL Database (SQL Server engine); SQL Server 2022 for development.<br>• Azure Blob Storage for Deliverable files. | • 13 core entities + 9 support tables + Identity tables.<br>• ACID transactions: full rollback when XML/XSD or a BR fails.<br>• rowversion against concurrent overwrites; DbInitializer loads Seed Data. |

### 4.2 Two-Tier Deployment

The brief does not accept evidence that only runs on localhost, so both tiers are deployed:

| Component | Platform | Configuration & verification |
|---|---|---|
| Backend API | Azure App Service (.NET 10 runtime), Azure for Students / Free plan | • Public URL https://\<app-name>.azurewebsites.net, HTTPS only.<br>• Swagger UI enabled on the deployed environment for marking: /swagger.<br>• Connection string, JWT key and Blob key kept in App Settings (never committed). |
| Database | Azure SQL Database (free offer) | • Migrations applied with `dotnet ef database update` in the pipeline (or on first start).<br>• DbInitializer loads Seed Data when the database is empty.<br>• Firewall opened for App Service and the team's IPs when evidence queries are needed. |
| File storage | Azure Blob Storage | • Deliverable files (PDF, DOCX, ZIP, CSV; max 20 MB) stored in a private container; the database stores only the path.<br>• No files stored on the App Service disk. |
| WPF frontend | GitHub Releases of the team repository | • `dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true`, zipped as RPMS-Wpf-vX.Y.zip.<br>• appsettings.json holds ApiBaseUrl pointing to the API on Azure.<br>• Markers download, unzip and run it without installing .NET. |
| CI/CD | GitHub Actions | • Build + tests on every push/PR.<br>• Workflow deploys the API to App Service and creates a WPF Release on tag. |

### 4.3 Security
- **Authentication:** Sign-in returns a JWT valid for 60 minutes (no refresh token); WPF asks the user to sign in again on expiry. Accounts are locked for 15 minutes after 5 failed attempts (Identity Lockout).
- **Passwords:** At least 8 characters with upper case, lower case and digits; hashed with the Identity PasswordHasher.
- **Authorization:** Role policies on every endpoint + resource checks (PI of the proposal, project member, assigned Reviewer, committee of the Call).
- **Input:** FluentValidation on the server, INotifyDataErrorInfo in WPF; upload size and extension limits; XML with DTD and external resources disabled (DtdProcessing.Prohibit, XmlResolver = null) against XXE.
- **Secrets:** Never commit passwords, connection strings or keys; use User Secrets in development and App Settings on Azure. Never put personal data or keys into AI tools.

### 4.4 Permission matrix (role × function × data scope)

Authorization is enforced in two layers. WPF shows only the menus, screens and buttons the role may use (taken from GET /auth/me); this keeps the UI tidy but is not a security layer. The API decides: every endpoint has a role-based Authorization Policy, then an Authorization Handler checks the permission on the exact record requested. Calling the API directly (Postman, a modified client) is blocked in the same way.
- **Scope legend:** "All" = every record; "Own" = proposals/projects the user is a member of (Proposal_Member); "PI" = only when the user has is_pi = true on that record; "Assigned" = reviews assigned to that Reviewer; "Own calls" = calls where the user is in Call_Committee; "Read" = view only; "—" = no permission (menu hidden, API returns 403).

| Function | Researcher | PI | Reviewer | Research Office | Committee | Admin |
|---|---|---|---|---|---|---|
| Sign in, view own profile (SCR-01) | Yes | Yes | Yes | Yes | Yes | Yes |
| Accounts & role assignment (SCR-01) | — | — | — | — | — | Full |
| Organisation master data (unit tree, filters) | Read | Read | Read | Create / edit | Read | Create / edit |
| Researcher, Reviewer master data | Read | Read | — | Create / edit | — | Create / edit |
| Calls, criteria, committee (SCR-02) | Read (PUBLISHED, CLOSED) | Read (PUBLISHED, CLOSED) | — | Full (edit and delete while DRAFT; committee also while PUBLISHED) | Read (own calls) | Read |
| View proposals & history (SCR-03) | Own | Own | Assigned, after confirming no COI | All | Own calls | Read all |
| Create / edit proposals (DRAFT, REVISION_REQUIRED) | Own (must choose a PI) | Own (becomes PI) | — | — | — | — |
| Manage members; submit / withdraw / resubmit; delete draft | — | PI | — | — | — | — |
| Import / export proposal XML | Export: own | Import (PI in the file); export: own | — | Import; export all | — | — |
| Assign reviewers (SCR-04) | — | — | — | All | — | — |
| Confirm no COI / decline, score & submit review (SCR-04) | — | — | Assigned | — | — | — |
| View review scores & comments | — | Own, anonymised, after the decision | Own reviews only | All | Own calls | — |
| Issue decisions (SCR-05) | — | — | — | — | Own calls | — |
| View projects, milestones, deliverables (SCR-06) | Own | Own | — | All | Own calls | Read all |
| Plan milestones & budget (SCR-06, SCR-07) | — | PI | — | — | — | — |
| Update milestone %, upload / resubmit deliverables (ACTIVE project) | Own | Own | — | — | — | — |
| Download deliverable files | Own | Own | — | All | Own calls | All |
| Verify / reject deliverables | — | — | — | All | — | — |
| View budget & expenses (SCR-07) | Own | Own | — | All | Own calls (read) | Read all |
| Create expenses (ACTIVE project) | Own | Own | — | — | — | — |
| Confirm / reject expenses at PENDING_PI | — | PI | — | — | — | — |
| Approve / reject expenses at PENDING_RO | — | — | — | All (except projects they belong to) | — | — |
| Final evaluation (SCR-05) | — | — | — | — | Own calls | — |
| Close / cancel projects | — | — | — | All | — | — |
| Dashboard, drill-down, report export (SCR-08) | — | Own projects | — | System-wide | System-wide | System-wide |

#### Enforcement rules
- **Lists filtered by scope:** GET /proposals, /projects, /reviews, /reports/... return only records within the caller's scope, regardless of the filters WPF sends.
- **Access outside scope:** requesting by id a record outside the caller's scope → 403 ERR_FORBIDDEN_RESOURCE; a role without the function → 403 from the Policy; not signed in or token expired → 401. Two record checks use their own code instead of ERR_FORBIDDEN_RESOURCE: ERR_NOT_PROJECT_PI (BR-02) and ERR_COMMITTEE_UNAUTHORIZED (BR-05).
- **Role inheritance:** ROLE_PI includes every permission of ROLE_RES; the "Researcher" policy accepts ROLE_RES or ROLE_PI.
- **One person, several roles:** permissions are the union of the roles, but separation of duties still applies: nobody reviews or decides on a proposal they are a member of (BR-01, BR-05); nobody approves expenses of a project they belong to; the Admin performs no business operations (read-only on calls, proposals, reviews, projects and expenses; writes only accounts and master data).
- **Blind review:** a committee user who is a member of a proposal gets no committee view of its reviews; a Reviewer cannot see other reviews; the PI sees only scores and comments with reviewer names hidden, after the committee has issued the decision for that round.
- **Implementation:** each row of the matrix maps to an Authorization Policy (for example CanApproveExpense) and has at least one 403 test case in the API test suite (Chapter 9).

### 4.5 Compliance with the general technical requirements (Section II of the brief)

| Requirement group | Minimum requirement | Design in RPMS |
|---|---|---|
| Architecture | ASP.NET Core Web API; EF Core; SQL Server/PostgreSQL/MySQL; Web or WPF; REST JSON; XML+XSD; Dashboard; Auth + RBAC; 2-tier deployment | ASP.NET Core 10 Web API + EF Core 10 + Azure SQL; WPF .NET 10; JSON; XSD 1.0; 7-indicator Dashboard; Identity + JWT + RBAC; Azure App Service + GitHub Releases. |
| Functional scope | >= 6 entities; >= 5 screens; >= 12 endpoints; CRUD/search/filter/sort/paging/detail; >= 2 roles; validation on both sides; exception handling; Swagger; 1 multi-step workflow with history; Seed Data | 13 core entities + 9 support tables; 8 WPF screens; 69 endpoints (Chapter 7) with full Create/Read/Update/Delete; 6 roles; FluentValidation + INotifyDataErrorInfo; IExceptionHandler + ProblemDetails; Swagger UI; 9-step workflow + Workflow_Status_History; Seed Data in section 5.3. |
| XML & XSD | Meaningful import/export; XSD validation before writing to the DB; specific errors; reject without partial updates; 1 valid + 2 invalid | POST /proposals/import-xml and GET /proposals/{id}/export-xml with proposal_metadata.xsd; returns the error list with line/column; 1 transaction; 3 sample files verified with the .NET 10 XmlSchemaSet. |
| Aggregation & reports | >= 3 KPIs; 1 grouped table; 2 chart types; date filter; business dimension filter; drill-down; 1 aggregate API; export; documented formulas | 7 indicators; summary table by Organisation; 4 chart types; from/to + orgId/callId/researchField filters; drill-down; GET /reports/aggregate; JSON/XML/CSV/PDF export; formulas in Chapter 8. |
| Deployment | Backend + database on a backend service; WPF released as an installable package calling the deployed API | Azure App Service + Azure SQL + Blob; self-contained WPF on GitHub Releases. |

## CHAPTER 5. DATABASE DESIGN (ERD)

The database holds the 13 core entities of brief SSI-08 and 9 support tables for many-to-many relations, detailed scores, committees, final evaluations and status history, plus the ASP.NET Core Identity tables. Primary keys are INT IDENTITY; money is DECIMAL(18,2) (VND); timestamps are DATETIME2 in UTC; business dates are DATE.

![erd.png](diagrams/erd.png)

*Figure 5.1: Entity-relationship diagram (ERD) of RPMS — 13 core entities and support tables*

### 5.1 The 13 core entities

| No. | Entity | Main attributes | Relationships & constraints |
|---|---|---|---|
| 01 | Call | call_id (PK), code (UNIQUE), title, fiscal_year, open_date, close_date, max_budget, status, created_at | 1:N Criterion, Proposal; N:M committee users via Call_Committee. CHECK(open_date < close_date), CHECK(max_budget > 0). |
| 02 | Proposal | proposal_id (PK), call_id (FK), org_id (FK), title, research_field, duration_months, requested_budget, status, round_no, submitted_at, created_at, updated_at, row_version | N:1 Call, Organisation (the PI's unit); 1:N Proposal_Member, Proposal_Keyword, Proposal_Milestone, Proposal_Budget_Item, Review, Decision; 1:0..1 Project. CHECK(duration_months BETWEEN 3 AND 60). |
| 03 | Researcher | researcher_id (PK), user_id (FK, UNIQUE, NULL), org_id (FK), full_name, email (UNIQUE), academic_title, orcid | N:1 Organisation; N:M Proposal via Proposal_Member; 1:0..1 Reviewer; optional link to a login account. |
| 04 | Organisation | org_id (PK), parent_org_id (FK, NULL), code (UNIQUE), name, org_type (FACULTY / INSTITUTE / LAB / EXTERNAL), is_active | Self-referencing unit tree; 1:N Researcher, Proposal, Project. The faculty-level unit (faculty_root) of a unit is its ancestor (itself included) closest to the root with org_type FACULTY / INSTITUTE, used by BR-01; EXTERNAL units, and units with no such ancestor, are their own faculty_root. |
| 05 | Reviewer | reviewer_id (PK), researcher_id (FK, UNIQUE), expertise_areas, max_quota, is_active | 1:N Review, COI_Declaration. The unit is taken from Researcher.org_id (used by BR-01). |
| 06 | Criterion | criterion_id (PK), call_id (FK), name, description, weight_percent DECIMAL(5,2), max_score | N:1 Call; 1:N Review_Score. Sum of weight_percent per call = 100 (checked in the service, BR-06). |
| 07 | Review | review_id (PK), proposal_id (FK), reviewer_id (FK), round_no, status, coi_confirmed_at (NULL), decline_reason (COI / OTHER, NULL), decline_note, total_score DECIMAL(5,2), recommendation (FUND / REVISE / REJECT), comments, assigned_at, due_date, submitted_at | UNIQUE(proposal_id, reviewer_id, round_no); 1:N Review_Score. Scores can be saved and submitted only when coi_confirmed_at is not NULL. total_score is computed on submission (section 6.3). |
| 08 | Decision | decision_id (PK), proposal_id (FK), round_no, committee_user_id (FK), outcome (APPROVED / REVISION_REQUIRED / REJECTED), approved_budget (NULL), project_start_date (NULL), rationale, decided_at | UNIQUE(proposal_id, round_no): one decision per round. approved_budget and project_start_date are required when APPROVED; approved_budget <= requested_budget. |
| 09 | Project | project_id (PK), proposal_id (FK, UNIQUE), org_id (FK), project_code (UNIQUE, RPMS-YYYY-NNN), start_date, end_date, status, cancel_reason | 1:1 with an APPROVED Proposal; start_date = Decision.project_start_date, end_date = start_date + duration_months months − 1 day. The PI and approved budget come from Proposal_Member and Decision (not duplicated). CHECK(start_date < end_date). |
| 10 | Milestone | milestone_id (PK), project_id (FK), code, title, due_date, completion_pct (0–100), status, completed_at | N:1 Project; UNIQUE(project_id, code); CHECK(completion_pct BETWEEN 0 AND 100). due_date within the project dates is checked in the service (BR-04). Deletable while not COMPLETED and without Deliverables. |
| 11 | Deliverable | deliverable_id (PK), project_id (FK), milestone_id (FK, NULL), title, type (REPORT / PAPER / SOFTWARE / DATASET), is_required, blob_name, original_file_name, status, reject_reason, submitted_by, submitted_at, verified_by, verified_at | N:1 Project, Milestone. Files are kept in a private Azure Blob Storage container; downloads use a read-only SAS link valid for 10 minutes (no public URL stored). |
| 12 | Budget | budget_id (PK), project_id (FK), category (PERSONNEL / EQUIPMENT / MATERIALS / TRAVEL / PUBLICATION / OTHER), planned_amount | N:1 Project; UNIQUE(project_id, category); 1:N Expense. Sum of planned_amount <= approved_budget; planned_amount >= total APPROVED spending of the line (BR-03). |
| 13 | Expense | expense_id (PK), budget_id (FK), description, amount, expense_date, invoice_ref, status, created_by, pi_confirmed_at, approved_by, approved_at, reject_reason, row_version | N:1 Budget (project reached via Budget). CHECK(amount > 0). expense_date within [start_date, end_date] and not after today (BR-04). APPROVED spending + new expense <= planned_amount (BR-03). |

### 5.2 Support tables

| Table | Main attributes | Purpose |
|---|---|---|
| Proposal_Member | proposal_id + researcher_id (PK), is_pi | Proposal members. A filtered unique index (proposal_id) WHERE is_pi = 1 guarantees at most 1 PI inside SQL Server; "exactly 1 PI" and "the PI's account holds ROLE_PI" are checked in the service (BR-02). |
| Proposal_Keyword | proposal_id + keyword (PK) | Keywords (3–10, matching the XSD). |
| Proposal_Milestone | proposal_id + code (PK), title, target_month | Milestone plan in the proposal; when the Project is created it is copied to Milestone with due_date = start_date + target_month months − 1 day (not beyond end_date). |
| Proposal_Budget_Item | proposal_id + category (PK), amount | Proposed budget items; the total = requested_budget. When the Project is created they are copied to Budget proportionally: planned = amount × approved_budget / requested_budget, rounded down to 1,000 VND; the remainder is added to the largest line so the total equals approved_budget exactly. |
| Review_Score | review_id + criterion_id (PK), score, comment | Score per criterion of one review; 0 <= score <= max_score. |
| COI_Declaration | coi_id (PK), reviewer_id, proposal_id, reason, declared_at; UNIQUE(reviewer_id, proposal_id) | Created when a Reviewer declines with reason COI; used by condition (3) of BR-01 in every later round. |
| Call_Committee | call_id + user_id (PK) | Committee members responsible for the Call (BR-05); editable while the Call is DRAFT or PUBLISHED. |
| Final_Evaluation | evaluation_id (PK), project_id (UNIQUE), committee_user_id, score DECIMAL(5,2) (0–100), grade, comments, evaluated_at | Final evaluation result. grade is computed by the system: score >= 90 EXCELLENT; >= 75 GOOD; >= 50 PASS; otherwise FAIL. |
| Workflow_Status_History | history_id (PK), entity_type, entity_id, from_status, to_status, changed_by, changed_at, note; INDEX(entity_type, entity_id) | Status-change history of every workflow entity. |
| AspNetUsers / AspNetRoles / AspNetUserRoles | Standard ASP.NET Core Identity tables (INT keys) | Accounts, the 6 roles, many roles per user. |

### 5.3 Seed Data

The DbInitializer class loads data when the database is empty, enough for every report and demo scenario to show figures:

| Data group | Count & distribution |
|---|---|
| Demo accounts | 16 accounts: 1 Admin, 1 Research Office, 3 Committee Members, 4 Reviewers (1 in the same unit as a PI to demo COI blocking), 3 PIs, 4 Researchers. Demo passwords are in the handover document, not in the report. |
| Organisation | 5 units: 4 faculties/institutes inside the university + 1 external unit (EXTERNAL). |
| Call | 4 calls: 1 CLOSED (previous year), 2 PUBLISHED, 1 DRAFT with weights summing to 90% to demo the BR-06 error. |
| Proposal | 21 proposals: 3 DRAFT, 2 SUBMITTED, 3 UNDER_REVIEW, 1 REVISION_REQUIRED, 9 APPROVED, 2 REJECTED, 1 CANCELLED; spread over 12 months, covering all 6 fields. |
| Review / Decision | >= 2 reviews for every proposal that entered review (including 1 DECLINED); 13 decisions: 9 APPROVED, 2 REJECTED, 2 REVISION_REQUIRED (1 proposal approved in round 2, 1 awaiting resubmission). Scores, review comments and decision rationales in the Seed Data are written by team members, never generated by AI (section 10.2). |
| Project | 9 projects: 6 ACTIVE, 1 EVALUATED, 1 CLOSED, 1 CANCELLED. |
| Milestone / Deliverable | >= 30 milestones (with >= 5 overdue and some completed on time); >= 15 deliverables in SUBMITTED, VERIFIED, REJECTED. |
| Budget / Expense | 6 budget categories; >= 40 expenses over 12 months in every status PENDING_PI, PENDING_RO, APPROVED, REJECTED. |

## CHAPTER 6. BUSINESS SCREENS AND VALIDATION RULES

### 6.1 The 8 WPF screens

Every list uses a DataGrid with server-side search, filtering, sorting and paging; every detail screen shows the status history. The menu shows only the screens the user's roles may use.

| ID | Screen | Roles | Functions & APIs used |
|---|---|---|---|
| SCR-01 | Sign-in & User administration | All / Admin | Sign in (POST /auth/login), show roles; the Admin creates accounts, assigns roles, locks accounts. |
| SCR-02 | Calls, Criteria & Committee | RO; others read-only | Call list (filter by status, year); create/edit Calls; Criterion grid showing the weight total live; assign the committee (the search offers only researchers whose account holds ROLE_COM); publish. |
| SCR-03 | Proposals (list, detail, XML) | Researcher, PI, RO; Reviewer, COM, Admin (read) | Proposal CRUD, members/PI, keywords, milestone & budget plan; submit/withdraw; XML import (lists XSD errors by line/column) and XML export; history tab. |
| SCR-04 | Reviewer assignment & Peer review | RO, Reviewer | The RO selects a list of Reviewers (>= 2 the first time) and the system reports COI/quota issues; the Reviewer confirms no COI or declines with a reason, scores each criterion (total updates live) and submits. |
| SCR-05 | Committee: Decisions & Final evaluation | Committee Member | Score table per review and average; issue the decision, approved budget and start date (with a preview of the scaled budget); score the final evaluation of eligible projects. |
| SCR-06 | Projects, Milestones & Deliverables | PI, Researcher, RO; COM, Admin (read) | Project list; milestones (overdue ones highlighted in red); add/edit/delete milestones; update %; upload, resubmit, download deliverables; RO verification; close/cancel projects. |
| SCR-07 | Budget & Expenses | PI, Researcher, RO; COM, Admin (read) | Budget by category and remaining balance; create expenses; PI confirms, RO approves/rejects. |
| SCR-08 | Dashboard & Reports | RO, COM, Admin, PI | 7 KPI cards, summary table by unit, 4 charts, date/unit/call/field filters, click to drill down, file export. |

### 6.2 Business rules and two-sided validation (BR-01 → BR-10)

Each rule is checked in WPF (to report errors early) and must be checked again on the server. Malformed data returns 400 ERR_VALIDATION with per-field errors; a missing record returns 404 ERR_NOT_FOUND; a business rule violation returns 422; insufficient permission returns 403; an invalid status transition or update conflict returns 409.

| ID | Rule | Condition checked | HTTP / error code |
|---|---|---|---|
| BR-01 | Block reviewer conflicts of interest (COI) | Do not assign Reviewer R to Proposal P if: (1) R is a member of P; (2) R is in the same faculty/institute as the PI of P, i.e. the faculty_root of R's unit equals the faculty_root of the PI's unit (people in the same faculty but a different department are still blocked; EXTERNAL units compare org_id directly), using the units both people belong to at the time of assignment; (3) R has a COI_Declaration for P from any round. | 422 ERR_REVIEWER_COI_DETECTED |
| BR-02 | Mandatory Principal Investigator | A Proposal must have exactly 1 member with is_pi = true at submission; the PI cannot be removed and a second PI cannot be added; only a Researcher whose account holds ROLE_PI can have is_pi = true. PI-only operations can be done only by the PI of that record. | 422 ERR_PI_REQUIRED_SINGLE / 422 ERR_PI_ROLE_REQUIRED / 403 ERR_NOT_PROJECT_PI |
| BR-03 | Budget checks | (1) requested_budget <= Call.max_budget and = sum of the proposed items; (2) approved_budget <= requested_budget; (3) when the Project is created, the budget = proposed items scaled by approved/requested (section 5.2), so the total equals approved_budget exactly; (4) when the PI edits the budget: sum of planned_amount <= approved_budget and each planned_amount >= the APPROVED spending of that line; (5) APPROVED expenses + the new one <= the line's planned_amount (checked when the RO approves). | 422 ERR_BUDGET_EXCEEDED / 422 ERR_BUDGET_BELOW_SPENT |
| BR-04 | Date checks | (1) open_date < close_date; (2) the first submission is within [open_date 00:00, close_date 23:59:59] Vietnam time (UTC+7); resubmission after REVISION_REQUIRED is not bound by close_date; (3) APPROVED requires start_date, end_date = start_date + duration_months months − 1 day; (4) Milestone.due_date within [start_date, end_date]; (5) Expense.expense_date within [start_date, end_date] and not after today. | 422 ERR_INVALID_DATE_RANGE |
| BR-05 | Committee authority | Only ROLE_COM users listed in the Call_Committee of the Call who are not members of the proposal can issue a Decision or score the final evaluation. | 403 ERR_COMMITTEE_UNAUTHORIZED |
| BR-06 | Criterion weight total | The weight_percent of a Call's Criteria must sum to exactly 100.00 before publishing; criteria of a published Call cannot be edited. | 422 ERR_CRITERION_WEIGHT_SUM |
| BR-07 | Reviewer count & quota | The first assignment of each round (Proposal SUBMITTED) must send a list of >= 2 valid Reviewers; on success the Reviews are created and the Proposal moves to UNDER_REVIEW in the same transaction; if one reviewer fails, the whole list is rejected. While UNDER_REVIEW, replacements can be added one by one. A Reviewer's ASSIGNED reviews (across all Calls) must be < max_quota before assignment, also when assignments are sent at the same time. | 422 ERR_MIN_REVIEWERS / ERR_REVIEWER_QUOTA |
| BR-08 | Enough reviews before a decision | The current round has >= 2 SUBMITTED reviews and no ASSIGNED reviews left. A Reviewer can save scores and submit only after confirming no COI. | 422 ERR_REVIEWS_INCOMPLETE / 409 ERR_COI_NOT_CONFIRMED |
| BR-09 | Final evaluation conditions | Every Milestone COMPLETED, every Deliverable with is_required = true VERIFIED, and no Expense of the Project still PENDING_PI or PENDING_RO (the PI and the RO settle them before the evaluation). The message states how many of each are outstanding. | 422 ERR_PROJECT_NOT_READY |
| BR-10 | Status & edit locks | (1) Status changes only as in section 2.2; (2) a Proposal is editable only in DRAFT/REVISION_REQUIRED and deletable only in DRAFT; a Call and its Criteria are editable/deletable only in DRAFT, but its committee list can still be edited while PUBLISHED (section 2.2); (3) milestone updates, deliverable uploads, creating/confirming/approving/rejecting expenses and budget edits only while the Project is ACTIVE; (4) a COMPLETED Milestone cannot lower its %, change due_date or be deleted; a Milestone with Deliverables cannot be deleted; (5) concurrent updates are blocked with row_version. | 409 ERR_INVALID_STATE_TRANSITION / ERR_CONCURRENCY_CONFLICT |

### 6.3 Review score formula
- **Score of one review (0–100):** total_score = Σ (score_i / max_score_i × weight_percent_i), rounded to 2 decimals, computed when the Reviewer submits.
- **Score of a proposal in one round:** the average total_score of the SUBMITTED reviews in that round (DECLINED reviews are excluded). The committee sees this score with each review's recommendation; the final decision is issued by the committee, the system never approves automatically.
- **Example:** 3 criteria weighted 40/35/25, maximum scores 10/10/5, the Reviewer gives 8/7/4 → 8/10×40 + 7/10×35 + 4/5×25 = 32 + 24.5 + 20 = 76.50.

## CHAPTER 7. RESTFUL API AND XML/XSD SPECIFICATION

### 7.1 General conventions and the JSON contract
- **Base URL:** https://\<app-name>.azurewebsites.net/api/v1; the OpenAPI 3.1 document is at /openapi/v1.json and Swagger UI at /swagger.
- **Formats:** camelCase JSON; dates as "yyyy-MM-dd"; timestamps ISO 8601 UTC (Z suffix); money as decimals with 2 places (VND); enums as upper-case strings.
- **List queries:** page (default 1), pageSize (default 20, max 100), search, sortBy, sortDir (asc | desc) plus specific filters (status, callId, orgId, researchField, from, to).
- **HTTP codes:** 200 OK; 201 Created (with a Location header); 204 No Content; 400 malformed data (ERR_VALIDATION, with per-field errors) or XML failing the XSD (ERR_XML_SCHEMA_INVALID); 401 not signed in; 403 insufficient permission; 404 not found (ERR_NOT_FOUND); 409 wrong status/conflict; 415 missing or unsupported Content-Type (ERR_VALIDATION); 422 business rule violation; 500 server error (no stack trace exposed).
- **Shared DTOs:** the Rpms.Contracts project holds the request/response DTOs and is referenced by both the API and WPF so the two tiers always share the same contract.

#### Paged response — GET /api/v1/proposals?status=SUBMITTED&page=1&pageSize=20&sortBy=submittedAt&sortDir=desc

```json
{
  "items": [
    {
      "proposalId": 12,
      "title": "Deep learning for surface defect detection on production lines",
      "callCode": "CALL-2026-01",
      "orgCode": "FIT",
      "piName": "Nguyễn Văn An",
      "status": "SUBMITTED",
      "requestedBudget": 450000000.00,
      "submittedAt": "2026-03-14T02:15:00Z"
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 57,
  "totalPages": 3
}
```

#### Business error (ProblemDetails, RFC 9457) — POST /api/v1/proposals/12/reviewers → 422

```json
{
  "type": "https://rpms.local/errors/ERR_REVIEWER_COI_DETECTED",
  "title": "Reviewer has a conflict of interest",
  "status": 422,
  "detail": "Reviewer 7 is in the same unit (FIT) as the PI of proposal 12.",
  "instance": "/api/v1/proposals/12/reviewers",
  "errorCode": "ERR_REVIEWER_COI_DETECTED",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
}
```

#### Invalid XML — POST /api/v1/proposals/import-xml → 400

```json
{
  "title": "XML does not conform to proposal_metadata.xsd",
  "status": 400,
  "errorCode": "ERR_XML_SCHEMA_INVALID",
  "errors": [
    { "line": 13, "column": 17, "message": "The value '-5' is invalid according to its datatype 'DurationType'." },
    { "line": 15, "column": 23, "message": "The string 'abc' is not a valid Decimal value." },
    { "line": 23, "column": 5,  "message": "The element 'Keywords' has incomplete content. Expected: 'Keyword'." }
  ]
}
```

### 7.2 Endpoint catalogue (69 endpoints, base /api/v1)

| Group | Method & Endpoint | Roles | Function & rules |
|---|---|---|---|
| Auth & Users | POST /auth/login<br>GET /auth/me<br>GET /users<br>POST /users<br>PUT /users/{id}/roles<br>PATCH /users/{id}/lock | Public (login); every user (me); Admin | Sign in and receive a JWT; profile and roles of the signed-in user; manage accounts, roles, lock/unlock. POST /users takes email, password (SRS 4.3 rules) and at least one role; a duplicate email or a weak password returns 400 ERR_VALIDATION on the field `email` / `password`. The Admin cannot lock their own account or remove their own ROLE_ADM (403 ERR_FORBIDDEN_RESOURCE), so the system always keeps an administrator. |
| Organisations | GET /organisations<br>POST /organisations<br>PUT /organisations/{id} | Every user (GET); RO, Admin (write) | Unit tree master data; used by report filters. A duplicate code, an unknown parent or a parent that would create a cycle returns 400 ERR_VALIDATION. There is no delete: a unit is retired with isActive = false. |
| Researchers & Reviewers | GET /researchers<br>GET /researchers/{id}<br>POST /researchers<br>PUT /researchers/{id}<br>GET /reviewers<br>POST /reviewers | RO, Admin (write); Researcher, PI, RO, Admin (read) | Researcher profiles (search, filter by unit, filter by the role of the linked account with `role`, e.g. `role=ROLE_COM`; an unknown role returns 400 ERR_VALIDATION); register reviewers and their quota. A duplicate email, an unknown unit or account, or an account that already has a profile returns 400 ERR_VALIDATION. POST /reviewers requires the researcher to have an account with ROLE_REV, and the profile of a registered reviewer must keep such an account (400). The account of a researcher who is a member of a proposal cannot be unlinked: PUT without userId returns 400. |
| Calls | GET /calls<br>GET /calls/{id}<br>POST /calls<br>PUT /calls/{id}<br>DELETE /calls/{id}<br>PUT /calls/{id}/criteria<br>PUT /calls/{id}/committee<br>PATCH /calls/{id}/publish<br>PATCH /calls/{id}/close | RO (write); Researcher, PI, COM, Admin (read within the scope of 4.4) | Call CRUD (edit, delete while DRAFT); replace criteria (DRAFT only); assign committee (DRAFT or PUBLISHED); publish (BR-04, BR-06); close. A duplicate call code, or a committee account that does not exist or does not hold ROLE_COM, returns 400 ERR_VALIDATION on the field `code` / `userIds`. The criteria weights are checked against 100% only when publishing (422 ERR_CRITERION_WEIGHT_SUM), not when they are saved. Read scope (4.4): RO and Admin see every call; Researcher and PI see PUBLISHED and CLOSED calls; a Committee member sees the calls whose committee they are on (any status); a call outside the scope returns 403 ERR_FORBIDDEN_RESOURCE. |
| Proposals | GET /proposals<br>GET /proposals/{id}<br>POST /proposals<br>PUT /proposals/{id}<br>DELETE /proposals/{id}<br>PUT /proposals/{id}/members<br>POST /proposals/{id}/submit<br>POST /proposals/{id}/cancel<br>POST /proposals/import-xml<br>GET /proposals/{id}/export-xml | Researcher, PI (write per 4.4); RO, COM, Admin, Reviewer (read within scope) | CRUD, search, filter, sort, paging (PUT includes keywords, milestone plan, budget items); delete draft (PI); members and PI (BR-02); submit / resubmit (BR-02/03/04); withdraw; XML import/export against the XSD. POST /proposals takes the content (title 10–300, field, duration 3–60, budget items, 3–10 keywords, 1–20 milestones with targetMonth <= duration; the same limits as the XSD) and, for a creator without ROLE_PI, piResearcherId; requestedBudget is the sum of the items and may exceed max_budget while DRAFT (checked on submit). The creator needs a researcher profile (403 ERR_FORBIDDEN_RESOURCE) and the Call must be PUBLISHED (409). Any member edits the content (PUT requires rowVersion, 409 ERR_CONCURRENCY_CONFLICT); only the PI changes members, submits, withdraws and deletes (403 ERR_NOT_PROJECT_PI). The PI cannot be replaced. A CLOSED Call accepts no first submission (409) but still accepts resubmission. |
| Peer Review | POST /proposals/{id}/reviewers<br>GET /reviews<br>GET /reviews/{id}<br>POST /reviews/{id}/accept<br>PUT /reviews/{id}/scores<br>POST /reviews/{id}/submit<br>POST /reviews/{id}/decline | RO (assignment); Reviewer | Assign a list of reviewers with COI and quota checks (BR-01, BR-07); my reviews; confirm no COI; save draft scores; submit; decline with reason COI / OTHER. Assignment takes reviewerIds and an optional dueDate (not in the past), only while the Proposal is SUBMITTED or UNDER_REVIEW (409); while UNDER_REVIEW exactly 1 replacement per call; an unknown or inactive reviewer, one without ROLE_REV, or one already assigned in the round returns 400 ERR_VALIDATION. PUT scores replaces the whole draft (scores, comments, recommendation). Submitting needs a score for every criterion, a recommendation and a comment (400). Accept, scores, submit and decline work only on an ASSIGNED review of a Proposal UNDER_REVIEW (409). GET /reviews is also open to RO, COM and PI within the scope of 4.4; the scores, comments and recommendation of a draft are returned only to its Reviewer. |
| Decisions | GET /proposals/{id}/decisions<br>POST /proposals/{id}/decisions | COM (write; read for own calls); RO, PI, Admin (read) | View aggregated scores and decisions per round; issue a decision (BR-05, BR-08); APPROVED carries approvedBudget, startDate and automatically creates the Project. POST takes outcome, an optional rationale and, only for APPROVED, approvedBudget (> 0) and startDate (2000–2100, may be in the past); it needs the Proposal UNDER_REVIEW (409); approvedBudget above requestedBudget returns 422 ERR_BUDGET_EXCEEDED; a concurrent write returns 409 ERR_CONCURRENCY_CONFLICT. The project code RPMS-YYYY-NNN takes the year of start_date. GET: RO and the committee of the call see every round and review; a committee user who is a member of the proposal gets no committee view; the PI sees decided rounds with reviewer names hidden; the Admin sees decisions and average scores without the individual reviews. |
| Projects | GET /projects<br>GET /projects/{id}<br>POST /projects/{id}/evaluation<br>PATCH /projects/{id}/close<br>PATCH /projects/{id}/cancel | PI, Researcher (own projects); RO; COM (own calls); Admin (read) | Project list and detail; final evaluation (BR-05, BR-09); close; cancel with a reason (pending expenses rejected automatically). The list filters by status, callId, orgId, researchField and from/to (start date) and searches the title and project code. POST evaluation takes score (0–100, at most 2 decimals) and optional comments, needs an ACTIVE project (409) and returns 201 with the grade; GET /projects/{id} includes it. PATCH close needs EVALUATED; PATCH cancel needs ACTIVE and a reason (at most 1000 characters), which is also the reject reason of the pending expenses. Both return 200 with the project. |
| Milestones & Deliverables | GET /projects/{id}/milestones<br>POST /projects/{id}/milestones<br>PUT /milestones/{id}<br>DELETE /milestones/{id}<br>PATCH /milestones/{id}/progress<br>GET /projects/{id}/deliverables<br>POST /projects/{id}/deliverables<br>PUT /deliverables/{id}<br>GET /deliverables/{id}/file<br>PATCH /deliverables/{id}/verify | PI (planning); project members; RO (verification); COM, Admin (read) | Create, edit, delete milestones (BR-04, BR-10); update %; upload deliverables (multipart, stored in Blob); resubmit rejected deliverables; get a SAS download link; verify or reject deliverables. The milestone list is paged, filters by status and searches code and title. POST and PUT take code (the XSD CodeType, unique in the project: a duplicate returns 400 ERR_VALIDATION on `code`), title (at most 200) and dueDate; PATCH progress takes completionPct (0-100). Setting a started milestone back to 0% keeps it IN_PROGRESS. Milestone changes write no Workflow_Status_History row (2.1). The deliverable list is paged, filters by status, type and milestoneId, searches title and file name and sorts by submittedAt (default), title, status or type. POST takes multipart/form-data with `file`, title (at most 300), type, isRequired and an optional milestoneId of the project; the file is a non-empty .pdf, .docx, .zip or .csv of at most 20 MB (400 ERR_VALIDATION on `file`). PUT takes `file`, title, type and milestoneId, only on a REJECTED deliverable; isRequired keeps its value and the replaced file is deleted. PATCH verify takes status (VERIFIED / REJECTED) and reason (required when rejecting, at most 1000). Upload, resubmit and verify need an ACTIVE project (409); a Research Office user who is a project member cannot verify (403). GET file returns url, fileName and expiresAt (10 minutes). Without a storage account (development only) the url points to a signed, expiring download route of the API instead of Azure. |
| Budgets & Expenses | GET /projects/{id}/budgets<br>PUT /projects/{id}/budgets<br>GET /projects/{id}/expenses<br>POST /projects/{id}/expenses<br>PATCH /expenses/{id}/confirm<br>PATCH /expenses/{id}/approve<br>PATCH /expenses/{id}/reject | PI, project members; RO; COM, Admin (read) | Allocate the budget by category (BR-03); record expenses (BR-04); PI confirms; RO approves (BR-03) or rejects. GET budgets returns the approved budget, the totals and every line with planned, spent (APPROVED expenses) and remaining amounts (not paged: at most one line per category). PUT budgets takes lines[] (category, plannedAmount >= 0) as the whole allocation: a category left out is allocated nothing and its line is removed, or kept at 0 when an expense refers to it. The expense list is paged, filters by status, category and from/to (expense date), searches description and invoiceRef and sorts by expenseDate (default), amount, status, category or description. POST takes budgetId (a line of this project, else 400 ERR_VALIDATION), description (at most 500), amount (> 0), expenseDate and an optional invoiceRef (at most 100) from a project member, and returns 201; it starts at PENDING_RO when the PI of the project creates it, otherwise PENDING_PI. PATCH confirm and approve take no body. PATCH reject takes reason (required, at most 1000): the PI rejects at PENDING_PI, the Research Office at PENDING_RO. Like create, confirm and approve, it needs an ACTIVE project (409). Confirm, approve and reject return 200 with the expense. |
| Status History | GET /history | Users who can read the source record | Status history by entityType (CALL / PROPOSAL / REVIEW / PROJECT / DELIVERABLE / EXPENSE) and entityId; access follows the source record (404 unknown record, 403 outside the scope; Deliverable and Expense follow their project). Paged, oldest first (sortDir=desc reverses). Each row has fromStatus, toStatus, changedBy, changedByName (full name, or the sign-in email without a researcher profile), changedAt and note. A caller who sees a review without the reviewer's name (the PI) gets no changedBy or changedByName in its history. |
| Reports | GET /reports/aggregate<br>GET /reports/drilldown<br>GET /reports/export | RO, COM, Admin; PI (own projects only) | Aggregate endpoint for KPIs, grouped table, chart data; detail lists; JSON/XML/CSV/PDF export. |

### 7.3 XML/XSD: proposal metadata import/export

The proposal_metadata.xsd schema (W3C XSD 1.0, namespace http://rpms.edu.vn/schema/proposal) checks exactly the fields the brief requires: title, field, investigators, duration, budget, keywords, milestones. The schema and the 3 sample files have been verified with the .NET 10 XmlSchemaSet.

#### POST /api/v1/proposals/import-xml flow
- **1. Schema validation:** Read the file with an XmlReader using the XmlSchemaSet (DtdProcessing.Prohibit, XmlResolver = null) and collect every error with line/column. Any error → 400 ERR_XML_SCHEMA_INVALID, the database is not touched.
- **2. Business checks (what XSD cannot express):** callCode exists and the Call is PUBLISHED within its submission window (BR-04); sum of Budget/Item = TotalAmount and <= max_budget (BR-03); every TargetMonth <= Duration; investigator emails match existing Researchers; the caller is the PI in the file or the RO. Violation → 422 with the matching error code (ERR_XML_UNKNOWN_RESEARCHER, ERR_BUDGET_EXCEEDED, ...).
- **3. Write:** In one transaction create the Proposal (DRAFT, org_id = the PI's unit), Proposal_Member, Proposal_Keyword, Proposal_Milestone, Proposal_Budget_Item and one history row; any error → full rollback. Success → 201 Created with the proposalId.
- **XML export (GET /api/v1/proposals/{id}/export-xml):** Build the document from the database and validate it again with the same schema before returning it (application/xml); if invalid, return 500 and log it, never return a wrong file.
- **Request and remaining cases:** POST /proposals/import-xml takes multipart/form-data with one field `file` (.xml, max 1 MB). Unknown callCode → 404; Call not PUBLISHED → 409; caller neither the PI in the file nor the RO → 403 ERR_NOT_PROJECT_PI; PI without ROLE_PI → 422 ERR_PI_ROLE_REQUIRED; TargetMonth > Duration → 422 ERR_INVALID_DATE_RANGE; unknown OrganisationCode, currency other than VND, or a repeated investigator, keyword or budget category → 400 ERR_VALIDATION. The proposal's unit is the PI's unit from the database, not the file. RO exports any proposal; Researcher and PI export their own. Call codes follow the XSD pattern (upper-case letters, digits, '-', '_', 2–50) so that every proposal can be exported.

#### The 3 sample test files (xml folder of the repository)

| File | Content | Result of validation with .NET 10 |
|---|---|---|
| proposal_valid_sample.xml | 1 PrincipalInvestigator + 2 CoInvestigators; Duration 18; TotalAmount 450,000,000.00 VND = 3 items; 4 Keywords; 3 Milestones. | Valid. |
| proposal_invalid_no_pi.xml | Only 2 CoInvestigators, PrincipalInvestigator missing (minOccurs = 1). | 1 error, line 7: CoInvestigator found where PrincipalInvestigator is expected. |
| proposal_invalid_datatypes.xml | Duration = -5; TotalAmount = "abc"; only 1 Keyword (minOccurs = 3). | 3 errors, lines 13, 15, 23: invalid positiveInteger, invalid decimal, missing Keyword. |

#### The proposal_metadata.xsd schema

See [xml/proposal_metadata.xsd](../xml/proposal_metadata.xsd) (the file in the repository is the source of truth).

## CHAPTER 8. DATA AGGREGATION AND REPORTS

The reporting module uses one aggregate endpoint, GET /api/v1/reports/aggregate, which returns every indicator, the summary table and the chart data for screen SCR-08. Aggregations run in LINQ (GROUP BY in SQL Server) without loading all records into memory.

### 8.1 Filters, date boundaries and cancelled records
- **Date filter:** from, to (yyyy-MM-dd, default: the last 12 months). Boundaries use Vietnam time (UTC+7) and include both days: the condition is >= from 00:00 and < (to + 1 day) 00:00, converted to UTC before querying.
- **Business dimension filters:** orgId (including sub-units), callId, researchField. Filters are combined with AND.
- **Reference date of each indicator:** proposal volume by submitted_at; approval rate by decided_at of the final decision; spending by expense_date; projects and milestones by the project period overlapping [from, to]. The overdue indicator is a snapshot at today's date and ignores the date filter.
- **Cancelled / inactive records:** DRAFT and CANCELLED Proposals are excluded from volume and approval rate; CANCELLED Projects are excluded from active projects, budget and milestones; PENDING_* and REJECTED Expenses do not count as actual spending; Organisations with is_active = false still show historical figures. The summary table has a "Draft/Cancelled" column when the user turns that option on.
- **Zero denominator:** ratio indicators return null and WPF shows "N/A".

### 8.2 The seven indicators and their formulas

| No. | Indicator | Formula | Display |
|---|---|---|---|
| 01 | Proposal Volume | COUNT(Proposal) WHERE status NOT IN ('DRAFT','CANCELLED') AND submitted_at within [from, to]. | KPI card + Stacked Bar by unit × status |
| 02 | Approval Rate | For proposals with a final decision (APPROVED/REJECTED) whose decided_at is within [from, to]: COUNT(APPROVED) / COUNT(APPROVED + REJECTED) × 100. REVISION_REQUIRED is not a final decision and is excluded. | KPI card + Donut (APPROVED / REJECTED / REVISION_REQUIRED) |
| 03 | Active Projects | COUNT(Project) WHERE status = 'ACTIVE' AND start_date <= to AND end_date >= from. | KPI card + column in the summary table |
| 04 | Budget Utilisation | SUM(Expense.amount WHERE status = 'APPROVED' AND expense_date <= to) / SUM(Budget.planned_amount) × 100, over ACTIVE/EVALUATED/CLOSED Projects overlapping [from, to] (cumulative up to the to date). | KPI card + progress bar |
| 05 | Milestone Completion | Let D = MIN(to, today). COUNT(Milestone WHERE status = 'COMPLETED' AND due_date <= D) / COUNT(Milestone WHERE due_date <= D) × 100, only on Projects that are not CANCELLED. Numerator and denominator use the same set of due milestones, so the result never exceeds 100%. | KPI card |
| 06 | Overdue Work | COUNT(Milestone) WHERE due_date < today AND status <> 'COMPLETED' AND Project.status = 'ACTIVE'. | Warning KPI card + drill-down table |
| 07 | Planned vs. Actual Expenditure | By Budget.category: SUM(planned_amount) against SUM(Expense.amount APPROVED, expense_date within [from, to]); plus the monthly actual spending series (yyyy-MM). | Grouped Column by category + Line by month |

### 8.3 Summary table, charts, drill-down and report export
- **Grouped summary table:** one row per Organisation; columns: proposals submitted, APPROVED, REJECTED, approval rate, ACTIVE projects, total budget, actual spending, utilisation, overdue milestones; a grand total row at the bottom.
- **Charts (4 types, above the required 2):** Stacked Bar (proposals by unit and status), Donut (decision outcomes), Grouped Column (planned vs. actual by category), Line (actual spending by month). Drawn with LiveCharts2 in WPF.
- **Drill-down:** clicking a table cell or a chart column → GET /api/v1/reports/drilldown?metric=\<name>&orgId=..&from=..&to=.. returns a paged list of the detail records (proposals, projects, milestones or expenses); each can open the source record.
- **Report export:** GET /api/v1/reports/export?format=json|xml|csv|pdf with the same filters; PDF generated with QuestPDF (free Community licence for academic projects).

#### Sample response — GET /api/v1/reports/aggregate?from=2026-01-01&to=2026-12-31&orgId=2

```json
{
  "filters": { "from": "2026-01-01", "to": "2026-12-31", "orgId": 2, "callId": null, "researchField": null },
  "kpis": {
    "proposalVolume": 11,
    "approvalRate": 75.00,
    "activeProjects": 3,
    "budgetUtilisation": 41.35,
    "milestoneCompletion": 80.00,
    "overdueMilestones": 2
  },
  "byOrganisation": [
    { "orgId": 2, "orgCode": "FIT", "submitted": 11, "approved": 6, "rejected": 2, "approvalRate": 75.00,
      "activeProjects": 3, "planned": 1350000000.00, "actual": 558225000.00, "utilisation": 41.35, "overdue": 2,
      "draftCancelled": null }
  ],
  "total": { "orgId": 0, "orgCode": "TOTAL", "submitted": 11, "approved": 6, "rejected": 2, "approvalRate": 75.00,
    "activeProjects": 3, "planned": 1350000000.00, "actual": 558225000.00, "utilisation": 41.35, "overdue": 2,
    "draftCancelled": null },
  "proposalsByStatus": [ { "orgId": 2, "orgCode": "FIT", "status": "APPROVED", "count": 6 } ],
  "decisionOutcomes": [ { "outcome": "APPROVED", "count": 6 }, { "outcome": "REJECTED", "count": 2 }, { "outcome": "REVISION_REQUIRED", "count": 1 } ],
  "plannedVsActual": [ { "category": "PERSONNEL", "planned": 700000000.00, "actual": 312000000.00 } ],
  "monthlyExpenditure": [ { "month": "2026-01", "actual": 42500000.00 } ]
}
```

#### Implementation notes (aggregate, drill-down, export)

- **Aggregate query:** `from`, `to`, `orgId`, `callId`, `researchField` and `includeDraftCancelled` (default false). A ratio that has no denominator is `null`. `byOrganisation` has one row per unit that appears in any indicator, ordered by `orgCode`; `total` is the grand total row (`orgId` 0). `draftCancelled` is `null` unless `includeDraftCancelled=true`; then it counts the DRAFT and CANCELLED proposals of the unit by `created_at` within [from, to]. `proposalsByStatus` feeds the stacked bar and `decisionOutcomes` the donut.
- **Scope (4.4):** RO, COM and Admin see the whole system; a PI sees only the projects and proposals they are a member of, whatever filters are sent. Other roles get 403. An unknown `orgId` is 404; a bad filter is 400 `ERR_VALIDATION`.
- **Drill-down:** `metric` is one of `proposalVolume`, `approvalRate`, `activeProjects`, `budgetUtilisation`, `milestoneCompletion`, `overdueMilestones`, `plannedVsActual`, with the aggregate filters plus `category`, `month` (yyyy-MM), `status`, `page` and `pageSize` (max 100). It returns a paged list of `{ kind, id, projectId, code, title, orgCode, status, date, amount }`; `kind` is PROPOSAL, PROJECT, MILESTONE or EXPENSE. `approvalRate` lists the decisions of the period (any outcome, so the REVISION_REQUIRED slice of the donut can be opened).
- **Export:** `format` is `json` (the aggregate response), `xml` (root `<report>`, a null ratio is left out), `csv` (the seven indicators, the summary table with its TOTAL row, planned against actual by category and the monthly series; `N/A` for a null ratio; UTF-8 with BOM) or `pdf` (QuestPDF Community licence). The file name is `rpms-report-<from>-<to>.<ext>`.

## CHAPTER 9. TESTING AND END-TO-END SCENARIOS

### 9.1 Test strategy

| Level | Tools | Scope & criteria |
|---|---|---|
| Unit test | xUnit | Services for rules BR-01 → BR-10, the review score formula, the 7 indicator formulas, the state machines. Each BR has at least 1 valid and 1 violating case. |
| Integration test | xUnit + WebApplicationFactory + SQL Server (container or LocalDB) | Real API calls over in-memory HTTP: 401/403 authorization, transaction rollback on failed XML import, paging/filtering/sorting. |
| API test collection | Postman (tests/Rpms.Tests/api/RPMS*.postman_collection.json + an Azure environment) | Requests following the business workflow with assertions on HTTP codes and JSON fields; run with Newman in GitHub Actions and against the deployed URL. |
| XML tests | Unit tests + 3 sample files | The valid file is accepted; the 2 invalid files are rejected with the right number of errors; the database is unchanged after rejection. |
| WPF unit test | xUnit (tests/Rpms.Wpf.Tests, net10.0-windows) | `ApiClient` calls the endpoints of the catalogue and turns ProblemDetails into errors; ViewModels validate on the client, follow the role and status for buttons and show API errors; the screens open without crashing (STA thread). No API or database needed. |
| UI tests | Manual testing with a checklist | Each screen: client validation, API error messages, role-based display. Automated ViewModel tests complement, but do not replace, the checklist. |

### 9.2 Representative API test cases

| ID | Scenario | Expected result |
|---|---|---|
| TC-01 | Sign in with a wrong password 5 times | 401; the 6th attempt is temporarily locked out. |
| TC-02 | A Researcher calls POST /calls | 403. |
| TC-03 | Publish a Call whose weights sum to 90% | 422 ERR_CRITERION_WEIGHT_SUM; the Call stays DRAFT. |
| TC-04 | Submit a proposal without a PI | 422 ERR_PI_REQUIRED_SINGLE. |
| TC-05 | Submit a proposal above max_budget | 422 ERR_BUDGET_EXCEEDED. |
| TC-06 | Submit a proposal after close_date | 422 ERR_INVALID_DATE_RANGE. |
| TC-07 | Assign a Reviewer from the PI's unit | 422 ERR_REVIEWER_COI_DETECTED. |
| TC-08 | POST /proposals/{id}/reviewers with a list of 1 Reviewer for a SUBMITTED proposal | 422 ERR_MIN_REVIEWERS; the proposal stays SUBMITTED, no Review is created. |
| TC-09 | A committee member of another Call issues a decision | 403 ERR_COMMITTEE_UNAUTHORIZED. |
| TC-10 | Issue a decision while ASSIGNED reviews remain | 422 ERR_REVIEWS_INCOMPLETE. |
| TC-11 | APPROVED decision: requested 450,000,000, approved 420,000,000, startDate 2026-06-01, duration 18 | 201; Project ACTIVE, end_date 2027-11-30; Milestones copied by target_month; Budget total = 420,000,000 (scaled); history rows written. |
| TC-12 | Create a Milestone with due_date after end_date | 422 ERR_INVALID_DATE_RANGE. |
| TC-13 | Approve an expense that exceeds the budget line | 422 ERR_BUDGET_EXCEEDED; the expense stays PENDING_RO. |
| TC-14 | Final evaluation while some milestones are not completed, or while an expense is still PENDING_PI / PENDING_RO | 422 ERR_PROJECT_NOT_READY (the message gives the number of pending expenses). |
| TC-15 | Import the 3 sample XML files | Valid file 201; the two invalid files 400 with 1 and 3 errors; the Proposal count is unchanged. |
| TC-16 | Edit a SUBMITTED proposal | 409 ERR_INVALID_STATE_TRANSITION. |
| TC-17 | GET /reports/aggregate after approving an expense | budgetUtilisation increases by exactly the approved amount / total budget. |
| TC-18 | A Reviewer calls GET /projects/{id}/expenses | 403 (the role cannot view budgets). |
| TC-19 | A Researcher calls GET /proposals/{id} for a proposal they are not a member of | 403 ERR_FORBIDDEN_RESOURCE; GET /proposals does not list that proposal. |
| TC-20 | A Reviewer opens another Reviewer's review (GET /reviews/{id}) | 403 ERR_FORBIDDEN_RESOURCE. |
| TC-21 | An RO account that is also a project member approves an expense of that project | 403 ERR_FORBIDDEN_RESOURCE (separation of duties). |
| TC-22 | Call the API without a token or with an expired token | 401. |
| TC-23 | Assign a Reviewer from the same faculty but a different department than the PI | 422 ERR_REVIEWER_COI_DETECTED. |
| TC-24 | Set is_pi = true on a member without ROLE_PI | 422 ERR_PI_ROLE_REQUIRED. |
| TC-25 | A Reviewer calls PUT /reviews/{id}/scores before confirming no COI | 409 ERR_COI_NOT_CONFIRMED. |
| TC-26 | A Reviewer declines with reason COI, then the RO assigns the same Reviewer again (later round) | Review DECLINED + COI_Declaration created; the re-assignment returns 422 ERR_REVIEWER_COI_DETECTED. |
| TC-27 | The PI lowers a line's planned_amount below its APPROVED spending | 422 ERR_BUDGET_BELOW_SPENT. |
| TC-28 | Create an expense with expense_date outside the project dates or after today | 422 ERR_INVALID_DATE_RANGE. |
| TC-29 | Create an expense or update a milestone on a CANCELLED project | 409 ERR_INVALID_STATE_TRANSITION. |
| TC-30 | Cancel a project that has PENDING_PI and PENDING_RO expenses | 200; the project is CANCELLED, those expenses become REJECTED, with a history row for each. |
| TC-31 | DELETE /proposals/{id} on a SUBMITTED proposal; DELETE /calls/{id} on a PUBLISHED Call | 409 ERR_INVALID_STATE_TRANSITION for both. |
| TC-32 | Lower completion_pct of a COMPLETED milestone from 100 to 80 | 409 ERR_INVALID_STATE_TRANSITION. |
| TC-33 | Submit a proposal at 23:59 on close_date (Vietnam time) and at 00:01 the next day | The first succeeds; the second returns 422 ERR_INVALID_DATE_RANGE. |

### 9.3 End-to-End scenarios on the deployed system

| Step | Action | Tiers involved | Required evidence |
|---|---|---|---|
| E2E-01 | In WPF (Release build), the RO approves an expense of an ACTIVE project. | WPF → API on Azure | WPF screenshot + Fiddler/HTTP log showing the URL https://\<app-name>.azurewebsites.net (not localhost), status 200 and the JSON response. |
| E2E-02 | The API writes the APPROVED Expense and the Workflow_Status_History row in one transaction. | EF Core 10 → Azure SQL | Screenshot of a SELECT on Azure SQL (Query editor or SSMS) showing the updated record. |
| E2E-03 | Refresh the Dashboard, check the Budget Utilisation indicator and the planned vs. actual chart; drill down and export CSV. | Aggregate API → WPF | Dashboard screenshots before and after; recompute the figure by hand with the formula in section 8.2. |
| E2E-04 | Import the 3 sample XML files through screen SCR-03. | XML endpoint → XSD validator | The valid file creates a proposal; the 2 invalid files show the error list by line/column; no partial records in the database. |

## CHAPTER 10. TEAM PROCESS, AI-USAGE RECORDS AND DELIVERABLES

### 10.1 Team organisation and repository

The team uses one shared GitHub repository; each task is an Issue, developed on its own branch and merged through a Pull Request reviewed by at least 1 other member. Commits are meaningful and reference the Issue so individual contributions are visible. Every member must understand the whole system to defend it in the viva.

| Area of responsibility | Main content |
|---|---|
| Analysis & database | Use cases, ERD, migrations, Seed Data, report formulas. |
| Backend API | Controllers, BR-01 → BR-10 services, authorization, ProblemDetails, Swagger. |
| WPF frontend | 8 MVVM screens, client validation, charts, Release packaging. |
| XML/XSD & reports | proposal_metadata.xsd, import/export, aggregate/drilldown/export endpoints. |
| Testing & deployment | Unit/integration tests, Postman collection, GitHub Actions, Azure. |
| AI records & documentation | AI-Usage folder, final report, slides, video. |

Repository structure: src/Rpms.Api, src/Rpms.Application, src/Rpms.Domain, src/Rpms.Infrastructure, src/Rpms.Contracts, src/Rpms.Wpf; tests/Rpms.Tests (unit + integration), tests/Rpms.Tests/api, tests/Rpms.Wpf.Tests (WPF ApiClient and ViewModel tests); xml/; docs/ (diagrams, report, slides); AI-Usage/.

### 10.2 AI usage records (Section III of the brief)

These records document how the team used AI during development; they are not a feature of the RPMS software. Every use of AI must be declared and verified by a team member.

| File in the AI-Usage/ folder | Content |
|---|---|
| 01_AI_Tool_Register.md | AI tools, versions, users, purpose. |
| 02_AI_Usage_Register.md | Table following the Section VII template: ID & date, member & tool, phase & purpose, prompt ID & decision (Accepted / Modified / Rejected / Learning only), verification & commit. |
| 03_Progress_Timeline.md | Timeline following the Section VIII template: initial state → AI action → output → human assessment → decision → implementation (file, issue, PR, commit) → verification → lesson. |
| 04_Prompt_Log/ | Full prompts and outputs by ID AI-001, AI-002, ... (passwords, keys and personal data removed). |
| 05_Output_Evaluation.md | Assessment of output quality: correct/incorrect, risks, what had to be fixed. |
| 06_Human_Verification.md | How each output was verified (tests, code review, official documentation) and the result. |
| 07_Contribution_Map.md | Which parts were written by people, which had AI help, who is responsible. |
| 08_Reflection.md | Team reflection and at least 3 cases where AI suggestions were corrected or rejected (also presented in the final report). |

> **MANDATORY RULES FOR USING AI (PROJECT-SPECIFIC AI EVIDENCE)**
>
> • Record AI use for the 6 work areas of brief SSI-08: workflows, validation, reports, code review, testing, deployment.  
> • Never use AI to produce review scores, review comments or committee decisions. In the Seed Data these values are written by team members by hand; every Review and Decision performed live in the demo or shown in evidence screenshots is entered by a real user through a signed-in account.  
> • Never put passwords, connection strings, API keys, personal data or confidential information into AI tools.  
> • Each case where an AI suggestion was corrected or rejected records: the original suggestion, why it was wrong or unsuitable, the option the team chose, how it was verified (tests, trial runs, official documentation) and the related commit. Record only real cases.  

### 10.3 Deliverables (Section V of the brief)

| Deliverable | Location / how submitted |
|---|---|
| Repository URL and commit history | The team's GitHub link (Issues, PRs, commits per member). |
| Deployed backend API URL | https://\<app-name>.azurewebsites.net (Swagger: /swagger). |
| WPF release package | GitHub Releases: RPMS-Wpf-vX.Y.zip (self-contained, win-x64). |
| Demo accounts for every role | Account table in the handover document (section 5.3), without passwords in the report. |
| Migrations and Seed Data | src/Rpms.Infrastructure/Persistence/Migrations, src/Rpms.Infrastructure/Seed (DbInitializer). |
| Swagger/OpenAPI documentation | /swagger and /openapi/v1.json on the deployed API. |
| 1 valid XML, 2 invalid XML files and the XSD | xml/proposal_metadata.xsd, proposal_valid_sample.xml, proposal_invalid_no_pi.xml, proposal_invalid_datatypes.xml. |
| API test suite and evidence | tests/Rpms.Tests/api (Postman collection + environment), Newman report, result screenshots. |
| Use case, architecture and database diagrams | docs/diagrams (Figures 3.1, 4.1, 5.1). |
| Final report, 20–30 pages | docs/report. |
| AI evidence records | AI-Usage/ (section 10.2). |
| Contribution table confirmed by every member | docs/contribution.md (signed/confirmed). |
| Demo video, 7–10 minutes | Video link (unlisted YouTube or Drive). |
| Presentation slides | docs/slides. |

### 10.4 Mapping to the marking scheme (Section VI) and completion conditions (Section IX)

| Marking criterion | Weight | Covered in this document |
|---|---|---|
| Requirements, business rules, architecture, database | 1.00 | Chapters 1, 2, 4, 5; section 6.2 |
| ASP.NET Core RESTful API backend | 1.75 | Chapter 7 |
| Frontend completeness and usability | 1.25 | Sections 4.1, 6.1 |
| Frontend-backend integration and JSON contracts | 1.00 | Section 7.1 (Rpms.Contracts, ProblemDetails, paging) |
| XML and XSD validation | 0.75 | Section 7.3 |
| Data aggregation, dashboard, and reports | 1.25 | Chapter 8 |
| Security, validation, error handling, and tests | 0.75 | Sections 4.3, 4.4 (permission matrix), 6.2, Chapter 9 |
| AI disclosure, prompts, progress, and verification | 1.00 | Section 10.2 |
| Deployment of backend and frontend | 0.75 | Section 4.2 |
| Repository, documentation, demonstration, defence | 0.50 | Sections 10.1, 10.3 |

> **CONDITIONS FOR THE PROJECT NOT TO BE CONSIDERED INCOMPLETE**
>
> • WPF must call the API deployed on Azure (not localhost); missing either tier means the project is incomplete.  
> • XML must be validated with XSD; reports must include aggregation; AI-Usage records must exist.  
> • In the viva, each member may be asked to explain a database relationship, trace a request from WPF to the API, validate an XML file, recompute a report figure, or explain a decision that involved AI. A member who does not understand their own work receives 0 marks.
