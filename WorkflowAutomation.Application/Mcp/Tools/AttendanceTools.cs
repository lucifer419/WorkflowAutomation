using System.Text.Json;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Mcp.Tools
{
    // ===== Attendance tools (same rules as AttendanceController: Admin has no attendance) =====

    public class GetMyAttendanceTodayTool : IMcpTool
    {
        private readonly IAttendanceService _attendance;
        public GetMyAttendanceTodayTool(IAttendanceService attendance) => _attendance = attendance;

        public string Name => "get_my_attendance_today";
        public string Description => "Get today's attendance of the current user: sessions, total worked minutes, and whether checked in now. Times are UTC.";
        public object InputSchema => ToolArgs.NoInput;
        public bool IsAllowed(string role) => role != "Admin";

        public async Task<object> RunAsync(JsonElement args, McpUser user) =>
            await _attendance.GetTodayAsync(user.UserId);
    }

    public class GetMyAttendanceMonthTool : IMcpTool
    {
        private readonly IAttendanceService _attendance;
        public GetMyAttendanceMonthTool(IAttendanceService attendance) => _attendance = attendance;

        public string Name => "get_my_attendance_month";
        public string Description => "Get the current user's attendance sessions for a month (default: current month). Times are UTC.";
        public object InputSchema => new
        {
            type = "object",
            properties = new
            {
                year = new { type = "integer", description = "e.g. 2026 (optional)" },
                month = new { type = "integer", description = "1-12 (optional)" }
            }
        };
        public bool IsAllowed(string role) => role != "Admin";

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var filter = new AttendanceFilter
            {
                Year = ToolArgs.GetInt(args, "year"),
                Month = ToolArgs.GetInt(args, "month") ?? (ToolArgs.GetInt(args, "year") == null ? DateTime.UtcNow.AddHours(5.5).Month : null),
                PageSize = 100
            };
            var result = await _attendance.GetMyAsync(user.UserId, filter);
            return new { totalSessions = result.TotalCount, sessions = result.Items };
        }
    }

    public class GetTeamAttendanceTodayTool : IMcpTool
    {
        private readonly IAttendanceService _attendance;
        public GetTeamAttendanceTodayTool(IAttendanceService attendance) => _attendance = attendance;

        public string Name => "get_team_attendance_today";
        public string Description => "Manager only: today's first check-in and latest check-out of every team member. Null check-in = not checked in yet. Times are UTC.";
        public object InputSchema => ToolArgs.NoInput;
        public bool IsAllowed(string role) => role == "Manager";

        public async Task<object> RunAsync(JsonElement args, McpUser user) =>
            await _attendance.GetTeamTodayAsync(user.UserId);
    }
}
