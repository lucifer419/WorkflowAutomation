# WorkflowAutomation

.NET 8 Web API for everyday office workflows: purchase requests, leave, attendance and an AI policy assistant that runs on a local LLM.

## Features

- **Auth** – JWT with logout (token blacklist), role-based access, change password, profile picture
- **Purchase requests** – create, search, approve, reject, cancel
- **Leave** – apply, approve/reject, yearly balance
- **Attendance** – multiple check-in/check-out sessions per day, monthly view, team view for managers
- **Users and departments** – management and paged search
- **Audit log** – every domain event is stored
- **Policy assistant** – upload policy PDFs, ask questions (RAG) and perform actions from chat with a yes/no confirmation
- **MCP server** – `POST /mcp` (JSON-RPC 2.0) exposes the same tools to AI clients
- **Logging** – Serilog to console and Seq, global exception handler

## Tech stack

ASP.NET Core 8, EF Core 8 (SQL Server), PostgreSQL + pgvector, Ollama, AutoMapper, Serilog, xUnit.

## Project structure

| Project | Contents |
|---|---|
| `WorkflowAutomation.API` | Controllers, `Program.cs`, middleware |
| `WorkflowAutomation.Application` | Services, events, MCP tools, chatbot |
| `WorkflowAutomation.Domain` | Entities, DTOs, mappings |
| `WorkflowAutomation.Infrastructure` | `DbContext`, migrations, Ollama and vector store |
| `WorkflowAutomation.Tests` | Unit tests |

## Getting started

### Prerequisites

- .NET 8 SDK and the EF tool (`dotnet tool install --global dotnet-ef`)
- SQL Server
- PostgreSQL with pgvector, e.g. `docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=<password> pgvector/pgvector:pg16`
- [Ollama](https://ollama.com) with the models:
  ```bash
  ollama pull qwen2.5-coder:3b
  ollama pull nomic-embed-text
  ```
- Optional: [Seq](https://datalust.co/seq) on `http://localhost:5341`

### Configuration

Set `ConnectionStrings:DefaultConnection` in `WorkflowAutomation.API/appsettings.json` to your SQL Server.

Secrets are not stored in the repository. Set them with user secrets:

```bash
cd WorkflowAutomation.API
dotnet user-secrets set "Jwt:Key" "<random key, at least 32 characters>"
dotnet user-secrets set "ConnectionStrings:VectorDb" "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=<password>"
```

### Run

From the repository root:

```bash
dotnet ef database update -p WorkflowAutomation.Infrastructure -s WorkflowAutomation.API
dotnet run --project WorkflowAutomation.API --launch-profile https
```

Swagger: `https://localhost:7295/swagger`. CORS allows `http://localhost:4200`.

> No data is seeded. `POST api/Auth/register` is Admin only, so add the roles and the first Admin user directly in the database.

## Roles

`Admin`, `Manager`, `Auditor` and other employees. Attendance is not available to Admin.

## API overview

| Area | Base route |
|---|---|
| Auth | `api/Auth` |
| Users, roles, departments | `api/User`, `api/Role`, `api/Department` |
| Purchase requests | `api/PurchaseRequest` |
| Leave | `api/LeaveRequest` |
| Attendance | `api/Attendance` |
| Audit log | `api/AuditLog` |
| Policies and chat | `api/Policy` |
| MCP | `mcp` |

Errors are returned as `{ "message": "..." }`.

## Tests

```bash
dotnet test
```
