# WorkflowAutomation

## Working rules
- Give specific, short answers. Do not explain unless the user asks for an explanation.
- No extra/unrequested content: no unrelated features, files, summaries or suggestions.
- Do exactly what is asked. Keep controllers clean (no try/catch, no logging).
- **Keep this file updated automatically** after every change that affects the project (new feature, structure, convention, package, config). Update it in the same turn, without being asked.

## Project
.NET 8 Web API, layered:
- `WorkflowAutomation.API` – controllers, `Program.cs`, `Middleware/GlobalExceptionHandler.cs`
- `WorkflowAutomation.Application` – services (`AuthService`, `PurchaseRequestService`, ...), `Events/`
- `WorkflowAutomation.Domain` – entities/DTOs (`DTO/`), AutoMapper `Mappings/`
- `WorkflowAutomation.Infrastructure` – EF Core `ApplicationDbContext`, migrations (SQL Server)

Auth: JWT with token blacklist (`TokenBlacklistService`). Roles: Admin, Manager, others.

## Logging & events
- Serilog -> console + Seq (`Serilog:Seq:ServerUrl` in `appsettings.json`, default `http://localhost:5341`).
- Domain events (`Application/Events/`): services publish via `IEventPublisher`; `AuditLogHandler` logs each event. New handlers implement `IEventHandler<T>` and are registered in `Program.cs`.
- Errors: only `GlobalExceptionHandler` logs errors (500 as Error with stack trace). `InvalidOperationException` -> 400, `UnauthorizedAccessException` -> 401, not logged. Response shape: `{ message }`.
- No request-logging middleware. Do not add duplicate logging.
- Business-rule violations: throw `InvalidOperationException` in services; bad credentials: `UnauthorizedAccessException`.

## Features
- `GET api/Auth/me` – current user (name, role, dept).
- Purchase requests: `search` (filters: status, fromDate, toDate, name; paged), `cancel/{id}`. Edit/cancel only by creator while Pending. Status: Pending, Approved, Rejected, Cancelled. Response has `CreatedByName`, `ActionByName`.
- Users: `GET api/User/search?search=&page=&pageSize=` (paged).
- Audit log: `DbAuditHandler<T>` (open generic) stores every `IAuditable` event in `AuditLogs`; `GET api/AuditLog` (Admin, Auditor; filters entityType, entityId, actorUserId; paged). New events implement `IAuditable`.
- Paging: `PageQuery` (page default 1, pageSize default 10, max 100) -> `PagedResult<T>`.

## Tests
`WorkflowAutomation.Tests` (xUnit + EF InMemory): `dotnet test`. Covers `AuthService` and `PurchaseRequestService`.

## Migrations
Run `dotnet ef database update -p WorkflowAutomation.Infrastructure -s WorkflowAutomation.API` after pulling new migrations.
- Departments: `GET api/Department/search?search=&page=&pageSize=` (paged, with `UserCount`); `POST`, `PUT {id}`, `DELETE {id}` (Admin). Duplicate name -> 400; delete with users -> 400. Events: Department Created/Updated/Deleted (audited).
- `GET api/User/search` also accepts `deptId` (users of a department).
