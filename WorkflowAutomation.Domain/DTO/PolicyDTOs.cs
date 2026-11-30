namespace WorkflowAutomation.Domain.DTO
{
    public class PolicyDocumentDTO
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
        public int PageCount { get; set; }
        public int ChunkCount { get; set; }
        public string? UploadedByName { get; set; }
        public DateTime UploadedAt { get; set; }
        public DateTime? IndexedAt { get; set; }
    }

    public class PolicyFilter : PageQuery
    {
        public string? Search { get; set; }
    }

    public class AskPolicyRequest
    {
        // Null starts a new chat.
        public int? ChatId { get; set; }
        public string Question { get; set; } = string.Empty;
    }

    public class PolicySourceDTO
    {
        public int DocumentId { get; set; }
        public string Title { get; set; } = string.Empty;
        public int Page { get; set; }
    }

    public class PolicyAnswerDTO
    {
        public int ChatId { get; set; }
        public string Answer { get; set; } = string.Empty;
        public List<PolicySourceDTO> Sources { get; set; } = new();
    }

    public class PolicyChatDTO
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
    }

    public class PolicyChatMessageDTO
    {
        public int Id { get; set; }
        public string Role { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public List<PolicySourceDTO> Sources { get; set; } = new();
        public DateTime CreatedAt { get; set; }
    }

    public class PolicyFileDTO
    {
        public string Path { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;
    }
}
