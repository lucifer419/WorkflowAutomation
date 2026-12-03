using System.Text.Json;
using WorkflowAutomation.Application.Mcp;
using Xunit;

namespace WorkflowAutomation.Tests
{
    public class McpTests
    {
        private class FakeTool : IMcpTool
        {
            private readonly Func<string, bool> _allowed;
            private readonly Func<object> _run;
            public FakeTool(string name, Func<string, bool> allowed, Func<object>? run = null)
            {
                Name = name;
                _allowed = allowed;
                _run = run ?? (() => new { ok = true });
            }
            public string Name { get; }
            public string Description => "test";
            public object InputSchema => ToolArgs.NoInput;
            public bool IsAllowed(string role) => _allowed(role);
            public Task<object> RunAsync(JsonElement args, McpUser user) => Task.FromResult(_run());
        }

        private static McpToolRegistry NewRegistry() => new(new IMcpTool[]
        {
            new FakeTool("everyone", _ => true),
            new FakeTool("manager_only", r => r == "Manager"),
            new FakeTool("fails", _ => true, () => throw new InvalidOperationException("Bad input."))
        });

        private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement;

        [Fact]
        public void GetTools_FiltersByRole()
        {
            var registry = NewRegistry();
            Assert.Contains(registry.GetTools("Manager"), t => t.Name == "manager_only");
            Assert.DoesNotContain(registry.GetTools("Employee"), t => t.Name == "manager_only");
        }

        [Fact]
        public async Task CallAsync_NotAllowedRole_ReturnsError()
        {
            var result = await NewRegistry().CallAsync("manager_only", Json("{}"), new McpUser(1, "Employee"));
            Assert.True(result.IsError);
        }

        [Fact]
        public async Task CallAsync_Allowed_ReturnsJson()
        {
            var result = await NewRegistry().CallAsync("manager_only", Json("{}"), new McpUser(1, "Manager"));
            Assert.False(result.IsError);
            Assert.Equal("{\"ok\":true}", result.Text);
        }

        [Fact]
        public async Task CallAsync_BusinessError_ReturnsErrorMessage()
        {
            var result = await NewRegistry().CallAsync("fails", Json("{}"), new McpUser(1, "Employee"));
            Assert.True(result.IsError);
            Assert.Equal("Bad input.", result.Text);
        }

        [Fact]
        public async Task Server_ToolsList_ReturnsOnlyAllowedTools()
        {
            var server = new McpServer(NewRegistry());
            var response = await server.HandleAsync(Json("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"tools/list\"}"), new McpUser(1, "Employee"));

            var json = JsonSerializer.Serialize(response);
            Assert.Contains("everyone", json);
            Assert.DoesNotContain("manager_only", json);
        }

        [Fact]
        public async Task Server_Notification_ReturnsNull()
        {
            var server = new McpServer(NewRegistry());
            var response = await server.HandleAsync(Json("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}"), new McpUser(1, "Employee"));
            Assert.Null(response);
        }

        [Fact]
        public async Task Server_UnknownMethod_ReturnsError()
        {
            var server = new McpServer(NewRegistry());
            var response = await server.HandleAsync(Json("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"foo\"}"), new McpUser(1, "Employee"));
            Assert.Contains("-32601", JsonSerializer.Serialize(response));
        }
    }
}

namespace WorkflowAutomation.Tests
{
    public class OllamaTextToolCallTests
    {
        private static readonly HashSet<string> Tools = new() { "get_my_leave_requests", "check_in" };

        [Theory]
        [InlineData("{\"name\": \"get_my_leave_requests\", \"arguments\": {\"status\": \"Pending\"}}")]
        [InlineData("```json\n{\"name\": \"get_my_leave_requests\", \"arguments\": {\"status\": \"Pending\"}}\n```")]
        [InlineData("<tool_call>\n{\"name\": \"get_my_leave_requests\", \"arguments\": {\"status\": \"Pending\"}}\n</tool_call>")]
        public void Parses_ToolCallWrittenAsText(string text)
        {
            var calls = WorkflowAutomation.Infrastructure.Rag.OllamaClient.ParseToolCallsFromText(text, Tools);
            var call = Assert.Single(calls);
            Assert.Equal("get_my_leave_requests", call.Name);
            Assert.Equal("Pending", call.Arguments.GetProperty("status").GetString());
        }

        [Theory]
        [InlineData("You have 2 pending leave requests.")]
        [InlineData("{\"name\": \"delete_everything\", \"arguments\": {}}")]
        public void Ignores_NormalTextAndUnknownTools(string text)
        {
            Assert.Empty(WorkflowAutomation.Infrastructure.Rag.OllamaClient.ParseToolCallsFromText(text, Tools));
        }
    }
}

namespace WorkflowAutomation.Tests
{
    public class OllamaBareToolNameTests
    {
        [Theory]
        [InlineData("get_my_leave_requests")]
        [InlineData("`get_my_leave_requests`")]
        public void BareToolName_BecomesToolCall(string text)
        {
            var calls = WorkflowAutomation.Infrastructure.Rag.OllamaClient.ParseToolCallsFromText(text, new HashSet<string> { "get_my_leave_requests" });
            Assert.Equal("get_my_leave_requests", Assert.Single(calls).Name);
        }
    }
}
