using System.Text.Json;

namespace WorkflowAutomation.Application.Mcp
{
    // The logged-in user who is calling a tool (taken from the JWT token).
    public record McpUser(int UserId, string Role);

    // One MCP tool = one small action the AI is allowed to run.
    // To add a new tool: create a class in Mcp/Tools that implements this interface
    // and register it in Program.cs (AddScoped<IMcpTool, YourTool>()).
    public interface IMcpTool
    {
        // Unique name the AI uses to call the tool, e.g. "get_my_attendance_today".
        string Name { get; }

        // Plain-English text that tells the AI WHEN to use this tool.
        string Description { get; }

        // JSON schema of the tool input (which arguments the AI can send).
        object InputSchema { get; }

        // Role check: return true if a user with this role may use the tool.
        bool IsAllowed(string role);

        // ACTION tools change data. In the policy chat they run only after the user replies "yes".
        bool IsAction => Description.StartsWith("ACTION");

        // Does the work and returns any object; it is sent back to the AI as JSON.
        Task<object> RunAsync(JsonElement args, McpUser user);
    }
}
