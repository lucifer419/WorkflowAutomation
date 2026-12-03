using System.Text.Json;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Mcp.Tools
{
    // ===== Leave request tools (same rules as LeaveRequestController) =====

    public class GetMyLeaveRequestsTool : IMcpTool
    {
        private readonly ILeaveRequestService _leaves;
        public GetMyLeaveRequestsTool(ILeaveRequestService leaves) => _leaves = leaves;

        public string Name => "get_my_leave_requests";
        public string Description => "List the current user's own leave requests (latest 20). Optional status filter.";
        public object InputSchema => new
        {
            type = "object",
            properties = new
            {
                status = new { type = "string", description = "Filter by status (optional).", @enum = Enum.GetNames<RequestStatus>() }
            }
        };
        public bool IsAllowed(string role) => true;

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var filter = new LeaveFilter { Mine = true, Status = ToolArgs.GetStatus(args), PageSize = 20 };
            var result = await _leaves.SearchAsync(filter, user.UserId, user.Role);
            return new { totalCount = result.TotalCount, items = result.Items };
        }
    }

    public class GetMyLeaveBalanceTool : IMcpTool
    {
        private readonly ILeaveRequestService _leaves;
        public GetMyLeaveBalanceTool(ILeaveRequestService leaves) => _leaves = leaves;

        public string Name => "get_my_leave_balance";
        public string Description => "Get the current user's leave balance for a year: per leave type the yearly quota, approved days, pending days and remaining days (null = no limit).";
        public object InputSchema => new
        {
            type = "object",
            properties = new { year = new { type = "integer", description = "e.g. 2026 (optional, default current year)" } }
        };
        public bool IsAllowed(string role) => true;

        public async Task<object> RunAsync(JsonElement args, McpUser user) =>
            await _leaves.GetBalanceAsync(user.UserId, ToolArgs.GetInt(args, "year"));
    }

    public class ApplyLeaveTool : IMcpTool
    {
        private readonly ILeaveRequestService _leaves;
        public ApplyLeaveTool(ILeaveRequestService leaves) => _leaves = leaves;

        public string Name => "apply_leave";
        public string Description => "ACTION: apply for leave for the current user. Use only when the user asks to apply. Dates are yyyy-MM-dd; both days included.";
        public object InputSchema => new
        {
            type = "object",
            properties = new
            {
                leaveType = new { type = "string", @enum = Enum.GetNames<LeaveType>() },
                fromDate = new { type = "string", description = "First leave day, yyyy-MM-dd." },
                toDate = new { type = "string", description = "Last leave day, yyyy-MM-dd (same as fromDate for one day)." },
                reason = new { type = "string", description = "Reason for the leave." }
            },
            required = new[] { "leaveType", "fromDate", "toDate", "reason" }
        };
        public bool IsAllowed(string role) => true;

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var typeText = ToolArgs.GetString(args, "leaveType");
            if (!Enum.TryParse<LeaveType>(typeText, true, out var leaveType) || !Enum.IsDefined(leaveType))
                throw new InvalidOperationException("leaveType must be Casual, Sick, Earned or Unpaid.");

            var request = new LeaveRequestDTO
            {
                LeaveType = leaveType,
                FromDate = ToolArgs.RequireDate(args, "fromDate"),
                ToDate = ToolArgs.RequireDate(args, "toDate"),
                Reason = ToolArgs.RequireString(args, "reason", 1000)
            };
            var id = await _leaves.CreateAsync(request, user.UserId);
            return new { id, message = "Leave request created with status Pending." };
        }
    }

    public class CancelLeaveRequestTool : IMcpTool
    {
        private readonly ILeaveRequestService _leaves;
        public CancelLeaveRequestTool(ILeaveRequestService leaves) => _leaves = leaves;

        public string Name => "cancel_leave_request";
        public string Description => "ACTION: cancel one of the current user's own Pending leave requests by id.";
        public object InputSchema => IdSchema.Create("Leave request id.");
        public bool IsAllowed(string role) => true;

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var id = ToolArgs.RequireInt(args, "id");
            return await _leaves.CancelAsync(id, user.UserId, user.Role)
                ? new { id, message = "Leave request cancelled." }
                : throw new InvalidOperationException("Leave request not found.");
        }
    }

    public class GetPendingLeaveApprovalsTool : IMcpTool
    {
        private readonly ILeaveRequestService _leaves;
        public GetPendingLeaveApprovalsTool(ILeaveRequestService leaves) => _leaves = leaves;

        public string Name => "get_pending_leave_approvals";
        public string Description => "Admin/Manager: leave requests waiting for approval (status Pending) that this user can see (latest 20).";
        public object InputSchema => ToolArgs.NoInput;
        public bool IsAllowed(string role) => role is "Admin" or "Manager";

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var filter = new LeaveFilter { Status = RequestStatus.Pending, PageSize = 20 };
            var result = await _leaves.SearchAsync(filter, user.UserId, user.Role);
            return new { totalCount = result.TotalCount, items = result.Items };
        }
    }

    public class ApproveLeaveRequestTool : IMcpTool
    {
        private readonly ILeaveRequestService _leaves;
        public ApproveLeaveRequestTool(ILeaveRequestService leaves) => _leaves = leaves;

        public string Name => "approve_leave_request";
        public string Description => "ACTION (Admin/Manager): approve a Pending leave request by id. Use only when the user asks to approve it.";
        public object InputSchema => IdSchema.Create("Leave request id.");
        public bool IsAllowed(string role) => role is "Admin" or "Manager";

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var id = ToolArgs.RequireInt(args, "id");
            return await _leaves.ApproveAsync(id, user.UserId, user.Role)
                ? new { id, message = "Leave request approved." }
                : throw new InvalidOperationException("Leave request not found.");
        }
    }

    public class RejectLeaveRequestTool : IMcpTool
    {
        private readonly ILeaveRequestService _leaves;
        public RejectLeaveRequestTool(ILeaveRequestService leaves) => _leaves = leaves;

        public string Name => "reject_leave_request";
        public string Description => "ACTION (Admin/Manager): reject a Pending leave request by id, with optional remarks.";
        public object InputSchema => IdSchema.CreateWithRemarks("Leave request id.");
        public bool IsAllowed(string role) => role is "Admin" or "Manager";

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var id = ToolArgs.RequireInt(args, "id");
            var remarks = ToolArgs.GetString(args, "remarks");
            if (remarks?.Length > 500) throw new InvalidOperationException("remarks must be 500 characters or fewer.");
            return await _leaves.RejectAsync(id, remarks, user.UserId, user.Role)
                ? new { id, message = "Leave request rejected." }
                : throw new InvalidOperationException("Leave request not found.");
        }
    }
}
