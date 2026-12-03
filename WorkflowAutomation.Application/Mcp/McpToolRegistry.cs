using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorkflowAutomation.Application.Mcp
{
    // Result of a tool call. Text = JSON data (or the error message).
    public record McpToolResult(string Text, bool IsError);

    public interface IMcpToolRegistry
    {
        IReadOnlyList<IMcpTool> GetTools(string role);
        IMcpTool? Find(string name, string role);
        Task<McpToolResult> CallAsync(string name, JsonElement args, McpUser user);
    }

    // Keeps the list of all tools and runs them with a role check.
    // Used by the MCP endpoint (POST /mcp) and by the policy chat (PolicyService).
    public class McpToolRegistry : IMcpToolRegistry
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            ReferenceHandler = ReferenceHandler.IgnoreCycles,
            Converters = { new JsonStringEnumConverter() }
        };

        private readonly IEnumerable<IMcpTool> _tools;

        public McpToolRegistry(IEnumerable<IMcpTool> tools)
        {
            _tools = tools;
        }

        // Only the tools this role is allowed to use.
        public IReadOnlyList<IMcpTool> GetTools(string role) =>
            _tools.Where(t => t.IsAllowed(role)).ToList();

        // The tool with this name, or null if it does not exist or the role may not use it.
        public IMcpTool? Find(string name, string role) =>
            GetTools(role).FirstOrDefault(t => t.Name == name);

        public async Task<McpToolResult> CallAsync(string name, JsonElement args, McpUser user)
        {
            var tool = Find(name, user.Role);
            if (tool == null)
                return new McpToolResult($"Tool '{name}' does not exist or is not allowed for role '{user.Role}'.", true);

            try
            {
                var data = await tool.RunAsync(args, user);
                return new McpToolResult(JsonSerializer.Serialize(data, JsonOptions), false);
            }
            catch (Exception ex) when (ex is InvalidOperationException or UnauthorizedAccessException)
            {
                // Business-rule errors go back to the AI as a normal tool error.
                return new McpToolResult(ex.Message, true);
            }
        }
    }
}
