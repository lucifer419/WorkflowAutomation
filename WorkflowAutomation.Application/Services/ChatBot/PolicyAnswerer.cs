using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;
using WorkflowAutomation.Infrastructure.Rag;

namespace WorkflowAutomation.Application.Services.ChatBot
{
    // RAG: finds the right text in the policy PDFs and answers a POLICY question from it.
    public class PolicyAnswerer
    {
        public const string NotAvailableAnswer = "This information is not available in the policy.";

        // Kept SHORT on purpose: tested on qwen2.5-coder:3b, a long numbered rule list made it answer worse
        // (e.g. "12 leaves per month" instead of "1 per month").
        private const string PolicyPrompt =
            "You are the company policy assistant. Answer the user's question using ONLY the policy excerpts below. " +
            "If the answer is not in the excerpts, say that you could not find it in the company policies. Do not invent rules. " +
            "Only include information that directly answers the question, and copy numbers exactly as written. " +
            "Answer in English, clearly and concisely.\n\nPolicy excerpts:\n";

        // Phrases small models use when the answer is not in the excerpts -> replaced by NotAvailableAnswer.
        private static readonly Regex NotFoundPattern = new(
            @"could ?n[o']t find|no information|not (specified|mentioned|available|provided|found|stated|covered|included) in (the )?(provided |given |above )?(company |policy |policies|excerpt|context|document|handbook)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // "According to the policy excerpts, ..." / "Based on the provided excerpts, ..." at the start of an answer.
        private static readonly Regex SourcePhrasePattern = new(
            @"^(according to|based on|as per)\b[^,\n]{0,80}(excerpt|polic|handbook|page|context)[^,\n]{0,40},\s*",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly ApplicationDbContext _context;
        private readonly IOllamaClient _ollama;
        private readonly IPolicyVectorStore _vectors;
        private readonly RagOptions _options;

        public PolicyAnswerer(ApplicationDbContext context, IOllamaClient ollama, IPolicyVectorStore vectors, RagOptions options)
        {
            _context = context;
            _ollama = ollama;
            _vectors = vectors;
            _options = options;
        }

        // Step 1: search the PDFs. Embeds ONLY the current question, takes the TopK nearest chunks and drops weak ones.
        public async Task<PolicySearchResult> SearchAsync(string question)
        {
            var queryEmbedding = (await _ollama.EmbedAsync(new[] { _options.QueryPrefix + question }))[0];
            var matches = FilterMatches(await _vectors.SearchAsync(queryEmbedding, _options.TopK), _options.MinSimilarity, _options.MaxSimilarityGap);

            var docIds = matches.Select(m => m.DocumentId).Distinct().ToList();
            var titles = await _context.PolicyDocuments.AsNoTracking()
                .Where(d => docIds.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, d => d.Title);
            return new PolicySearchResult(matches.Where(m => titles.ContainsKey(m.DocumentId)).ToList(), titles);
        }

        // Step 2: answer from the found text (no tools). Nothing found -> fixed "not available" answer, no AI call.
        public async Task<ChatReply> AnswerAsync(string question, PolicySearchResult found, List<PolicyChatMessage> history)
        {
            if (found.Matches.Count == 0)
                return new ChatReply(NotAvailableAnswer, new());

            var messages = new List<ChatMessage> { new("system", PolicyPrompt + found.Context) };
            messages.AddRange(history.Select(h => new ChatMessage(h.Role, h.Content)));
            messages.Add(new ChatMessage("user", question));

            var answer = CleanPolicyAnswer(await _ollama.ChatAsync(messages));
            return new ChatReply(answer, answer == NotAvailableAnswer ? new() : found.Sources());
        }

        // Small AI call that only corrects spelling/grammar for the SEARCH ("leve policy" -> "Leave policy").
        // Falls back to the original on a strange reply.
        public async Task<string> FixSpellingAsync(string question)
        {
            var fixedQuestion = (await _ollama.ChatAsync(new List<ChatMessage>
            {
                new("system", "Fix the spelling and grammar of the user's question about company HR policy. " +
                              "Do not answer it, do not add new information. Reply with only the corrected question."),
                new("user", question)
            })).Trim().Trim('"');
            return fixedQuestion.Length == 0 || fixedQuestion.Length > question.Length * 2 + 20 ? question : fixedQuestion;
        }

        // Similarity = 1 - cosine distance. Keep a chunk only if it is good enough AND close to the best chunk.
        public static List<PolicyChunkMatch> FilterMatches(List<PolicyChunkMatch> matches, double minSimilarity, double maxGap)
        {
            if (matches.Count == 0) return matches;
            var best = matches.Max(m => 1 - m.Distance);
            return matches.Where(m => 1 - m.Distance >= minSimilarity && 1 - m.Distance >= best - maxGap).ToList();
        }

        // Short "not found" style answer -> the fixed NotAvailableAnswer. Removes "According to the policy excerpts, " at the start.
        public static string CleanPolicyAnswer(string answer)
        {
            answer = answer.Trim();
            if (answer.Length == 0 || (answer.Length < 250 && NotFoundPattern.IsMatch(answer)))
                return NotAvailableAnswer;

            var cleaned = SourcePhrasePattern.Replace(answer, "");
            return cleaned.Length == 0 ? answer : char.ToUpper(cleaned[0]) + cleaned[1..];
        }
    }

    // The chunks found for a question + their document titles.
    public record PolicySearchResult(List<PolicyChunkMatch> Matches, Dictionary<int, string> Titles)
    {
        // Text sent to the AI: "[1] Leave Policy (page 3): ...".
        public string Context => string.Join("\n\n", Matches.Select((m, i) => $"[{i + 1}] {Titles[m.DocumentId]} (page {m.Page}):\n{m.Content}"));

        // Citations = only the chunks that were sent to the AI.
        public List<PolicySourceDTO> Sources() =>
            Matches
                .GroupBy(m => (m.DocumentId, m.Page))
                .Select(g => new PolicySourceDTO { DocumentId = g.Key.DocumentId, Title = Titles[g.Key.DocumentId], Page = g.Key.Page })
                .ToList();
    }

    // One bot answer. PendingAction = an action waiting for "yes" or for missing details (saved on the chat).
    public record ChatReply(string Answer, List<PolicySourceDTO> Sources, string? PendingAction = null);
}
