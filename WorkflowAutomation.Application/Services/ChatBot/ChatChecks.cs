using System.Text.Json;
using System.Text.RegularExpressions;
using WorkflowAutomation.Infrastructure.Rag;

namespace WorkflowAutomation.Application.Services.ChatBot
{
    // Simple text rules for the chat. No AI here: only words and regex, so every rule can be unit tested.
    public static class ChatChecks
    {
        // ---------- Small talk ----------

        public const string SmallTalkAnswer =
            "Hello! I can answer company policy questions and help with your leaves, attendance and purchase requests.";

        private static readonly Regex SmallTalk = new(
            @"^(hi+|hello+|hey+|hlo|helo|good (morning|afternoon|evening)|thanks?|thank you|thx|ok+|okay|bye)( there| sir)?[\s!.?]*$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // "hi", "thanks", "ok" -> fixed reply, no search.
        public static bool IsSmallTalk(string text) => SmallTalk.IsMatch(text.Trim());

        // ---------- Yes / No ----------

        private static readonly HashSet<string> YesWords = new(StringComparer.OrdinalIgnoreCase)
            { "yes", "y", "yeah", "yep", "ok", "okay", "confirm", "confirmed", "sure", "go ahead", "do it" };

        private static readonly HashSet<string> NoWords = new(StringComparer.OrdinalIgnoreCase)
            { "no", "n", "nope", "cancel", "stop", "don't", "dont" };

        private static string Normalize(string text) => Regex.Replace(text.Trim().ToLowerInvariant(), @"[.!?,]+$", "").Trim();

        public static bool IsYes(string text) => YesWords.Contains(Normalize(text));
        public static bool IsNo(string text) => NoWords.Contains(Normalize(text));

        // ---------- Question or details? ----------

        // A message that starts like a question or a command is a NEW request, not details for the pending one.
        // "show my leaves", "what is the notice period", "check me in" -> new.  "casual", "tomorrow", "fever" -> details.
        private static readonly Regex NewRequestStart = new(
            @"^(show|list|display|get|give|tell|find|search|what|how|who|whom|when|where|why|which|whose|is|are|was|were|do|does|did|can|could|will|would|should|check|approve|reject|create|raise|apply|submit|cancel|delete|my)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsNewRequest(string text) => NewRequestStart.IsMatch(text.Trim());

        // Words of a policy question: "resign policy", "notice period", "leave rules" are never details for a request.
        private static readonly Regex PolicyWords = new(
            @"\b(polic(y|ies)|rules?|process|procedure|allowed|handbook|resign\w*|notice|entitle\w*|eligib\w*)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // A reply to "Please tell me the ..." that gives details ("casual", "tomorrow", "fever", "going home").
        public static bool IsDetailsReply(string text) => !IsNewRequest(text) && !PolicyWords.IsMatch(text);

        // "how many leaves are remaining for me", "my leave balance" -> always DATA (the 3B model sometimes says POLICY).
        // Needs a "me/my/I" word, so "what happens to remaining leaves at year end" is still a policy question.
        private static readonly Regex OwnBalanceQuestion = new(
            @"\b(balance|remaining|left|used|taken)\b.*\b(my|me|i)\b|\b(my|me|i)\b.*\b(balance|remaining|left|used|taken)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsOwnBalanceQuestion(string question) => OwnBalanceQuestion.IsMatch(question);

        // ---------- Did the user really ask for this action? ----------

        // An ACTION tool is only offered if the user's message asks for that action (the model sometimes picks
        // check_in for "resign policy"). Unknown action tools are allowed through.
        private static readonly Dictionary<string, Regex> ActionKeywords = new()
        {
            ["check_in"] = new(@"\bche?c?k(\s+me)?[\s-]?in\b|\bclock[\s-]?in\b", RegexOptions.IgnoreCase),
            ["check_out"] = new(@"\bche?c?k(\s+me)?[\s-]?out\b|\bclock[\s-]?out\b", RegexOptions.IgnoreCase),
            ["apply_leave"] = new(@"\bleav|\bleve|\bapply|\bapl|\boff\b|\bholiday|\bvacation", RegexOptions.IgnoreCase),
            ["create_purchase_request"] = new(@"\bpurchase|\bbuy|\border|\brequest|\braise", RegexOptions.IgnoreCase),
            ["cancel_purchase_request"] = new(@"\bcancel", RegexOptions.IgnoreCase),
            ["cancel_leave_request"] = new(@"\bcancel", RegexOptions.IgnoreCase),
            ["approve_purchase_request"] = new(@"\bapprove", RegexOptions.IgnoreCase),
            ["approve_leave_request"] = new(@"\bapprove", RegexOptions.IgnoreCase),
            ["reject_purchase_request"] = new(@"\breject", RegexOptions.IgnoreCase),
            ["reject_leave_request"] = new(@"\breject", RegexOptions.IgnoreCase)
        };

        public static bool UserAskedForAction(string toolName, string question) =>
            !ActionKeywords.TryGetValue(toolName, out var keywords) || keywords.IsMatch(question);

        // ---------- Did the AI invent a detail? ----------

        private static readonly HashSet<string> TextArgs = new() { "reason", "description", "name" };
        private static readonly HashSet<string> DateArgs = new() { "fromDate", "toDate" };

        // Common words that prove nothing: "Reason for the leave" must not pass just because the user wrote "leave".
        private static readonly HashSet<string> GenericWords = new()
            { "leave", "leaves", "request", "requests", "reason", "purchase", "apply", "need", "want", "the", "for", "and", "with", "this", "that", "please", "day", "days",
              "casual", "sick", "earned", "unpaid" };

        // Words that mean the user gave a date. Typos are allowed, see HasDateWord.
        private static readonly string[] DateWords =
        {
            "today", "tomorrow", "yesterday", "tmr", "tmrw",
            "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday",
            "mon", "tue", "wed", "thu", "fri", "sat", "sun", "next", "week", "month",
            "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec",
            "january", "february", "march", "april", "june", "july", "august", "september", "october", "november", "december"
        };

        // Argument names whose values the user never gave (the model made them up).
        //  - leaveType: the user must have written that type (typos allowed): "casula" = Casual
        //  - reason/description/name: at least one real word of it (not "leave", "casual", a date...) must come from the user
        //  - dates: the user must have written a number, a weekday, "today", "tomorrow", a month...
        //  - id: the number must appear in the user's messages
        public static List<string> FindInventedArguments(ToolCall call, string userText)
        {
            var invented = new List<string>();
            if (call.Arguments.ValueKind != JsonValueKind.Object) return invented;

            var userWords = Regex.Split(userText.ToLowerInvariant(), @"[^a-z0-9]+").ToHashSet();
            foreach (var arg in call.Arguments.EnumerateObject())
            {
                var value = arg.Value.ValueKind == JsonValueKind.String ? arg.Value.GetString() ?? "" : arg.Value.GetRawText();
                var ok = arg.Name switch
                {
                    "leaveType" => userWords.Any(u => IsSameWord(value.ToLowerInvariant(), u)),
                    _ when TextArgs.Contains(arg.Name) =>
                        Regex.Split(value.ToLowerInvariant(), @"[^a-z0-9]+").Any(w => w.Length >= 3 && !GenericWords.Contains(w) && !HasDateWord(w) && userWords.Any(u => IsSameWord(w, u))),
                    _ when DateArgs.Contains(arg.Name) => HasDateWord(userText),
                    "id" => userWords.Contains(value),
                    _ => true
                };
                if (!ok) invented.Add(arg.Name);
            }
            return invented;
        }

        // True if the user wrote any number or a date word. Long words allow more typos: "tommorw", "towmoorow" = "tomorrow".
        public static bool HasDateWord(string userText)
        {
            if (userText.Any(char.IsDigit)) return true;
            var words = Regex.Split(userText.ToLowerInvariant(), @"[^a-z]+").Where(w => w.Length > 0);
            return words.Any(u => DateWords.Any(d =>
            {
                if (u == d) return true;
                var allowed = d.Length >= 7 ? 3 : d.Length >= 5 ? 1 : 0;
                return allowed > 0 && Math.Abs(u.Length - d.Length) <= allowed && EditDistance(u, d) <= allowed;
            }));
        }

        // Same word, allowing small spelling mistakes: "casula" = "casual", "sik" = "sick".
        // Allowed typos: 0 for words up to 3 letters, 1 for 4-5 letters, 2 for 6+ letters.
        private static bool IsSameWord(string word, string userWord)
        {
            if (word == userWord) return true;
            var allowed = word.Length <= 3 ? 0 : word.Length <= 5 ? 1 : 2;
            return allowed > 0 && Math.Abs(word.Length - userWord.Length) <= allowed && EditDistance(word, userWord) <= allowed;
        }

        // Number of single-letter changes (insert, delete, replace) to turn a into b.
        private static int EditDistance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (var j = 0; j <= b.Length; j++) d[0, j] = j;
            for (var i = 1; i <= a.Length; i++)
                for (var j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length];
        }

        // ---------- Other ----------

        // True if the text is only JSON like {"name": "...", "arguments": {...}} (never shown to the user).
        public static bool LooksLikeToolCall(string text)
        {
            var t = text.Trim().Trim('`').Trim();
            if (t.StartsWith("json", StringComparison.OrdinalIgnoreCase)) t = t[4..].Trim();
            return (t.StartsWith("{") || t.StartsWith("[")) && t.Contains("\"name\"") && (t.Contains("\"arguments\"") || t.Contains("\"parameters\""));
        }

        // Date facts for prompts, so the AI can turn "tomorrow" into a real date.
        public static string DatesLine(DateTime today) =>
            $"Today (IST) is {today:yyyy-MM-dd} ({today:dddd}). Tomorrow is {today.AddDays(1):yyyy-MM-dd} ({today.AddDays(1):dddd}). " +
            $"Day after tomorrow is {today.AddDays(2):yyyy-MM-dd}. The user may make spelling mistakes; understand what they mean.";
    }
}
