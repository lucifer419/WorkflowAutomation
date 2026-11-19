using System.ComponentModel.DataAnnotations;

namespace WorkflowAutomation.Domain.DTO
{
    public class AuditLog
    {
        [Key]
        public int Id { get; set; }

        [Required, MaxLength(100)]
        public string Action { get; set; } = string.Empty;

        public int? ActorUserId { get; set; }

        [MaxLength(50)]
        public string? EntityType { get; set; }

        public int? EntityId { get; set; }

        public string? Details { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
