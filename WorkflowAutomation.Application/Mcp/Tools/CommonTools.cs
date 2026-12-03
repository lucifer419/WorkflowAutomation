using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WorkflowAutomation.Application.Interfaces;
using WorkflowAutomation.Domain.DTO;
using WorkflowAutomation.Infrastructure.Data;
using WorkflowAutomation.Infrastructure.Rag;

namespace WorkflowAutomation.Application.Mcp.Tools
{
    // ===== Tools for EVERY logged-in user =====

    public class GetMyProfileTool : IMcpTool
    {
        private readonly IUserService _users;
        public GetMyProfileTool(IUserService users) => _users = users;

        public string Name => "get_my_profile";
        public string Description => "Get the current user's profile: name, email, role, department and manager.";
        public object InputSchema => ToolArgs.NoInput;
        public bool IsAllowed(string role) => true;

        public async Task<object> RunAsync(JsonElement args, McpUser user) =>
            await _users.GetCurrentAsync(user.UserId) ?? throw new InvalidOperationException("User not found.");
    }

    public class SearchPoliciesTool : IMcpTool
    {
        public const string ToolName = "search_policies";

        private readonly IOllamaClient _ollama;
        private readonly IPolicyVectorStore _vectors;
        private readonly ApplicationDbContext _context;
        private readonly RagOptions _options;

        public SearchPoliciesTool(IOllamaClient ollama, IPolicyVectorStore vectors, ApplicationDbContext context, RagOptions options)
        {
            _ollama = ollama;
            _vectors = vectors;
            _context = context;
            _options = options;
        }

        public string Name => ToolName;
        public string Description => "Search the company policy documents (leave, travel, HR rules...) and return the most relevant text.";
        public object InputSchema => new
        {
            type = "object",
            properties = new { query = new { type = "string", description = "What to search for, e.g. 'sick leave rules'." } },
            required = new[] { "query" }
        };
        public bool IsAllowed(string role) => true;

        // Same RAG search as the policy chat: question -> embedding -> nearest chunks in pgvector.
        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var query = ToolArgs.GetString(args, "query") ?? throw new InvalidOperationException("query is required.");
            var embedding = (await _ollama.EmbedAsync(new[] { _options.QueryPrefix + query }))[0];
            var matches = await _vectors.SearchAsync(embedding, _options.TopK);

            var docIds = matches.Select(m => m.DocumentId).Distinct().ToList();
            var titles = await _context.PolicyDocuments.AsNoTracking()
                .Where(d => docIds.Contains(d.Id))
                .ToDictionaryAsync(d => d.Id, d => d.Title);

            return matches
                .Where(m => titles.ContainsKey(m.DocumentId))
                .Select(m => new { documentId = m.DocumentId, title = titles[m.DocumentId], page = m.Page, text = m.Content })
                .ToList();
        }
    }

    public class ListDepartmentsTool : IMcpTool
    {
        private readonly IDepartmentService _departments;
        public ListDepartmentsTool(IDepartmentService departments) => _departments = departments;

        public string Name => "list_departments";
        public string Description => "List departments with how many users each has. Optional name search.";
        public object InputSchema => new
        {
            type = "object",
            properties = new { search = new { type = "string", description = "Part of the department name (optional)." } }
        };
        public bool IsAllowed(string role) => true;

        public async Task<object> RunAsync(JsonElement args, McpUser user) =>
            (await _departments.SearchAsync(new DepartmentFilter { Search = ToolArgs.GetString(args, "search"), PageSize = 100 })).Items;
    }

    public class GetMyPurchaseRequestsTool : IMcpTool
    {
        private readonly IPurchaseRequestService _requests;
        public GetMyPurchaseRequestsTool(IPurchaseRequestService requests) => _requests = requests;

        public string Name => "get_my_purchase_requests";
        public string Description => "List purchase requests created by the current user (latest 20). Optional status filter.";
        public object InputSchema => new
        {
            type = "object",
            properties = new
            {
                status = new { type = "string", description = "Filter by status (optional).", @enum = Enum.GetNames<RequestStatus>() }
            }
        };
        public bool IsAllowed(string role) => true;

        public async Task<object> RunAsync(JsonElement args, McpUser user)
        {
            var filter = new RequestFilter { Mine = true, Status = ToolArgs.GetStatus(args), PageSize = 20 };
            var result = await _requests.SearchAsync(filter, user.UserId, user.Role);
            return new { totalCount = result.TotalCount, items = result.Items.Select(PurchaseRequestSummary.From) };
        }
    }

    // Short version of a purchase request so the AI gets only useful fields.
    public static class PurchaseRequestSummary
    {
        public static object From(PurchaseRequestResponseDTO r) => new
        {
            r.Id,
            r.Name,
            r.Description,
            Status = r.Status.ToString(),
            r.CreatedByName,
            r.CreatedDate,
            r.ActionByName,
            r.ActionDate,
            r.Remarks
        };
    }
}
