using WorkflowAutomation.Infrastructure.Rag;

namespace WorkflowAutomation.Application.Services.ChatBot
{
    // Decides: is the question about company rules (POLICY) or about my own data / an action (DATA)?
    // Small models mix these up when they see tools, so we decide first and hide the tools for policy questions.
    public class ChatRouter
    {
        // Examples are sent as a fake chat (few-shot): small models follow examples much better than long instructions.
        private static readonly (string Question, string Label)[] Examples =
        {
            ("how many sick leaves are allowed in a year", "POLICY"),
            ("apply casual leave for tomorrow", "DATA"),
            ("what is the notice period", "POLICY"),
            ("show my leave requests", "DATA"),
            ("can I carry forward unused leave", "POLICY"),
            ("create a purchase request for a laptop", "DATA"),
            ("how many leave i can take in a month", "POLICY"),
            ("approve request 7", "DATA"),
            ("how do I apply for leave", "POLICY"),
            ("check me out", "DATA"),
            ("what is the travel allowance", "POLICY"),
            ("how many hours did I work this week", "DATA"),
            // Typos (users type fast)
            ("crate casul leve for tmrw", "DATA"),
            ("leve polcy", "POLICY"),
            // Own leave balance (get_my_leave_balance tool)
            ("how many casual leaves do I have left", "DATA"),
            ("what is my remaining leave", "DATA")
        };

        private readonly IOllamaClient _ollama;

        public ChatRouter(IOllamaClient ollama) => _ollama = ollama;

        // true = DATA (use tools), false = POLICY (answer from the PDFs).
        public async Task<bool> IsDataQuestionAsync(string question)
        {
            if (ChatChecks.IsOwnBalanceQuestion(question))
                return true;

            var messages = new List<ChatMessage>
            {
                new("system",
                    "You are a router. Decide if the user's message needs the company policy document (POLICY) " +
                    "or the user's own records / an action in the HR system (DATA). Messages can have spelling mistakes. " +
                    "Reply with one word: POLICY or DATA.")
            };
            foreach (var (q, label) in Examples)
            {
                messages.Add(new ChatMessage("user", q));
                messages.Add(new ChatMessage("assistant", label));
            }
            messages.Add(new ChatMessage("user", question));

            var reply = await _ollama.ChatAsync(messages);
            return reply.Contains("DATA", StringComparison.OrdinalIgnoreCase);
        }
    }
}
