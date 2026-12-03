using System.Text.Json;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Mcp.Tools
{
    // ===== Admin / Manager / Auditor tools =====

    public class GetPendingApprovalsTool : IMcpTool
    {
        private readonly IPurchaseRequestService _requests;
        public GetPendingApprovalsTool(IPurchaseRequestService requests) => _requests = requests;

        public string Name => "get_pending_approvals";
        public string Description => "Admin/Manager: purchase requests waiting for approval (status Pending) that this user can see (latest 20).";
        public object InputSchema => ToolArgs.NoInput;
        public bool IsAllowed(string role) => role is "Admin" or "Manager";

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var filter = new RequestFilter { Status = RequestStatus.Pending, PageSize = 20 };
            var result = await _requests.SearchAsync(filter, user.UserId, user.Role);
            return new { totalCount = result.TotalCount, items = result.Items.Select(PurchaseRequestSummary.From) };
        }
    }

    public class SearchUsersTool : IMcpTool
    {
        private readonly IUserService _users;
        public SearchUsersTool(IUserService users) => _users = users;

        public string Name => "search_users";
        public string Description => "Admin/Manager: find users by name or email (Manager sees only allowed users). Returns name, email, department, role.";
        public object InputSchema => new
        {
            type = "object",
            properties = new { search = new { type = "string", description = "Part of name or email (optional)." } }
        };
        public bool IsAllowed(string role) => role is "Admin" or "Manager";

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var filter = new UserFilter { Search = ToolArgs.GetString(args, "search"), PageSize = 20 };
            var result = await _users.SearchAsync(filter, user.UserId, user.Role);
            return new
            {
                totalCount = result.TotalCount,
                items = result.Items.Select(u => new
                {
                    u.Id,
                    Name = u.FirstName + " " + u.LastName,
                    u.Email,
                    Department = u.Department?.Name,
                    Role = u.Role?.Name
                })
            };
        }
    }

    public class GetAuditLogsTool : IMcpTool
    {
        private readonly IAuditLogService _auditLogs;
        public GetAuditLogsTool(IAuditLogService auditLogs) => _auditLogs = auditLogs;

        public string Name => "get_audit_logs";
        public string Description => "Admin/Auditor: latest audit log entries (who did what). Optional filter by entity type, e.g. PurchaseRequest, Department, Attendance.";
        public object InputSchema => new
        {
            type = "object",
            properties = new
            {
                entityType = new { type = "string", description = "Entity type (optional)." },
                count = new { type = "integer", description = "How many entries, 1-50 (default 20)." }
            }
        };
        public bool IsAllowed(string role) => role is "Admin" or "Auditor";

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var page = new PageQuery { PageSize = Math.Clamp(ToolArgs.GetInt(args, "count") ?? 20, 1, 50) };
            var result = await _auditLogs.GetAsync(page, ToolArgs.GetString(args, "entityType"), null, null);
            return result.Items.Select(a => new { a.Action, a.EntityType, a.EntityId, a.ActorUserId, a.Details, a.CreatedAt });
        }
    }
}
