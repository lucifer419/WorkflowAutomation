# WorkflowAutomation

## Working rules
- Give specific, short answers. Do not explain unless the user asks for an explanation.
- No extra/unrequested content: no unrelated features, files, summaries or suggestions.
- Do exactly what is asked. Keep controllers clean (no try/catch, no logging).
- **Never commit/push sensitive info** (passwords, keys, tokens). Secrets live in `dotnet user-secrets` (API project); `appsettings.json` keeps them empty (`ConnectionStrings:VectorDb`, `Jwt:Key`).
- **Keep this file updated automatically** after every change that affects the project (new feature, structure, convention, package, config). Update it in the same turn, without being asked.

## Project
.NET 8 Web API, layered:
- `WorkflowAutomation.API` – controllers, `Program.cs`, `Middleware/GlobalExceptionHandler.cs`
- `WorkflowAutomation.Application` – services (`AuthService`, `PurchaseRequestService`, ...), `Events/`
- `WorkflowAutomation.Domain` – entities/DTOs (`DTO/`), AutoMapper `Mappings/`
- `WorkflowAutomation.Infrastructure` – EF Core `ApplicationDbContext`, migrations (SQL Server)

Auth: JWT with token blacklist (`TokenBlacklistService`). Roles: Admin, Manager, others.

## Logging & events
- Packages must stay on .NET 8-compatible versions (e.g. `Serilog.AspNetCore` 8.0.x). Newer ones pull `System.Text.Json` 9+/11 and crash startup with `MissingMethodException`.
- Serilog -> console + Seq (`Serilog:Seq:ServerUrl` in `appsettings.json`, default `http://localhost:5341`).
- Domain events (`Application/Events/`): services publish via `IEventPublisher`; `AuditLogHandler` logs each event. New handlers implement `IEventHandler<T>` and are registered in `Program.cs`.
- Errors: only `GlobalExceptionHandler` logs errors (500 as Error with stack trace). `InvalidOperationException` -> 400, `UnauthorizedAccessException` -> 401, not logged. Response shape: `{ message }`.
- No request-logging middleware. Do not add duplicate logging.
- Business-rule violations: throw `InvalidOperationException` in services; bad credentials: `UnauthorizedAccessException`.

## Features
- `GET api/Auth/me` – current user (name, role, dept, managerName, profilePicture); any authenticated role.
- `POST api/Auth/profile-picture` (multipart, field `file`; content type `image/*` + jpg/jpeg/png/gif/webp extension, max 2 MB) -> `{ profilePicture: "/uploads/<guid>.<ext>" }`. Saved in `API/wwwroot/uploads` (git-ignored), served via `UseStaticFiles`; old picture deleted.
- `POST api/Auth/change-password` `{ currentPassword, newPassword }` – user id from token; wrong current password -> 400. Event: UserPasswordChanged (audited).
- Purchase requests: `search` (filters: status, fromDate, toDate, name, mine; paged; `mine=true` -> only requests created by the current user, role filter skipped), `cancel/{id}`. Edit/cancel only by creator while Pending. Status: Pending, Approved, Rejected, Cancelled. Response has `CreatedByName`, `ActionByName`.
- Users: `GET api/User/search?search=&page=&pageSize=` (paged).
- Audit log: `DbAuditHandler<T>` (open generic) stores every `IAuditable` event in `AuditLogs`; `GET api/AuditLog` (Admin, Auditor; filters entityType, entityId, actorUserId; paged). New events implement `IAuditable`.
- Attendance (`AttendanceController`, policy `NonAdmin` = any authenticated role except Admin -> Admin gets 403): Each `Attendance` row is one session; many sessions per day (breaks between them). `POST api/Attendance/check-in` (400 if a session is open; otherwise new session), `POST check-out` (closes latest open session; 400 if none), `GET today` -> `{ sessions[], totalMinutes, totalSeconds, isCheckedIn }` (total = sum of today's sessions, an open one counts up to now, so breaks are excluded), `GET my?year=&month=&page=&pageSize=` (paged sessions; month without year = current IST year; invalid month/year -> 400), `GET team-today` (Manager only; all users with `ManagerId` = me: first check-in today + latest session's check-out, null if none/open). `WorkDate` = IST day of check-in. Filtered unique index: one open session (`CheckOutTime IS NULL`) per user. Times are server time saved in UTC (`CheckInTime`, `CheckOutTime`), returned with `Z`; frontend shows them in IST. Events: AttendanceCheckedIn/CheckedOut (audited). Service uses `TimeProvider` (singleton `TimeProvider.System`).
- Paging: `PageQuery` (page default 1, pageSize default 10, max 100) -> `PagedResult<T>`.

## Tests
`WorkflowAutomation.Tests` (xUnit + EF InMemory): `dotnet test`. Covers `AuthService`, `PurchaseRequestService`, `DepartmentService` and `AttendanceService`.

## Migrations
Run `dotnet ef database update -p WorkflowAutomation.Infrastructure -s WorkflowAutomation.API` after pulling new migrations.
- Departments: `GET api/Department/search?search=&page=&pageSize=` (paged, with `UserCount`); `POST`, `PUT {id}`, `DELETE {id}` (Admin). Duplicate name -> 400; delete with users -> 400. Events: Department Created/Updated/Deleted (audited).
- `GET api/User/search` also accepts `deptId` (users of a department).
- Policy RAG (`PolicyController`, `PolicyService`): admin uploads PDFs -> text per page (PdfPig) -> chunks (`Rag:ChunkSize`/`ChunkOverlap`) -> Ollama embeddings (`Rag:EmbeddingModel`) -> PostgreSQL/pgvector table `policy_chunks` (`ConnectionStrings:VectorDb`, created on first use by `PgPolicyVectorStore`). Metadata/chat history in SQL Server (`PolicyDocuments`, `PolicyChats`, `PolicyChatMessages`). PDFs stored in `API/App_Data/policies` (git-ignored, `Rag:StoragePath`), not public.
  - Admin: `POST api/Policy` (multipart `file`, .pdf, max `Rag:MaxFileSizeMb`), `PUT {id}` (replace file + re-index), `POST {id}/reindex`, `DELETE {id}`. Events: PolicyUploaded/Replaced/Reindexed/Deleted (audited).
  - Any authenticated role: `GET search?search=&page=&pageSize=`, `GET {id}/file`, `POST ask { chatId?, question }` -> `{ chatId, answer, sources[{documentId,title,page}] }` (null chatId = new chat; last `Rag:HistoryMessages` messages sent as history; answers in English, only from top `Rag:TopK` chunks), `GET chats` (paged, own), `GET chats/{chatId}` (messages), `DELETE chats/{chatId}`.
  - Ollama via typed `HttpClient` `OllamaClient` (`Rag:OllamaUrl`, `Rag:ChatModel`). Packages: `Npgsql` 8.0.x (Infrastructure), `PdfPig` (Application; NOT `UglyToad.PdfPig`, that NuGet id is not the official one).
