using WorkflowAutomation.Application.Mcp;
using WorkflowAutomation.Application.Mcp.Tools;
using WorkflowAutomation.Infrastructure.Rag;

namespace WorkflowAutomation.Application.Services.ChatBot
{
    // Answers a DATA question ("show my leaves", "apply leave tomorrow") with the MCP tools of the user's role.
    //  - read tool (my leaves, balance...)   -> run it once, then answer from its data
    //  - action tool (apply leave, check in) -> do NOT run; ChatActions asks for details or "yes"
    public class DataAnswerer
    {
        private readonly IOllamaClient _ollama;
        private readonly IMcpToolRegistry _tools;
        private readonly TimeProvider _time;

        public DataAnswerer(IOllamaClient ollama, IMcpToolRegistry tools, TimeProvider time)
        {
            _ollama = ollama;
            _tools = tools;
            _time = time;
        }

        public async Task<ChatReply> AnswerAsync(string question, McpUser user, PolicySearchResult policy)
        {
            var today = _time.GetUtcNow().UtcDateTime.AddHours(5.5).Date;

            // Step 1: the AI picks a tool. Current message only - NO chat history (the 3B model copies old bot lines).
            var messages = new List<ChatMessage>
            {
                new("system",
                    $"You are the WorkflowAutomation assistant. The user's role is {user.Role}. " + ChatChecks.DatesLine(today) + "\n" +
                    "- For the user's own data (profile, attendance, purchase requests, leave requests, team, users, audit logs) " +
                    "call the matching tool. Never guess this data. If no tool fits, say you do not have access to that.\n" +
                    "- Tools whose description starts with ACTION change data (check in/out, create, apply, cancel, approve, reject). " +
                    "Call them ONLY when the user's latest message clearly asks for that action, and never for questions. " +
                    "Use only details the user gave. If a required detail (id, dates, leave type, reason, name) is missing, " +
                    "ask the user for it instead of calling the tool.\n" +
                    "- Times returned by tools are UTC; show them in IST (UTC+5:30).\n" +
                    "- If the user also asks about a company rule, use only the policy context below and copy numbers and units exactly.\n" +
                    "Answer in English, short and clear.\n\n" +
                    "Policy context:\n" + (policy.Matches.Count == 0 ? "(none)" : policy.Context)),
                new("user", question)
            };
            // Policy text is already in the prompt, so search_policies is not needed here.
            var tools = _tools.GetTools(user.Role)
                .Where(t => t.Name != SearchPoliciesTool.ToolName)
                .Select(t => new ToolDefinition(t.Name, t.Description, t.InputSchema))
                .ToList();

            var reply = await _ollama.ChatWithToolsAsync(messages, tools);

            // No tool -> the AI answered in text. Never show a raw tool call (e.g. a tool this role may not use).
            if (reply.ToolCalls.Count == 0)
            {
                var text = ChatChecks.LooksLikeToolCall(reply.Content)
                    ? "Sorry, I can't do that for you. Please rephrase your request or use the app screens."
                    : reply.Content;
                return new ChatReply(text, policy.Sources());
            }

            // Step 2a: ACTION tool -> do not run it now; ask for details or for "yes".
            var action = reply.ToolCalls.FirstOrDefault(c => _tools.Find(c.Name, user.Role)?.IsAction == true);
            if (action != null)
            {
                if (!ChatChecks.UserAskedForAction(action.Name, question))
                    return new ChatReply("Sorry, I did not understand that. Please rephrase your question.", new());
                return ChatActions.AskOrConfirm(action, question);
            }

            // Step 2b: read tools -> run them ONCE, then answer with a fresh, simple prompt that only has the data.
            // (The 3B model does not read "tool" messages well: it kept calling the same tool again.)
            var results = new List<string>();
            foreach (var call in reply.ToolCalls)
            {
                var result = await _tools.CallAsync(call.Name, call.Arguments, user);
                results.Add($"{call.Name}: {result.Text}");
            }
            var answer = await _ollama.ChatAsync(new List<ChatMessage>
            {
                new("system",
                    $"You are the WorkflowAutomation assistant. Today (IST) is {today:yyyy-MM-dd}. " +
                    "Answer the user's question using ONLY the data below from the HR system. " +
                    "Times in the data are UTC; show them in IST (UTC+5:30). A null remaining/quota means there is no limit. " +
                    "Answer in English, short and clear, in full sentences.\n\nData:\n" + string.Join("\n", results)),
                new("user", question)
            });
            return new ChatReply(answer, new());
        }
    }
}
