using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorkflowAutomation.Infrastructure.Rag
{
    // Role: "system" | "user" | "assistant" | "tool".
    // ToolCalls: tools the model asked us to run (assistant message).
    // ToolName: which tool produced this result (tool message).
    public record ChatMessage(string Role, string Content, List<ToolCall>? ToolCalls = null, string? ToolName = null);

    // One tool call requested by the model, e.g. "get_my_attendance_today" with arguments {}.
    public record ToolCall(string Name, JsonElement Arguments);

    // A tool the model is allowed to use. Parameters = JSON schema of the tool input.
    public record ToolDefinition(string Name, string Description, object Parameters);

    // Model reply: a text answer and/or the tools it wants us to run.
    public record ChatResult(string Content, List<ToolCall> ToolCalls);

    public interface IOllamaClient
    {
        Task<float[][]> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct = default);
        Task<string> ChatAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default);
        Task<ChatResult> ChatWithToolsAsync(IReadOnlyList<ChatMessage> messages, IReadOnlyList<ToolDefinition> tools, CancellationToken ct = default);
    }

    public class OllamaClient : IOllamaClient
    {
        private const int EmbedBatchSize = 16;

        private readonly HttpClient _http;
        private readonly RagOptions _options;

        public OllamaClient(HttpClient http, RagOptions options)
        {
            _http = http;
            _options = options;
        }

        public async Task<float[][]> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct = default)
        {
            var result = new List<float[]>(inputs.Count);
            foreach (var batch in inputs.Chunk(EmbedBatchSize))
            {
                var response = await _http.PostAsJsonAsync("api/embed", new { model = _options.EmbeddingModel, input = batch }, ct);
                response.EnsureSuccessStatusCode();
                var body = await response.Content.ReadFromJsonAsync<EmbedResponse>(cancellationToken: ct);
                if (body?.Embeddings == null || body.Embeddings.Length != batch.Length)
                    throw new InvalidOperationException("Ollama returned an invalid embedding response.");
                result.AddRange(body.Embeddings);
            }
            return result.ToArray();
        }

        public async Task<string> ChatAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default)
            => (await ChatWithToolsAsync(messages, Array.Empty<ToolDefinition>(), ct)).Content;

        public async Task<ChatResult> ChatWithToolsAsync(IReadOnlyList<ChatMessage> messages, IReadOnlyList<ToolDefinition> tools, CancellationToken ct = default)
        {
            var request = new Dictionary<string, object>
            {
                ["model"] = _options.ChatModel,
                ["stream"] = false,
                ["options"] = new { temperature = _options.Temperature },
                ["messages"] = messages.Select(ToOllamaMessage).ToList()
            };
            if (tools.Count > 0)
                request["tools"] = tools.Select(t => new
                {
                    type = "function",
                    function = new { name = t.Name, description = t.Description, parameters = t.Parameters }
                }).ToList();

            var response = await _http.PostAsJsonAsync("api/chat", request, ct);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken: ct);

            var calls = body?.Message?.ToolCalls?
                .Where(c => c.Function?.Name != null)
                .Select(c => new ToolCall(c.Function!.Name!, NormalizeArguments(c.Function.Arguments)))
                .ToList() ?? new();
            var content = body?.Message?.Content?.Trim() ?? string.Empty;

            // Some small models (e.g. qwen2.5-coder) write the tool call as plain JSON text
            // instead of using tool_calls. If the whole reply is such JSON, treat it as a tool call.
            if (calls.Count == 0 && tools.Count > 0)
            {
                var textCalls = ParseToolCallsFromText(content, tools.Select(t => t.Name).ToHashSet());
                if (textCalls.Count > 0)
                    return new ChatResult(string.Empty, textCalls);
            }
            return new ChatResult(content, calls);
        }

        // Reads replies like {"name": "get_my_leave_requests", "arguments": {"status": "Pending"}}
        // (also inside ```json fences or <tool_call> tags, or a JSON array of them).
        // Returns an empty list if the text is not ONLY tool-call JSON for known tools.
        public static List<ToolCall> ParseToolCallsFromText(string text, ISet<string> toolNames)
        {
            // Only a tool name, e.g. "get_my_leave_requests" -> call it with no arguments.
            var bare = text.Trim().Trim('`', '"', '\'', '.').Trim();
            if (toolNames.Contains(bare))
                return new() { new ToolCall(bare, NormalizeArguments(default)) };

            var json = text.Replace("<tool_call>", "").Replace("</tool_call>", "").Trim();
            if (json.StartsWith("```"))
            {
                json = json.Trim('`').Trim();
                if (json.StartsWith("json", StringComparison.OrdinalIgnoreCase)) json = json[4..].Trim();
            }
            if (!json.StartsWith("{") && !json.StartsWith("["))
                return new();

            // Several calls may come one per line: wrap them into an array.
            if (json.StartsWith("{") && json.Contains("}\n"))
                json = "[" + string.Join(",", json.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) + "]";

            try
            {
                var root = JsonDocument.Parse(json).RootElement;
                var items = root.ValueKind == JsonValueKind.Array ? root.EnumerateArray().ToList() : new List<JsonElement> { root };

                var calls = new List<ToolCall>();
                foreach (var item in items)
                {
                    if (item.ValueKind != JsonValueKind.Object ||
                        !item.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String ||
                        !toolNames.Contains(name.GetString()!))
                        return new();

                    var args = item.TryGetProperty("arguments", out var a) ? a
                        : item.TryGetProperty("parameters", out var p) ? p
                        : default;
                    calls.Add(new ToolCall(name.GetString()!, NormalizeArguments(args)));
                }
                return calls;
            }
            catch (JsonException)
            {
                return new();
            }
        }

        // Always give tools a JSON object (some models send a JSON string or nothing).
        private static JsonElement NormalizeArguments(JsonElement args)
        {
            if (args.ValueKind == JsonValueKind.Object)
                return args.Clone();
            if (args.ValueKind == JsonValueKind.String)
            {
                try
                {
                    var parsed = JsonDocument.Parse(args.GetString()!).RootElement;
                    if (parsed.ValueKind == JsonValueKind.Object) return parsed.Clone();
                }
                catch (JsonException) { }
            }
            return JsonDocument.Parse("{}").RootElement.Clone();
        }

        private static object ToOllamaMessage(ChatMessage m)
        {
            var msg = new Dictionary<string, object> { ["role"] = m.Role, ["content"] = m.Content };
            if (m.ToolCalls?.Count > 0)
                msg["tool_calls"] = m.ToolCalls.Select(c => new { function = new { name = c.Name, arguments = c.Arguments } }).ToList();
            if (m.ToolName != null)
                msg["tool_name"] = m.ToolName;
            return msg;
        }

        private class EmbedResponse
        {
            [JsonPropertyName("embeddings")]
            public float[][]? Embeddings { get; set; }
        }

        private class ChatResponse
        {
            [JsonPropertyName("message")]
            public ChatResponseMessage? Message { get; set; }
        }

        private class ChatResponseMessage
        {
            [JsonPropertyName("content")]
            public string? Content { get; set; }

            [JsonPropertyName("tool_calls")]
            public List<OllamaToolCall>? ToolCalls { get; set; }
        }

        private class OllamaToolCall
        {
            [JsonPropertyName("function")]
            public OllamaFunction? Function { get; set; }
        }

        private class OllamaFunction
        {
            [JsonPropertyName("name")]
            public string? Name { get; set; }

            [JsonPropertyName("arguments")]
            public JsonElement Arguments { get; set; }
        }
    }
}
