using System.Text.Json;
using WorkflowAutomation.Application.Mcp;
using WorkflowAutomation.Infrastructure.Rag;

namespace WorkflowAutomation.Application.Services.ChatBot
{
    // Tools that CHANGE data (apply leave, check in, approve...) never run straight away in chat.
    // Flow:  missing details -> "Please tell me the ..."  ->  all details -> "I will ... Reply yes/no"  ->  "yes" -> run it.
    // The waiting step is saved on the chat (PolicyChats.PendingAction) as JSON:
    //   { kind: "details", name, text }               -> waiting for missing details
    //   { kind: "confirm", name, arguments, text }    -> waiting for yes / no
    public class ChatActions
    {
        // Friendly names for the details we ask for.
        private static readonly Dictionary<string, string> ArgLabels = new()
        {
            ["leaveType"] = "leave type (Casual, Sick, Earned or Unpaid)",
            ["fromDate"] = "start date",
            ["toDate"] = "end date",
            ["reason"] = "reason",
            ["name"] = "item name",
            ["description"] = "description",
            ["id"] = "request id"
        };

        private readonly IOllamaClient _ollama;
        private readonly IMcpToolRegistry _tools;
        private readonly TimeProvider _time;

        public ChatActions(IOllamaClient ollama, IMcpToolRegistry tools, TimeProvider time)
        {
            _ollama = ollama;
            _tools = tools;
            _time = time;
        }

        // Missing (made-up) details -> ask for them and remember what the user wrote ("details").
        // Everything given by the user -> show what will be done and wait for yes/no ("confirm").
        public static ChatReply AskOrConfirm(ToolCall call, string userText)
        {
            var invented = ChatChecks.FindInventedArguments(call, userText);
            if (invented.Count > 0)
            {
                var labels = invented.Select(a => ArgLabels.GetValueOrDefault(a, a));
                var text = userText.Length > 1000 ? userText[^1000..] : userText;
                return new ChatReply($"Please tell me the {string.Join(", ", labels)}.", new(),
                    JsonSerializer.Serialize(new { kind = "details", name = call.Name, text }));
            }
            return new ChatReply(ConfirmationText(call), new(),
                JsonSerializer.Serialize(new { kind = "confirm", name = call.Name, arguments = call.Arguments, text = userText }));
        }

        // e.g. "I will apply leave with: leaveType = Sick, fromDate = 2026-12-01 ... Reply yes to confirm or no to cancel."
        // Plain words, not the tool name, so the model does not copy tool names from the chat history.
        public static string ConfirmationText(ToolCall call)
        {
            var details = call.Arguments.ValueKind == JsonValueKind.Object
                ? string.Join(", ", call.Arguments.EnumerateObject().Select(p => $"{p.Name} = {(p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : p.Value.GetRawText())}"))
                : "";
            return $"I will {call.Name.Replace('_', ' ')}" + (details.Length > 0 ? $" with: {details}." : ".") +
                   " Reply \"yes\" to confirm or \"no\" to cancel.";
        }

        // The user answered our "Please tell me the ..." question. allText = everything they wrote for this request.
        // The AI gets ONLY this one tool and NO chat history, so it cannot copy old bot messages.
        // Returns null if the AI does not call the tool -> the message is handled as a normal question.
        public async Task<ChatReply?> FillDetailsAsync(string toolName, string allText, McpUser user)
        {
            var tool = _tools.Find(toolName, user.Role);
            if (tool == null) return null;

            var today = _time.GetUtcNow().UtcDateTime.AddHours(5.5).Date;
            var messages = new List<ChatMessage>
            {
                new("system", ChatChecks.DatesLine(today) + " " +
                    $"Call the tool {toolName} using the details from the user's messages below. Use only details the user wrote."),
                new("user", allText)
            };
            var reply = await _ollama.ChatWithToolsAsync(messages, new List<ToolDefinition> { new(tool.Name, tool.Description, tool.InputSchema) });
            var call = reply.ToolCalls.FirstOrDefault(c => c.Name == toolName);
            return call == null ? null : AskOrConfirm(call, allText);
        }

        // The user said "yes": run the saved tool call and show its result message.
        public async Task<string> RunAsync(JsonElement pending, McpUser user)
        {
            var name = pending.GetProperty("name").GetString() ?? "";
            var result = await _tools.CallAsync(name, pending.GetProperty("arguments"), user);
            if (result.IsError)
                return "Could not complete it: " + result.Text;

            // Tools return { message: "..." }; show that message.
            try
            {
                var data = JsonDocument.Parse(result.Text).RootElement;
                if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("message", out var msg))
                    return "Done. " + msg.GetString() + (data.TryGetProperty("id", out var id) ? $" (id {id})" : "");
            }
            catch (JsonException) { }
            return "Done.";
        }
    }
}
