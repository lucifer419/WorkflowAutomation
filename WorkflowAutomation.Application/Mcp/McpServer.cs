using System.Text.Json;

namespace WorkflowAutomation.Application.Mcp
{
    public interface IMcpServer
    {
        // Returns the JSON-RPC response, or null for notifications (no reply needed).
        Task<object?> HandleAsync(JsonElement request, McpUser user);
    }

    // MCP speaks JSON-RPC 2.0. Every request looks like:
    //   { "jsonrpc": "2.0", "id": 1, "method": "tools/list", "params": { ... } }
    // We support the 3 methods a client needs: initialize, tools/list, tools/call (+ ping).
    public class McpServer : IMcpServer
    {
        private const string DefaultProtocolVersion = "2025-06-18";

        private readonly IMcpToolRegistry _registry;

        public McpServer(IMcpToolRegistry registry)
        {
            _registry = registry;
        }

        public async Task<object?> HandleAsync(JsonElement request, McpUser user)
        {
            var id = request.TryGetProperty("id", out var idValue) ? idValue.Clone() : (JsonElement?)null;
            var method = request.TryGetProperty("method", out var m) ? m.GetString() ?? "" : "";
            var parameters = request.TryGetProperty("params", out var p) ? p : default;

            // Notifications (e.g. "notifications/initialized") have no id and need no answer.
            if (id == null)
                return null;

            switch (method)
            {
                case "initialize":
                    var version = parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("protocolVersion", out var v)
                        ? v.GetString() ?? DefaultProtocolVersion
                        : DefaultProtocolVersion;
                    return Success(id, new
                    {
                        protocolVersion = version,
                        capabilities = new { tools = new { } },
                        serverInfo = new { name = "WorkflowAutomation", version = "1.0.0" }
                    });

                case "ping":
                    return Success(id, new { });

                case "tools/list":
                    return Success(id, new
                    {
                        tools = _registry.GetTools(user.Role)
                            .Select(t => new { name = t.Name, description = t.Description, inputSchema = t.InputSchema })
                    });

                case "tools/call":
                    if (parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("name", out var name))
                        return Error(id, -32602, "Tool name is required.");
                    var args = parameters.TryGetProperty("arguments", out var a) && a.ValueKind == JsonValueKind.Object
                        ? a
                        : JsonDocument.Parse("{}").RootElement;

                    var result = await _registry.CallAsync(name.GetString() ?? "", args, user);
                    return Success(id, new
                    {
                        content = new[] { new { type = "text", text = result.Text } },
                        isError = result.IsError
                    });

                default:
                    return Error(id, -32601, $"Method '{method}' not found.");
            }
        }

        private static object Success(JsonElement? id, object result) =>
            new { jsonrpc = "2.0", id, result };

        private static object Error(JsonElement? id, int code, string message) =>
            new { jsonrpc = "2.0", id, error = new { code, message } };
    }
}
