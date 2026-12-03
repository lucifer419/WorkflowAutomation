using System.Text.Json;
using WorkflowAutomation.Domain.DTO;

namespace WorkflowAutomation.Application.Mcp
{
    // Small helpers to read tool arguments safely (missing/empty -> null).
    public static class ToolArgs
    {
        // Schema for a tool that takes no input.
        public static readonly object NoInput = new { type = "object", properties = new { } };

        public static string? GetString(JsonElement args, string name)
        {
            if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var value))
                return null;
            var text = value.ValueKind == JsonValueKind.String ? value.GetString() : value.ToString();
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        // Required text argument; throws a clear error if missing or too long.
        public static string RequireString(JsonElement args, string name, int maxLength)
        {
            var text = GetString(args, name) ?? throw new InvalidOperationException($"{name} is required.");
            return text.Length <= maxLength ? text : throw new InvalidOperationException($"{name} must be {maxLength} characters or fewer.");
        }

        public static int RequireInt(JsonElement args, string name) =>
            GetInt(args, name) ?? throw new InvalidOperationException($"{name} is required.");

        // Date in "yyyy-MM-dd" format, e.g. "2026-12-05".
        public static DateTime RequireDate(JsonElement args, string name)
        {
            var text = GetString(args, name) ?? throw new InvalidOperationException($"{name} is required (yyyy-MM-dd).");
            return DateTime.TryParseExact(text, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var date)
                ? date
                : throw new InvalidOperationException($"{name} must be a date in yyyy-MM-dd format.");
        }

        // Optional "status" argument: Pending, Approved, Rejected or Cancelled.
        public static RequestStatus? GetStatus(JsonElement args)
        {
            var text = GetString(args, "status");
            if (text == null) return null;
            return Enum.TryParse<RequestStatus>(text, true, out var status) && Enum.IsDefined(status)
                ? status
                : throw new InvalidOperationException("status must be Pending, Approved, Rejected or Cancelled.");
        }

        public static int? GetInt(JsonElement args, string name)
        {
            if (args.ValueKind != JsonValueKind.Object || !args.TryGetProperty(name, out var value))
                return null;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
                return number;
            if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out number))
                return number;
            return null;
        }
    }
}
