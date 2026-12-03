using System.Text.Json;
using WorkflowAutomation.Application.Mcp;
using WorkflowAutomation.Application.Services;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Rag;

namespace WorkflowAutomation.Tests
{
    // ACTION tools must not run until the user replies "yes".
    public class PolicyChatActionTests
    {
        private class FakeOllama : IOllamaClient
        {
            public string ReplyText { get; set; } = "";
            public List<ToolCall> ReplyCalls { get; set; } = new();

            public Task<float[][]> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct = default) =>
                Task.FromResult(inputs.Select(_ => new[] { 1f }).ToArray());

            public Task<string> ChatAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default) =>
                Task.FromResult(messages[0].Content.StartsWith("You are a router") ? "DATA" : ReplyText);

            public Task<ChatResult> ChatWithToolsAsync(IReadOnlyList<ChatMessage> messages, IReadOnlyList<ToolDefinition> tools, CancellationToken ct = default) =>
                Task.FromResult(new ChatResult(ReplyText, ReplyCalls));
        }

        private class NoVectors : IPolicyVectorStore
        {
            public Task ReplaceChunksAsync(int documentId, IReadOnlyList<PolicyChunk> chunks, CancellationToken ct = default) => Task.CompletedTask;
            public Task DeleteDocumentAsync(int documentId, CancellationToken ct = default) => Task.CompletedTask;
            public Task<List<PolicyChunkMatch>> SearchAsync(float[] embedding, int topK, CancellationToken ct = default) => Task.FromResult(new List<PolicyChunkMatch>());
        }

        private class ApplyLeaveFake : IMcpTool
        {
            public int Runs { get; private set; }
            public string Name => "apply_leave";
            public string Description => "ACTION: apply leave";
            public object InputSchema => ToolArgs.NoInput;
            public bool IsAllowed(string role) => role != "Admin";
            public Task<object> RunAsync(JsonElement args, McpUser user)
            {
                Runs++;
                return Task.FromResult<object>(new { id = 7, message = "Leave request created with status Pending." });
            }
        }

        private static ToolCall ApplyCall() =>
            new("apply_leave", JsonDocument.Parse("{\"leaveType\":\"Sick\",\"fromDate\":\"2026-12-01\",\"toDate\":\"2026-12-01\",\"reason\":\"Fever\"}").RootElement);

        private static (PolicyService Svc, FakeOllama Ollama, ApplyLeaveFake Tool) Create()
        {
            var ctx = TestHelpers.NewContext();
            TestHelpers.AddUser(ctx, 1, 3);
            var ollama = new FakeOllama();
            var tool = new ApplyLeaveFake();
            var svc = new PolicyService(ctx, new FakeEventPublisher(), ollama, new NoVectors(), new RagOptions(),
                TimeProvider.System, new McpToolRegistry(new IMcpTool[] { tool }));
            return (svc, ollama, tool);
        }

        [Fact]
        public async Task ActionTool_AsksForConfirmation_ThenRunsOnYes()
        {
            var (svc, ollama, tool) = Create();
            ollama.ReplyCalls = new() { ApplyCall() };

            var first = await svc.AskAsync(1, "Employee", new AskPolicyRequest { Question = "apply sick leave tomorrow, fever" });
            Assert.Equal(0, tool.Runs);
            Assert.Contains("Reply \"yes\" to confirm", first.Answer);
            Assert.Contains("fromDate = 2026-12-01", first.Answer);
            Assert.StartsWith("I will apply leave with:", first.Answer);

            var second = await svc.AskAsync(1, "Employee", new AskPolicyRequest { ChatId = first.ChatId, Question = "Yes" });
            Assert.Equal(1, tool.Runs);
            Assert.StartsWith("Done. Leave request created", second.Answer);

            // The action is used once: another "yes" does not run it again.
            ollama.ReplyCalls = new();
            ollama.ReplyText = "Okay.";
            await svc.AskAsync(1, "Employee", new AskPolicyRequest { ChatId = first.ChatId, Question = "yes" });
            Assert.Equal(1, tool.Runs);
        }

        [Fact]
        public async Task ActionTool_No_Cancels()
        {
            var (svc, ollama, tool) = Create();
            ollama.ReplyCalls = new() { ApplyCall() };

            var first = await svc.AskAsync(1, "Employee", new AskPolicyRequest { Question = "apply sick leave tomorrow, fever" });
            var second = await svc.AskAsync(1, "Employee", new AskPolicyRequest { ChatId = first.ChatId, Question = "no" });

            Assert.Equal(0, tool.Runs);
            Assert.Contains("cancelled", second.Answer);
        }

        [Fact]
        public async Task RawToolCallJson_IsNeverShown()
        {
            var (svc, ollama, _) = Create();
            ollama.ReplyText = "{\"name\": \"check_out\", \"arguments\": {\"id\":10}}";

            var answer = await svc.AskAsync(1, "Employee", new AskPolicyRequest { Question = "create a leave request" });

            Assert.DoesNotContain("check_out", answer.Answer);
        }

        [Fact]
        public async Task NotAllowedActionTool_IsNotConfirmed()
        {
            var (svc, ollama, tool) = Create();
            ollama.ReplyCalls = new() { ApplyCall() };   // Admin may not use apply_leave in this fake
            ollama.ReplyText = "";

            var answer = await svc.AskAsync(1, "Admin", new AskPolicyRequest { Question = "apply sick leave tomorrow" });

            Assert.Equal(0, tool.Runs);
            Assert.DoesNotContain("Reply \"yes\"", answer.Answer);
        }
    }
}

namespace WorkflowAutomation.Tests
{
    public class InventedArgumentTests
    {
        private static ToolCall Call(string json) => new("apply_leave", JsonDocument.Parse(json).RootElement);

        [Fact]
        public void CreateLeaveWithoutDetails_ReportsInventedFields()
        {
            var call = Call("{\"leaveType\":\"Casual\",\"fromDate\":\"2026-12-01\",\"toDate\":\"2026-12-01\",\"reason\":\"Need to attend a family event.\"}");
            var invented = WorkflowAutomation.Application.Services.ChatBot.ChatChecks.FindInventedArguments(call, "create a leave request");
            Assert.Equal(new[] { "leaveType", "fromDate", "toDate", "reason" }, invented);
        }

        [Fact]
        public void DetailsGivenByUser_AreAccepted()
        {
            var call = Call("{\"leaveType\":\"Sick\",\"fromDate\":\"2026-12-01\",\"toDate\":\"2026-12-01\",\"reason\":\"Fever\"}");
            Assert.Empty(WorkflowAutomation.Application.Services.ChatBot.ChatChecks.FindInventedArguments(call, "apply sick leave for tomorrow, I have fever"));
        }

        [Fact]
        public void Id_MustBeWrittenByUser()
        {
            var call = new ToolCall("approve_leave_request", JsonDocument.Parse("{\"id\":10}").RootElement);
            Assert.Equal(new[] { "id" }, WorkflowAutomation.Application.Services.ChatBot.ChatChecks.FindInventedArguments(call, "approve the leave"));
            Assert.Empty(WorkflowAutomation.Application.Services.ChatBot.ChatChecks.FindInventedArguments(call, "approve leave 10"));
        }
    }
}

namespace WorkflowAutomation.Tests
{
    public class InventedArgumentTypoTests
    {
        [Theory]
        [InlineData("casula leave , from tomorrow only i want to go home", "Casual", "Going home")]
        [InlineData("sik leave tomorrow, fevr", "Sick", "Fever")]
        public void SmallTypos_AreAccepted(string userText, string leaveType, string reason)
        {
            var call = new ToolCall("apply_leave", JsonDocument.Parse(
                $"{{\"leaveType\":\"{leaveType}\",\"fromDate\":\"2026-12-01\",\"toDate\":\"2026-12-01\",\"reason\":\"{reason}\"}}").RootElement);
            Assert.Empty(WorkflowAutomation.Application.Services.ChatBot.ChatChecks.FindInventedArguments(call, userText));
        }

        [Fact]
        public void DifferentWord_IsStillInvented()
        {
            var call = new ToolCall("apply_leave", JsonDocument.Parse("{\"leaveType\":\"Earned\"}").RootElement);
            Assert.Equal(new[] { "leaveType" }, WorkflowAutomation.Application.Services.ChatBot.ChatChecks.FindInventedArguments(call, "casual leave tomorrow"));
        }
    }
}

namespace WorkflowAutomation.Tests
{
    public class PendingActionFollowUpTests
    {
        [Theory]
        [InlineData("show my leave requests", true)]
        [InlineData("what is the notice period", true)]
        [InlineData("who is my manager", true)]
        [InlineData("check me out", true)]
        [InlineData("casual", false)]
        [InlineData("tomorrow", false)]
        [InlineData("fever", false)]
        [InlineData("going home", false)]
        [InlineData("change the date to 10 dec", false)]
        [InlineData("I have to attend a wedding", false)]
        public void IsNewRequest_SeparatesQuestionsFromDetails(string text, bool expected)
        {
            Assert.Equal(expected, WorkflowAutomation.Application.Services.ChatBot.ChatChecks.IsNewRequest(text));
        }

        [Fact]
        public void GenericReason_IsInvented()
        {
            var call = new ToolCall("apply_leave", JsonDocument.Parse("{\"reason\":\"Reason for the leave.\"}").RootElement);
            Assert.Equal(new[] { "reason" }, WorkflowAutomation.Application.Services.ChatBot.ChatChecks.FindInventedArguments(call, "i need sick leave on 2026-12-08"));
        }
    }
}

namespace WorkflowAutomation.Tests
{
    public class DateWordAndSmallTalkTests
    {
        [Theory]
        [InlineData("create a casual leave for tommorw  i want to go home", true)]
        [InlineData("for towmoorow", true)]
        [InlineData("tmrw", true)]
        [InlineData("on 5 dec", true)]
        [InlineData("next wednesdy", true)]
        [InlineData("create a leave for me", false)]
        [InlineData("i want to go home", false)]
        public void HasDateWord_AllowsTypos(string text, bool expected)
        {
            Assert.Equal(expected, WorkflowAutomation.Application.Services.ChatBot.ChatChecks.HasDateWord(text));
        }

        [Theory]
        [InlineData("hi", true)]
        [InlineData("Hello!", true)]
        [InlineData("thank you", true)]
        [InlineData("hi, what is the leave policy", false)]
        [InlineData("how many leaves can I take", false)]
        public void IsSmallTalk(string text, bool expected)
        {
            Assert.Equal(expected, WorkflowAutomation.Application.Services.ChatBot.ChatChecks.IsSmallTalk(text));
        }
    }
}

namespace WorkflowAutomation.Tests
{
    public class LeaveTypeAndReasonCheckTests
    {
        private static List<string> Check(string json, string userText) =>
            WorkflowAutomation.Application.Services.ChatBot.ChatChecks.FindInventedArguments(
                new ToolCall("apply_leave", JsonDocument.Parse(json).RootElement), userText);

        [Fact]
        public void LeaveTypeWrittenByUser_IsAccepted() =>
            Assert.Empty(Check("{\"leaveType\":\"Casual\",\"reason\":\"Going home\"}", "create a casual leave for tommorw, going home"));

        [Fact]
        public void ReasonThatIsOnlyTheLeaveType_IsInvented() =>
            Assert.Equal(new[] { "reason" }, Check("{\"leaveType\":\"Casual\",\"reason\":\"Reason for casual leave\"}", "create a casual leave for tommorw"));

        [Fact]
        public void ReasonThatIsOnlyADate_IsInvented() =>
            Assert.Equal(new[] { "reason" }, Check("{\"reason\":\"To go to towmoorow\"}", "for towmoorow"));
    }
}

namespace WorkflowAutomation.Tests
{
    public class OwnBalanceQuestionTests
    {
        [Theory]
        [InlineData("how many leaves are remaining for me this year", true)]
        [InlineData("what is my leave balance", true)]
        [InlineData("how many leaves have I taken", true)]
        [InlineData("what happens to remaining leaves at year end", false)]
        [InlineData("how many leaves can I take in a month", false)]
        public void IsOwnBalanceQuestion(string text, bool expected)
        {
            Assert.Equal(expected, WorkflowAutomation.Application.Services.ChatBot.ChatChecks.IsOwnBalanceQuestion(text));
        }
    }
}

namespace WorkflowAutomation.Tests
{
    public class PendingAndActionGuardTests
    {
        [Theory]
        [InlineData("resign policy", false)]
        [InlineData("notice period", false)]
        [InlineData("leave rules", false)]
        [InlineData("show my leave requests", false)]
        [InlineData("casual", true)]
        [InlineData("fever", true)]
        [InlineData("wedding", true)]
        [InlineData("tomorrow", true)]
        public void IsDetailsReply(string text, bool expected)
        {
            Assert.Equal(expected, WorkflowAutomation.Application.Services.ChatBot.ChatChecks.IsDetailsReply(text));
        }

        [Theory]
        [InlineData("check_in", "resign policy", false)]
        [InlineData("check_in", "check me in", true)]
        [InlineData("check_in", "chek in please", true)]
        [InlineData("apply_leave", "what is the dress code", false)]
        [InlineData("apply_leave", "create a casual leave for tommorw", true)]
        [InlineData("approve_leave_request", "show pending approvals", false)]
        [InlineData("approve_leave_request", "approve leave 3", true)]
        public void UserAskedForAction(string tool, string question, bool expected)
        {
            Assert.Equal(expected, WorkflowAutomation.Application.Services.ChatBot.ChatChecks.UserAskedForAction(tool, question));
        }
    }
}
