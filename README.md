# RPMS — Research Project and Progress Management System

Course project for Software Systems Integration (topic SSI-08). RPMS manages the lifecycle of research projects: calls for proposals, submission, peer review with conflict-of-interest checks, committee decisions, milestones, deliverables, budgets, expenses, final evaluation and reporting.

- **Backend:** ASP.NET Core 10 Web API, EF Core 10, SQL Server / Azure SQL, Identity + JWT
- **Frontend:** WPF (.NET 10, MVVM)
- **Data exchange:** XML validated against [xml/proposal_metadata.xsd](xml/proposal_metadata.xsd)

## Documents

| File | Purpose |
|---|---|
| [docs/SRS.md](docs/SRS.md) | Requirements and design (SRS V4.2): workflow, business rules, database, API, reports, test cases |
| [AGENTS.md](AGENTS.md) | Coding conventions and workflow for people and AI agents (read before writing code) |
| [PLAN.md](PLAN.md) | Work breakdown and 2-week schedule for the team |

## Getting started

Requirements: .NET SDK 10.0.404 or later (see [global.json](global.json)), SQL Server 2022 or LocalDB, Visual Studio 2026 or another .NET 10 IDE.

```powershell
dotnet tool restore
dotnet build RPMS.slnx
dotnet test RPMS.slnx
```

Before the first run, set your own secrets once (User Secrets live outside the repository; never commit them):

```powershell
dotnet user-secrets set "Jwt:SigningKey" "<random string of at least 32 characters>" --project src/Rpms.Api
dotnet user-secrets set "SeedAdmin:Email" "<admin email>" --project src/Rpms.Api
dotnet user-secrets set "SeedAdmin:Password" "<password: 8+ characters with upper case, lower case and a digit>" --project src/Rpms.Api
dotnet run --project src/Rpms.Api
```

On startup the API applies the migrations, creates the 6 roles and the seed Administrator. Swagger UI: `/swagger`; sign in with `POST /api/v1/auth/login`, then paste the `accessToken` into **Authorize**.
Integration tests create a temporary LocalDB database per test class and drop it afterwards.

Development uses LocalDB (`(localdb)\MSSQLLocalDB`, database `Rpms`) by default. To use another SQL Server, set the connection string with User Secrets; never commit it:

```powershell
dotnet user-secrets set "ConnectionStrings:Rpms" "<connection string>" --project src/Rpms.Api
```

Deliverable files are kept in a local folder (`%TEMP%/rpms-files`, or `Storage:LocalPath`) until a storage account is configured. To use Azure Blob Storage, set its connection string (it must contain the account key) with User Secrets, or as the App Setting `Storage__ConnectionString` on Azure; never commit it. Production refuses uploads and downloads without it:

```powershell
dotnet user-secrets set "Storage:ConnectionString" "<storage account connection string>" --project src/Rpms.Api
```

More commands are in [AGENTS.md section 13](AGENTS.md#13-common-commands).

## API tests with Postman

The collections are in [tests/Rpms.Tests/api](tests/Rpms.Tests/api):

| File | Covers |
|---|---|
| `RPMS.postman_collection.json` | Auth, Users, Calls, Proposals, XML, History, Expenses, Reports |
| `RPMS.master-data-peer-review.postman_collection.json` | Master data, peer review, decisions |
| `RPMS.milestones-budgets.postman_collection.json` | Project setup, milestones, budgets, deliverables. Uploads `sample-deliverable.pdf`: set the Postman working directory to `tests/Rpms.Tests/api`, or run Newman with `--working-dir tests/Rpms.Tests/api` |

1. Start the API with `dotnet run --project src/Rpms.Api` (`http://localhost:5278`).
2. In Postman, import a collection and create an environment with `adminEmail` and `adminPassword` (the seed Administrator from User Secrets) and, for another server, `baseUrl`. Never save the password into the collection file.
3. Run the whole collection from the top. Each run creates its own accounts and records, so it can be repeated; it leaves them in the database.

## Team

| Member | GitHub | Area |
|---|---|---|
| Dũng | @phdungDA | Foundation, Calls, Proposals, XML/XSD |
| Minh | @Minhnhie123 | Master data, Peer review, Decisions, Final evaluation, Seed Data |
| Trường | @hoangtruong05 | Project execution, Reports, WPF shell, Azure, CI |
