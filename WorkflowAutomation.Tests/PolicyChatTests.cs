using System.Text.Json;
using WorkflowAutomation.Application.Mcp;
using WorkflowAutomation.Application.Services;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Rag;

namespace WorkflowAutomation.Tests
{
    public class PolicyChatTests
    {
        // Fake AI: the classifier call returns `classification`; other calls return a fixed answer and are recorded.
        private class FakeOllama : IOllamaClient
        {
            private readonly string _classification;
            public FakeOllama(string classification) => _classification = classification;
            public int PolicyAnswerCalls { get; private set; }
            public List<int> ToolCountsSent { get; } = new();
            public string? LastSystemPrompt { get; private set; }

            public Task<float[][]> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct = default) =>
                Task.FromResult(inputs.Select(_ => new[] { 1f }).ToArray());

            public Task<string> ChatAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default)
            {
                if (messages[0].Content.StartsWith("Fix the spelling"))
                    return Task.FromResult(messages[1].Content);
                if (messages[0].Content.StartsWith("You are a router"))
                    return Task.FromResult(_classification);
                PolicyAnswerCalls++;
                LastSystemPrompt = messages[0].Content;
                return Task.FromResult("You can take 1 Casual Leave per month.");
            }

            public Task<ChatResult> ChatWithToolsAsync(IReadOnlyList<ChatMessage> messages, IReadOnlyList<ToolDefinition> tools, CancellationToken ct = default)
            {
                ToolCountsSent.Add(tools.Count);
                return Task.FromResult(new ChatResult("You have no leave requests.", new()));
            }
        }

        private class FakeVectors : IPolicyVectorStore
        {
            private readonly List<PolicyChunkMatch> _matches;
            public FakeVectors(List<PolicyChunkMatch> matches) => _matches = matches;
            public Task ReplaceChunksAsync(int documentId, IReadOnlyList<PolicyChunk> chunks, CancellationToken ct = default) => Task.CompletedTask;
            public Task DeleteDocumentAsync(int documentId, CancellationToken ct = default) => Task.CompletedTask;
            public Task<List<PolicyChunkMatch>> SearchAsync(float[] embedding, int topK, CancellationToken ct = default) =>
                Task.FromResult(_matches.Take(topK).ToList());
        }

        private class LeaveListTool : IMcpTool
        {
            public string Name => "get_my_leave_requests";
            public string Description => "test";
            public object InputSchema => ToolArgs.NoInput;
            public bool IsAllowed(string role) => true;
            public Task<object> RunAsync(JsonElement args, McpUser user) => Task.FromResult<object>(new { });
        }

        private static readonly List<PolicyChunkMatch> GoodChunk = new()
        {
            new(1, 3, "Employees are entitled to 1 Casual Leave (CL) per month.", 0.2),   // similarity 0.8
            new(1, 7, "Resignation requires 30 days notice.", 0.6)                       // similarity 0.4 -> dropped
        };

        private static async Task<(PolicyAnswerDTO Answer, FakeOllama Ollama)> Ask(string classification, List<PolicyChunkMatch> chunks)
        {
            var ctx = TestHelpers.NewContext();
            TestHelpers.AddUser(ctx, 1, 3);
            ctx.PolicyDocuments.Add(new PolicyDocument { Id = 1, Title = "Leave Policy", FileName = "leave.pdf", StoredFileName = "x.pdf", UploadedByUserId = 1 });
            ctx.SaveChanges();

            var ollama = new FakeOllama(classification);
            var svc = new PolicyService(ctx, new FakeEventPublisher(), ollama, new FakeVectors(chunks), new RagOptions(),
                TimeProvider.System, new McpToolRegistry(new IMcpTool[] { new LeaveListTool() }));
            var answer = await svc.AskAsync(1, "Employee", new AskPolicyRequest { Question = "how many leaves can I take in a month" });
            return (answer, ollama);
        }

        [Fact]
        public async Task PolicyQuestion_UsesStrictPrompt_NoTools_OnlyUsedChunksCited()
        {
            var (answer, ollama) = await Ask("POLICY", GoodChunk);

            Assert.Empty(ollama.ToolCountsSent);
            Assert.Equal(1, ollama.PolicyAnswerCalls);
            Assert.Contains("1 Casual Leave (CL) per month", ollama.LastSystemPrompt);
            Assert.DoesNotContain("Resignation", ollama.LastSystemPrompt);
            Assert.Equal(3, answer.Sources.Single().Page);
        }

        [Fact]
        public async Task PolicyQuestion_NoGoodChunk_ReturnsNotAvailable_WithoutCallingLlm()
        {
            var (answer, ollama) = await Ask("POLICY", new() { new(1, 7, "Resignation requires 30 days notice.", 0.7) });

            Assert.Equal(WorkflowAutomation.Application.Services.ChatBot.PolicyAnswerer.NotAvailableAnswer, answer.Answer);
            Assert.Empty(answer.Sources);
            Assert.Equal(0, ollama.PolicyAnswerCalls);
        }

        [Fact]
        public async Task DataQuestion_SendsTools()
        {
            var (_, ollama) = await Ask("DATA", GoodChunk);
            Assert.Equal(1, ollama.ToolCountsSent.Single());
        }

        [Fact]
        public void FilterMatches_DropsLowAndFarFromBest()
        {
            var matches = new List<PolicyChunkMatch>
            {
                new(1, 1, "a", 0.20),   // 0.80 best
                new(1, 2, "b", 0.28),   // 0.72 kept (gap 0.08)
                new(1, 3, "c", 0.35),   // 0.65 dropped (gap 0.15)
                new(1, 4, "d", 0.60)    // 0.40 dropped (below 0.5)
            };
            var kept = WorkflowAutomation.Application.Services.ChatBot.PolicyAnswerer.FilterMatches(matches, 0.5, 0.1);
            Assert.Equal(new[] { 1, 2 }, kept.Select(m => m.Page));
        }

        [Theory]
        [InlineData("The dress code for Fridays is not specified in the provided policy excerpts.")]
        [InlineData("I could not find it in the company policies.")]
        [InlineData("")]
        public void CleanPolicyAnswer_NotFound_BecomesFixedAnswer(string answer)
        {
            Assert.Equal(WorkflowAutomation.Application.Services.ChatBot.PolicyAnswerer.NotAvailableAnswer, WorkflowAutomation.Application.Services.ChatBot.PolicyAnswerer.CleanPolicyAnswer(answer));
        }

        [Theory]
        [InlineData("According to the policy excerpts, employees are entitled to 1 Casual Leave (CL) per month.")]
        [InlineData("According to Policy Handbook (page 3), employees are entitled to 1 Casual Leave (CL) per month.")]
        [InlineData("Based on the excerpts provided, employees are entitled to 1 Casual Leave (CL) per month.")]
        public void CleanPolicyAnswer_RemovesSourcePhrase(string answer)
        {
            Assert.Equal("Employees are entitled to 1 Casual Leave (CL) per month.", WorkflowAutomation.Application.Services.ChatBot.PolicyAnswerer.CleanPolicyAnswer(answer));
        }

        [Fact]
        public void CleanPolicyAnswer_KeepsNormalAnswer_EvenWithNotProvided()
        {
            const string answer = "Leave credit is not provided to employees who join after the 16th of the month.";
            Assert.Equal(answer, WorkflowAutomation.Application.Services.ChatBot.PolicyAnswerer.CleanPolicyAnswer(answer));
        }
    }
}
