using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace WorkflowAutomation.Domain.DTO
{
    public class PolicyDocument
    {
        [Key]
        public int Id { get; set; }

        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        // Original upload name.
        [MaxLength(260)]
        public string FileName { get; set; } = string.Empty;

        // Name on disk (Rag:StoragePath).
        [MaxLength(100)]
        public string StoredFileName { get; set; } = string.Empty;

        public int PageCount { get; set; }
        public int ChunkCount { get; set; }

        [ForeignKey(nameof(UploadedBy))]
        public int UploadedByUserId { get; set; }
        public User UploadedBy { get; set; } = null!;

        // UTC.
        public DateTime UploadedAt { get; set; }
        public DateTime? IndexedAt { get; set; }
    }

    public class PolicyChat
    {
        [Key]
        public int Id { get; set; }

        [ForeignKey(nameof(User))]
        public int UserId { get; set; }
        public User User { get; set; } = null!;

        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        // UTC.
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        // An ACTION tool call (JSON: { name, arguments }) waiting for the user to reply "yes" or "no".
        public string? PendingAction { get; set; }

        public List<PolicyChatMessage> Messages { get; set; } = new();
    }

    public class PolicyChatMessage
    {
        [Key]
        public int Id { get; set; }

        [ForeignKey(nameof(Chat))]
        public int ChatId { get; set; }
        public PolicyChat Chat { get; set; } = null!;

        // "user" or "assistant".
        [MaxLength(20)]
        public string Role { get; set; } = string.Empty;

        public string Content { get; set; } = string.Empty;

        // JSON array of PolicySourceDTO (assistant messages).
        public string? Sources { get; set; }

        // UTC.
        public DateTime CreatedAt { get; set; }
    }
}
