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
dotnet ef database update --project src/Rpms.Infrastructure --startup-project src/Rpms.Api
dotnet run --project src/Rpms.Api
```

Development uses LocalDB (`(localdb)\MSSQLLocalDB`, database `Rpms`) by default. To use another SQL Server, set the connection string with User Secrets; never commit it:

```powershell
dotnet user-secrets set "ConnectionStrings:Rpms" "<connection string>" --project src/Rpms.Api
```

More commands are in [AGENTS.md section 13](AGENTS.md#13-common-commands).

## Team

| Member | GitHub | Area |
|---|---|---|
| Dũng | @phdungDA | Foundation, Calls, Proposals, XML/XSD |
| Minh | @Minhnhie123 | Master data, Peer review, Decisions, Final evaluation, Seed Data |
| Trường | @hoangtruong05 | Project execution, Reports, WPF shell, Azure, CI |
