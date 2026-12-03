using System.Text.Json;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Mcp.Tools
{
    // ===== ACTION tools: these CHANGE data. Same service rules as the REST API apply. =====

    public class CheckInTool : IMcpTool
    {
        private readonly IAttendanceService _attendance;
        public CheckInTool(IAttendanceService attendance) => _attendance = attendance;

        public string Name => "check_in";
        public string Description => "ACTION: check in (start a work session) for the current user. Use only when the user asks to check in.";
        public object InputSchema => ToolArgs.NoInput;
        public bool IsAllowed(string role) => role != "Admin";

        public async Task<object> RunAsync(JsonElement args, McpUser user) =>
            await _attendance.CheckInAsync(user.UserId);
    }

    public class CheckOutTool : IMcpTool
    {
        private readonly IAttendanceService _attendance;
        public CheckOutTool(IAttendanceService attendance) => _attendance = attendance;

        public string Name => "check_out";
        public string Description => "ACTION: check out (close the open work session) for the current user. Use only when the user asks to check out.";
        public object InputSchema => ToolArgs.NoInput;
        public bool IsAllowed(string role) => role != "Admin";

        public async Task<object> RunAsync(JsonElement args, McpUser user) =>
            await _attendance.CheckOutAsync(user.UserId);
    }

    public class CreatePurchaseRequestTool : IMcpTool
    {
        private readonly IPurchaseRequestService _requests;
        public CreatePurchaseRequestTool(IPurchaseRequestService requests) => _requests = requests;

        public string Name => "create_purchase_request";
        public string Description => "ACTION: create a new purchase request for the current user. Use only when the user asks to raise/create one.";
        public object InputSchema => new
        {
            type = "object",
            properties = new
            {
                name = new { type = "string", description = "What to buy, e.g. 'Laptop'." },
                description = new { type = "string", description = "Why it is needed / details." }
            },
            required = new[] { "name", "description" }
        };
        public bool IsAllowed(string role) => true;

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var request = new PurchaseRequestDTO
            {
                Name = ToolArgs.RequireString(args, "name", 150),
                Description = ToolArgs.RequireString(args, "description", 1000),
                CreatedDate = DateTime.UtcNow
            };
            var id = await _requests.CreateAsync(request, user.UserId);
            return new { id, message = "Purchase request created with status Pending." };
        }
    }

    public class CancelPurchaseRequestTool : IMcpTool
    {
        private readonly IPurchaseRequestService _requests;
        public CancelPurchaseRequestTool(IPurchaseRequestService requests) => _requests = requests;

        public string Name => "cancel_purchase_request";
        public string Description => "ACTION: cancel one of the current user's own Pending purchase requests by id.";
        public object InputSchema => IdSchema.Create("Purchase request id.");
        public bool IsAllowed(string role) => true;

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var id = ToolArgs.RequireInt(args, "id");
            return await _requests.CancelAsync(id, user.UserId, user.Role)
                ? new { id, message = "Purchase request cancelled." }
                : throw new InvalidOperationException("Purchase request not found.");
        }
    }

    public class ApprovePurchaseRequestTool : IMcpTool
    {
        private readonly IPurchaseRequestService _requests;
        public ApprovePurchaseRequestTool(IPurchaseRequestService requests) => _requests = requests;

        public string Name => "approve_purchase_request";
        public string Description => "ACTION (Admin/Manager): approve a Pending purchase request by id. Use only when the user asks to approve it.";
        public object InputSchema => IdSchema.Create("Purchase request id.");
        public bool IsAllowed(string role) => role is "Admin" or "Manager";

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var id = ToolArgs.RequireInt(args, "id");
            return await _requests.ApproveAsync(id, user.UserId, user.Role)
                ? new { id, message = "Purchase request approved." }
                : throw new InvalidOperationException("Purchase request not found.");
        }
    }

    public class RejectPurchaseRequestTool : IMcpTool
    {
        private readonly IPurchaseRequestService _requests;
        public RejectPurchaseRequestTool(IPurchaseRequestService requests) => _requests = requests;

        public string Name => "reject_purchase_request";
        public string Description => "ACTION (Admin/Manager): reject a Pending purchase request by id, with optional remarks.";
        public object InputSchema => IdSchema.CreateWithRemarks("Purchase request id.");
        public bool IsAllowed(string role) => role is "Admin" or "Manager";

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var id = ToolArgs.RequireInt(args, "id");
            var remarks = ToolArgs.GetString(args, "remarks");
            if (remarks?.Length > 500) throw new InvalidOperationException("remarks must be 500 characters or fewer.");
            return await _requests.RejectAsync(id, remarks, user.UserId, user.Role)
                ? new { id, message = "Purchase request rejected." }
                : throw new InvalidOperationException("Purchase request not found.");
        }
    }

    // Input schemas shared by "act on one item by id" tools.
    public static class IdSchema
    {
        public static object Create(string idDescription) => new
        {
            type = "object",
            properties = new { id = new { type = "integer", description = idDescription } },
            required = new[] { "id" }
        };

        public static object CreateWithRemarks(string idDescription) => new
        {
            type = "object",
            properties = new
            {
                id = new { type = "integer", description = idDescription },
                remarks = new { type = "string", description = "Reason for rejection (optional)." }
            },
            required = new[] { "id" }
        };
    }
}
