using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace WorkflowAutomation.Infrastructure.Rag
{
    public record ChatMessage(string Role, string Content);

    public interface IOllamaClient
    {
        Task<float[][]> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken ct = default);
        Task<string> ChatAsync(IReadOnlyList<ChatMessage> messages, CancellationToken ct = default);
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
        {
            var request = new
            {
                model = _options.ChatModel,
                stream = false,
                messages = messages.Select(m => new { role = m.Role, content = m.Content })
            };
            var response = await _http.PostAsJsonAsync("api/chat", request, ct);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken: ct);
            return body?.Message?.Content?.Trim() ?? string.Empty;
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
        }
    }
}
